using System;
using System.Diagnostics;
using AutoStances.Patches;
using BepInEx;
using BepInEx.Logging;
using SPT.Reflection.Patching;
using UnityEngine;

namespace AutoStances;

[BepInPlugin("shwng.autostances", "shwng's Auto Stances", "1.0.0")]
[BepInDependency("com.SPT.core")]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;

    // Different for every (hot) load of this assembly.
    private static readonly string LoadId = DateTime.Now.Ticks.ToString();
    internal static string PatchId(string patchName) => $"shwng.autostances.{patchName}.{LoadId}";


    private void Awake()
    {
        Log = Logger;

        // Config first, so patches can never see unbound settings.
        // (Bind also turns BepInEx's save-on-every-change off; changes are saved from Update, see SaveDelay.)
        Settings.Bind(Config);
        Config.SettingChanged += OnSettingChanged;
        CurveTransition.Init(BepInEx.Paths.ConfigPath);
        Settings.CameraOffsetEnabled.SettingChanged += (_, _) => StanceDirector.MarkCameraDirty();
        Settings.CameraRight.SettingChanged += (_, _) => StanceDirector.MarkCameraDirty();
        Settings.CameraUp.SettingChanged += (_, _) => StanceDirector.MarkCameraDirty();
        Settings.CameraForward.SettingChanged += (_, _) => StanceDirector.MarkCameraDirty();

        // Each patch is isolated: if a game update breaks one, the others keep working.
        TryEnable(new HandsSpringPatch());
        TryEnable(new AdsCameraPatch());
        TryEnable(new AnimEventPatch());
        TryEnable(new AimChangePatch());
        TryEnable(new SetFovPatch());
        TryEnable(new LookPatch());
        TryEnable(new TriggerPatch());
        TryEnable(new FovClampPatch());
        TryEnable(new FovSliderPatch());

        Log.LogInfo("AutoStances loaded");
    }

    private static readonly System.Collections.Generic.List<ModulePatch> Patches = new();

    private static void TryEnable(ModulePatch patch)
    {
        try
        {
            patch.Enable();
            Patches.Add(patch);
        }
        catch (Exception e)
        {
            Log.LogError($"{patch.GetType().Name} disabled: {e.Message}");
        }
    }

    // Lets BepInEx ScriptEngine hot-reload this plugin without restarting the game:
    // the old copy removes its patches and offsets before the new one loads.
    private void OnDestroy()
    {
        Config.SettingChanged -= OnSettingChanged;
        if (_saveRequested || _saveAt >= 0f)
            SaveConfig(); // a change made within the last second must not be lost (hot reload, game exit)

        foreach (var patch in Patches)
        {
            try { patch.Disable(); } catch { /* already gone */ }
        }
        Patches.Clear();
        StanceDirector.Shutdown();
    }

    // ---------- config saving ----------
    // BepInEx would rewrite the whole cfg on every change (every frame while an F12 slider is dragged).
    // Instead: one save, SaveDelay after the last change.
    private const float SaveDelay = 1f;
    private bool _saveRequested;
    private float _saveAt = -1f;

    private void OnSettingChanged(object sender, BepInEx.Configuration.SettingChangedEventArgs e) => _saveRequested = true;

    private void SaveConfig()
    {
        _saveRequested = false;
        _saveAt = -1f;
        try
        {
            Config.Save();
        }
        catch (Exception e)
        {
            Log.LogWarning($"Config save failed: {e.Message}");
        }
    }

    // ---------- error back-off ----------
    // If Tick throws every frame (e.g. after a game update), each throw costs ~5 us and ~1 KB of garbage.
    // After ErrorsBeforePause quick failures Tick rests for ErrorPause seconds, then tries once more.
    private const int ErrorsBeforePause = 5;
    private const float ErrorPause = 2f;
    private const float ErrorLogInterval = 5f;
    private int _errorStreak, _errorTotal;
    private float _lastErrorTime = -999f, _pausedUntil = -1f, _nextErrorLog = -1f;

    private void Update()
    {
        float now = Time.unscaledTime;

        if (Settings.DefaultStanceKey.Value.MainKey != KeyCode.None && Settings.DefaultStanceKey.Value.IsDown())
            Settings.DefaultStanceEnabled.Value = !Settings.DefaultStanceEnabled.Value;

        if (_saveRequested)
        {
            _saveRequested = false;
            _saveAt = now + SaveDelay;
        }
        if (_saveAt >= 0f && now >= _saveAt)
            SaveConfig();

        if (now < _pausedUntil)
            return;

        try
        {
            CurveTransition.PollFile(now);
            Perf.Frame(now);
            long started = Perf.Begin();
            StanceDirector.Tick(Time.deltaTime);
            Perf.EndTick(started);

            if (_errorStreak > 0 && now - _lastErrorTime > 1f)
                _errorStreak = 0;
        }
        catch (Exception e)
        {
            _errorTotal++;
            _errorStreak++;
            _lastErrorTime = now;
            bool pause = _errorStreak >= ErrorsBeforePause;
            if (pause)
                _pausedUntil = now + ErrorPause;

            // Never spam the log every frame
            if (now >= _nextErrorLog)
            {
                _nextErrorLog = now + ErrorLogInterval;
                Log.LogError($"Tick failed ({_errorTotal} so far{(pause ? ", resting between tries" : "")}): {e}");
            }
        }
    }
}

/// <summary>
/// Optional in-game cost measurement ("3. Debug" > Log Performance, off by default).
/// Off: one bool read per frame. On: a few Stopwatch timestamps per frame, no allocations;
/// one log line every 10 seconds.
/// </summary>
internal static class Perf
{
    private const float Interval = 10f;

    private static bool _on;
    private static float _nextReport;
    private static long _tickSum, _tickMax, _raySum, _rayMax;
    private static int _frames, _rayFrames, _rayCasts;

    /// <summary>Once per frame, before the measured code.</summary>
    public static void Frame(float now)
    {
        bool want = Settings.LogPerformance.Value;
        if (want != _on)
        {
            _on = want;
            Clear();
            _nextReport = now + Interval;
            return;
        }
        if (!_on || now < _nextReport)
            return;

        _nextReport = now + Interval;
        Report();
        Clear();
    }

    /// <summary>Start time, or 0 while measuring is off.</summary>
    public static long Begin() => _on ? Stopwatch.GetTimestamp() : 0L;

    public static void EndTick(long started)
    {
        if (started == 0L)
            return;
        long t = Stopwatch.GetTimestamp() - started;
        _tickSum += t;
        if (t > _tickMax) _tickMax = t;
        _frames++;
    }

    public static void EndRays(long started, int casts)
    {
        if (started == 0L)
            return;
        long t = Stopwatch.GetTimestamp() - started;
        _raySum += t;
        if (t > _rayMax) _rayMax = t;
        _rayFrames++;
        _rayCasts += casts;
    }

    private static void Clear()
    {
        _tickSum = _tickMax = _raySum = _rayMax = 0L;
        _frames = _rayFrames = _rayCasts = 0;
    }

    private static double Us(long ticks) => ticks * 1e6 / Stopwatch.Frequency;

    private static void Report()
    {
        if (_frames == 0)
            return;
        // Tick includes the rays. Ray numbers: per SphereCast on average, and the worst single frame.
        Plugin.Log.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "perf {0:0} s: {1} frames | Tick avg {2:0.0} us, max {3:0.0} us | tight-space rays: {4} casts ({5:0.0}/s) in {6} frames, avg {7:0.0} us/cast, worst frame {8:0.0} us",
            Interval, _frames, Us(_tickSum) / _frames, Us(_tickMax),
            _rayCasts, _rayCasts / Interval, _rayFrames,
            _rayCasts > 0 ? Us(_raySum) / _rayCasts : 0.0, Us(_rayMax)));
    }
}
