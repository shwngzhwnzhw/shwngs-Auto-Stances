using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// "Ready triggers": bring the weapon into its ready (hip-fire) stance before a fight can start.
///  1. Looking at a closed door (its action menu is up) and while it opens.
///  1b. Walking into a doorway (open door, empty frame, corridor mouth): narrow ahead, wider around it.
///  2. A moving enemy whose straight path will cross the enemy screen circle with a clear view.
///  3. Peek: the view was blocked close by, then suddenly opens up while the camera barely turns.
///  4. "First Shot Readies In Every Stance": see HipFire.OnTrigger and <see cref="OnFirstPress"/>.
/// Each trigger keeps the ready stance for Hip Fire Hold seconds, like a hip shot.
/// </summary>
public static class ReadyTriggers
{
    private const string Section = "10. Ready Triggers";

    public static ConfigEntry<bool> Enabled, Door, Doorway, Approach, ApproachOnlyHunting, ViewOpens, EveryStance, LogTriggers;
    public static ConfigEntry<float> DoorwayMaxWidth;
    public static ConfigEntry<float> ApproachDistance, ApproachMinSpeed, ApproachLookahead;
    public static ConfigEntry<float> PeekNearDistance, PeekNearTime, PeekOpenDistance, PeekMaxTurn;
    public static ConfigEntry<float> SeatForward, SeatUp, SeatPitch;

    public static void Bind(ConfigFile cfg, ref int o)
    {
        Enabled = Settings.Bool(cfg, Section, "Enable Ready Triggers", true, "Master switch for everything in this section", ref o);
        Door = Settings.Bool(cfg, Section, "Ready At Closed Doors", true, "Looking at a closed door (its action menu is up) and while it opens: ready stance", ref o);
        Doorway = Settings.Bool(cfg, Section, "Ready At Doorways", true, "Walking into a door opening (open door, empty door frame, corridor mouth into a room): ready stance while passing", ref o);
        DoorwayMaxWidth = Settings.Float(cfg, Section, "Doorway Max Width", 1.6f, 0.8f, 3f, "Meters. Openings up to this wide count as doorways", ref o);
        Approach = Settings.Bool(cfg, Section, "Ready For Approaching Enemy", true, "A moving enemy whose straight path will cross the enemy screen circle (same circle as 'Enemy Screen Circle') with a clear view: ready stance", ref o);
        ApproachDistance = Settings.Float(cfg, Section, "Approach Distance", 25f, 5f, 60f, "Meters. Enemies farther than this are ignored", ref o);
        ApproachMinSpeed = Settings.Float(cfg, Section, "Approach Min Speed", 3f, 0.5f, 8f, "m/s. Only enemies moving at least this fast (running, sprinting: they make noise). Walking is about 1.5-2.5", ref o);
        ApproachLookahead = Settings.Float(cfg, Section, "Approach Lookahead", 1.5f, 0.3f, 4f, "Seconds the enemy's path is moved forward", ref o);
        ApproachOnlyHunting = Settings.Bool(cfg, Section, "Approach Only Bots Hunting You", false, "Only bots whose current target is you (the game's bot memory; also works with most AI mods, they use the same memory)", ref o);
        ViewOpens = Settings.Bool(cfg, Section, "Ready When Peeking", true, "Peek: the view straight ahead was blocked close by (corner, wall edge), then suddenly gets long while the camera barely turns (stepping or leaning out): ready stance", ref o);
        PeekNearDistance = Settings.Float(cfg, Section, "Peek Near Distance", 5f, 0.5f, 15f, "Meters. The view counts as blocked when the wall/corner ahead is closer than this", ref o);
        PeekNearTime = Settings.Float(cfg, Section, "Peek Near Time", 0.3f, 0.05f, 3f, "Seconds the view must have been blocked (within the last 0.6 s) before an opening counts", ref o);
        PeekOpenDistance = Settings.Float(cfg, Section, "Peek Open Distance", 8f, 2f, 40f, "Meters. The view counts as opened when it is at least this long (and 2.5x the blocked distance)", ref o);
        PeekMaxTurn = Settings.Float(cfg, Section, "Peek Max Turn", 25f, 5f, 180f, "Degrees the camera may have turned in the last ~0.25 s. More = looking around, not peeking", ref o);
        EveryStance = Settings.Bool(cfg, Section, "First Shot Readies In Every Stance", true, "With 'First Shot Readies Weapon' on: the first press readies the weapon in every stance, not only High/Low Ready. Tucked goes to the hip-fire stance; if already there, the weapon seats into the shoulder. Not when a ready trigger or the enemy rule is active (then it shoots)", ref o);
        SeatForward = Settings.Float(cfg, Section, "Seat Kick Forward", 0.35f, -2f, 2f, "m/s. 'Seat into the shoulder' push when the weapon is already ready (+ = away from you, the spring brings it back)", ref o);
        SeatUp = Settings.Float(cfg, Section, "Seat Kick Up", 0.05f, -2f, 2f, "m/s", ref o);
        SeatPitch = Settings.Float(cfg, Section, "Seat Kick Pitch", -15f, -200f, 200f, "deg/s (+ = muzzle down)", ref o);
        LogTriggers = Settings.Bool(cfg, Section, "Log Ready Triggers", false, "Write a 'ready trigger: ...' line to LogOutput.log each time one fires", ref o);
    }

    private static float _lastTrigger = -999f;
    private static float _lastTick = -999f;

    // 1. Door
    private static WorldInteractiveObject _door;
    private static float _doorSeen = -999f;
    private static bool _doorWas, _doorwayWas;
    private const float DoorwayInterval = 0.1f;
    private static float _nextDoorway;

    // 2. Approaching enemy
    private sealed class Track
    {
        public Vector3 Pos, Vel;
        public float Time;
        public int Seen;
    }
    private static readonly Dictionary<Player, Track> Tracks = new();
    private static readonly List<Player> Stale = new();
    private const float ApproachInterval = 0.1f;
    private static float _nextApproach;
    private static int _pass;
    private static bool _approachWas;

    // 3. View opens
    private const float ViewInterval = 0.05f;
    private const float ViewMax = 40f;
    private static float _nextView, _lastView = -999f;
    private static Vector3 _lastFwd;
    private static ViewOpening _view;

    public static void Reset()
    {
        _lastTrigger = _lastTick = _doorSeen = -999f;
        _door = null;
        _doorWas = _doorwayWas = _approachWas = false;
        _nextDoorway = 0f;
        Tracks.Clear();
        _nextApproach = _nextView = 0f;
        _lastView = -999f;
        _view.Reset();
    }

    /// <summary>Was a trigger fired within Hip Fire Hold? Doesn't run the sensors (see <see cref="Tick"/>).</summary>
    public static bool IsActive(float now) => now - _lastTrigger < Settings.HipFireHold.Value;

    /// <summary>Runs the sensors (called from StanceDirector.Decide, only when nothing more important decided) and returns IsActive.</summary>
    public static bool Tick(Player me, Transform cam, float now)
    {
        if (Enabled == null || !Enabled.Value || cam == null)
            return false;

        // A gap (aiming, sprinting, reload...) breaks the view history: start it over.
        if (now - _lastTick > 0.3f)
        {
            _view.Reset();
            _lastFwd = Vector3.zero;
        }
        _lastTick = now;

        bool door = Door.Value && DoorNow(me, now);
        if (door && !_doorWas) Fire("door", now);
        else if (door) _lastTrigger = now;
        _doorWas = door;

        if (Doorway.Value && now >= _nextDoorway)
        {
            _nextDoorway = now + DoorwayInterval;
            bool doorway = DoorwayNow(me, cam, out float width);
            if (doorway && !_doorwayWas)
            {
                Fire(null, now);
                if (LogTriggers.Value) Plugin.Log.LogInfo($"ready trigger: doorway ({width:0.0} m wide)");
            }
            else if (doorway) _lastTrigger = now;
            _doorwayWas = doorway;
        }

        if (Approach.Value && now >= _nextApproach)
        {
            _nextApproach = now + ApproachInterval;
            bool approaching = ApproachNow(me, cam);
            if (approaching && !_approachWas) Fire("approaching enemy", now);
            else if (approaching) _lastTrigger = now;
            _approachWas = approaching;
        }

        if (ViewOpens.Value && now >= _nextView)
        {
            _nextView = now + ViewInterval;
            float d = Physics.SphereCast(cam.position, 0.05f, cam.forward, out RaycastHit hit, ViewMax,
                LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore) ? hit.distance : ViewMax;
            float vdt = Mathf.Clamp(now - _lastView, 0.01f, 0.3f);
            _lastView = now;
            float turn = _lastFwd == Vector3.zero ? 0f : Vector3.Angle(_lastFwd, cam.forward);
            _lastFwd = cam.forward;
            if (_view.Feed(d, vdt, turn, PeekNearDistance.Value, PeekNearTime.Value, PeekOpenDistance.Value, PeekMaxTurn.Value))
            {
                Fire(null, now);
                if (LogTriggers.Value) Plugin.Log.LogInfo($"ready trigger: peek, view opened to {d:0} m (turned {_view.RecentTurn:0} deg)");
            }
        }

        return IsActive(now);
    }

    private static void Fire(string why, float now)
    {
        _lastTrigger = now;
        if (why != null && LogTriggers.Value)
            Plugin.Log.LogInfo("ready trigger: " + why); // string built only when logging
    }

    // ---------- 1. Closed door ----------
    private static bool DoorNow(Player me, float now)
    {
        // The game sets InteractableObject to what the crosshair is on, within action-menu range.
        if (me.InteractableObject is Door d && d is not DoorSwitch &&
            (d.DoorState & (EDoorState.Shut | EDoorState.Locked)) != 0)
        {
            _door = d;
            _doorSeen = now;
            return true;
        }
        // While that door is opening (the game drops it from InteractableObject during the interaction).
        return _door != null && now - _doorSeen < 4f && (_door.DoorState & (EDoorState.Interacting | EDoorState.Breaching)) != 0;
    }

    // ---------- 1b. Doorway ahead ----------
    private const float SideRay = 2f; // meters each side; a miss counts as this

    /// <summary>
    /// Probes 0.4-1.6 m ahead (every 0.3 m) in the walking direction: narrow there, but wider where you stand or just past it,
    /// and open beyond = a doorway. About 13 rays every 0.1 s, only while walking.
    /// </summary>
    private static bool DoorwayNow(Player me, Transform cam, out float width)
    {
        width = 0f;
        Vector3 v = me.Velocity;
        v.y = 0f;
        if (v.sqrMagnitude < 0.6f * 0.6f)
            return false;
        Vector3 dir = v.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 o = cam.position + Vector3.down * 0.3f; // chest-ish: below door lintels
        int mask = LayersMaskController.HighPolyWithTerrainMask;

        // Probes every 0.3 m (walls are thin: a door frame is only ~0.2 m deep), up to a wall ahead.
        float reach = Physics.Raycast(o, dir, out RaycastHit ahead, 1.7f, mask, QueryTriggerInteraction.Ignore) ? ahead.distance - 0.1f : 1.7f;
        float here = Width(o, right, mask);
        for (float d = 0.4f; d <= reach; d += 0.3f)
        {
            Vector3 p = o + dir * d;
            float at = Width(p, right, mask);
            if (at > DoorwayMaxWidth.Value)
                continue;
            bool beyondClear = !Physics.Raycast(p, dir, 1.2f, mask, QueryTriggerInteraction.Ignore);
            float beyond = beyondClear ? Width(p + dir * 0.9f, right, mask) : 0f;
            if (DoorwayMath.IsDoorway(here, at, beyond, beyondClear, DoorwayMaxWidth.Value))
            {
                width = at;
                return true;
            }
        }
        return false;
    }

    private static float Width(Vector3 p, Vector3 right, int mask)
    {
        float l = Physics.Raycast(p, -right, out RaycastHit hl, SideRay, mask, QueryTriggerInteraction.Ignore) ? hl.distance : SideRay;
        float r = Physics.Raycast(p, right, out RaycastHit hr, SideRay, mask, QueryTriggerInteraction.Ignore) ? hr.distance : SideRay;
        return l + r;
    }

    // ---------- 2. Approaching enemy ----------
    private static bool ApproachNow(Player me, Transform cam)
    {
        var world = Comfort.Common.Singleton<GameWorld>.Instance;
        if (world == null)
            return false;

        _pass++;
        float now = Time.time;
        Vector3 eye = cam.position;
        Vector3 fwd = cam.forward;
        float maxDist = ApproachDistance.Value;
        float minSpeedSq = ApproachMinSpeed.Value * ApproachMinSpeed.Value;
        float minCos = Mathf.Cos(Settings.EnemyConeAngle.Value * Mathf.Deg2Rad);
        bool found = false;

        foreach (Player p in world.AllAlivePlayersList)
        {
            if (p == null || ReferenceEquals(p, me))
                continue;

            // Own velocity estimate from positions: works the same for every bot type and AI mod.
            Vector3 pos = p.Position;
            if (!Tracks.TryGetValue(p, out Track t))
            {
                Tracks[p] = new Track { Pos = pos, Time = now, Seen = _pass };
                continue;
            }
            float tdt = now - t.Time;
            if (tdt > 0.01f)
            {
                Vector3 raw = (pos - t.Pos) / tdt;
                raw.y = 0f;
                t.Vel = raw.sqrMagnitude > 15f * 15f ? Vector3.zero : Vector3.Lerp(t.Vel, raw, 0.5f); // teleport/respawn: reset
                t.Pos = pos;
                t.Time = now;
            }
            t.Seen = _pass;

            if (found || t.Vel.sqrMagnitude < minSpeedSq || (pos - eye).sqrMagnitude > maxDist * maxDist)
                continue;
            if (ApproachOnlyHunting.Value && !IsHuntingMe(p, me))
                continue;
            if (Settings.EnemyOnlyHostile.Value && !Sensors.IsHostile(p, me))
                continue;

            Vector3 aim = Sensors.AimPoint(p);
            // Up to two predicted points in the circle; the first may still be behind the corner.
            for (int k = 0; k < 2 && !found; k++)
            {
                if (!ApproachMath.PathEntersCircle(eye, fwd, aim, t.Vel, maxDist, minCos, ApproachLookahead.Value, 0.15f, k, out Vector3 point))
                    break;
                found = !Physics.Linecast(eye, point, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
            }
        }

        // Forget players not seen for a while (dead, despawned).
        if (_pass % 50 == 0)
        {
            Stale.Clear();
            foreach (var kv in Tracks)
                if (kv.Key == null || _pass - kv.Value.Seen > 10)
                    Stale.Add(kv.Key);
            foreach (Player p in Stale)
                Tracks.Remove(p);
        }
        return found;
    }

    private static bool IsHuntingMe(Player p, Player me)
    {
        try
        {
            var goal = p.AIData?.BotOwner?.Memory?.GoalEnemy;
            return goal != null && goal.Person != null && goal.Person.ProfileId == me.ProfileId;
        }
        catch
        {
            return false;
        }
    }

    // ---------- 4. First press in every stance ----------
    /// <summary>
    /// HipFire calls this for a first press outside High/Low Ready. True = swallow the press and ready the weapon.
    /// Already in the hip-fire stance: the press only "seats" the weapon (small spring push).
    /// </summary>
    public static bool OnFirstPress(float now)
    {
        if (Enabled == null || !Enabled.Value || !EveryStance.Value)
            return false;
        // Something already readied the weapon for a reason (trigger, enemy, recent shot): shoot.
        if (IsActive(now) || StanceDirector.EnemyRuleActive(now) ||
            now - StanceDirector.LastHipShotTime < Settings.FirstShotReadyHold.Value)
            return false;

        if (StanceDirector.Current == StanceDirector.HipFireStance)
            StanceDirector.AddKick(new Vector3(SeatPitch.Value, 0f, 0f), Settings.SpringPosition(0f, SeatUp.Value, SeatForward.Value));
        return true;
    }
}
