using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// "Is the local player's weapon busy?" — reloading, inspecting, checking/clearing a malfunction.
///
/// Reload / malfunction / weapon checks are firearm OPERATIONS: classified by the operation's class
/// (and base classes) name, cached per type, so it keeps working when the game renames internals.
/// Inspecting has no operation: it starts with FirearmsAnimator.LookTrigger() (LookPatch) and ends on
/// the IdleStart animation event, aiming, a shot, or a timeout.
/// </summary>
public static class WeaponActivity
{
    private static readonly Dictionary<Type, string> Kinds = new();

    private static float _inspectUntil = -1f;
    private static float _busyUntil = -1f;

    public static void Reset()
    {
        _inspectUntil = -1f;
        _busyUntil = -1f;
    }

    /// <summary>Called by LookPatch when the local player starts inspecting the weapon.</summary>
    public static void OnInspectStart() => _inspectUntil = Time.time + 8f; // safety timeout

    /// <summary>Called by AnimEventPatch for the local player's weapon animation events.</summary>
    public static void OnAnimEvent(string name)
    {
        switch (name)
        {
            case "IdleStart":
                _inspectUntil = -1f;
                break;

            // The weapon was changed (mod, stock, magazine): re-read its cached devices and stats now,
            // instead of waiting for their slow periodic refresh.
            case "ModChanged":
            case "FoldOn":
            case "FoldOff":
            case "MagIn":
                WeaponDevices.Invalidate();
                TacSprint.Invalidate();
                break;
        }
    }

    public static void CancelInspect() => _inspectUntil = -1f;

    public static bool IsBusy(Player.FirearmController firearm, float now)
    {
        if (Classify(firearm?.CurrentOperation) != null || now < _inspectUntil)
        {
            _busyUntil = now + Settings.BusyHold.Value;
            return true;
        }

        // Short hold after the activity ends, so the weapon doesn't flick between steps of a reload.
        return now < _busyUntil;
    }

    private static string Classify(object operation)
    {
        if (operation == null)
            return null;

        Type type = operation.GetType();
        if (Kinds.TryGetValue(type, out string cached))
            return cached;

        string kind = null;
        for (Type t = type; t != null && kind == null; t = t.BaseType)
        {
            string n = t.Name;
            if (n.Contains("Reload") || n == "InsertMagOperation" || n == "PullOutMagOperation")
                kind = "reloading";
            else if (n.Contains("Malfunction"))
                kind = "malfunction";
            else if (n == "UtilityOperation")
                kind = "checking weapon";
        }

        Kinds[type] = kind;
        return kind;
    }
}
