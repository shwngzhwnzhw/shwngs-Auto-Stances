using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using AutoStances;
using UnityEngine;

static class Program
{
    static int failures;
    static string Managed;

    static int Main()
    {
        Managed = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\..\EscapeFromTarkov_Data\Managed"));
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string p = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };

        SpringIsFrameRateIndependent();
        SpringSurvivesHugeFrames();
        FovClampMethodIsFound();
        TightSpaceScenes();
        RingBudgetIsTimeBased();

        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }

    static Vector3 Simulate(float fps, float seconds, float freq, float zeta, Vector3 kick)
    {
        var s = new DampedSpring();
        s.Reset(Vector3.zero);
        s.AddImpulse(kick);
        var target = new Vector3(-30f, -10f, 5f);
        float dt = 1f / fps;
        for (float t = 0; t < seconds - 1e-5f; t += dt)
            s.Step(target, freq, zeta, dt);
        return s.Position;
    }

    static void SpringIsFrameRateIndependent()
    {
        foreach (float zeta in new[] { 0.3f, 1f, 1.5f })
        {
            var kick = new Vector3(-20, 25, -15);
            Vector3 hi = Simulate(144, 0.5f, 2.5f, zeta, kick);
            Vector3 lo = Simulate(10, 0.5f, 2.5f, zeta, kick);
            Check($"zeta {zeta}: 10fps vs 144fps after 0.5s  diff={(hi - lo).magnitude:0.0000}", (hi - lo).magnitude < 0.01f);
        }
    }

    static void SpringSurvivesHugeFrames()
    {
        // The old Euler spring exploded here (k=1500, c=50, dt=0.05 -> 0.5s of 'flying' weapon).
        Vector3 p = Simulate(2, 3f, 15f, 0.05f, new Vector3(200, 200, 200));
        Check($"2 FPS, 15 Hz, damping 0.05 stays bounded  |p|={p.magnitude:0.0}", p.magnitude < 100f && !float.IsNaN(p.x));
    }

    static void FovClampMethodIsFound()
    {
        var asm = Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));
        var group = asm.GetType("EFT.Settings.Game.GameSettingsGroup");
        MethodInfo found = null;
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var nested in group.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        foreach (var m in nested.GetMethods(all))
        {
            var ps = m.GetParameters();
            if (m.ReturnType != typeof(int) || ps.Length != 1 || ps[0].ParameterType != typeof(int)) continue;
            try
            {
                object o = m.IsStatic ? null : FormatterServices.GetUninitializedObject(nested);
                if ((int)m.Invoke(o, new object[] { 0 }) == 50 && (int)m.Invoke(o, new object[] { 1000 }) == 75) found = m;
            }
            catch { }
        }
        Check($"FOV clamp method found: {found?.DeclaringType.Name}.{found?.Name}", found != null);
    }

    // Ring layout: 0 N, 1 NE, 2 E, 3 SE, 4 S, 5 SW, 6 W, 7 NW, 8 up. Opposites are i and i+4.
    const float X = float.PositiveInfinity;

    static SpaceScore.Result Scene(string name, float[] d, bool expectTight)
    {
        var r = SpaceScore.Evaluate(d, range: 3f, corridorWidth: 2.2f, rooms: true, ceilingRange: 1f, explain: true);
        bool tight = r.Score >= 0.6f;
        Check($"{name,-32} score {r.Score:0.00}  {r.Why,-22} -> {(tight ? "TIGHT" : "open")}", tight == expectTight);
        return r;
    }

    static void TightSpaceScenes()
    {
        float d45 = 0.8f / Mathf.Cos(45f * Mathf.Deg2Rad); // diagonal distance to a wall 0.8 m away

        // 1.6 m wide corridor running N-S: walls E and W at 0.8 m, diagonals hit the same walls further away.
        Scene("corridor N-S 1.6m",          new[] { X, d45, 0.8f, d45, X, d45, 0.8f, d45, X }, true);
        // Same corridor running diagonally (NE-SW): still found, via the NW-SE pair.
        Scene("corridor diagonal 1.6m",     new[] { d45, X, d45, 0.8f, d45, X, d45, 0.8f, X }, true);
        // Wide street 6 m: both walls out of a tight width.
        Scene("street 6m",                  new[] { X, X, 3f, X, X, X, 3f, X, X }, false);
        // Hugging one wall: wall only on the east side.
        Scene("hugging one wall",           new[] { X, 0.6f, 0.4f, 0.6f, X, X, X, X, X }, false);
        // Open field.
        Scene("open field",                 new[] { X, X, X, X, X, X, X, X, X }, false);
        // Low ceiling alone (under a tarp in the open) must not trigger.
        Scene("open + low ceiling",         new[] { X, X, X, X, X, X, X, X, 0.5f }, false);
        // Small 2.6 x 2.6 m room: every direction blocked, close.
        Scene("small room 2.6m",            new[] { 1.3f, 1.8f, 1.3f, 1.8f, 1.3f, 1.8f, 1.3f, 1.8f, X }, true);
        // Big hall 10 m: nothing within 3 m range.
        Scene("hall 10m",                   new[] { X, X, X, X, X, X, X, X, X }, false);
        // Doorway 1 m wide, standing in it (walls E/W at 0.5), open N and S.
        Scene("in a doorway 1m",            new[] { X, 0.7f, 0.5f, 0.7f, X, 0.7f, 0.5f, 0.7f, X }, true);
        // Corner of an open yard: two walls (N and E) only.
        Scene("open corner",                new[] { 0.6f, 0.85f, 0.6f, X, X, X, X, X, X }, false);
    }

    // Rays cast in `seconds` at `fps`, walking at `speed` m/s, optionally aiming for the first `aimFor` seconds.
    static int Rays(float fps, float seconds, float speed, float aimFor, out int lastFrame, out int maxFrame)
    {
        var b = new RingBudget();
        float dt = 1f / fps;
        int total = 0;
        lastFrame = maxFrame = 0;
        int frames = Mathf.RoundToInt(seconds * fps);
        for (int f = 0; f < frames; f++)
        {
            float t = f * dt;
            int n = b.Next(new Vector3(speed * t, 1.6f, 0f), dt, 9, 0.15f, 0.75f, forceSlow: t < aimFor);
            if (f > 0) { total += n; if (n > maxFrame) maxFrame = n; } // frame 0 is the start-up burst
            lastFrame = n;
        }
        return total;
    }

    static void RingBudgetIsTimeBased()
    {
        // Walking: 9 rays per 0.15 s = 60 rays/s, whatever the frame rate.
        foreach (float fps in new[] { 20f, 30f, 60f, 144f, 240f })
        {
            int n = Rays(fps, 10f, speed: 2f, aimFor: 0f, out _, out int max);
            Check($"ring budget walking @ {fps,3} fps: {n / 10f:0.0} rays/s, max {max}/frame", Mathf.Abs(n / 10f - 60f) < 1.5f && max <= 9);
        }

        // Standing still: after the first ring only the slow refresh (9 rays per 0.75 s = 12 rays/s).
        foreach (float fps in new[] { 30f, 144f })
        {
            int n = Rays(fps, 10f, speed: 0f, aimFor: 0f, out _, out _);
            Check($"ring budget standing @ {fps,3} fps: {n / 10f:0.0} rays/s", Mathf.Abs(n / 10f - 12f) < 1.5f);
        }

        // Slow creep (0.3 m/s): leaves the 10 cm circle 3 times a second, so the ring stays mostly fast.
        int creep = Rays(60f, 10f, speed: 0.3f, aimFor: 0f, out _, out _);
        Check($"ring budget creeping 0.3 m/s: {creep / 10f:0.0} rays/s (between slow and fast)", creep / 10f > 20f && creep / 10f <= 61.5f);

        // Aiming while walking: slow ring; the frame aiming ends refreshes the whole ring at once.
        int aimed = Rays(60f, 5f, speed: 2f, aimFor: 999f, out _, out _);
        Check($"ring budget aiming: {aimed / 5f:0.0} rays/s", Mathf.Abs(aimed / 5f - 12f) < 1.5f);
        Rays(60f, 2f + 1f / 60f, speed: 2f, aimFor: 2f - 0.001f, out int last, out _);
        Check($"ring budget: aim released -> {last} rays that frame (full ring)", last == 9);

        // A huge frame (1 s hitch) never casts more than one ring.
        var b = new RingBudget();
        b.Next(Vector3.zero, 0.016f, 9, 0.15f, 0.75f, false);
        int hitch = b.Next(new Vector3(5f, 0f, 0f), 1f, 9, 0.15f, 0.75f, false);
        Check($"ring budget: 1 s hitch casts {hitch} rays", hitch == 9);
    }

    static void Check(string name, bool ok)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
        if (!ok) failures++;
    }
}
