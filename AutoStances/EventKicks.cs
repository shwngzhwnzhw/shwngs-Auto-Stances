using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Spring "kicks" driven by the weapon's animation events (MagIn, OnBoltCatch, ...).
/// Event NAMES are shared by every weapon, only their timing differs per weapon,
/// so one table works for all guns.
/// </summary>
public static class EventKicks
{
    private const string Section = "9b. Animation Event Kicks";

    public sealed class Kick
    {
        public string EventName;
        public ConfigEntry<float> Pitch, Yaw, Roll, Right, Up, Forward;

        // HandsRotation spring axes: X = pitch, Y = roll, Z = yaw (see Settings.PoseConfig)
        public Vector3 Rotation => new(Pitch.Value, Roll.Value, Yaw.Value);
        public Vector3 Position => new(Right.Value, Up.Value, Forward.Value);
    }

    public static ConfigEntry<bool> Enabled;
    public static ConfigEntry<float> Strength;

    private static readonly Dictionary<string, Kick> Kicks = new();


    /// <summary>
    /// Defaults: velocity added to the springs (deg/s, m/s). Signs follow the game's spring axes:
    /// + pitch = muzzle down. They are a starting point, tune them in F12.
    /// </summary>
    public static void Bind(ConfigFile cfg, ref int order)
    {
        Enabled = cfg.Bind(Section, "Enable Event Kicks", false,
            new ConfigDescription("Give the weapon a small spring kick on reload/bolt/draw animation events", null, Attr(ref order)));
        Strength = cfg.Bind(Section, "Global Strength", 1f,
            new ConfigDescription("Multiplies every kick below. 0 = off", new AcceptableValueRange<float>(0f, 3f), Attr(ref order)));

        //                   event            pitch  yaw  roll   right   up     fwd
        Add(cfg, ref order, "MagOut",          40f,   0f,  30f,   0f,   -0.10f,  0f);
        Add(cfg, ref order, "MagIn",          -70f,   0f, -25f,   0f,    0.15f,  0.05f);
        Add(cfg, ref order, "PutMagToRig",     15f,   0f,  10f,   0f,   -0.05f,  0f);
        Add(cfg, ref order, "SliderOut",       25f,  10f,   0f,   0f,    0f,    -0.20f);
        Add(cfg, ref order, "OnBoltCatch",    -20f,   0f,   0f,   0f,    0f,    -0.10f);
        Add(cfg, ref order, "OffBoltCatch",   -45f,   0f,  -10f,  0f,    0.05f,  0.15f);
        Add(cfg, ref order, "AddAmmoInChamber",-30f,  0f,   0f,   0f,    0f,     0.10f);
        Add(cfg, ref order, "MalfunctionOff", -35f,   0f,  -15f,  0f,    0.05f,  0.10f);
        Add(cfg, ref order, "WeapIn",         -50f, -20f,   0f,   0f,    0.10f,  0f);
        Add(cfg, ref order, "WeapOut",         30f,  20f,   0f,   0f,   -0.05f,  0f);
        Add(cfg, ref order, "FoldOn",          10f,   0f,   25f,  0f,    0f,     0f);
        Add(cfg, ref order, "FoldOff",         10f,   0f,  -25f,  0f,    0f,     0f);
        Add(cfg, ref order, "ModChanged",       0f,   0f,   15f,  0f,    0f,     0f);
        Add(cfg, ref order, "BipodOpen",       15f,   0f,   0f,   0f,   -0.05f,  0f);
        Add(cfg, ref order, "BipodClose",     -15f,   0f,   0f,   0f,    0.05f,  0f);
        // Every shot: off by default, the game already has recoil
        Add(cfg, ref order, "FiringBullet",     0f,   0f,   0f,   0f,    0f,     0f);
        Add(cfg, ref order, "ShellEject",       0f,   0f,   0f,   0f,    0f,     0f);
    }

    private static void Add(ConfigFile cfg, ref int order, string evt,
        float pitch, float yaw, float roll, float right, float up, float fwd)
    {
        var k = new Kick { EventName = evt };
        k.Pitch = F(cfg, evt, "Pitch", pitch, 300f, "deg/s", ref order);
        k.Yaw = F(cfg, evt, "Yaw", yaw, 300f, "deg/s", ref order);
        k.Roll = F(cfg, evt, "Roll", roll, 300f, "deg/s", ref order);
        k.Right = F(cfg, evt, "Right", right, 1f, "m/s", ref order);
        k.Up = F(cfg, evt, "Up", up, 1f, "m/s", ref order);
        k.Forward = F(cfg, evt, "Forward", fwd, 1f, "m/s", ref order);
        Kicks[evt] = k;
    }

    private static ConfigEntry<float> F(ConfigFile cfg, string evt, string axis, float def, float range, string unit, ref int order)
        => cfg.Bind(Section, $"{evt} {axis}", def,
            new ConfigDescription($"Spring velocity added on the '{evt}' animation event ({unit})",
                new AcceptableValueRange<float>(-range, range), Attr(ref order)));

    private static ConfigurationManagerAttributes Attr(ref int order) => new() { Order = order--, IsAdvanced = true };

    /// <summary>Called from AnimEventPatch for the local player's weapon only.</summary>
    public static void OnEvent(string name)
    {
        if (!Enabled.Value || !Kicks.TryGetValue(name, out var kick))
            return;

        float s = Strength.Value * Settings.WiggleAmount.Value;
        StanceDirector.AddKick(kick.Rotation * s, kick.Position * s);
    }
}
