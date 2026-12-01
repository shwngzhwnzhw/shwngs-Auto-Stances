using UnityEngine;

namespace AutoStances;

/// <summary>Pure scoring math (no Unity physics), so it can be unit-tested outside the game.</summary>
public static class SpaceScore
{
    public struct Result
    {
        public float Score;        // 0 open .. 1 tight
        public float Width;        // narrowest opposite pair, meters (inf = no corridor)
        public int Blocked;        // horizontal directions hit within range (0-8)
        public bool LowCeiling;
        public string Why;
    }

    /// <param name="dist">8 horizontal distances (index i and i+4 are opposite) + 1 up; +inf = no hit.</param>
    public static Result Evaluate(float[] dist, float range, float corridorWidth, bool rooms, float ceilingRange, bool explain = false)
    {
        var r = new Result { Width = float.PositiveInfinity };

        // Corridor: narrowest pair where BOTH sides hit.
        for (int i = 0; i < 4; i++)
        {
            float a = dist[i], b = dist[i + 4];
            if (!float.IsInfinity(a) && !float.IsInfinity(b))
                r.Width = Mathf.Min(r.Width, a + b);
        }
        // 1 at 70% of the width setting or narrower, 0 at 130% or wider.
        float corridor = float.IsInfinity(r.Width)
            ? 0f
            : Mathf.InverseLerp(corridorWidth * 1.3f, corridorWidth * 0.7f, r.Width);

        // Enclosure: blocked directions and how close they are.
        float sum = 0f;
        for (int i = 0; i < 8; i++)
        {
            if (!float.IsInfinity(dist[i]) && dist[i] <= range)
            {
                r.Blocked++;
                sum += dist[i];
            }
        }
        float room = 0f;
        if (rooms && r.Blocked > 0)
        {
            float avg = sum / r.Blocked;
            // Need most directions closed (6+ of 8 -> full), and walls fairly close on average.
            room = Mathf.InverseLerp(4f, 7f, r.Blocked) * Mathf.InverseLerp(range, range * 0.4f, avg);
        }

        r.LowCeiling = !float.IsInfinity(dist[8]) && dist[8] <= ceilingRange;
        float ceiling = r.LowCeiling ? 0.15f : 0f;

        // Two-argument Max only: the 3+ argument overload takes a params array and allocates every call.
        float best = Mathf.Max(corridor, room);
        r.Score = Mathf.Clamp01(best + ceiling * Mathf.Max(best, 0.5f));
        if (!explain)
            return r; // no per-frame string building in game; the text is only for tests

        if (corridor <= 0f && room <= 0f)
            r.Why = r.Blocked > 0 ? $"open ({r.Blocked}/8 walls)" : "open";
        else
            r.Why = corridor >= room ? $"corridor {r.Width:0.0}m" : $"room {r.Blocked}/8";
        if (r.LowCeiling) r.Why += " +ceiling";
        return r;
    }
}

/// <summary>
/// How many ring rays to cast this frame (pure, so it can be tested outside the game).
///
/// The budget is TIME based, not frame based: the ring refreshes in `fastRing` seconds at any FPS
/// (144 FPS no longer casts 2.4x the rays of 60 FPS, and 30 FPS no longer reacts 2x slower).
/// Two cases need far fewer rays and get the slow ring instead:
///  - the eye has stayed within <see cref="StillDistance"/> of where the whole ring was last sampled:
///    the distances are still valid, only moving geometry (doors) can change them;
///  - `forceSlow` (aiming: the result isn't used). When it ends, the whole ring is refreshed at once,
///    so the stance decision after ADS sees fresh distances.
/// </summary>
public struct RingBudget
{
    public const float StillDistance = 0.1f;

    private float _credit;
    private Vector3 _anchor;
    private int _sameSpot;     // rays cast since the eye last left the anchor (capped at the ring size)
    private bool _started;
    private bool _wasForcedSlow;

    public void Reset() => this = default;

    public int Next(Vector3 eye, float dt, int slots, float fastRing, float slowRing, bool forceSlow)
    {
        bool burst = !_started || (_wasForcedSlow && !forceSlow);
        _wasForcedSlow = forceSlow;

        if (!_started || (eye - _anchor).sqrMagnitude > StillDistance * StillDistance)
        {
            _anchor = eye;
            _sameSpot = 0;
            _started = true;
        }

        if (burst)
        {
            _credit = slots;
        }
        else
        {
            bool slow = forceSlow || _sameSpot >= slots;
            float ring = slow && slowRing > fastRing ? slowRing : fastRing;
            _credit += dt * slots / Mathf.Max(ring, 0.01f);
            if (_credit > slots) _credit = slots; // a huge frame never casts more than one full ring
        }

        int n = (int)_credit;
        _credit -= n;
        _sameSpot += n;
        if (_sameSpot > slots) _sameSpot = slots;
        return n;
    }
}
