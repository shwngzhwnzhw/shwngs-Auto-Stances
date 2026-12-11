using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace AutoStances;

public enum Stance
{
    Default,
    HighReady,
    LowReady,
    Canted,
    Tucked     // weapon pulled in to the body, for tight spaces
}

/// <summary>What pistols use where rifles would cant.</summary>
/// <summary>What replaces High/Low Ready while a weapon light or laser is on.</summary>
public enum DeviceStanceChoice
{
    Canted,
    Tucked,
    Default
}

public enum PistolCantReplacement
{
    Default,
    Tucked,
    Canted
}

/// <summary>Which ready stance to use after a while without aiming.</summary>
public enum ReadyChoice
{
    Auto,      // moving = High Ready, standing still = Low Ready
    HighReady,
    LowReady
}

/// <summary>Six sliders that describe one weapon pose (offset from the game's own pose).</summary>
public sealed class PoseConfig
{
    public ConfigEntry<float> Pitch, Yaw, Roll, Right, Up, Forward;

    // Spring axes (decompiled ProceduralWeaponAnimation, see DEVELOPMENT.md):
    // HandsRotation X = pitch (+ muzzle down), Y = ROLL (+ top of weapon right), Z = YAW (+ muzzle right).
    // HandsPosition X = right, Y = BACK (toward the shooter), Z = UP. Not the usual Unity order.
    public Vector3 Rotation => new(Pitch.Value, Roll.Value, Yaw.Value);
    public Vector3 Position => Settings.SpringPosition(Right.Value, Up.Value, Forward.Value);

    public static PoseConfig Bind(ConfigFile cfg, string section, ref int order,
        float pitch, float yaw, float roll, float right, float up, float forward)
    {
        var p = new PoseConfig();
        p.Pitch = Settings.Float(cfg, section, "Pitch", pitch, -60f, 60f, "Degrees. + = muzzle down, - = muzzle up", ref order);
        p.Yaw = Settings.Float(cfg, section, "Yaw", yaw, -60f, 60f, "Degrees. + = muzzle right, - = muzzle left", ref order);
        p.Roll = Settings.Float(cfg, section, "Roll", roll, -90f, 90f, "Degrees. Weapon cant. + = top of the weapon tilts right, - = left", ref order);
        p.Right = Settings.Float(cfg, section, "Offset Right", right, -0.3f, 0.3f, "Meters. + = right", ref order);
        p.Up = Settings.Float(cfg, section, "Offset Up", up, -0.3f, 0.3f, "Meters. + = up, - = down", ref order);
        p.Forward = Settings.Float(cfg, section, "Offset Forward", forward, -0.3f, 0.3f, "Meters. + = forward (away from you), - = back (toward you)", ref order);
        return p;
    }
}

public static class Settings
{
    // Sections are numbered so Configuration Manager (F12) lists them in this order.
    private const string SecAuto = "1. Auto Stance";
    private const string SecAds = "2. ADS";
    private const string SecDebug = "3. Debug";
    private const string SecSpring = "4. Springs";
    private const string SecCurves = "4b. Transition Curves";
    private const string SecHigh = "5. Pose - High Ready";
    private const string SecLow = "6. Pose - Low Ready";
    private const string SecCant = "7. Pose - Canted Aim";
    private const string SecTuck = "7b. Pose - Tucked (Tight Space)";
    private const string SecSprint = "8. High Ready Sprint";
    private const string SecCamera = "9. Camera & FOV";
    private const string SecFov = "9. Camera & FOV";

    // Auto stance
    public static ConfigEntry<bool> AutoEnabled;
    public static ConfigEntry<bool> HighReadyWhileSprinting;
    public static ConfigEntry<float> HighReadyHoldAfterSprint;
    public static ConfigEntry<bool> HighReadyWhenBusy, CantedOnHipFire, DefaultStanceEnabled;
    public static ConfigEntry<KeyboardShortcut> DefaultStanceKey;
    public static ConfigEntry<PistolCantReplacement> PistolInsteadOfCanted;
    public static ConfigEntry<bool> CantOnlyTacSprintWeapons;
    public static ConfigEntry<float> BusyHold, HipFireHold, HipFireReadyAt, HipFireMaxDelay;
    public static ConfigEntry<bool> HipFireFromStance, FirstShotReadies;
    public static ConfigEntry<float> FirstShotReadyHold;
    public static ConfigEntry<bool> CantedOnEnemy;
    public static ConfigEntry<float> EnemyDistance;
    public static ConfigEntry<float> EnemyConeAngle;
    public static ConfigEntry<bool> EnemyNeedsLineOfSight;
    public static ConfigEntry<bool> EnemyOnlyHostile;
    public static ConfigEntry<float> EnemyHoldTime;
    public static ConfigEntry<bool> CantedInTightSpace;
    public static ConfigEntry<float> TightSpaceWidth, TightSpaceRange, TightSpaceCeiling;
    public static ConfigEntry<bool> TightSpaceRooms;
    public static ConfigEntry<float> TightSpaceRefresh;
    public static ConfigEntry<float> TightSpaceHold;
    public static ConfigEntry<bool> DeviceStanceEnabled;
    public static ConfigEntry<DeviceStanceChoice> DeviceStance;
    public static ConfigEntry<ReadyChoice> ReadyStance;
    public static ConfigEntry<float> MovingSpeed;
    public static ConfigEntry<float> StillDelay;
    public static ConfigEntry<float> MinStanceHoldTime;


    // ADS
    public static ConfigEntry<bool> AdsWeaponToCamera;
    public static ConfigEntry<float> AdsWeaponShare;
    public static ConfigEntry<float> AdsTransitionSpeed;
    public static ConfigEntry<bool> AdsZoomAfterAds;
    public static ConfigEntry<float> AdsZoomStart, AdsZoomTime, AdsZoomOutTime;
    public static ConfigEntry<float> AdsExitSpeed, AdsExitStart;

    /// <summary>Speed of the move out of ADS: the main ADS Transition Speed slider times the relative ADS Exit Speed.</summary>
    public static float ExitSpeed => AdsTransitionSpeed.Value * AdsExitSpeed.Value;
    public static ConfigEntry<bool> AdsExitWaitForEye;
    public static ConfigEntry<float> AdsExitKickPitch, AdsExitKickYaw, AdsExitKickRoll, AdsExitKickUp, AdsExitKickForward;
    public static ConfigEntry<bool> AdsWaitForStance;
    public static ConfigEntry<float> AdsGateRotation, AdsGatePosition, AdsGateMaxWait;
    public static ConfigEntry<float> AdsKickPitch, AdsKickYaw, AdsKickRoll, AdsKickUp, AdsKickForward;

    // Debug
    public static ConfigEntry<bool> LogPerformance;

    // Springs
    public static ConfigEntry<float> StancePosFrequency, StancePosDamping, StanceRotFrequency, StanceRotDamping;
    public static ConfigEntry<float> AdsPosFrequency, AdsPosDamping, AdsRotFrequency, AdsRotDamping;
    public static ConfigEntry<float> WeaponWeightInfluence;
    public static ConfigEntry<float> WiggleAmount;
    public static ConfigEntry<float> KickPitch, KickYaw, KickRoll, KickUp, KickForward;
    public static ConfigEntry<float> StanceSoundVolume;

    // Curves
    public static ConfigEntry<bool> CurvesEnabled;
    public static ConfigEntry<float> CurveArcStrength, CurveDurationScale, CurveAdsDurationScale;

    // Poses
    public static PoseConfig HighReady, LowReady, Canted, Tucked;

    // Sprint
    public static ConfigEntry<bool> TacSprintEnabled;
    public static ConfigEntry<float> TacSprintMaxWeight;
    public static ConfigEntry<int> TacSprintMaxLength;
    public static ConfigEntry<float> TacSprintMinErgo;
    public static ConfigEntry<float> TacSprintResetDelay;

    // Camera
    public static ConfigEntry<bool> CameraOffsetEnabled;
    public static ConfigEntry<float> CameraRight, CameraUp, CameraForward;

    // FOV
    public static ConfigEntry<bool> FovExpand;
    public static ConfigEntry<int> FovMin, FovMax;

    /// <summary>
    /// BepInEx rewrites the whole cfg file on every Bind and on every value change while SaveOnConfigSet
    /// is on (~200 binds = a 0.2-0.35 s freeze on every load / hot reload, ~1 ms per F12 slider step).
    /// So it is switched off for good: one Save after binding, and Plugin saves changes ~1 s after the
    /// last one (and when the plugin is destroyed).
    /// </summary>
    /// <summary>
    /// Settings / kicks (right, up, forward) -> HandsPosition spring vector, whose axes are
    /// X = right, Y = back (toward the shooter), Z = up.
    /// </summary>
    public static Vector3 SpringPosition(float right, float up, float forward) => new(right, -forward, up);

    public static ConfigEntry<int> PositionAxesVersion;

    public static void Bind(ConfigFile cfg)
    {
        cfg.SaveOnConfigSet = false;
        try
        {
            // Before 1.0.2 "Offset Up" drove the back/forward axis and "Offset Forward" the up/down axis.
            // An existing file without the version key holds values in that old meaning.
            bool oldAxes = false;
            try
            {
                string path = cfg.ConfigFilePath;
                if (File.Exists(path))
                {
                    string text = File.ReadAllText(path);
                    oldAxes = text.Contains("Offset Forward") && !text.Contains("Position Axes Version");
                }
            }
            catch (Exception) { }

            BindAll(cfg);
            PositionAxesVersion = cfg.Bind(SecDebug, "Position Axes Version", 2, new ConfigDescription(
                "Internal: format of the Up / Forward settings. Do not change", null,
                new ConfigurationManagerAttributes { Browsable = false, IsAdvanced = true }));
            if (oldAxes)
                MigratePositionAxes();
        }
        finally
        {
            cfg.Save();
        }
    }

    /// <summary>Old (Up, Forward) = (back, up) -> new (Up, Forward) = (up, forward). The motion stays the same.</summary>
    private static void MigratePositionAxes()
    {
        static void Swap(ConfigEntry<float> up, ConfigEntry<float> forward)
        {
            float oldUp = up.Value, oldForward = forward.Value;
            up.Value = oldForward;
            forward.Value = -oldUp;
        }
        foreach (var pose in new[] { HighReady, LowReady, Canted, Tucked })
            Swap(pose.Up, pose.Forward);
        Swap(AdsKickUp, AdsKickForward);
        Swap(AdsExitKickUp, AdsExitKickForward);
        KickUp.Value = KickForward.Value; // the old "Forward" stance kick pushed up
        KickForward.Value = 0f;
        PositionAxesVersion.Value = 2;
        Plugin.Log.LogInfo("Settings: Offset Up / Forward and kick Up / Forward converted to the corrected axes (same motion)");
    }

    private static void BindAll(ConfigFile cfg)
    {
        int o = 1000; // descending Order keeps declaration order inside each section

        // ---------- Auto stance ----------
        AutoEnabled = Bool(cfg, SecAuto, "Enable Auto Stance", true, "Pick the stance automatically from what the player is doing", ref o);
        HighReadyWhileSprinting = Bool(cfg, SecAuto, "High Ready While Sprinting", true, "", ref o);
        HighReadyHoldAfterSprint = Float(cfg, SecAuto, "High Ready Hold After Sprint", 0.5f, 0f, 3f, "Seconds the weapon stays in high ready after you stop sprinting", ref o);
        HighReadyWhenBusy = Bool(cfg, SecAuto, "High Ready When Busy", true, "High ready while reloading, inspecting the weapon, checking the weapon or clearing a malfunction", ref o);
        BusyHold = Float(cfg, SecAuto, "Busy Hold", 0.3f, 0f, 2f, "Seconds high ready stays after the reload/inspect/fix ends (no flicker between steps)", ref o);
        DefaultStanceEnabled = cfg.Bind(SecAuto, "Default Stance", false,
            new ConfigDescription("Allow the default (vanilla) pose outside ADS. When on, hip fire uses Default instead of Canted. Toggle in game with the key below", null, BasicAttr(ref o, "Use Default Stance Too")));
        DefaultStanceKey = cfg.Bind(SecAuto, "Default Stance Toggle Key", new KeyboardShortcut(KeyCode.None), new ConfigDescription("Press in game to turn 'Default Stance' on/off. None = no key", null, Attr(ref o)));
        CantedOnHipFire = Bool(cfg, SecAuto, "Stance On Hip Fire", true, "Shooting without aiming switches to the hip-fire stance: Canted, or Default when 'Default Stance' is on", ref o);
        PistolInsteadOfCanted = Enum(cfg, SecAuto, "Pistols Instead Of Canted", PistolCantReplacement.Default, "Pistols never cant: wherever a rifle would go Canted (hip fire, enemy ahead), a pistol uses this stance instead", ref o);
        CantOnlyTacSprintWeapons = Bool(cfg, SecAuto, "Cant Only Compact Weapons", true, "Weapons that fail the compact sprint limits (High Ready Sprint section: weight, length, ergonomics) never cant: they use Default if 'Use Default Stance Too' is on, otherwise Tucked", ref o);
        HipFireHold = Float(cfg, SecAuto, "Hip Fire Hold", 1.5f, 0.1f, 10f, "Seconds canted stays after the last hip-fire shot", ref o);
        FirstShotReadies = Bool(cfg, SecAuto, "First Shot Readies Weapon", true, "Pressing fire without aiming while in high/low ready doesn't shoot: it only brings the weapon into the hip-fire stance (Canted, Tucked or Default, whichever fits). The next press shoots", ref o);
        FirstShotReadyHold = Float(cfg, SecAuto, "First Shot Ready Hold", 3f, 0.5f, 15f, "Seconds the weapon stays ready after that first press. After this, the next press readies it again", ref o);
        HipFireFromStance = Bool(cfg, SecAuto, "Cant Before First Hip Shot", true, "If you fire from the hip while in high/low ready, the shot waits until the weapon has moved into canted (normal transition), then fires", ref o);
        HipFireReadyAt = Float(cfg, SecAuto, "First Shot Ready At", 1f, 0.1f, 1f, "How far the move into canted (0-1) must be before the held shot goes", ref o);
        HipFireMaxDelay = Float(cfg, SecAuto, "First Shot Max Delay", 1.5f, 0.05f, 1.5f, "Seconds. The held shot goes after this no matter what", ref o);
        CantedOnEnemy = Bool(cfg, SecAuto, "Canted When Enemy Ahead", true, "Cant the weapon when an enemy is close and near the center of the screen", ref o);
        EnemyDistance = Float(cfg, SecAuto, "Enemy Distance", 20f, 3f, 60f, "Meters", ref o);
        EnemyConeAngle = Float(cfg, SecAuto, "Enemy Screen Circle", 12f, 2f, 45f, "Degrees from screen center (radius of the imaginary circle on screen)", ref o);
        EnemyNeedsLineOfSight = Bool(cfg, SecAuto, "Enemy Must Be Visible", true, "Ignore enemies behind walls (one raycast per check, to the best candidate only)", ref o);
        EnemyOnlyHostile = Bool(cfg, SecAuto, "Only Hostile Bots", true, "Skip bots that are friendly to you (e.g. scavs while playing scav)", ref o);
        EnemyHoldTime = Float(cfg, SecAuto, "Enemy Canted Hold", 1f, 0f, 5f, "Seconds canted stays after the enemy leaves the circle", ref o);
        CantedInTightSpace = Bool(cfg, SecAuto, "Tucked In Tight Space", true, "Pull the weapon in to the body (Tucked stance) in corridors, doorways and small rooms (ring of 8 rays + 1 up around the eye, spread over time)", ref o);
        TightSpaceWidth = Float(cfg, SecAuto, "Tight Space Width", 2.2f, 0.8f, 5f, "Meters. Corridor: two opposite walls (any direction) closer than this in total", ref o);
        TightSpaceRange = Float(cfg, SecAuto, "Tight Space Range", 3f, 1f, 8f, "Meters. How far each ray looks. Also the 'small room' size", ref o);
        TightSpaceRooms = Bool(cfg, SecAuto, "Small Rooms Count", true, "Also count rooms closed on most sides (6+ of 8 directions) as tight, not only corridors", ref o);
        TightSpaceCeiling = Float(cfg, SecAuto, "Low Ceiling", 1f, 0.3f, 3f, "Meters above the eye. A ceiling closer than this makes a tight space a bit tighter (never triggers alone)", ref o);
        // Replaces the old "Rays Per Frame" (frame based: cost grew with FPS, reaction slowed at low FPS).
        TightSpaceRefresh = Float(cfg, SecAuto, "Ring Refresh Time", 0.075f, 0.05f, 0.5f, "Cost control: seconds for the 9-ray ring to refresh while you move (same at any FPS). Lower = reacts a little sooner, more rays. Standing still or aiming refreshes much slower", ref o);
        TightSpaceHold = Float(cfg, SecAuto, "Tight Space Hold", 1.5f, 0f, 10f, "Seconds Tucked stays after the tight space ends, so a short gap (doorway, open side) never drops to Low Ready", ref o);
        DeviceStanceEnabled = Bool(cfg, SecAuto, "Light/Laser On: No Ready Stances", true, "While a flashlight or laser on the weapon is on, never use High or Low Ready (they point the beam at the ceiling/floor)", ref o);
        DeviceStance = Enum(cfg, SecAuto, "Light/Laser On Stance", DeviceStanceChoice.Canted, "What to use instead of High/Low Ready while a light or laser is on. Canted becomes Default when 'Use Default Stance Too' is on (pistols: Canted follows 'Pistols Instead Of Canted')", ref o);
        ReadyStance = Enum(cfg, SecAuto, "Ready Stance", ReadyChoice.Auto, "Stance when nothing else applies (with a gun, not aiming the weapon is never in the default pose). Auto = High Ready while moving, Low Ready while standing", ref o);
        MovingSpeed = Float(cfg, SecAuto, "Moving Speed", 0.5f, 0.05f, 3f, "m/s. Above this the player counts as moving (for Ready Stance = Auto)", ref o);
        StillDelay = Float(cfg, SecAuto, "Still Delay", 1f, 0f, 10f, "Seconds you must stand still before Auto switches High Ready -> Low Ready (short stops keep High Ready)", ref o);
        MinStanceHoldTime = Float(cfg, SecAuto, "Min Stance Hold Time", 0.2f, 0f, 2f, "A new auto stance has to win for this long before it is used (prevents flicker)", ref o);

        // ---------- ADS ----------
        AdsWeaponToCamera = Bool(cfg, SecAds, "Weapon Comes To Camera", true, "On ADS the weapon is brought up to the eye instead of the camera moving to the sight. Uses the ADS Position spring", ref o);
        AdsTransitionSpeed = cfg.Bind(SecAds, "ADS Transition Speed", 1.25f, new ConfigDescription(
            "Speed of every weapon move, keeping its shape: into and out of ADS and between stances. Scales the transition curves and springs together (going out of ADS is further scaled by the advanced ADS Exit Speed). 2 = twice as fast, 0.5 = half speed",
            new AcceptableValueRange<float>(0.25f, 3f), BasicAttr(ref o)));
        AdsZoomAfterAds = Bool(cfg, SecAds, "Zoom After ADS", true, "Hold the game's sight zoom (FOV change) until our ADS move has arrived, then zoom", ref o);
        AdsZoomStart = Float(cfg, SecAds, "Zoom Start", 1f, 0.3f, 1f, "How far the ADS move must be (0-1) before the zoom starts. 1 = after it has fully arrived, lower = overlap a little", ref o);
        AdsZoomTime = Float(cfg, SecAds, "Zoom Time", 1.5f, 0.05f, 1.5f, "Seconds the zoom takes once it starts (the game uses 1)", ref o);
        AdsZoomOutTime = Float(cfg, SecAds, "Zoom Out Time", 1.5f, 0.05f, 1.5f, "Seconds the zoom back to normal FOV takes when you stop aiming (the game uses 1)", ref o);
        AdsExitSpeed = Float(cfg, SecAds, "ADS Exit Speed", 0.7f, 0.25f, 3f, "Speed of the move out of ADS RELATIVE to ADS Transition Speed (that slider scales both in and out). 1 = same speed as going in, 0.7 = a bit slower. Scales the Aim>... curve, the ADS springs while leaving and the exit kick together", ref o);
        AdsExitWaitForEye = Bool(cfg, SecAds, "Exit: Leave Eye First", true, "When you stop aiming, the weapon first comes off the eye, then swings into the stance (mirror of the ADS entry)", ref o);
        AdsExitStart = Float(cfg, SecAds, "Exit Start", 0.15f, 0f, 0.6f, "How far off the eye (0-1) the weapon must be before the stance swing starts", ref o);
        AdsExitKickPitch = Float(cfg, SecAds, "ADS Exit Kick Pitch", 20f, -300f, 300f, "deg/s added when you stop aiming (+ = muzzle down)", ref o);
        AdsExitKickYaw = Float(cfg, SecAds, "ADS Exit Kick Yaw", -10f, -300f, 300f, "deg/s", ref o);
        AdsExitKickRoll = Float(cfg, SecAds, "ADS Exit Kick Roll", 15f, -300f, 300f, "deg/s", ref o);
        AdsExitKickUp = Float(cfg, SecAds, "ADS Exit Kick Up", -0.12f, -1f, 1f, "m/s. + = up", ref o);
        AdsExitKickForward = Float(cfg, SecAds, "ADS Exit Kick Forward", 0.03f, -1f, 1f, "m/s. + = away from you", ref o);
        AdsWeaponShare = Float(cfg, SecAds, "Weapon Share", 1f, 0f, 1f, "1 = only the weapon moves, 0 = vanilla (only the camera moves), in between = both meet", ref o);
        AdsWaitForStance = Bool(cfg, SecAds, "Reset Stance Before ADS", true, "ADS camera/weapon move is coupled to the stance springs: it advances exactly as far as the stance has come back, so the weapon goes straight from the stance into the sight", ref o);
        AdsGateRotation = Float(cfg, SecAds, "Reset Done Rotation", 3f, 0.5f, 20f, "Degrees. Stance rotation left below this counts as reset (ADS fully engaged)", ref o);
        AdsGatePosition = Float(cfg, SecAds, "Reset Done Position", 0.015f, 0.002f, 0.1f, "Meters. Stance offset left below this counts as reset", ref o);
        AdsGateMaxWait = Float(cfg, SecAds, "Max Wait", 0.6f, 0.1f, 2f, "Seconds. ADS is fully engaged after this even if the stance is not back yet", ref o);
        AdsKickPitch = Float(cfg, SecAds, "ADS Kick Pitch", -35f, -300f, 300f, "deg/s added to the rotation spring when you start aiming (+ = muzzle down). 0 on all = no kick", ref o);
        AdsKickYaw = Float(cfg, SecAds, "ADS Kick Yaw", 20f, -300f, 300f, "deg/s", ref o);
        AdsKickRoll = Float(cfg, SecAds, "ADS Kick Roll", -25f, -300f, 300f, "deg/s", ref o);
        AdsKickUp = Float(cfg, SecAds, "ADS Kick Up", -0.2f, -1f, 1f, "m/s added to the position spring. + = up", ref o);
        AdsKickForward = Float(cfg, SecAds, "ADS Kick Forward", -0.05f, -1f, 1f, "m/s. + = away from you", ref o);

        // ---------- Debug ----------
        LogPerformance = Bool(cfg, SecDebug, "Log Performance", false, "Measure this mod's per-frame cost and write the average / worst microseconds to BepInEx/LogOutput.log every 10 seconds. Leave off unless you are investigating performance", ref o);

        // ---------- Springs ----------
        StancePosFrequency = Float(cfg, SecSpring, "Stance Position Frequency", 2f, 0.2f, 15f, "Hz. Higher = faster stance movement", ref o);
        StancePosDamping = Float(cfg, SecSpring, "Stance Position Damping", 0.5f, 0.05f, 2f, "<1 bounces, 1 = no overshoot, >1 sluggish", ref o);
        StanceRotFrequency = Float(cfg, SecSpring, "Stance Rotation Frequency", 2f, 0.2f, 15f, "Hz", ref o);
        StanceRotDamping = Float(cfg, SecSpring, "Stance Rotation Damping", 0.5f, 0.05f, 2f, "", ref o);
        AdsPosFrequency = Float(cfg, SecSpring, "ADS Position Frequency", 2f, 0.2f, 15f, "Hz. Used while aiming (and when leaving aim)", ref o);
        AdsPosDamping = Float(cfg, SecSpring, "ADS Position Damping", 0.5f, 0.05f, 2f, "", ref o);
        AdsRotFrequency = Float(cfg, SecSpring, "ADS Rotation Frequency", 2f, 0.2f, 15f, "Hz", ref o);
        AdsRotDamping = Float(cfg, SecSpring, "ADS Rotation Damping", 0.5f, 0.05f, 2f, "", ref o);
        WiggleAmount = cfg.Bind(SecSpring, "Wiggle Amount", 0.75f, new ConfigDescription(
            "How much the weapon bounces and settles, for stance changes and ADS in/out alike. 0 = no bounce (smooth, no overshoot, no kicks), 1 = the tuned values below, 2 = very springy (stronger kicks, less damping)",
            new AcceptableValueRange<float>(0f, 2f), BasicAttr(ref o)));
        WeaponWeightInfluence = Float(cfg, SecSpring, "Weapon Weight Influence", 1f, 0f, 1f, "0 = all weapons move the same. 1 = heavy/low-ergo weapons are fully slowed by the game's aiming speed", ref o);
        KickPitch = Float(cfg, SecSpring, "Stance Change Kick Pitch", 0f, -200f, 200f, "deg/s added to the rotation spring when the stance changes", ref o);
        KickYaw = Float(cfg, SecSpring, "Stance Change Kick Yaw", 0f, -200f, 200f, "deg/s", ref o);
        KickRoll = Float(cfg, SecSpring, "Stance Change Kick Roll", 0f, -200f, 200f, "deg/s", ref o);
        KickUp = Float(cfg, SecSpring, "Stance Change Kick Up", 0f, -1f, 1f, "m/s added to the position spring. + = up", ref o);
        KickForward = Float(cfg, SecSpring, "Stance Change Kick Forward", 0f, -1f, 1f, "m/s. + = away from you", ref o);
        StanceSoundVolume = Float(cfg, SecSpring, "Stance Change Sound Volume", 2f, 0f, 2f, "Weapon rattle on stance change. 0 = off", ref o);

        // ---------- Transition curves ----------
        CurvesEnabled = Bool(cfg, SecCurves, "Use Transition Curves", true, "Stance changes follow the curves in BepInEx/config/shwng.autostances.curves.json (springs follow the curve). Off = springs go straight to the pose", ref o);
        CurveArcStrength = Float(cfg, SecCurves, "Arc Strength", 1f, 0f, 3f, "Multiplies the arc (detour) part of every curve. 0 = straight path, only timing", ref o);
        CurveDurationScale = Float(cfg, SecCurves, "Duration Scale", 1f, 0.2f, 3f, "Multiplies every transition duration (heavier weapons are slower on top of this)", ref o);
        CurveAdsDurationScale = Float(cfg, SecCurves, "ADS Duration Scale", 1f, 0.1f, 2f, "Extra multiplier for going into ADS when the curves file has no '...>Aim' or 'Aim' curve for it (authored ADS curves keep their own duration)", ref o);

        // ---------- Poses ----------
        HighReady = PoseConfig.Bind(cfg, SecHigh, ref o, pitch: -30f, yaw: 0f, roll: -5f, right: 0f, up: -0.2049296f, forward: 0f);
        LowReady = PoseConfig.Bind(cfg, SecLow, ref o, pitch: 25f, yaw: -10f, roll: 0f, right: 0f, up: -0.02f, forward: 0.03f);
        Canted = PoseConfig.Bind(cfg, SecCant, ref o, pitch: 0f, yaw: 0f, roll: -60f, right: -0.0554f, up: 0f, forward: 0f);
        // Tucked: weapon lowered and slightly canted and moved left, for moving through tight spaces.
        Tucked = PoseConfig.Bind(cfg, SecTuck, ref o, pitch: 0f, yaw: 0f, roll: -8f, right: -0.04f, up: -0.1f, forward: 0.02f);

        // ---------- High ready sprint ----------
        TacSprintEnabled = Bool(cfg, SecSprint, "Compact Sprint Animation", false, "Use the compact (tac sprint) animation while sprinting in high ready", ref o);
        TacSprintMaxWeight = Float(cfg, SecSprint, "Max Weapon Weight", 5.5f, 1f, 15f, "kg", ref o);
        TacSprintMaxLength = cfg.Bind(SecSprint, "Max Weapon Length", 6,
            new ConfigDescription("Inventory cells", new AcceptableValueRange<int>(1, 10), Attr(ref o)));
        TacSprintMinErgo = Float(cfg, SecSprint, "Min Ergonomics", 40f, 0f, 100f, "", ref o);
        TacSprintResetDelay = Float(cfg, SecSprint, "Reset Delay", 0.35f, 0f, 1f, "Seconds after sprint before the normal animation comes back", ref o);

        // ---------- Camera ----------
        CameraOffsetEnabled = Bool(cfg, SecCamera, "Enable Camera Offset", true, "Added on top of the game's own camera offset", ref o);
        CameraRight = Float(cfg, SecCamera, "Camera Right", 0f, -0.3f, 0.3f, "Meters", ref o);
        CameraUp = Float(cfg, SecCamera, "Camera Up", 0.075f, -0.3f, 0.3f, "Meters", ref o);
        CameraForward = Float(cfg, SecCamera, "Camera Forward", 0f, -0.3f, 0.3f, "Meters", ref o);

        // ---------- FOV ----------
        FovExpand = Bool(cfg, SecFov, "Expand FOV Range", true, "Lets the in-game FOV slider go past 50-75. Reopen the settings screen after changing", ref o);
        FovMin = cfg.Bind(SecFov, "Minimum FOV", 30, new ConfigDescription("", new AcceptableValueRange<int>(1, 50), Attr(ref o)));
        FovMax = cfg.Bind(SecFov, "Maximum FOV", 120, new ConfigDescription("", new AcceptableValueRange<int>(75, 170), Attr(ref o)));

        // ---------- Animation event kicks ----------
        EventKicks.Bind(cfg, ref o);

        // ---------- Ready triggers ----------
        ReadyTriggers.Bind(cfg, ref o);
    }

    // ---------- helpers ----------
    // Every setting is "advanced" (hidden until Configuration Manager's "Show advanced" is ticked),
    // except the few players are meant to touch, which use BasicAttr.
    private static ConfigurationManagerAttributes Attr(ref int order) => new() { Order = order--, IsAdvanced = true };
    private static ConfigurationManagerAttributes BasicAttr(ref int order, string displayName = null)
        => new() { Order = order--, IsAdvanced = false, DispName = displayName };

    internal static ConfigEntry<float> Float(ConfigFile cfg, string section, string key, float def, float min, float max, string desc, ref int order)
        => cfg.Bind(section, key, def, new ConfigDescription(desc, new AcceptableValueRange<float>(min, max), Attr(ref order)));

    internal static ConfigEntry<bool> Bool(ConfigFile cfg, string section, string key, bool def, string desc, ref int order)
        => cfg.Bind(section, key, def, new ConfigDescription(desc, null, Attr(ref order)));

    internal static ConfigEntry<T> Enum<T>(ConfigFile cfg, string section, string key, T def, string desc, ref int order) where T : Enum
        => cfg.Bind(section, key, def, new ConfigDescription(desc, null, Attr(ref order)));
}
