using System.Collections.Generic;
using System.Reflection;
using AnimationEventSystem;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace AutoStances.Patches;

/// <summary>
/// Every weapon's animation events (MagIn, OnBoltCatch, ...) go through this one static method,
/// for every player and bot. Only the local player's weapon animator owns the consumers list
/// StanceDirector tracks, so comparing that list reference filters everything else out.
/// </summary>
public class AnimEventPatch : ModulePatch
{
    // Unique Harmony id per load, so a hot-reloaded copy and the old copy never remove each other's patches.
    public AnimEventPatch() : base(Plugin.PatchId(nameof(AnimEventPatch))) { }

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(AnimationControllerEventsTable), nameof(AnimationControllerEventsTable.AnimatorEventHandler),
            new[] { typeof(List<IEventsConsumer>), typeof(int), typeof(AnimationEventParameter) });

    [PatchPrefix]
    private static void Prefix(List<IEventsConsumer> eventsConsumers, int functionNameHash)
    {
        if (eventsConsumers == null || !ReferenceEquals(eventsConsumers, StanceDirector.MainEventConsumers))
            return;

        if (!AnimationControllerEventsTable._hashToFunctionName.TryGetValue(functionNameHash, out string name))
            return; // unknown event: nothing below can use it

        EventKicks.OnEvent(name);
        WeaponActivity.OnAnimEvent(name);
    }
}
