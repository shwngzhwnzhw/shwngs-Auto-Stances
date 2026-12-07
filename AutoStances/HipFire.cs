using EFT;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// "First hip shot comes from the stance": when the trigger is pressed without aiming while the weapon is
/// in high/low ready (or still on its way into canted), the press is HELD, the stance goes to Canted through
/// the normal curve + spring transition, and the press is released to the game once the weapon is there.
///
/// - Only from high/low ready: in any other stance the press goes straight through.
/// - Only the first shot of a burst is affected: once canted, presses go straight through.
/// - A tap (press + release while held) is not lost: we press and release for it.
/// - Never stuck: after Max Delay the shot goes anyway.
///
/// "First Shot Readies Weapon": a press from high/low ready doesn't fire at all, it only brings the
/// weapon into the hip-fire stance. The next press fires. Never swallows two presses in a row.
/// </summary>
public static class HipFire
{
    internal static bool Bypass;

    private static Player.FirearmController _heldFor;
    private static float _heldSince = -1f;
    private static bool _releasedWhileHeld;
    private static int _releaseFrame = -1;

    private static Player.FirearmController _readiedFor;
    private static float _readiedAt = -999f;

    public static bool Holding => _heldSince >= 0f;

    /// <summary>A press has readied the weapon: StanceDirector keeps the hip-fire stance for Ready Hold.</summary>
    public static bool Readied(float now)
        => now - _readiedAt < Settings.FirstShotReadyHold.Value && ReferenceEquals(_readiedFor, StanceDirector.MainFirearm);

    /// <summary>Readied just now: that stance change skips the hold time, like a shot.</summary>
    public static bool JustReadied(float now) => now - _readiedAt < 0.1f;

    /// <summary>The player wants to fire from the hip; StanceDirector reads this to go canted right away.</summary>
    public static bool Requested => Holding;

    public static void Reset()
    {
        _heldFor = null;
        _heldSince = -1f;
        _releasedWhileHeld = false;
        _releaseFrame = -1;
        _readiedFor = null;
        _readiedAt = -999f;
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

        if (!Settings.CantedOnHipFire.Value || Holding)
            return !Holding;

        var pwa = StanceDirector.MainPwa;
        if (pwa == null || pwa.IsAiming)
            return true;

        float now = Time.time;
        if (Settings.FirstShotReadies.Value && !Readied(now) && !WeaponActivity.IsBusy(fc, now) &&
            (NeedsReadying() || ReadyTriggers.OnFirstPress(now))) // other stances: 'First Shot Readies In Every Stance'
        {
            _readiedFor = fc;
            _readiedAt = now;
            return false; // this press only readies the weapon
        }

        if (!Settings.HipFireFromStance.Value)
            return true;

        // Only a shot from high/low ready (or right after a press readied the weapon) waits for the stance.
        // Tucked, Canted or Default: shoot right away.
        if (!NeedsReadying() && !Readied(now))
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

        if (aiming)
            _readiedAt = -999f;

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

    /// <summary>High or low ready. Tucked and Canted already count as ready: their first press shoots.</summary>
    private static bool NeedsReadying()
    {
        Stance s = StanceDirector.Current;
        return s == Stance.HighReady || s == Stance.LowReady;
    }

    private static void Press(Player.FirearmController fc, bool pressed)
    {
        if (fc == null)
            return;
        Bypass = true;
        try { fc.SetTriggerPressed(pressed); }
        finally { Bypass = false; }
    }
}
