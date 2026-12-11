using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Curve-shaped stance transitions, driven through springs.
///
/// A stance change starts a short "path" from the old pose to the new one:
///   target(t) = from + (to - from) * blend(t) + arc(t) * ArcStrength,   t: 0 -> 1 over `duration`
/// blend(t) shapes the timing per axis (0..1, can overshoot), arc(t) adds a detour that is 0 at both ends
/// (e.g. the muzzle dips then rises). The closed-form springs then FOLLOW this moving target, so the
/// curve gives the shape and the spring adds weight/overshoot, stable at any FPS.
///
/// Curves live in BepInEx\config\shwng.autostances.curves.json; edits are picked up while the game runs.
/// </summary>
public static class CurveTransition
{
    private static readonly string[] Axes = { "pitch", "yaw", "roll", "right", "up", "forward" };

    private sealed class Def
    {
        public float Duration = 0.35f;
        public AnimationCurve[] Blend = new AnimationCurve[6];
        public AnimationCurve[] Arc = new AnimationCurve[6];
        public AnimationCurve Ads; // only for "...>Aim": how far ADS (camera/weapon to the sight) has engaged, 0..1
    }

    // Keys: "HighReady" (into a stance from anywhere), "HighReady>LowReady" (specific pair),
    // "HighReady>Aim" (from a stance into ADS), "Aim" (into ADS from anywhere), "Aim>HighReady" (leaving ADS).
    private static readonly Dictionary<string, Def> Defs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly AnimationCurve DefaultBlend = Curve(new[] { 0f, 0f }, new[] { 1f, 1f });

    private static Def _active;
    private static string _activeKey = "";
    private static bool _toAds;
    private static float _t = 1f;
    private static float _duration = 1f;
    private static Vector3 _fromRot, _fromPos;
    private static Vector3 _lastRot, _lastPos;

    private static string _path;
    private static DateTime _fileTime;
    private static float _nextFileCheck;

    public static float Progress => _t;
    public static float Duration => _duration;
    public static string ActiveKey => _activeKey;
    public static string LoadError { get; private set; }

    /// <summary>True while an into-ADS transition with an "ads" curve is driving how far ADS has engaged.</summary>
    public static bool DrivesAds => _toAds && _active?.Ads != null && Settings.CurvesEnabled.Value;

    /// <summary>ADS engagement 0..1 from the active "...>Aim" curve (1 once the transition is done).</summary>
    public static float AdsValue => _t >= 1f || _active?.Ads == null ? 1f : Mathf.Clamp01(_active.Ads.Evaluate(_t));

    // ---------- runtime ----------

    public static void Reset()
    {
        _active = null;
        _activeKey = "";
        _toAds = false;
        _t = 1f;
        _fromRot = _fromPos = _lastRot = _lastPos = Vector3.zero;
    }

    /// <summary>Endpoint index for ADS; stances use their enum value (0..4).</summary>
    public const int Aim = 5;

    // Curve keys for every endpoint and every pair, built once: a stance change allocates nothing.
    private static readonly string[] Names = BuildNames();
    private static readonly string[,] PairKeys = BuildPairKeys();

    private static string[] BuildNames()
    {
        var names = new string[Aim + 1];
        for (int i = 0; i < Aim; i++)
            names[i] = ((Stance)i).ToString();
        names[Aim] = "Aim";
        return names;
    }

    private static string[,] BuildPairKeys()
    {
        var keys = new string[Aim + 1, Aim + 1];
        for (int f = 0; f <= Aim; f++)
        for (int t = 0; t <= Aim; t++)
            keys[f, t] = Names[f] + ">" + Names[t];
        return keys;
    }

    private static bool Pick(string key)
    {
        if (!Defs.TryGetValue(key, out Def def))
            return false;
        _active = def;
        _activeKey = key;
        return true;
    }

    /// <summary>
    /// Begin a transition, starting from wherever the previous target was.
    /// `from` / `to` are (int)Stance values, or <see cref="Aim"/> for ADS. The most specific curve wins:
    /// "from>to", then "to" (and for ADS finally "Default").
    /// </summary>
    public static void Start(int from, int to, float weightScale)
    {
        _toAds = to == Aim;
        _active = null;
        _activeKey = "";
        if (!Pick(PairKeys[from, to]) && !Pick(Names[to]) && _toAds)
            Pick(Names[(int)Stance.Default]);

        _fromRot = _lastRot;
        _fromPos = _lastPos;
        _t = 0f;
        // ADS Duration Scale only shortens the generic fallback; authored "...>Aim" / "Aim" curves keep their timing.
        bool fallbackAds = _toAds && (_activeKey == "Default" || _activeKey == "");
        float scale = Settings.CurveDurationScale.Value * (fallbackAds ? Settings.CurveAdsDurationScale.Value : 1f);
        if (_toAds)
            scale /= Mathf.Max(0.05f, Settings.AdsTransitionSpeed.Value);
        if (from == Aim)
            scale /= Mathf.Max(0.05f, Settings.ExitSpeed);
        if (!_toAds && from != Aim)
            scale /= Mathf.Max(0.05f, Settings.AdsTransitionSpeed.Value); // stance to stance: same slider
        _duration = Mathf.Max(0.01f, (_active?.Duration ?? 0.3f) * scale / Mathf.Max(weightScale, 0.1f));
    }

    /// <summary>Spring targets for this frame. Pose values are read live, so F12 sliders still work mid-transition.</summary>
    public static void Evaluate(Vector3 toRot, Vector3 toPos, float dt, out Vector3 rot, out Vector3 pos, float rate = 1f)
    {
        if (!Settings.CurvesEnabled.Value || _active == null || _t >= 1f)
        {
            _t = 1f;
            rot = toRot;
            pos = toPos;
        }
        else
        {
            _t = Mathf.Min(1f, _t + dt / _duration * rate);
            float arc = Settings.CurveArcStrength.Value;

            // Spring axis order: rotation (pitch, roll, yaw), position (right, BACK, up); see Settings.PoseConfig.
            // The "forward" curve drives the back axis, so its arc (meters, + = away) is negated; blends are shares.
            rot = new Vector3(
                Axis(0, _fromRot.x, toRot.x, arc),
                Axis(2, _fromRot.y, toRot.y, arc),
                Axis(1, _fromRot.z, toRot.z, arc));
            pos = new Vector3(
                Axis(3, _fromPos.x, toPos.x, arc),
                Axis(5, _fromPos.y, toPos.y, -arc),
                Axis(4, _fromPos.z, toPos.z, arc));
        }

        _lastRot = rot;
        _lastPos = pos;
    }

    private static float Axis(int i, float from, float to, float arcStrength)
    {
        float b = (_active.Blend[i] ?? DefaultBlend).Evaluate(_t);
        float a = _active.Arc[i]?.Evaluate(_t) ?? 0f;
        return from + (to - from) * b + a * arcStrength;
    }

    // ---------- file ----------

    public static void Init(string configDir)
    {
        _path = Path.Combine(configDir, "shwng.autostances.curves.json");
        if (!File.Exists(_path))
            File.WriteAllText(_path, DefaultJson);
        else
            MergeNewDefaults();
        Load();
    }

    /// <summary>
    /// Adds transitions that exist in the built-in defaults but not in the user's file (new features),
    /// without touching anything the user already has.
    /// </summary>
    private static void MergeNewDefaults()
    {
        try
        {
            var user = JObject.Parse(File.ReadAllText(_path));
            var userTransitions = user["transitions"] as JObject;
            var defaults = (JObject)JObject.Parse(DefaultJson)["transitions"];
            if (userTransitions == null)
                return;

            bool migrated = false;
            if ((int?)user["axes"] != 2)
            {
                foreach (var prop in userTransitions.Properties())
                    if (prop.Value is JObject t)
                        MigrateAxes(t);
                user["axes"] = 2;
                migrated = true;
            }

            var added = new List<string>();
            foreach (var prop in defaults.Properties())
            {
                if (userTransitions[prop.Name] != null)
                    continue;
                userTransitions[prop.Name] = prop.Value.DeepClone();
                added.Add(prop.Name);
            }
            user["_help"] = JObject.Parse(DefaultJson)["_help"];
            if (migrated)
                Plugin.Log.LogInfo("Curves file: up / forward converted to the corrected axes (same motion)");
            if (added.Count > 0 || migrated)
            {
                File.WriteAllText(_path, user.ToString(Newtonsoft.Json.Formatting.Indented));
                if (added.Count > 0)
                    Plugin.Log.LogInfo($"Curves file: added new default transitions {string.Join(", ", added)}");
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Curves file merge skipped: {e.Message}");
        }
    }

    /// <summary>
    /// Before 1.0.2 "up" drove the back/forward axis (+ = toward you) and "forward" the up/down axis (+ = up).
    /// Swap them so each name means what it says; the old "up" arc becomes a "forward" arc with the sign flipped.
    /// </summary>
    private static void MigrateAxes(JObject transition)
    {
        if (transition["blend"] is JObject blend)
            Swap(blend, false);
        if (transition["arc"] is JObject arc)
            Swap(arc, true);

        static void Swap(JObject axes, bool negateNewForward)
        {
            JToken up = axes["up"], forward = axes["forward"];
            axes.Remove("up");
            axes.Remove("forward");
            if (forward != null)
                axes["up"] = forward;
            if (up != null)
                axes["forward"] = negateNewForward ? Negate(up) : up;
        }

        static JToken Negate(JToken curve)
        {
            if (curve is not JArray keys)
                return curve;
            var result = new JArray();
            foreach (var k in keys)
                result.Add(new JArray(k[0], -(float)k[1]));
            return result;
        }
    }

    private const float FileCheckInterval = 3f;

    /// <summary>Reload the JSON when it changes on disk (checked every few seconds: a file stat is not free).</summary>
    public static void PollFile(float now)
    {
        if (_path == null || now < _nextFileCheck)
            return;
        _nextFileCheck = now + FileCheckInterval;
        try
        {
            if (File.GetLastWriteTimeUtc(_path) != _fileTime)
                Load();
        }
        catch
        {
            // file being written; try at the next check
        }
    }

    private static void Load()
    {
        try
        {
            _fileTime = File.GetLastWriteTimeUtc(_path);
            var root = JObject.Parse(File.ReadAllText(_path));
            var transitions = (JObject)root["transitions"];
            Defs.Clear();
            foreach (var prop in transitions.Properties())
            {
                if (prop.Value is not JObject j)
                    continue;
                var def = new Def { Duration = (float?)j["duration"] ?? 0.35f };
                for (int i = 0; i < Axes.Length; i++)
                {
                    def.Blend[i] = ReadCurve(j["blend"]?[Axes[i]]);
                    def.Arc[i] = ReadCurve(j["arc"]?[Axes[i]]);
                }
                def.Ads = ReadCurve(j["ads"]);
                Defs[prop.Name] = def;
            }
            LoadError = null;
            Plugin.Log.LogInfo($"Curves loaded ({Defs.Count} transitions) from {_path}");
        }
        catch (Exception e)
        {
            LoadError = e.Message;
            Plugin.Log.LogError($"Curves file error, keeping previous curves: {e.Message}");
        }
    }

    /// <summary>[[time, value], ...] -> smooth AnimationCurve (flat at both ends).</summary>
    private static AnimationCurve ReadCurve(JToken token)
    {
        if (token is not JArray arr || arr.Count == 0)
            return null;
        var keys = new List<float[]>();
        foreach (var k in arr)
            keys.Add(new[] { (float)k[0], (float)k[1] });
        return Curve(keys.ToArray());
    }

    private static AnimationCurve Curve(params float[][] points)
    {
        var curve = new AnimationCurve();
        foreach (var p in points)
            curve.AddKey(new Keyframe(p[0], p[1]));
        for (int i = 1; i < curve.length - 1; i++)
            curve.SmoothTangents(i, 0f);
        return curve;
    }

    // Our own starting curves. blend: 0..1 share of the way to the new pose. arc: degrees / meters added mid-way.
    private const string DefaultJson = @"{
  ""_help"": ""Stance transition curves. Each key is [time 0-1, value]. blend = share of the way from the old pose to the new one (0..1, may overshoot). arc = extra offset during the move, should be 0 at time 0 and 1 (pitch/yaw/roll in degrees, right/up/forward in meters; + pitch = muzzle down, + yaw = muzzle right, + roll = top of the weapon right, + right = right, + up = up, + forward = away from you). Missing axis: blend = smooth 0->1, arc = none. Keys: 'HighReady' = into a stance from anywhere, 'HighReady>LowReady' = that exact pair, 'HighReady>Aim' = from a stance into ADS, 'Aim' = into ADS from anywhere, 'Aim>HighReady' = leaving ADS. The most specific key wins. ads (only for ...>Aim) = how far the ADS camera/weapon move has engaged over the transition (0..1); it never runs ahead of the weapon. Save the file and it reloads in game within a few seconds."",
  ""axes"": 2,
  ""transitions"": {
    ""HighReady"": {
      ""duration"": 0.4,
      ""blend"": {
        ""pitch"":   [[0, 0], [0.3, 0.15], [0.75, 0.95], [1, 1]],
        ""forward"": [[0, 0], [0.45, 0.7], [1, 1]],
        ""up"":      [[0, 0], [0.5, 0.8], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.35, -0.03], [1, 0]],
        ""roll"":    [[0, 0], [0.4, 6], [1, 0]]
      }
    },
    ""LowReady"": {
      ""duration"": 0.5,
      ""blend"": {
        ""pitch"": [[0, 0], [0.4, 0.55], [0.8, 1.04], [1, 1]]
      },
      ""arc"": {
        ""forward"": [[0, 0], [0.5, 0.015], [1, 0]],
        ""roll"": [[0, 0], [0.45, -5], [1, 0]]
      }
    },
    ""Canted"": {
      ""duration"": 0.3,
      ""blend"": {
        ""roll"": [[0, 0], [0.2, 0.1], [0.75, 1.05], [1, 1]]
      },
      ""arc"": {
        ""pitch"": [[0, 0], [0.4, -3], [1, 0]],
        ""right"": [[0, 0], [0.5, 0.01], [1, 0]]
      }
    },
    ""Default"": {
      ""duration"": 0.3,
      ""arc"": {
        ""pitch"":   [[0, 0], [0.4, -4], [1, 0]],
        ""up"":      [[0, 0], [0.5, 0.02], [1, 0]]
      }
    },
    ""HighReady>Aim"": {
      ""duration"": 0.6,
      ""blend"": {
        ""pitch"":   [[0, 0], [0.3, 0.2], [0.7, 0.92], [1, 1]],
        ""forward"": [[0, 0], [0.5, 0.65], [1, 1]],
        ""up"":      [[0, 0], [0.35, 0.55], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.35, -0.045], [0.75, 0.008], [1, 0]],
        ""roll"":    [[0, 0], [0.4, -9], [0.8, 1.5], [1, 0]],
        ""pitch"":   [[0, 0], [0.65, 3], [1, 0]]
      },
      ""ads"": [[0, 0], [0.4, 0.08], [0.75, 0.75], [1, 1]]
    },
    ""LowReady>Aim"": {
      ""duration"": 0.6,
      ""blend"": {
        ""pitch"":   [[0, 0], [0.3, 0.3], [0.72, 1.04], [1, 1]],
        ""forward"": [[0, 0], [0.45, 0.6], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.4, -0.035], [1, 0]],
        ""forward"": [[0, 0], [0.35, 0.015], [1, 0]],
        ""roll"":    [[0, 0], [0.45, 7], [0.85, -1], [1, 0]]
      },
      ""ads"": [[0, 0], [0.45, 0.12], [0.8, 0.8], [1, 1]]
    },
    ""Canted>Aim"": {
      ""duration"": 0.5,
      ""blend"": {
        ""roll"":    [[0, 0], [0.25, 0.15], [0.7, 1.05], [1, 1]]
      },
      ""arc"": {
        ""pitch"":   [[0, 0], [0.4, -2.5], [1, 0]],
        ""up"":      [[0, 0], [0.4, -0.03], [1, 0]]
      },
      ""ads"": [[0, 0], [0.35, 0.15], [0.75, 0.85], [1, 1]]
    },
    ""Aim>HighReady"": {
      ""duration"": 0.5,
      ""blend"": {
        ""pitch"":   [[0, 0], [0.25, 0.1], [0.7, 1.05], [1, 1]],
        ""forward"": [[0, 0], [0.5, 0.7], [1, 1]],
        ""up"":      [[0, 0], [0.4, 0.6], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.3, -0.03], [1, 0]],
        ""roll"":    [[0, 0], [0.45, 7], [0.85, -1], [1, 0]]
      }
    },
    ""Aim>LowReady"": {
      ""duration"": 0.55,
      ""blend"": {
        ""pitch"":   [[0, 0], [0.3, 0.25], [0.75, 1.04], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.3, -0.035], [1, 0]],
        ""forward"": [[0, 0], [0.25, -0.01], [1, 0]],
        ""roll"":    [[0, 0], [0.5, -6], [1, 0]]
      }
    },
    ""Aim>Canted"": {
      ""duration"": 0.4,
      ""blend"": {
        ""roll"":    [[0, 0], [0.3, 0.2], [0.75, 1.06], [1, 1]]
      },
      ""arc"": {
        ""up"":      [[0, 0], [0.35, -0.02], [1, 0]]
      }
    },
    ""Tucked"": {
      ""duration"": 0.4,
      ""blend"": {
        ""up"":      [[0, 0], [0.3, 0.45], [0.75, 1.04], [1, 1]],
        ""yaw"":     [[0, 0], [0.4, 0.3], [1, 1]],
        ""pitch"":   [[0, 0], [0.5, 0.6], [1, 1]]
      },
      ""arc"": {
        ""forward"": [[0, 0], [0.4, -0.015], [1, 0]],
        ""roll"": [[0, 0], [0.45, -5], [1, 0]]
      }
    },
    ""Tucked>Aim"": {
      ""duration"": 0.5,
      ""blend"": {
        ""up"":      [[0, 0], [0.35, 0.35], [0.8, 1.02], [1, 1]],
        ""yaw"":     [[0, 0], [0.3, 0.4], [0.75, 1], [1, 1]],
        ""pitch"":   [[0, 0], [0.5, 0.7], [1, 1]]
      },
      ""arc"": {
        ""roll"":  [[0, 0], [0.4, 6], [0.85, -1], [1, 0]],
        ""forward"": [[0, 0], [0.45, -0.01], [1, 0]]
      },
      ""ads"": [[0, 0], [0.4, 0.1], [0.8, 0.85], [1, 1]]
    },
    ""Aim>Tucked"": {
      ""duration"": 0.4,
      ""blend"": {
        ""up"":      [[0, 0], [0.25, 0.4], [0.7, 1.04], [1, 1]],
        ""yaw"":     [[0, 0], [0.5, 0.5], [1, 1]]
      },
      ""arc"": {
        ""roll"": [[0, 0], [0.45, -5], [1, 0]]
      }
    },
    ""Aim"": {
      ""duration"": 0.4,
      ""arc"": {
        ""pitch"":   [[0, 0], [0.4, -3], [1, 0]],
        ""up"":      [[0, 0], [0.4, -0.02], [1, 0]]
      },
      ""ads"": [[0, 0], [0.3, 0.2], [1, 1]]
    }
  }
}
";
}
