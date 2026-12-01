using EFT;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// "First hip shot comes from the stance": when the trigger is pressed without aiming while the weapon is
/// in high/low ready (or still on its way into canted), the press is HELD, the stance goes to Canted through
/// the normal curve + spring transition, and the press is released to the game once the weapon is there.
///
/// - Only the first shot of a burst is affected: once canted, presses go straight through.
/// - A tap (press + release while held) is not lost: we press and release for it.
/// - Never stuck: after Max Delay the shot goes anyway.
/// </summary>
public static class HipFire
{
    internal static bool Bypass;

    private static Player.FirearmController _heldFor;
    private static float _heldSince = -1f;
    private static bool _releasedWhileHeld;
    private static int _releaseFrame = -1;

    public static bool Holding => _heldSince >= 0f;

    /// <summary>The player wants to fire from the hip; StanceDirector reads this to go canted right away.</summary>
    public static bool Requested => Holding;

    public static void Reset()
    {
        _heldFor = null;
        _heldSince = -1f;
        _releasedWhileHeld = false;
        _releaseFrame = -1;
    }

    /// <summary>TriggerPatch prefix. Returns false to swallow the game's trigger call.</summary>
    public static bool OnTrigger(Player.FirearmController fc, bool pressed)
    {
        if (Bypass || !ReferenceEquals(fc, StanceDirector.MainFirearm))
            return true;

        if (!pressed)
        {
            if (Holding)
            {
                // Released before we let the shot out: remember it was a tap, fire it when ready.
                _releasedWhileHeld = true;
                return false;
            }
            return true;
        }

        if (!Settings.HipFireFromStance.Value || !Settings.CantedOnHipFire.Value || Holding)
            return !Holding;

        var pwa = StanceDirector.MainPwa;
        if (pwa == null || pwa.IsAiming)
            return true;

        if (IsCantedReady())
            return true; // already canted: normal shot

        _heldFor = fc;
        _heldSince = Time.time;
        _releasedWhileHeld = false;
        return false;
    }

    /// <summary>Called every frame from StanceDirector, after the springs have stepped.</summary>
    public static void Tick(bool aiming)
    {
        // Finish a tap: release the trigger one frame after we pressed it.
        if (_releaseFrame >= 0 && Time.frameCount > _releaseFrame)
        {
            Press(_heldFor ?? StanceDirector.MainFirearm, false);
            _releaseFrame = -1;
            _heldFor = null;
        }

        if (!Holding)
            return;

        var fc = _heldFor;
        if (fc == null || !ReferenceEquals(fc, StanceDirector.MainFirearm))
        {
            Reset();
            return;
        }

        // Started aiming while holding: just shoot from ADS (the aim pose is the default pose anyway).
        bool timedOut = Time.time - _heldSince >= Settings.HipFireMaxDelay.Value;
        if (!aiming && !IsCantedReady() && !timedOut)
            return;

        _heldSince = -1f;
        Press(fc, true);
        if (_releasedWhileHeld)
            _releaseFrame = Time.frameCount; // tap: release next frame
        else
            _heldFor = null;                 // still held by the player: the game gets the real release later
        _releasedWhileHeld = false;
    }

    /// <summary>The weapon is in the hip-fire stance (Canted, or Default when enabled) and far enough into it.</summary>
    private static bool IsCantedReady()
        => StanceDirector.Current == StanceDirector.HipFireStance &&
           CurveTransition.Progress >= Settings.HipFireReadyAt.Value;

    private static void Press(Player.FirearmController fc, bool pressed)
    {
        if (fc == null)
            return;
        Bypass = true;
        try { fc.SetTriggerPressed(pressed); }
        finally { Bypass = false; }
    }
}
