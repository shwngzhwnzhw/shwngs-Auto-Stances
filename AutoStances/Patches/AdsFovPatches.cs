using System.Reflection;
using EFT.Animations;
using EFT.CameraControl;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace AutoStances.Patches;

/// <summary>
/// The game zooms the camera to the sight's FOV (35 for optics, FOV-15 for irons) the moment you aim:
/// ProceduralWeaponAnimation.OnAimOrPoseChanged -> CameraManager.SetFov(x, 1s).
/// We hold that call while our ADS transition (StanceDirector.AdsGate) is still running and release it
/// once ADS has arrived, so the zoom happens after the weapon is up, not during the swing.
/// </summary>
public static class AdsFov
{
    [System.ThreadStatic] internal static bool InAimChange;
    internal static bool Releasing;

    private static bool _pending;
    private static float _pendingFov;
    private static bool _pendingApply;

    public static bool Pending => _pending;

    internal static void Hold(float fov, bool applyOnCamera)
    {
        _pending = true;
        _pendingFov = fov;
        _pendingApply = applyOnCamera;
    }

    public static void Clear() => _pending = false;

    /// <summary>Apply a held zoom right now (hot reload / shutdown, so the camera is never left un-zoomed while aiming).</summary>
    public static void Flush() => Tick(aiming: true, gate: float.MaxValue);

    /// <summary>Called every frame from StanceDirector.</summary>
    public static void Tick(bool aiming, float gate)
    {
        if (!_pending)
            return;
        if (!aiming)
        {
            _pending = false; // aim released before arrival: the game's own "back to hip FOV" call goes through
            return;
        }
        if (gate < Settings.AdsZoomStart.Value)
            return;

        _pending = false;
        Releasing = true;
        try
        {
            CameraManager.Instance.SetFov(_pendingFov, Settings.AdsZoomTime.Value, _pendingApply);
        }
        finally
        {
            Releasing = false;
        }
    }
}

/// <summary>Marks "this SetFov comes from the local player's aim change".</summary>
public class AimChangePatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public AimChangePatch() : base(Plugin.PatchId(nameof(AimChangePatch))) { }

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.OnAimOrPoseChanged));

    [PatchPrefix]
    private static void Prefix(ProceduralWeaponAnimation __instance)
        => AdsFov.InAimChange = ReferenceEquals(__instance, StanceDirector.MainPwa);

    [PatchPostfix]
    private static void Postfix() => AdsFov.InAimChange = false;
}

/// <summary>Holds the aim-in zoom until our ADS transition has arrived.</summary>
public class SetFovPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public SetFovPatch() : base(Plugin.PatchId(nameof(SetFovPatch))) { }

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(CameraManager), nameof(CameraManager.SetFov),
            new[] { typeof(float), typeof(float), typeof(bool) });

    [PatchPrefix]
    private static bool Prefix(float x, ref float time, bool applyFovOnCamera)
    {
        if (AdsFov.Releasing || !AdsFov.InAimChange)
            return true;

        var pwa = StanceDirector.MainPwa;
        if (pwa == null || !pwa.IsAiming)
        {
            // Leaving aim: drop any held zoom and zoom back out quickly (the game takes 1 s).
            AdsFov.Clear();
            time = Settings.AdsZoomOutTime.Value;
            return true;
        }

        if (!Settings.AdsZoomAfterAds.Value)
            return true;

        // Aiming in (or switching sights) while our ADS move hasn't arrived yet: hold the zoom.
        if (StanceDirector.AdsGate < Settings.AdsZoomStart.Value)
        {
            AdsFov.Hold(x, applyFovOnCamera);
            return false;
        }
        return true;
    }
}
