using System.Reflection;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace AutoStances.Patches;

/// <summary>Weapon inspection has no firearm operation; it starts here (FirearmsAnimator.LookTrigger).</summary>
public class LookPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public LookPatch() : base(Plugin.PatchId(nameof(LookPatch))) { }

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(FirearmsAnimator), nameof(FirearmsAnimator.LookTrigger));

    [PatchPostfix]
    private static void Postfix(FirearmsAnimator __instance)
    {
        var player = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
        if (player != null && ReferenceEquals(__instance, player.HandsController?.FirearmsAnimator))
            WeaponActivity.OnInspectStart();
    }
}
