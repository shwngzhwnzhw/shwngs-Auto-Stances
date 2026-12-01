using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Is a flashlight or laser on the weapon switched on? Flashlights, lasers and combo devices all carry a
/// LightComponent; IsActive is true while it's on. The weapon's component list is cached, so the per-frame
/// check is just a few bool reads. The list is re-read when the weapon changes, when an animation event says
/// the weapon was modified (<see cref="Invalidate"/>), and every few seconds as a fallback (a mod swapped
/// without such an event). Does nothing while the "Light/Laser On" rule is switched off.
/// </summary>
public static class WeaponDevices
{
    private const float FallbackRefresh = 3f;

    private static Player.FirearmController _for;
    private static float _nextRefresh;
    private static float _followUp = -1f;
    private static readonly List<LightComponent> Lights = new();

    public static bool AnyOn { get; private set; }

    public static void Reset()
    {
        _for = null;
        _nextRefresh = 0f;
        _followUp = -1f;
        Lights.Clear();
        AnyOn = false;
    }

    /// <summary>
    /// The weapon was just modified: re-read now, and once more a second later
    /// (the event can arrive before the item itself has changed).
    /// </summary>
    public static void Invalidate()
    {
        _nextRefresh = 0f;
        _followUp = Time.time + 1f;
    }

    public static void Tick(Player.FirearmController firearm, float now)
    {
        if (firearm == null || !Settings.DeviceStanceEnabled.Value)
        {
            if (_for != null)
                Reset();
            return;
        }

        bool followUp = _followUp >= 0f && now >= _followUp;
        if (!ReferenceEquals(firearm, _for) || now >= _nextRefresh || followUp)
        {
            _for = firearm;
            _nextRefresh = now + FallbackRefresh;
            if (followUp) _followUp = -1f;
            Lights.Clear();
            try
            {
                // Fills our own list: none of the iterator / delegate garbage of GetItemComponentsInChildren.
                firearm.Item.GetItemComponentsInChildrenNonAlloc(Lights);
            }
            catch
            {
                // weapon being rebuilt; try again at the next refresh
                Lights.Clear();
            }
        }

        bool on = false;
        foreach (var light in Lights)
        {
            if (light != null && light.IsActive)
            {
                on = true;
                break;
            }
        }
        AnyOn = on;
    }
}
