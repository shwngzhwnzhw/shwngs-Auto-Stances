using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace AimAssist;

/// <summary>
/// Offline SPT only (bots). Slowly and smoothly turns the view toward the head of the enemy closest to the
/// screen center, inside an imaginary circle around the crosshair. Made for recording videos.
/// </summary>
[BepInPlugin("shwng.aimassist", "shwng's Aim Assist", "0.1.0")]
public class Plugin : BaseUnityPlugin
{
    private const string Sec = "Aim Assist";

    private ConfigEntry<bool> _enabled, _onlyAiming, _visibleOnly, _onlyHostile, _showCrosshair, _showCircle;
    private ConfigEntry<KeyboardShortcut> _toggleKey;
    private ConfigEntry<float> _radius, _maxDistance, _smoothTime, _maxSpeed, _engageTime, _headOffset, _crossSize;

    private Player _target;
    private float _engage; // 0..1, ramps up after a target is picked so the view never snaps
    private Texture2D _white;

    private void Awake()
    {
        int o = 100;
        _enabled = Bind("Enabled", true, "Turn the aim assist on/off", ref o);
        _toggleKey = Config.Bind(Sec, "Toggle Key", new KeyboardShortcut(KeyCode.None), new ConfigDescription("Press in game to turn the aim assist on/off", null, Order(ref o)));
        _onlyAiming = Bind("Only While Aiming", false, "Assist only while aiming down sights", ref o);
        _radius = Bind("Circle Radius", 8f, 1f, 45f, "Degrees from the screen center. Enemies inside this imaginary circle are targeted", ref o);
        _maxDistance = Bind("Max Distance", 120f, 5f, 500f, "Meters", ref o);
        _smoothTime = Bind("Smooth Time", 0.25f, 0.03f, 2f, "Seconds. How slowly the view follows the head (higher = slower, softer)", ref o);
        _maxSpeed = Bind("Max Turn Speed", 60f, 5f, 720f, "Degrees per second. The assist never turns faster than this", ref o);
        _engageTime = Bind("Engage Time", 0.35f, 0f, 2f, "Seconds to ramp up after a new target is picked (no snapping)", ref o);
        _headOffset = Bind("Head Height Offset", 0.06f, -0.2f, 0.3f, "Meters above the head bone", ref o);
        _visibleOnly = Bind("Visible Only", true, "Ignore enemies behind walls", ref o);
        _onlyHostile = Bind("Only Hostile Bots", true, "Skip bots friendly to you", ref o);
        _showCrosshair = Bind("Show Crosshair", true, "Draw a crosshair at the screen center", ref o);
        _crossSize = Bind("Crosshair Size", 6f, 2f, 30f, "Pixels", ref o);
        _showCircle = Bind("Show Circle", false, "Draw the target circle (for tuning)", ref o);

        _white = new Texture2D(1, 1);
        _white.SetPixel(0, 0, Color.white);
        _white.Apply();

        Logger.LogInfo("AimAssist loaded");
    }

    private void OnDestroy()
    {
        if (_white != null) Destroy(_white);
    }

    private void Update()
    {
        if (_toggleKey.Value.IsDown())
            _enabled.Value = !_enabled.Value;

        Player me = Singleton<GameWorld>.Instance?.MainPlayer;
        Camera cam = Camera.main;
        if (!_enabled.Value || me == null || cam == null || !me.HealthController.IsAlive ||
            Cursor.lockState != CursorLockMode.Locked ||
            (_onlyAiming.Value && !(me.ProceduralWeaponAnimation?.IsAiming ?? false)))
        {
            Drop();
            return;
        }

        Transform ct = cam.transform;
        Vector3 eye = ct.position;
        Vector3 fwd = ct.forward;

        // Keep the current target while it stays a bit outside the circle (no jumping between two bots).
        if (_target != null && !IsValid(me, _target, eye, fwd, _radius.Value * 1.25f, out _))
            Drop();
        if (_target == null)
            _target = PickTarget(me, eye, fwd);
        if (_target == null)
            return;

        float dt = Time.deltaTime;
        _engage = _engageTime.Value <= 0f ? 1f : Mathf.Min(1f, _engage + dt / _engageTime.Value);

        Vector3 dir = (HeadPoint(_target) - eye).normalized;
        float yawErr = Mathf.DeltaAngle(Yaw(fwd), Yaw(dir));
        float pitchErr = Pitch(dir) - Pitch(fwd);

        // Exponential approach (frame-rate independent), eased in, capped by Max Turn Speed.
        float k = (1f - Mathf.Exp(-dt / _smoothTime.Value)) * Mathf.SmoothStep(0f, 1f, _engage);
        Vector2 step = new Vector2(yawErr, pitchErr) * k;
        float max = _maxSpeed.Value * dt;
        if (step.sqrMagnitude > max * max)
            step = step.normalized * max;

        if (step.sqrMagnitude > 1e-8f)
            me.Rotate(step);
    }

    private Player PickTarget(Player me, Vector3 eye, Vector3 fwd)
    {
        var world = Singleton<GameWorld>.Instance;
        Player best = null;
        float bestAngle = float.MaxValue;
        foreach (Player p in world.AllAlivePlayersList)
        {
            if (p == null || ReferenceEquals(p, me))
                continue;
            if (IsValid(me, p, eye, fwd, _radius.Value, out float angle) && angle < bestAngle)
            {
                best = p;
                bestAngle = angle;
            }
        }
        _engage = 0f;
        return best;
    }

    private bool IsValid(Player me, Player p, Vector3 eye, Vector3 fwd, float radius, out float angle)
    {
        angle = 999f;
        if (p == null || !p.HealthController.IsAlive)
            return false;

        Vector3 head = HeadPoint(p);
        Vector3 to = head - eye;
        float dist = to.magnitude;
        if (dist < 0.5f || dist > _maxDistance.Value)
            return false;

        angle = Vector3.Angle(fwd, to);
        if (angle > radius)
            return false;

        if (_onlyHostile.Value && !IsHostile(p, me))
            return false;

        if (_visibleOnly.Value &&
            Physics.Linecast(eye, head, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore))
            return false;

        return true;
    }

    private Vector3 HeadPoint(Player p)
    {
        Transform head = p.PlayerBones?.Head?.Original;
        Vector3 pos = head != null ? head.position : p.Position + Vector3.up * 1.6f;
        return pos + Vector3.up * _headOffset.Value;
    }

    private static bool IsHostile(Player p, Player me)
    {
        try
        {
            var group = p.AIData?.BotOwner?.BotsGroup;
            return group == null || group.IsPlayerEnemy(me);
        }
        catch
        {
            return true;
        }
    }

    private void Drop()
    {
        _target = null;
        _engage = 0f;
    }

    private static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    private static float Pitch(Vector3 d) => -Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg; // + = down, like Player.Rotation.y

    // ---------- Drawing ----------

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !_enabled.Value)
            return;
        if (Singleton<GameWorld>.Instance?.MainPlayer == null || Cursor.lockState != CursorLockMode.Locked)
            return;

        Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Color old = GUI.color;

        if (_showCrosshair.Value)
        {
            float s = _crossSize.Value;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            Box(c.x - s - 1f, c.y - 2f, 2f * s + 2f, 4f);
            Box(c.x - 2f, c.y - s - 1f, 4f, 2f * s + 2f);
            GUI.color = Color.white;
            Box(c.x - s, c.y - 1f, 2f * s, 2f);
            Box(c.x - 1f, c.y - s, 2f, 2f * s);
        }

        Camera cam = Camera.main;
        if (_showCircle.Value && cam != null)
        {
            // Degrees -> pixels with the camera's vertical FOV.
            float r = Mathf.Tan(_radius.Value * Mathf.Deg2Rad) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Screen.height * 0.5f;
            GUI.color = _target != null ? new Color(1f, 0.3f, 0.3f, 0.8f) : new Color(1f, 1f, 1f, 0.5f);
            const int n = 64;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Box(c.x + Mathf.Cos(a) * r - 1f, c.y + Mathf.Sin(a) * r - 1f, 2f, 2f);
            }
        }

        GUI.color = old;
    }

    private void Box(float x, float y, float w, float h) => GUI.DrawTexture(new Rect(x, y, w, h), _white);

    // ---------- Config helpers ----------

    private static ConfigurationManagerAttributes Order(ref int o) => new() { Order = o-- };

    private ConfigEntry<bool> Bind(string key, bool def, string desc, ref int o)
        => Config.Bind(Sec, key, def, new ConfigDescription(desc, null, Order(ref o)));

    private ConfigEntry<float> Bind(string key, float def, float min, float max, string desc, ref int o)
        => Config.Bind(Sec, key, def, new ConfigDescription(desc, new AcceptableValueRange<float>(min, max), Order(ref o)));
}

/// <summary>Configuration Manager reads these fields by name.</summary>
internal sealed class ConfigurationManagerAttributes
{
    public int? Order;
}
