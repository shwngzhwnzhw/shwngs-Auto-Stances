using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT;
using EFT.CameraControl;
using EFT.InputSystem;
using EFT.Visual;
using HarmonyLib;
using UnityEngine;

namespace AutoLight;

/// <summary>
/// For recording videos. When the tactical device key turns the weapon's devices on, it reads the average
/// brightness of a circle at the screen center: dark = laser + flashlight, bright = laser only.
/// Works with combo devices (picks the right mode) and with separate light / laser devices (turns the light off).
/// Turning off, night vision / thermal and IR-only devices stay vanilla.
/// </summary>
[BepInPlugin("shwng.autolight", "shwng's Auto Light", "0.1.0")]
public class Plugin : BaseUnityPlugin
{
    private const string Sec = "Auto Light";

    [Flags]
    private enum Kind { None = 0, Light = 1, Laser = 2, IR = 4 }

    private static Plugin _instance;
    private static ManualLogSource _log;

    private static readonly AccessTools.FieldRef<TacticalComboVisualController, List<Transform>> ModeTransforms =
        AccessTools.FieldRefAccess<TacticalComboVisualController, List<Transform>>("_ligthbeamsTransforms");

    private ConfigEntry<bool> _enabled, _showReading;
    private ConfigEntry<float> _threshold, _radius;

    private Harmony _harmony;
    private FirearmHandsInputTranslator _pending;
    private Texture2D _tex;
    private readonly Dictionary<int, Kind[]> _kinds = new Dictionary<int, Kind[]>();

    private float _reading = -1f, _readingTime = -999f;
    private bool _readingDark;

    private void Awake()
    {
        _enabled = Config.Bind(Sec, "Enabled", true, "Pick laser only / laser + light from the brightness at the screen center");
        _threshold = Config.Bind(Sec, "Dark Threshold", 0.12f, new ConfigDescription(
            "Average brightness (0 = black, 1 = white) below which the spot you look at counts as dark. Every reading is written to LogOutput.log",
            new AcceptableValueRange<float>(0f, 1f)));
        _radius = Config.Bind(Sec, "Sample Radius", 0.12f, new ConfigDescription(
            "Radius of the measured circle, as a fraction of the screen height",
            new AcceptableValueRange<float>(0.02f, 0.4f)));
        _showReading = Config.Bind(Sec, "Show Reading", false, "Show the last reading on screen for a few seconds (for tuning the threshold)");

        _instance = this;
        _log = Logger;
        _harmony = new Harmony("shwng.autolight." + Guid.NewGuid().ToString("N"));
        _harmony.Patch(AccessTools.Method(typeof(FirearmHandsInputTranslator), nameof(FirearmHandsInputTranslator.TranslateCommand)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(Plugin), nameof(TranslatePrefix))));
        Logger.LogInfo("AutoLight loaded");
    }

    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();
        if (_tex != null) Destroy(_tex);
        if (_instance == this) _instance = null;
    }

    // ---------------------------------------------------------------- input

    private static bool TranslatePrefix(FirearmHandsInputTranslator __instance, ECommand command, ref InputNode.ETranslateResult __result)
    {
        if (command != ECommand.ToggleTacticalDevice && command != ECommand.ReleaseTactical) return true;
        Plugin self = _instance;
        if (self == null || !self._enabled.Value) return true;
        try
        {
            Player player = __instance._player;
            if (player == null || !player.IsYourPlayer) return true;

            if (command == ECommand.ReleaseTactical)
            {
                // Hold mode: released before the reading finished -> nothing turns on.
                if (self._pending == __instance) self._pending = null;
                return true;
            }

            LightsState[] states = __instance.GetCurrentLightStates();
            if (states == null || states.Length == 0 || VisionDeviceOn()) return true;

            bool press = __instance.IsPressTacticalInteraction;
            bool anyOn = false;
            for (int i = 0; i < states.Length; i++) anyOn |= states[i].IsActive;

            __result = InputNode.ETranslateResult.Ignore;
            if (anyOn)
            {
                // Toggle mode: one press turns everything off (vanilla flips each device, which would turn the
                // light on and the laser off after a "bright" press). Hold mode: already on, nothing to do.
                if (!press) return false;
                for (int i = 0; i < states.Length; i++) states[i].IsActive = false;
                __instance._controller.SetLightsState(states, false, true);
                return false;
            }

            if (self._pending != null) return false;
            self._pending = __instance;
            self.StartCoroutine(self.MeasureAndApply(__instance));
            return false;
        }
        catch (Exception e)
        {
            _log.LogError(e);
            return true;
        }
    }

    private static bool VisionDeviceOn()
    {
        CameraManager cm = CameraManager.Instance;
        if (cm == null) return false;
        return (cm.NightVision != null && cm.NightVision.On) || (cm.ThermalVision != null && cm.ThermalVision.On);
    }

    private IEnumerator MeasureAndApply(FirearmHandsInputTranslator tr)
    {
        yield return new WaitForEndOfFrame();
        float lum = -1f;
        try { lum = MeasureCenter(); }
        catch (Exception e) { _log.LogError(e); }

        yield return null; // apply in the normal update, not at the end of the frame
        if (_pending != tr) yield break; // released (hold mode) or reloaded
        _pending = null;
        try { Apply(tr, lum); }
        catch (Exception e) { _log.LogError(e); }
    }

    // ---------------------------------------------------------------- brightness

    /// <summary>Average luminance (0..1) of a circle at the screen center, read from the finished frame.</summary>
    private float MeasureCenter()
    {
        int w = Screen.width, h = Screen.height;
        int r = Mathf.Clamp(Mathf.RoundToInt(_radius.Value * h), 4, 256);
        int size = r * 2;
        if (_tex == null || _tex.width != size)
        {
            if (_tex != null) Destroy(_tex);
            _tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        }
        _tex.ReadPixels(new Rect(w / 2 - r, h / 2 - r, size, size), 0, 0, false);
        Color32[] px = _tex.GetPixels32();

        double sum = 0;
        int n = 0;
        float r2 = r * r;
        for (int y = 0; y < size; y++)
        {
            float dy = y - r + 0.5f;
            for (int x = 0; x < size; x++)
            {
                float dx = x - r + 0.5f;
                if (dx * dx + dy * dy > r2) continue;
                Color32 c = px[y * size + x];
                sum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
                n++;
            }
        }
        return n == 0 ? -1f : (float)(sum / n / 255.0);
    }

    // ---------------------------------------------------------------- devices

    private void Apply(FirearmHandsInputTranslator tr, float lum)
    {
        Player player = tr._player;
        if (player == null || tr._controller == null || !ReferenceEquals(player.HandsController, tr._controller)) return;
        LightsState[] states = tr.GetCurrentLightStates();
        if (states == null || states.Length == 0) return;

        bool known = lum >= 0f;
        bool dark = known && lum < _threshold.Value;
        _reading = lum;
        _readingDark = dark;
        _readingTime = Time.time;

        Dictionary<string, TacticalComboVisualController> visuals = FindVisuals(player);
        var log = new StringBuilder();
        log.Append(known ? $"brightness {lum:F3} (threshold {_threshold.Value:F3}) -> {(dark ? "dark: laser + light" : "bright: laser only")}" : "brightness unknown -> vanilla");

        for (int i = 0; i < states.Length; i++)
        {
            states[i].IsActive = true;
            if (!known || !visuals.TryGetValue(states[i].Id, out TacticalComboVisualController vc)) continue;
            Kind[] kinds = Classify(vc);
            int pick = Pick(kinds, states[i].LightMode, dark);
            if (pick == -1) states[i].IsActive = false;
            else if (pick >= 0) states[i].LightMode = pick;
            log.Append($" | {vc.name}: {(states[i].IsActive ? "mode " + states[i].LightMode + " " + KindAt(kinds, states[i].LightMode) : "off")}");
        }

        bool press = tr.IsPressTacticalInteraction;
        bool changed = tr._controller.SetLightsState(states, false, press);
        if (!press && changed) player.PlayTacticalSound();
        _log.LogInfo(log.ToString());
    }

    private static string KindAt(Kind[] kinds, int i) => i >= 0 && i < kinds.Length ? kinds[i].ToString() : "?";

    /// <summary>
    /// Mode to use: dark = light + laser, else light, else laser; bright = laser without light, else any laser mode, else off.
    /// The current mode wins ties (keeps strobe / user choice). Returns -1 = turn off, -2 = leave as is.
    /// </summary>
    private static int Pick(Kind[] kinds, int current, bool dark)
    {
        bool anyVisible = false;
        int best = -1, bestScore = 0;
        for (int i = 0; i < kinds.Length; i++)
        {
            Kind k = kinds[i];
            bool light = (k & Kind.Light) != 0, laser = (k & Kind.Laser) != 0;
            anyVisible |= light || laser;
            int score = dark
                ? (light && laser ? 3 : light ? 2 : laser ? 1 : 0)
                : (laser && !light ? 2 : laser ? 1 : 0); // a laser mode with a small extra light beats turning the device off
            if (score > bestScore || (score == bestScore && score > 0 && i == current))
            {
                best = i;
                bestScore = score;
            }
        }
        if (!anyVisible) return -2; // IR only or unknown: vanilla
        return best;
    }

    private static Dictionary<string, TacticalComboVisualController> FindVisuals(Player player)
    {
        var map = new Dictionary<string, TacticalComboVisualController>();
        GameObject go = player.HandsController?.ControllerGameObject;
        if (go == null) return map;
        foreach (TacticalComboVisualController vc in go.GetComponentsInChildren<TacticalComboVisualController>(true))
        {
            string id = vc.LightMod?.Item?.Id;
            if (id != null) map[id] = vc;
        }
        return map;
    }

    /// <summary>What each mode (mode_001, mode_002, ...) of a device turns on, from its children.</summary>
    private Kind[] Classify(TacticalComboVisualController vc)
    {
        int key = vc.GetInstanceID();
        if (_kinds.TryGetValue(key, out Kind[] cached)) return cached;

        List<Transform> modes = ModeTransforms(vc);
        if (modes == null || modes.Count == 0) { vc.Init(); modes = ModeTransforms(vc); }
        var kinds = new Kind[modes?.Count ?? 0];
        var log = new StringBuilder($"device {vc.name}:");
        var lights = new StringBuilder();
        for (int i = 0; i < kinds.Length; i++)
        {
            Transform t = modes[i];
            var irLights = new HashSet<Light>();
            foreach (IkLight ik in t.GetComponentsInChildren<IkLight>(true))
                if (ik.Light != null) irLights.Add(ik.Light);

            Kind k = Kind.None;
            foreach (LaserBeam lb in t.GetComponentsInChildren<LaserBeam>(true))
                k |= HasAbove<IkLight>(lb.transform, t) ? Kind.IR : Kind.Laser;
            foreach (Light l in t.GetComponentsInChildren<Light>(true))
            {
                if (HasAbove<LaserBeam>(l.transform, t)) continue; // the laser dot's own light
                bool ir = irLights.Contains(l) || HasAbove<IkLight>(l.transform, t);
                k |= ir ? Kind.IR : Kind.Light;
                lights.Append($" [{i}:{l.name} {l.type} range {l.range:F1} int {l.intensity:F2} angle {l.spotAngle:F0}{(ir ? " IR" : "")}]");
            }
            kinds[i] = k;
            log.Append($" {i}={t.name}:{k}");
        }
        _log.LogInfo(log.ToString() + " lights:" + lights);
        _kinds[key] = kinds;
        return kinds;
    }

    private static bool HasAbove<T>(Transform from, Transform root) where T : Component
    {
        for (Transform t = from; t != null; t = t.parent)
        {
            if (t.GetComponent<T>() != null) return true;
            if (t == root) break;
        }
        return false;
    }

    // ---------------------------------------------------------------- debug

    private void OnGUI()
    {
        if (!_showReading.Value || Time.time - _readingTime > 4f) return;
        string text = _reading < 0f ? "brightness: ?" : $"brightness {_reading:F3} / {_threshold.Value:F3} -> {(_readingDark ? "DARK" : "BRIGHT")}";
        GUI.Label(new Rect(20, Screen.height * 0.5f + 40, 400, 24), text);
    }
}
