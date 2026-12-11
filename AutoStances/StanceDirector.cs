using System;
using Comfort.Common;
using EFT;
using EFT.Animations;
using UnityEngine;

namespace AutoStances;

/// <summary>
/// Decides the stance from the player's situation and drives two closed-form springs
/// (hands position + hands rotation). Runs ONCE per frame from Plugin.Update;
/// the Spring.Get patch only reads the result.
/// </summary>
public static class StanceDirector
{
    public static Stance Current { get; private set; } = Stance.Default;

    // Read by HandsSpringPatch
    public static Spring HandsPositionSpring { get; private set; }
    public static Spring HandsRotationSpring { get; private set; }
    public static Vector3 PositionOffset => _posSpring.Position + _adsLocalOffset;
    public static Vector3 RotationOffset => _rotSpring.Position;

    // ADS "weapon to camera". The target comes from AdsCameraPatch, in WeaponRoot.parent space.
    public static ProceduralWeaponAnimation MainPwa { get; private set; }
    public static Player.FirearmController MainFirearm => _firearm;

    /// <summary>Stance used for hip fire: Default when the player turned "Default Stance" on, else Canted.</summary>
    public static Stance HipFireStance => ForWeapon(Settings.DefaultStanceEnabled.Value ? Stance.Default : Stance.Canted);

    /// <summary>Pistol (incl. pistol-class revolvers) in hand.</summary>
    public static bool IsPistol => _isPistol;
    private static bool _isPistol; // read once per weapon change (OnFirearmChanged)
    private static float _now;     // Time.time of the current Tick, for callers outside it (trigger patch)

    /// <summary>Pistols never cant: Canted becomes the "Pistols Instead Of Canted" stance.</summary>
    public static Stance ForWeapon(Stance s)
    {
        if (s != Stance.Canted)
            return s;

        // Pistols never cant.
        if (IsPistol)
        {
            s = Settings.PistolInsteadOfCanted.Value switch
            {
                PistolCantReplacement.Tucked => Stance.Tucked,
                PistolCantReplacement.Canted => Stance.Canted,
                _ => Stance.Default
            };
            if (s != Stance.Canted)
                return s;
        }

        // Weapons too heavy / long / unwieldy for the compact sprint can't cant either:
        // Default when the player turned "Use Default Stance Too" on, otherwise Tucked.
        if (Settings.CantOnlyTacSprintWeapons.Value && !TacSprint.Qualifies(_firearm, _now))
            return Settings.DefaultStanceEnabled.Value ? Stance.Default : Stance.Tucked;

        return s;
    }
    public static Vector3 AdsAppliedParentSpace => _adsSpring.Position;
    public static Vector3 AdsOffsetLocal => _adsLocalOffset;

    private static DampedSpring _posSpring;
    private static DampedSpring _rotSpring;
    private static DampedSpring _adsSpring;
    private static Vector3 _adsTarget;
    private static bool _adsTargetValid;
    private static Vector3 _adsLocalOffset;

    public static void SetAdsTarget(Vector3 parentSpaceOffset, bool valid)
    {
        _adsTarget = parentSpaceOffset;
        _adsTargetValid = valid;
    }

    /// <summary>The local player's weapon animator event consumers; AnimEventPatch filters on this list.</summary>
    public static System.Collections.Generic.List<IEventsConsumer> MainEventConsumers { get; private set; }

    /// <summary>Adds velocity to the stance springs (rotation: X pitch, Y roll, Z yaw).</summary>
    public static void AddKick(Vector3 rotationVelocity, Vector3 positionVelocity)
    {
        _rotSpring.AddImpulse(rotationVelocity);
        _posSpring.AddImpulse(positionVelocity);
    }

    private static Player _player;
    private static Player.FirearmController _firearm;
    private static PlayerSpring _handsContainer;
    private static Vector3 _baseCameraOffset;
    private static bool _cameraDirty = true;

    private static float _lastSprintTime = -999f;
    private static float _lastMovingTime = -999f;
    private static float _weightScale = 1f;
    private static float _lastEnemyTime = -999f;
    private static float _lastTightTime = -999f;
    private const float EnemyStanceHold = 0.05f; // seconds; replaces Min Stance Hold Time for a spotted enemy
    private static bool _enemyNow; // this frame's stance comes from the enemy rule
    private static bool _busy; // this frame's stance comes from reload / inspect / malfunction
    private static float _lastShotTime = -999f;
    private static float _lastHipShotTime = -999f;
    private static float _lastAimTime = -999f;
    private static bool _wasAiming;

    /// <summary>Time of the last shot fired without aiming.</summary>
    public static float LastHipShotTime => _lastHipShotTime;
    /// <summary>The "enemy ahead" rule is holding Canted right now.</summary>
    public static bool EnemyRuleActive(float now) => Settings.CantedOnEnemy.Value && now - _lastEnemyTime < Settings.EnemyHoldTime.Value;

    private static Stance _candidate = Stance.Default;
    private static float _candidateSince;


    public static void MarkCameraDirty() => _cameraDirty = true;

    /// <summary>
    /// The game's own camera offset for this container, remembered across hot reloads
    /// (AppDomain data survives when a new copy of this assembly is loaded; static fields don't).
    /// Without it, a reloaded copy would take the old copy's modified offset as the "original".
    /// </summary>
    private static Vector3 GetOriginalCameraOffset(PlayerSpring container)
    {
        string key = "shwng.autostances.camoffset." + container.GetInstanceID();
        if (AppDomain.CurrentDomain.GetData(key) is float[] saved && saved.Length == 3)
            return new Vector3(saved[0], saved[1], saved[2]);

        Vector3 original = container.CameraOffset;
        AppDomain.CurrentDomain.SetData(key, new[] { original.x, original.y, original.z });
        return original;
    }

    /// <summary>Undo everything this mod changed on the live player (used on hot reload).</summary>
    public static void Shutdown()
    {
        Patches.AdsFov.Flush();
        HipFire.Tick(aiming: true); // let a held hip shot out before unloading
        if (_handsContainer != null)
            _handsContainer.CameraOffset = _baseCameraOffset;
        if (_player != null)
            TacSprint.Tick(_player, _firearm, highReady: false, aiming: true, dt: 0f, now: _now); // forces an instant reset to the real size
        OnPlayerChanged(null);
        MainPwa = null;
        MainEventConsumers = null;
        HandsPositionSpring = null;
        HandsRotationSpring = null;
    }

    public static void Tick(float dt)
    {
        var player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
        if (!ReferenceEquals(player, _player))
            OnPlayerChanged(player);

        var pwa = player?.ProceduralWeaponAnimation;
        MainPwa = pwa;
        MainEventConsumers = player?.HandsController?.FirearmsAnimator?._eventsConsumers;
        var container = pwa?.HandsContainer;
        if (container == null)
        {
            HandsPositionSpring = null;
            HandsRotationSpring = null;
            return;
        }

        // Spring instances can be replaced (transit, weapon swap) – refresh every frame, it's two field reads.
        HandsPositionSpring = container.HandsPosition;
        HandsRotationSpring = container.HandsRotation;

        if (!ReferenceEquals(container, _handsContainer))
        {
            _handsContainer = container;
            _baseCameraOffset = GetOriginalCameraOffset(container);
            _cameraDirty = true;
        }
        if (_cameraDirty)
            ApplyCameraOffset();

        var firearm = player.HandsController as Player.FirearmController;
        if (!ReferenceEquals(firearm, _firearm))
            OnFirearmChanged(firearm);

        float now = Time.time;
        _now = now;
        bool aiming = pwa.IsAiming;
        if (aiming)
        {
            _lastAimTime = now;
            WeaponActivity.CancelInspect();
        }

        // Tight-space ring: a few rays on a time budget, round-robin. While aiming the result isn't used
        // (rule 1 wins), so the ring only idles along and is refreshed in full the moment aiming ends.
        if (firearm != null && Settings.CantedInTightSpace.Value)
        {
            Transform eye = pwa.HandsContainer.CameraTransform != null ? pwa.HandsContainer.CameraTransform : Camera.main?.transform;
            if (eye != null)
                SpaceSensor.Tick(eye.position, dt, slow: aiming);
        }

        WeaponDevices.Tick(firearm, now);

        Stance desired = Stance.Default;
        if (firearm != null)
        {
            _busy = false;
            _enemyNow = false;
            desired = Decide(player, pwa, aiming, now);

            // Light / laser on: no High or Low Ready (they would point the beam at the ceiling or floor).
            // Reload, inspect, malfunction (_busy) stay high ready; after the work it goes back to the device stance.
            if (Settings.DeviceStanceEnabled.Value && WeaponDevices.AnyOn && !_busy &&
                (desired == Stance.HighReady || desired == Stance.LowReady))
            {
                desired = Settings.DeviceStance.Value switch
                {
                    DeviceStanceChoice.Tucked => Stance.Tucked,
                    DeviceStanceChoice.Default => Stance.Default,
                    // With "Use Default Stance Too" on, hip fire already uses Default; using Canted here would
                    // make the weapon flip Default (shot) -> Canted (light on) -> Default (next shot).
                    _ => Settings.DefaultStanceEnabled.Value ? Stance.Default : Stance.Canted
                };
            }

            // Pistols never cant.
            desired = ForWeapon(desired);
        }

        // Hysteresis: auto stances must hold for a moment before they are used, so they don't flicker.
        // Aim changes and shots apply instantly.
        bool instant = aiming != _wasAiming || now - _lastShotTime < 0.1f || HipFire.Requested || HipFire.JustReadied(now) || firearm == null;
        if (desired != _candidate)
        {
            _candidate = desired;
            _candidateSince = now;
        }
        float hold = Settings.MinStanceHoldTime.Value;
        if (_enemyNow) hold = Mathf.Min(hold, EnemyStanceHold);
        if (desired != Current && (instant || now - _candidateSince >= hold))
            ChangeStance(desired, firearm, aiming);

        // Aim start: dramatic ADS kick on the stance springs (X pitch, Y roll, Z yaw), every time you aim.
        if (aiming && !_wasAiming && firearm != null)
        {
            // Kick scaled with ADS Transition Speed: stiffer springs need proportionally more velocity for the same swing.
            float k = Settings.AdsTransitionSpeed.Value * Settings.WiggleAmount.Value;
            _rotSpring.AddImpulse(new Vector3(Settings.AdsKickPitch.Value, Settings.AdsKickRoll.Value, Settings.AdsKickYaw.Value) * k);
            _posSpring.AddImpulse(Settings.SpringPosition(0f, Settings.AdsKickUp.Value, Settings.AdsKickForward.Value) * k);
            _exitStartTime = -1f;
        }

        // Aim end: start the exit (weapon leaves the eye first, see ExitReadiness) + its own kick.
        if (!aiming && _wasAiming && firearm != null)
        {
            _exitStartTime = now;
            _exitStartAds = _adsSpring.Position.magnitude;
            float k = Settings.ExitSpeed * Settings.WiggleAmount.Value;
            _rotSpring.AddImpulse(new Vector3(Settings.AdsExitKickPitch.Value, Settings.AdsExitKickRoll.Value, Settings.AdsExitKickYaw.Value) * k);
            _posSpring.AddImpulse(Settings.SpringPosition(0f, Settings.AdsExitKickUp.Value, Settings.AdsExitKickForward.Value) * k);
        }

        _wasAiming = aiming;

        StepSprings(pwa, aiming, now, dt);
        TacSprint.Tick(player, firearm, Current == Stance.HighReady, aiming, dt, now);
    }

    /// <summary>The stance rules, checked top to bottom; the first match wins.</summary>
    private static Stance Decide(Player player, ProceduralWeaponAnimation pwa, bool aiming, float now)
    {
        if (!Settings.AutoEnabled.Value)
            return Stance.Default;

        // 1) Any ADS = default pose. Never cant while aiming.
        if (aiming)
            return Stance.Default;

        // 2) Reloading, inspecting the weapon, checking/clearing a malfunction: high ready
        // (Also with a light/laser on: working on the weapon always goes high ready; see Tick.)
        _busy = Settings.HighReadyWhenBusy.Value && WeaponActivity.IsBusy(_firearm, now);
        if (_busy)
            return Stance.HighReady;

        // 3) Sprinting / just stopped sprinting: high ready (compact sprint animation)
        bool sprinting = player.IsSprintEnabled;
        if (sprinting) _lastSprintTime = now;
        if (Settings.HighReadyWhileSprinting.Value &&
            (sprinting || now - _lastSprintTime < Settings.HighReadyHoldAfterSprint.Value))
            return Stance.HighReady;

        // 4) Hip fire (shot without aiming): Canted, or Default if the player enabled it; held after the last shot
        if (Settings.CantedOnHipFire.Value &&
            (HipFire.Requested || HipFire.Readied(now) || now - _lastHipShotTime < Settings.HipFireHold.Value))
            return HipFireStance;

        Transform cam = pwa.HandsContainer.CameraTransform;
        if (cam == null && Camera.main != null) cam = Camera.main.transform;

        // 4b) Ready triggers: closed door, doorway, enemy about to cross the screen circle, peek.
        if (ReadyTriggers.Tick(player, cam, now))
        {
            _enemyNow = true; // same short hold as the enemy rule
            return HipFireStance;
        }

        // 5) Enemy close and near the screen center: canted (held for a moment after it leaves)
        if (Settings.CantedOnEnemy.Value)
        {
            if (cam != null && Sensors.IsEnemyAhead(player, cam, now))
                _lastEnemyTime = now;
            if (now - _lastEnemyTime < Settings.EnemyHoldTime.Value)
            {
                _enemyNow = true;
                return Stance.Canted;
            }
        }

        // 6) Narrow corridor / doorway / small room: tucked (weapon pulled in to the body).
        //    Held for Tight Space Hold after it ends, so a short gap never drops the weapon to Low Ready.
        if (Settings.CantedInTightSpace.Value)
        {
            if (SpaceSensor.Tight)
                _lastTightTime = now;
            if (now - _lastTightTime < Settings.TightSpaceHold.Value)
                return Stance.Tucked;
        }

        // 7) Everything else: high or low ready. "Moving" is held for Still Delay so short stops don't flip it.
        Vector3 v = player.Velocity;
        if (v.x * v.x + v.z * v.z > Settings.MovingSpeed.Value * Settings.MovingSpeed.Value)
            _lastMovingTime = now;
        bool moving = now - _lastMovingTime < Settings.StillDelay.Value;

        return Settings.ReadyStance.Value switch
        {
            ReadyChoice.HighReady => Stance.HighReady,
            ReadyChoice.LowReady => Stance.LowReady,
            _ => moving ? Stance.HighReady : Stance.LowReady
        };
    }

    private static void ChangeStance(Stance next, Player.FirearmController firearm, bool aiming)
    {
        Stance previous = Current;
        Current = next;
        // Curve key: stance names, or "Aim" for ADS (e.g. "HighReady>Aim", "Aim>LowReady"); keys are prebuilt.
        CurveTransition.Start(from: _wasAiming ? CurveTransition.Aim : (int)previous, to: aiming ? CurveTransition.Aim : (int)next, _weightScale);

        // Small velocity "kick" for a physical feel. The closed-form spring absorbs it at any FPS.
        // Going into / out of ADS get their own kicks in Tick, so no stance kick then (no double kick).
        if (!aiming && !_wasAiming)
        {
            float w = Settings.WiggleAmount.Value * Settings.AdsTransitionSpeed.Value; // stiffer springs need more velocity for the same swing
            _rotSpring.AddImpulse(new Vector3(Settings.KickPitch.Value, Settings.KickRoll.Value, Settings.KickYaw.Value) * w);
            _posSpring.AddImpulse(Settings.SpringPosition(0f, Settings.KickUp.Value, Settings.KickForward.Value) * w);
        }

        // The game already plays a rattle when you aim; only play ours for hip stance changes.
        if (!aiming && firearm != null)
            PlayRattle(firearm);
    }

    /// <summary>
    /// "Wiggle Amount" (one slider for all bounce): maps a spring's tuned damping ratio.
    ///   0   -> at least critically damped (no overshoot at all)
    ///   1   -> the tuned value from the Springs section (unchanged)
    ///   2   -> about a third of the tuned damping (much springier)
    /// Kicks (ADS in/out, stance change, animation events) are scaled by the same slider elsewhere.
    /// </summary>
    private static float Wiggle(float dampingRatio)
    {
        float w = Settings.WiggleAmount.Value;
        if (w <= 1f)
            return Mathf.Lerp(Mathf.Max(dampingRatio, 1f), dampingRatio, w);
        return Mathf.Max(0.05f, dampingRatio * Mathf.Lerp(1f, 0.35f, w - 1f));
    }

    private static void StepSprings(ProceduralWeaponAnimation pwa, bool aiming, float now, float dt)
    {
        PoseConfig pose = Current switch
        {
            Stance.HighReady => Settings.HighReady,
            Stance.LowReady => Settings.LowReady,
            Stance.Canted => Settings.Canted,
            Stance.Tucked => Settings.Tucked,
            _ => null
        };
        // Heavy / low-ergo weapons move slower. AimingSpeed is the game's own weight+ergo factor (~0.3-1+).
        float weightScale = Mathf.Lerp(1f, Mathf.Clamp(pwa.AimingSpeed, 0.3f, 1.5f), Settings.WeaponWeightInfluence.Value);
        _weightScale = weightScale;

        // The pose is the end point; the transition curve decides the path there and the springs follow it.
        // Leaving ADS: the stance curve waits until the weapon has left the eye (ExitReadiness ramps 0 -> 1).
        float exitRate = UpdateExitReadiness(aiming, now);
        CurveTransition.Evaluate(pose?.Rotation ?? Vector3.zero, pose?.Position ?? Vector3.zero, dt,
            out Vector3 targetRot, out Vector3 targetPos, exitRate);

        // Use the snappier ADS springs while aiming and briefly after leaving aim.
        bool ads = aiming || now - _lastAimTime < 0.35f;
        // ADS Transition Speed scales the ADS springs together with the ...>Aim curve, so the shape stays the same.
        // (ADS Exit Speed while leaving.)
        float adsSpeed = aiming ? Settings.AdsTransitionSpeed.Value : Settings.ExitSpeed;
        // Stance to stance uses the same slider (curve duration in CurveTransition.Start, springs here).
        float stanceSpeed = Settings.AdsTransitionSpeed.Value;
        float posF = (ads ? Settings.AdsPosFrequency.Value * adsSpeed : Settings.StancePosFrequency.Value * stanceSpeed) * weightScale;
        float posZ = Wiggle(ads ? Settings.AdsPosDamping.Value : Settings.StancePosDamping.Value);
        float rotF = (ads ? Settings.AdsRotFrequency.Value * adsSpeed : Settings.StanceRotFrequency.Value * stanceSpeed) * weightScale;
        float rotZ = Wiggle(ads ? Settings.AdsRotDamping.Value : Settings.StanceRotDamping.Value);

        _posSpring.Step(targetPos, posF, posZ, dt);

        // Weapon-to-camera ADS: always uses the ADS position spring, so it is the "bring the gun up" motion.
        Vector3 adsTarget = aiming && _adsTargetValid ? _adsTarget : Vector3.zero;
        _adsSpring.Step(adsTarget, Settings.AdsPosFrequency.Value * adsSpeed * weightScale, Wiggle(Settings.AdsPosDamping.Value), dt);
        if (!aiming && !_adsTargetValid && _adsSpring.IsSettled(Vector3.zero))
            _adsSpring.Reset(Vector3.zero);

        // The game measures the sight in WeaponRoot.parent space, but HandsPosition moves WeaponRootAnim
        // in its own parent's space: convert through world space.
        // Outside ADS the spring rests at exactly zero (Reset above): nothing to convert, skip the transform calls.
        Vector3 adsOffset = _adsSpring.Position;
        if (adsOffset.x == 0f && adsOffset.y == 0f && adsOffset.z == 0f)
        {
            _adsLocalOffset = Vector3.zero;
        }
        else
        {
            var hc = pwa.HandsContainer;
            Transform from = hc.WeaponRoot != null ? hc.WeaponRoot.parent : null;
            Transform to = hc.WeaponRootAnim != null ? hc.WeaponRootAnim.parent : null;
            _adsLocalOffset = from != null && to != null
                ? to.InverseTransformVector(from.TransformVector(adsOffset))
                : Vector3.zero;
        }
        _rotSpring.Step(targetRot, rotF, rotZ, dt);

        UpdateAdsGate(aiming, now);
        Patches.AdsFov.Tick(aiming, AdsGate);
        HipFire.Tick(aiming);
    }

    /// <summary>
    /// 0..1: how far ADS has engaged. It is COUPLED to the stance springs: the share of the stance offset
    /// that is already gone since aim start. 30% of the way back from high ready = 30% of the ADS camera/weapon
    /// move, so the weapon goes straight from the stance into the sight (no stop at the default pose, and
    /// no camera inside a still-tilted weapon). It never goes backwards (kicks can't un-aim), latches at 1,
    /// and is forced to 1 after Max Wait so aiming can never get stuck.
    /// </summary>
    public static float AdsGate { get; private set; } = 1f;

    /// <summary>
    /// 0..1 rate for the "Aim>Stance" curve while leaving ADS. The mirror of AdsGate: the weapon must first
    /// come off the eye (the weapon-to-camera spring returning), and only then may it swing into high/low
    /// ready/canted. Ramps from 0 (exit just started) to 1 between Exit Start and 60% of the way back.
    /// Vanilla ADS (no weapon-to-camera offset) uses a short time ramp instead. Never gets stuck.
    /// </summary>
    public static float ExitReadiness { get; private set; } = 1f;
    private static float _exitStartTime = -1f;
    private static float _exitStartAds;

    private static float UpdateExitReadiness(bool aiming, float now)
    {
        if (aiming || _exitStartTime < 0f || !Settings.AdsExitWaitForEye.Value)
        {
            ExitReadiness = 1f;
            return 1f;
        }

        float speed = Mathf.Max(0.05f, Settings.ExitSpeed);
        float elapsed = now - _exitStartTime;

        float progress;
        if (_exitStartAds > 0.002f)
        {
            // Share of the weapon-to-camera offset already gone.
            progress = 1f - Mathf.Clamp01(_adsSpring.Position.magnitude / _exitStartAds);
            progress = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Settings.AdsExitStart.Value, 0.6f, progress));
        }
        else
        {
            progress = Mathf.SmoothStep(0f, 1f, elapsed * speed / 0.25f);
        }

        // Safety: full rate after 0.6 s (scaled by exit speed) no matter what.
        float rate = Mathf.Clamp01(Mathf.Max(progress, elapsed * speed / 0.6f));
        if (rate >= 1f)
            _exitStartTime = -1f;
        ExitReadiness = rate;
        return rate;
    }
    private static float _aimStartTime = -1f;
    private static float _aimStartOffset;
    private static bool _gateLatched;

    /// <summary>Leftover stance offset in "thresholds": 1 = exactly at Reset Done Rotation/Position.</summary>
    private static float StanceOffsetAmount()
        => Mathf.Max(_rotSpring.Position.magnitude / Settings.AdsGateRotation.Value,
                     _posSpring.Position.magnitude / Settings.AdsGatePosition.Value);

    private static void UpdateAdsGate(bool aiming, float now)
    {
        if (!aiming)
        {
            _gateLatched = false;
            _aimStartTime = -1f;
            AdsGate = 0f;
            return;
        }
        if (_aimStartTime < 0f)
        {
            _aimStartTime = now;
            _aimStartOffset = StanceOffsetAmount();
            AdsGate = 0f;
        }

        if (!Settings.AdsWaitForStance.Value || _gateLatched)
        {
            AdsGate = 1f;
            return;
        }

        // Share of the way back: 0 at aim start, 1 once the offset is under the "reset done" threshold.
        float m = StanceOffsetAmount();
        float progress = _aimStartOffset <= 1f ? 1f : 1f - Mathf.Clamp01((m - 1f) / (_aimStartOffset - 1f));

        // With an authored "...>Aim" curve, its "ads" curve shapes the timing, but never runs ahead of the
        // weapon (min with the spring-coupled progress), so the camera can't end up inside a tilted gun.
        float maxWait = Settings.AdsGateMaxWait.Value / Mathf.Max(0.05f, Settings.AdsTransitionSpeed.Value);
        if (CurveTransition.DrivesAds)
        {
            progress = Mathf.Min(CurveTransition.AdsValue, progress);
            maxWait = Mathf.Max(maxWait, CurveTransition.Duration * 1.3f);
        }
        float timeout = (now - _aimStartTime) / maxWait;

        AdsGate = Mathf.Clamp01(Mathf.Max(AdsGate, Mathf.Max(progress, timeout))); // nested: no params-array allocation
        if (AdsGate >= 1f)
            _gateLatched = true;
    }

    private static void ApplyCameraOffset()
    {
        _cameraDirty = false;
        if (_handsContainer == null)
            return;

        Vector3 extra = Settings.CameraOffsetEnabled.Value
            ? new Vector3(Settings.CameraRight.Value, Settings.CameraUp.Value, Settings.CameraForward.Value)
            : Vector3.zero;
        _handsContainer.CameraOffset = _baseCameraOffset + extra;
    }

    private static void PlayRattle(Player.FirearmController firearm)
    {
        float mult = Settings.StanceSoundVolume.Value;
        if (mult <= 0f || firearm.WeaponSoundPlayer == null)
            return;
        try
        {
            firearm.WeaponSoundPlayer.PlayAimingSound(firearm.CalculateAimingSoundVolume() * mult);
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Stance sound failed: {e.Message}");
        }
    }

    private static void OnFirearmChanged(Player.FirearmController firearm)
    {
        if (_firearm != null) _firearm.OnShot -= OnShot;
        _firearm = firearm;
        _isPistol = firearm?.Item?.WeapClass == "pistol";
        if (_firearm != null) _firearm.OnShot += OnShot;
    }

    private static void OnShot()
    {
        _lastShotTime = Time.time;
        WeaponActivity.CancelInspect();
        if (MainPwa != null && !MainPwa.IsAiming)
            _lastHipShotTime = Time.time;
    }

    private static void OnPlayerChanged(Player player)
    {
        OnFirearmChanged(null);
        _player = player;
        _handsContainer = null;
        Current = Stance.Default;
        _candidate = Stance.Default;
        _posSpring.Reset(Vector3.zero);
        _rotSpring.Reset(Vector3.zero);
        _adsSpring.Reset(Vector3.zero);
        _adsLocalOffset = Vector3.zero;
        _adsTargetValid = false;
        _lastSprintTime = _lastShotTime = _lastHipShotTime = _lastAimTime = -999f;
        WeaponActivity.Reset();
        HipFire.Reset();
        _lastMovingTime = -999f;
        _lastEnemyTime = -999f;
        _lastTightTime = -999f;
        WeaponDevices.Reset();
        Sensors.Reset();
        ReadyTriggers.Reset();
        SpaceSensor.Reset();
        CurveTransition.Reset();
        _aimStartTime = -1f;
        _gateLatched = false;
        _wasAiming = false;
        TacSprint.Reset();
    }
}
