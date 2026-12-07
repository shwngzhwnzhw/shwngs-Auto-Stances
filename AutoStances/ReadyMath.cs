using UnityEngine;

namespace AutoStances;

// Pure math for ReadyTriggers (no physics): tested offline in AutoStances.Tests.

/// <summary>
/// Peek detection from one forward ray: the view was blocked close by (a corner, a wall edge) for a moment,
/// then it suddenly gets long while the camera barely turned (stepping or leaning out, not looking around).
/// Feed it every sample; it returns true once, on the sample where the view opened.
/// </summary>
public struct ViewOpening
{
    private float _nearTime;   // how long the view has been blocked close by
    private float _sinceNear;  // time since the last close sample
    private float _nearDist;   // how close it was (average of the close samples)
    private float _turn;       // degrees the camera turned recently (decays)
    private int _openCount;

    private const float Grace = 0.6f;     // seconds after the last close sample an opening still counts
    private const float OpenRatio = 2.5f; // the new distance must also be this many times the close one
    private const float TurnTime = 0.25f; // seconds the recent turn is remembered

    public float RecentTurn => _turn;

    public void Reset() => this = default;

    /// <param name="dist">This sample's ray length (already capped to the ray's max length).</param>
    /// <param name="turnDeg">Degrees the camera turned since the last sample.</param>
    public bool Feed(float dist, float dt, float turnDeg, float nearDist, float nearTime, float openDist, float maxTurn)
    {
        _turn = _turn * Mathf.Exp(-dt / TurnTime) + turnDeg;

        if (dist <= nearDist)
        {
            _nearDist = _nearTime <= 0f ? dist : Mathf.Lerp(_nearDist, dist, 0.3f);
            _nearTime += dt;
            _sinceNear = 0f;
            _openCount = 0;
            return false;
        }

        _sinceNear += dt;
        if (_sinceNear > Grace)
        {
            _nearTime = 0f;
            _openCount = 0;
            return false;
        }

        bool open = dist >= openDist && dist >= _nearDist * OpenRatio;
        _openCount = open ? _openCount + 1 : 0;
        // Two samples in a row (one ray slipping through a gap doesn't count), and no fast turn (looking around).
        if (_nearTime >= nearTime && _openCount >= 2 && _turn <= maxTurn)
        {
            _nearTime = 0f; // needs a new close stretch before it can fire again
            _openCount = 0;
            return true;
        }
        return false;
    }
}

public static class ApproachMath
{
    /// <summary>
    /// Moves `pos` straight along `vel` (horizontal) and returns the first point, up to `lookahead` seconds
    /// ahead, that lands inside the screen circle (`minCos` around `fwd`) within `maxDist` of the eye.
    /// `skip` in-circle points are passed over first (lets the caller try the next one when the first is behind a wall).
    /// </summary>
    public static bool PathEntersCircle(Vector3 eye, Vector3 fwd, Vector3 pos, Vector3 vel, float maxDist, float minCos,
        float lookahead, float step, int skip, out Vector3 point)
    {
        vel.y = 0f;
        float maxDistSq = maxDist * maxDist;
        for (float t = step; t <= lookahead + 0.0001f; t += step)
        {
            Vector3 p = pos + vel * t;
            Vector3 to = p - eye;
            float d2 = to.sqrMagnitude;
            if (d2 > maxDistSq || d2 < 0.25f)
                continue;
            if (Vector3.Dot(fwd, to) / Mathf.Sqrt(d2) < minCos)
                continue;
            if (skip-- > 0)
                continue;
            point = p;
            return true;
        }
        point = default;
        return false;
    }
}

public static class DoorwayMath
{
    /// <summary>
    /// Is the narrow spot ahead a doorway (and not just more corridor)?
    /// `here` = width where the player stands, `at` = width at the spot ahead, `beyond` = width just past it
    /// (each = left + right ray hits, capped). `beyondClear` = the way past the spot is open.
    /// </summary>
    public static bool IsDoorway(float here, float at, float beyond, bool beyondClear, float maxWidth)
    {
        const float MinWidth = 0.5f;  // narrower than this you can't pass: a gap between props
        const float Wider = 0.6f;     // the room on either side must be this much wider than the opening
        if (at < MinWidth || at > maxWidth || !beyondClear)
            return false;
        return here >= at + Wider || beyond >= at + Wider;
    }
}
