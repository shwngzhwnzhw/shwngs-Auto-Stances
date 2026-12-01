using EFT;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Compact "tac sprint" animation while sprinting in high ready.
/// Works by setting the animator's weapon size parameter to a small value (2 cells);
/// only touches the animator when the state changes.
/// </summary>
public static class TacSprint
{
    private const float CompactSize = 2f;

    private static bool _active;
    private static float _resetTimer = -1f;
    private static Player.FirearmController _sizeFor;
    private static float _realSize = 1f;

    public static bool Active => _active;

    // Weapon stats for the compact-sprint limits. The game recomputes these on every read (TotalWeight walks
    // every attached mod, ErgonomicsTotal runs a LINQ Sum that allocates), so they are cached per weapon and
    // re-read when the weapon changes, when an animation event says it was modified (Invalidate: mod, stock
    // fold, magazine), and every few seconds as a fallback.
    private const float FallbackRefresh = 3f;
    private static Player.FirearmController _statsFor;
    private static float _statsRefresh;
    private static float _followUp = -1f;
    private static float _weight, _length, _ergo;

    /// <summary>
    /// The weapon was just modified: re-read the stats at the next question, and once more a second later
    /// (the event can arrive before the item itself has changed).
    /// </summary>
    public static void Invalidate()
    {
        _statsRefresh = 0f;
        _followUp = Time.time + 1f;
    }

    private static void RefreshStats(Player.FirearmController firearm, float now)
    {
        bool followUp = _followUp >= 0f && now >= _followUp;
        if (ReferenceEquals(firearm, _statsFor) && now < _statsRefresh && !followUp)
            return;
        _statsFor = firearm;
        _statsRefresh = now + FallbackRefresh;
        if (followUp) _followUp = -1f;
        var weapon = firearm.Item;
        _weight = weapon.TotalWeight;
        _length = weapon.CalculateCellSize().X;
        _ergo = weapon.ErgonomicsTotal;
    }

    /// <summary>
    /// Does this weapon meet the compact-sprint limits (weight, length, ergonomics)? Also used by the stance
    /// rules: weapons that don't can't cant either. Allocation-free except for the occasional refresh.
    /// `now` = Time.time (the caller already has it).
    /// </summary>
    public static bool Qualifies(Player.FirearmController firearm, float now)
    {
        if (firearm == null)
            return false;
        RefreshStats(firearm, now);
        return _weight <= Settings.TacSprintMaxWeight.Value &&
               _length <= Settings.TacSprintMaxLength.Value &&
               _ergo >= Settings.TacSprintMinErgo.Value;
    }

    public static void Reset()
    {
        _active = false;
        _resetTimer = -1f;
        _sizeFor = null;
        _statsFor = null;
        _followUp = -1f;
    }

    public static void Tick(Player player, Player.FirearmController firearm, bool highReady, bool aiming, float dt, float now)
    {
        if (firearm != null && !ReferenceEquals(firearm, _sizeFor))
        {
            _sizeFor = firearm;
            _realSize = firearm.Item.CalculateCellSize().X;
        }

        bool want = Settings.TacSprintEnabled.Value && firearm != null && highReady && !aiming &&
                    player.IsSprintEnabled && Qualifies(firearm, now);

        if (want)
        {
            _resetTimer = -1f;
            if (!_active)
            {
                SetSize(player, CompactSize);
                _active = true;
            }
            return;
        }

        if (!_active)
            return;

        // Leaving sprint: wait a bit so the weapon doesn't snap. Aiming, swapping or losing the gun resets instantly.
        bool instant = firearm == null || aiming || Settings.TacSprintResetDelay.Value <= 0f;
        if (!instant)
        {
            if (_resetTimer < 0f) _resetTimer = Settings.TacSprintResetDelay.Value;
            _resetTimer -= dt;
            if (_resetTimer > 0f)
                return;
        }

        SetSize(player, firearm != null ? _realSize : 1f);
        _active = false;
        _resetTimer = -1f;
    }

    private static void SetSize(Player player, float size)
        => player.BodyAnimatorCommon?.SetFloat(PlayerAnimator.WEAPON_SIZE_MODIFIER_PARAM_HASH, size);
}
