using UnityEngine;

namespace AutoStances;

/// <summary>
/// "Am I in a tight space?" from a ring of rays around the eye, spread over time.
///
/// Rays: 8 horizontal directions (every 45°, fixed in WORLD space so turning the camera doesn't
/// scramble the samples) + 1 straight up. They are cast round-robin on a time budget
/// (<see cref="RingBudget"/>): the whole ring refreshes every `Ring Refresh Time` seconds at any FPS,
/// and much slower while the player stands still or aims.
///
/// From the ring (see <see cref="SpaceScore"/>):
///  - corridor width = narrowest of the 4 opposite pairs (N-S, NE-SW, E-W, SE-NW): works for corridors
///    in ANY direction, not just the camera's left/right. A wall on one side only is not a corridor.
///  - enclosure = how many of the 8 directions are blocked within range, and how close on average
///    (small rooms, stairwells, closets).
///  - low ceiling adds a little.
/// Score 0..1 is smoothed over time and uses hysteresis (enter / exit thresholds), so the tucked stance
/// doesn't flicker at doorways.
/// </summary>
public static class SpaceSensor
{
    private const int Horizontal = 8;
    private const int Slots = Horizontal + 1; // + up
    private const float SlowRing = 0.75f;     // seconds per ring while standing still / aiming

    private static readonly float[] Dist = new float[Slots];
    private static readonly Vector3[] Dirs = BuildDirs();
    // Opposite directions back to back, so both walls of a corridor are measured from (almost) the same spot.
    private static readonly int[] Order = { 0, 4, 1, 5, 2, 6, 3, 7, 8 };
    private static RingBudget _budget;
    private static int _next;
    private static int _filled;
    private static float _smoothed;

    public static bool Tight { get; private set; }
    public static SpaceScore.Result Last { get; private set; }
    public static float Smoothed => _smoothed;

    private static Vector3[] BuildDirs()
    {
        var d = new Vector3[Slots];
        for (int i = 0; i < Horizontal; i++)
        {
            float a = i * Mathf.PI * 2f / Horizontal;
            d[i] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        }
        d[Horizontal] = Vector3.up;
        return d;
    }

    public static void Reset()
    {
        _budget.Reset();
        _next = 0;
        _filled = 0;
        _smoothed = 0f;
        Tight = false;
        Last = default;
        for (int i = 0; i < Slots; i++) Dist[i] = float.PositiveInfinity;
    }

    /// <summary>
    /// Cast this frame's share of rays and update the score. Call once per frame.
    /// `slow` = the result is not needed right now (aiming): keep the ring only loosely up to date.
    /// </summary>
    public static void Tick(Vector3 eye, float dt, bool slow)
    {
        float range = Settings.TightSpaceRange.Value;
        int rays = _budget.Next(eye, dt, Slots, Settings.TightSpaceRefresh.Value, SlowRing, slow);

        if (rays > 0)
        {
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            long started = Perf.Begin();
            for (int n = 0; n < rays; n++)
            {
                int i = Order[_next];
                _next = (_next + 1) % Slots;
                float maxDist = i == Horizontal ? Settings.TightSpaceCeiling.Value : range;

                // Thin sphere cast instead of a ray: doesn't slip through fences/gaps between props.
                Dist[i] = Physics.SphereCast(eye, 0.05f, Dirs[i], out RaycastHit hit, maxDist, mask, QueryTriggerInteraction.Ignore)
                    ? hit.distance + 0.05f
                    : float.PositiveInfinity;
                if (_filled < Slots) _filled++;
            }
            Perf.EndRays(started, rays);

            if (_filled >= Slots)
                Last = SpaceScore.Evaluate(Dist, range, Settings.TightSpaceWidth.Value,
                    Settings.TightSpaceRooms.Value, Settings.TightSpaceCeiling.Value);
        }

        if (_filled < Slots)
            return; // ring not complete yet

        // Exponential smoothing (~0.25 s) every frame, then hysteresis.
        _smoothed = Mathf.Lerp(_smoothed, Last.Score, 1f - Mathf.Exp(-dt / 0.25f));
        if (!Tight && _smoothed >= 0.6f) Tight = true;
        else if (Tight && _smoothed <= 0.4f) Tight = false;
    }
}
