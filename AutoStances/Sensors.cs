using EFT;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Cheap world checks for the stance rules. They run on an interval, not every frame,
/// and only raycast to enemies that are inside the screen circle.
/// </summary>
public static class Sensors
{
    // ---------- Enemy in a screen circle within N meters ----------
    private const float EnemyInterval = 0.05f; // pure math unless a bot is inside the circle
    private static float _nextEnemy;
    private static bool _enemy;
    public static float LastEnemyDistance { get; private set; }

    public static bool IsEnemyAhead(Player me, Transform cam, float now)
    {
        if (now < _nextEnemy)
            return _enemy;
        _nextEnemy = now + EnemyInterval;
        _enemy = false;

        var world = Comfort.Common.Singleton<GameWorld>.Instance;
        if (world == null)
            return false;

        float maxDist = Settings.EnemyDistance.Value;
        float maxDistSq = maxDist * maxDist;
        float minCos = Mathf.Cos(Settings.EnemyConeAngle.Value * Mathf.Deg2Rad);
        Vector3 eye = cam.position;
        Vector3 fwd = cam.forward;

        // Pure math first; a linecast only for a hostile bot closer to the screen center than the best visible one.
        // (Checking only the closest one missed a visible enemy when another stood behind a wall nearer the center.)
        Player best = null;
        Vector3 bestPoint = default;
        float bestCos = minCos;
        foreach (Player p in world.AllAlivePlayersList)
        {
            if (p == null || ReferenceEquals(p, me))
                continue;

            Vector3 target = AimPoint(p);
            Vector3 to = target - eye;
            float distSq = to.sqrMagnitude;
            if (distSq > maxDistSq || distSq < 0.01f)
                continue;

            float cos = Vector3.Dot(fwd, to / Mathf.Sqrt(distSq));
            if (cos < bestCos)
                continue;

            if (Settings.EnemyOnlyHostile.Value && !IsHostile(p, me))
                continue;

            if (Settings.EnemyNeedsLineOfSight.Value &&
                Physics.Linecast(eye, target, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore))
                continue;

            best = p;
            bestPoint = target;
            bestCos = cos;
        }

        if (best == null)
            return false;

        LastEnemyDistance = Vector3.Distance(eye, bestPoint);
        _enemy = true;
        return true;
    }

    internal static Vector3 AimPoint(Player p)
    {
        var spine = p.PlayerBones?.Spine3?.Original;
        return spine != null ? spine.position : p.Position + Vector3.up * 1.4f;
    }

    internal static bool IsHostile(Player p, Player me)
    {
        try
        {
            var group = p.AIData?.BotOwner?.BotsGroup;
            // Non-bot players (or bots without a group yet) count as hostile.
            return group == null || group.IsPlayerEnemy(me);
        }
        catch
        {
            return true;
        }
    }

    public static void Reset()
    {
        _nextEnemy = 0f;
        _enemy = false;
    }
}
