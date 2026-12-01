using System.Reflection;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace AutoStances.Patches;

/// <summary>
/// Player.FirearmController.SetTriggerPressed is where the player's fire input reaches the weapon.
/// HipFire may hold the first hip press until the weapon has moved into canted.
/// </summary>
public class TriggerPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public TriggerPatch() : base(Plugin.PatchId(nameof(TriggerPatch))) { }

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.SetTriggerPressed), new[] { typeof(bool) });

    [PatchPrefix]
    private static bool Prefix(Player.FirearmController __instance, bool pressed)
        => HipFire.OnTrigger(__instance, pressed);
}
