// The spring math (GetCoefficients) is an altered version: a C# port of Ryan Juckett's "Damped Springs" code.
// Original notice:
/******************************************************************************
  Copyright (c) 2008-2012 Ryan Juckett
  http://www.ryanjuckett.com/

  This software is provided 'as-is', without any express or implied
  warranty. In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.

  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.

  3. This notice may not be removed or altered from any source
     distribution.
******************************************************************************/

using UnityEngine;

namespace AutoStances;

/// <summary>
/// Closed-form (analytic) damped harmonic oscillator.
///
/// Unlike an Euler-integrated spring, each step uses the exact solution of
///   x'' = -w^2 (x - target) - 2 z w x'
/// over the whole time step, so it is stable for ANY delta time: a 5 FPS frame
/// gives the same motion as twenty 100 FPS frames. Low FPS can no longer make
/// the weapon "fly off".
///
/// frequency  = how fast it moves (Hz, oscillations per second when undamped)
/// dampingRatio  &lt; 1 = overshoots/bounces, 1 = fastest without overshoot, &gt; 1 = sluggish
///
/// Based on Ryan Juckett, "Damped Springs" (2012).
/// </summary>
public struct DampedSpring
{
    public Vector3 Position;
    public Vector3 Velocity;

    public void Reset(Vector3 position)
    {
        Position = position;
        Velocity = Vector3.zero;
    }

    public void AddImpulse(Vector3 velocity) => Velocity += velocity;

    public void Step(Vector3 target, float frequencyHz, float dampingRatio, float dt)
    {
        if (dt <= 0f)
            return;

        GetCoefficients(dt, 2f * Mathf.PI * Mathf.Max(frequencyHz, 0.01f), Mathf.Max(dampingRatio, 0f),
            out float posPos, out float posVel, out float velPos, out float velVel);

        Vector3 offset = Position - target;
        Vector3 vel = Velocity;
        Position = offset * posPos + vel * posVel + target;
        Velocity = offset * velPos + vel * velVel;

        // Guard against NaN from a bad config value; never let it propagate into the hands transform.
        if (float.IsNaN(Position.x) || float.IsNaN(Position.y) || float.IsNaN(Position.z))
            Reset(target);
    }

    public bool IsSettled(Vector3 target, float posEpsilon = 1e-4f, float velEpsilon = 1e-3f)
        => (Position - target).sqrMagnitude < posEpsilon * posEpsilon && Velocity.sqrMagnitude < velEpsilon * velEpsilon;

    private static void GetCoefficients(float dt, float omega, float zeta,
        out float posPos, out float posVel, out float velPos, out float velVel)
    {
        const float epsilon = 0.0001f;

        if (omega < epsilon)
        {
            posPos = 1f; posVel = 0f; velPos = 0f; velVel = 1f;
            return;
        }

        if (zeta > 1f + epsilon)
        {
            // Over-damped
            float za = -omega * zeta;
            float zb = omega * Mathf.Sqrt(zeta * zeta - 1f);
            float z1 = za - zb;
            float z2 = za + zb;
            float e1 = Mathf.Exp(z1 * dt);
            float e2 = Mathf.Exp(z2 * dt);
            float invTwoZb = 1f / (2f * zb);
            float e1OverTwoZb = e1 * invTwoZb;
            float e2OverTwoZb = e2 * invTwoZb;
            float z1e1OverTwoZb = z1 * e1OverTwoZb;
            float z2e2OverTwoZb = z2 * e2OverTwoZb;

            posPos = e1OverTwoZb * z2 - z2e2OverTwoZb + e2;
            posVel = -e1OverTwoZb + e2OverTwoZb;
            velPos = (z1e1OverTwoZb - z2e2OverTwoZb + e2) * z2;
            velVel = -z1e1OverTwoZb + z2e2OverTwoZb;
        }
        else if (zeta < 1f - epsilon)
        {
            // Under-damped (bouncy)
            float omegaZeta = omega * zeta;
            float alpha = omega * Mathf.Sqrt(1f - zeta * zeta);
            float expTerm = Mathf.Exp(-omegaZeta * dt);
            float cosTerm = Mathf.Cos(alpha * dt);
            float sinTerm = Mathf.Sin(alpha * dt);
            float invAlpha = 1f / alpha;
            float expSin = expTerm * sinTerm;
            float expCos = expTerm * cosTerm;
            float expOmegaZetaSinOverAlpha = expTerm * omegaZeta * sinTerm * invAlpha;

            posPos = expCos + expOmegaZetaSinOverAlpha;
            posVel = expSin * invAlpha;
            velPos = -expSin * alpha - omegaZeta * expOmegaZetaSinOverAlpha;
            velVel = expCos - expOmegaZetaSinOverAlpha;
        }
        else
        {
            // Critically damped
            float expTerm = Mathf.Exp(-omega * dt);
            float timeExp = dt * expTerm;
            float timeExpFreq = timeExp * omega;

            posPos = timeExpFreq + expTerm;
            posVel = timeExp;
            velPos = -omega * timeExpFreq;
            velVel = -timeExpFreq + expTerm;
        }
    }
}
