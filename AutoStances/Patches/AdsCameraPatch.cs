using System.Reflection;
using EFT.Animations;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace AutoStances.Patches;

/// <summary>
/// Vanilla ADS: the weapon stays put and LerpCamera() slides the camera to the sight
/// (_vCameraTarget = sight position, in WeaponRoot.parent space).
///
/// Here: right after the game computes that target, keep the camera at its hip position
/// and hand the difference to StanceDirector, which moves the WEAPON there with a
/// closed-form spring. Weapon Share blends between vanilla (0) and fully weapon-to-camera (1).
/// </summary>
public class AdsCameraPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public AdsCameraPatch() : base(Plugin.PatchId(nameof(AdsCameraPatch))) { }

    private static AccessTools.FieldRef<ProceduralWeaponAnimation, Vector3> _cameraByFovOffset;

    protected override MethodBase GetTargetMethod()
    {
        _cameraByFovOffset = AccessTools.FieldRefAccess<ProceduralWeaponAnimation, Vector3>("_cameraByFOVOffset");
        return AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.CalculateCameraPosition));
    }

    [PatchPostfix]
    private static void Postfix(ProceduralWeaponAnimation __instance)
    {
        if (!ReferenceEquals(__instance, StanceDirector.MainPwa))
            return;

        if (!CanUse(__instance))
        {
            StanceDirector.SetAdsTarget(Vector3.zero, false);
            return;
        }

        // Where the camera sits when not aiming (same formula as the game's hip branch).
        Vector3 hip = __instance.HandsContainer.CameraOffset + _cameraByFovOffset(__instance) + __instance.TurnAway.CameraShift;

        // The sight position the game measured already includes the offset we applied this frame; remove it.
        Vector3 sight = __instance._vCameraTarget - StanceDirector.AdsAppliedParentSpace;

        // ADS gate: while the stance springs are still on their way back from high/low ready, the sight is
        // somewhere above/below the eye. Moving the camera (or the weapon) to it now puts the camera inside a
        // tilted weapon. So ADS only engages as the stance resets: gate 0 = stay at hip, 1 = full ADS.
        float gate = StanceDirector.AdsGate;

        float share = Settings.AdsWeaponToCamera.Value ? Settings.AdsWeaponShare.Value : 0f;
        StanceDirector.SetAdsTarget((hip - sight) * share * gate, true);

        // Fully aimed camera: hip for share = 1, the sight for share = 0. Blended from hip by the gate.
        Vector3 aimed = Vector3.Lerp(sight, hip, share);
        __instance._vCameraTarget = Vector3.Lerp(hip, aimed, gate);
    }

    private static bool CanUse(ProceduralWeaponAnimation pwa)
        => pwa.IsAiming &&
           pwa.ScopeAimTransforms.Count > 0 &&
           Mathf.Approximately(pwa.BlindfireBlender.Value, 0f) &&
           !pwa.IsMountedState &&
           !pwa.InLeftStance &&
           pwa.HandsContainer.WeaponRoot != null && pwa.HandsContainer.WeaponRootAnim != null;
}
