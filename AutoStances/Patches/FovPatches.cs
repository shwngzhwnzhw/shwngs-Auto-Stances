using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using EFT.Settings.Game;
using EFT.UI;
using EFT.UI.Settings;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace AutoStances.Patches;

/// <summary>
/// The game clamps FOV to 50-75 with a compiler-generated lambda inside GameSettingsGroup.
/// Instead of hard-coding its name (which changes between game versions), find it by behaviour:
/// the int(int) method that maps 0 -> 50 and 1000 -> 75.
/// </summary>
public class FovClampPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public FovClampPatch() : base(Plugin.PatchId(nameof(FovClampPatch))) { }

    protected override MethodBase GetTargetMethod()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var candidates = new System.Collections.Generic.List<MethodInfo>();
        foreach (Type nested in typeof(GameSettingsGroup).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (MethodInfo m in nested.GetMethods(all))
            {
                var ps = m.GetParameters();
                if (m.ReturnType == typeof(int) && ps.Length == 1 && ps[0].ParameterType == typeof(int))
                    candidates.Add(m);
            }
        }

        // 1) Read the IL: the clamp lambda loads the constants 50 and 75 (ldc.i4.s 50 / ldc.i4.s 75).
        //    No invocation needed, so it can't be fooled by an existing patch or a runtime quirk.
        foreach (MethodInfo m in candidates)
        {
            byte[] il = m.GetMethodBody()?.GetILAsByteArray();
            if (il != null && ContainsLdcI4S(il, 50) && ContainsLdcI4S(il, 75))
                return m;
        }

        // 2) Fallback: call each candidate and check its behaviour.
        string tried = "";
        foreach (MethodInfo m in candidates)
        {
            try
            {
                object target = m.IsStatic ? null : FormatterServices.GetUninitializedObject(m.DeclaringType);
                int lo = (int)m.Invoke(target, new object[] { 0 });
                int hi = (int)m.Invoke(target, new object[] { 1000 });
                tried += $" {m.DeclaringType.Name}.{m.Name}(0)={lo},(1000)={hi};";
                if (lo == 50 && hi == 75)
                    return m;
            }
            catch (Exception e)
            {
                tried += $" {m.DeclaringType.Name}.{m.Name}: {e.GetType().Name};";
            }
        }
        throw new MissingMethodException($"FOV clamp method not found in GameSettingsGroup ({candidates.Count} candidates:{tried})");
    }

    private static bool ContainsLdcI4S(byte[] il, byte value)
    {
        for (int i = 0; i + 1 < il.Length; i++)
            if (il[i] == 0x1F && il[i + 1] == value)
                return true;
        return false;
    }

    [PatchPostfix]
    private static void Postfix(int x, ref int __result)
    {
        if (Settings.FovExpand.Value)
            __result = Mathf.Clamp(x, Settings.FovMin.Value, Settings.FovMax.Value);
    }
}

/// <summary>Re-binds the FOV slider in the settings screen with the extended range.</summary>
public class FovSliderPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public FovSliderPatch() : base(Plugin.PatchId(nameof(FovSliderPatch))) { }

    private static FieldInfo _sliderField;
    private static FieldInfo _settingsField;

    protected override MethodBase GetTargetMethod()
    {
        const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        _sliderField = AccessTools.Field(typeof(GameSettingsTab), "_fov")
                       ?? throw new MissingFieldException("GameSettingsTab._fov");
        _settingsField = typeof(GameSettingsTab).GetFields(inst).FirstOrDefault(f => f.FieldType == typeof(GameSettingsGroup))
                         ?? throw new MissingFieldException("GameSettingsTab GameSettingsGroup field");
        return AccessTools.Method(typeof(GameSettingsTab), nameof(GameSettingsTab.Show));
    }

    [PatchPostfix]
    private static void Postfix(GameSettingsTab __instance)
    {
        if (!Settings.FovExpand.Value)
            return;

        var slider = _sliderField.GetValue(__instance) as NumberSlider;
        var group = _settingsField.GetValue(__instance) as GameSettingsGroup;
        if (slider == null || group == null)
            return;

#pragma warning disable CS0618 // the game itself still binds the FOV slider with this API
        SettingsTab.BindNumberSliderToSetting(slider, group.FieldOfView, Settings.FovMin.Value, Settings.FovMax.Value);
#pragma warning restore CS0618
    }
}
