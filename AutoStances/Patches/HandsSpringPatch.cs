using System.Reflection;
using EFT.Animations;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace AutoStances.Patches;

/// <summary>
/// Adds the stance offsets to the local player's hands springs.
/// No simulation happens here: Spring.Get() is called many times per frame,
/// so it only adds the value StanceDirector already computed this frame.
/// </summary>
public class HandsSpringPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public HandsSpringPatch() : base(Plugin.PatchId(nameof(HandsSpringPatch))) { }

    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Spring), nameof(Spring.Get));

    [PatchPostfix]
    private static void Postfix(Spring __instance, ref Vector3 __result)
    {
        if (ReferenceEquals(__instance, StanceDirector.HandsRotationSpring))
            __result += StanceDirector.RotationOffset;
        else if (ReferenceEquals(__instance, StanceDirector.HandsPositionSpring))
            __result += StanceDirector.PositionOffset;
    }
}
