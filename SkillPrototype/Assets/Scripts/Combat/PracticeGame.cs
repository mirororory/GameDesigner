using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame : MonoBehaviour
    {
        public const int MaxHealth = 100;
        public const float StepSeconds = 1f / 60f;

        private const float DummyClearance = 0.65f;
        private const float DummyBarHeight = 1.90f;
        private const float DummyRefillDelay = 0.35f;
        private const float StunSeconds = 0.40f;
        private const float ContactFlashSeconds = 0.20f;

        private readonly List<string> events = new List<string>(9);
        private readonly List<SwordWave> waves = new List<SwordWave>(4);
        private SwordWaveEffects waveEffects;
        private readonly Plane aimPlane = new Plane(Vector3.up, Vector3.zero);
        private Transform fighter;
        private Transform dummy;
        private Camera aimCamera;
        private FighterArt fighterArt;
        private DummyArt dummyArt;
        private SectorPreview sector;
        private Vector3 fighterStart;
        private Vector3 dummyStart;
        private SlashSettings chargeSettings;
        private SwordMove chargeMove;
        private Vector3 castOrigin;
        private Vector3 castForward;
        private bool checkedHit;
        private bool landedHit;
        private bool mouseCharge;
        private float chargeElapsed;
        private float jumpElapsed;
        private float contactFlash;
        private float dummyRefillRemaining;

        public Func<Vector2, bool> PointerOverHud { get; set; }
        public bool Paused { get; set; }
        public float Speed { get; set; } = 1f;
        public bool ShowSector { get; set; } = true;
        public int Health { get; private set; } = MaxHealth;
        public Vector3 DummyHealthAnchor => dummy.position + Vector3.up * DummyBarHeight;
        public Camera PracticeCamera => aimCamera;
        public FighterAction ActionState { get; private set; }
        public bool IsCasting => ActionState == FighterAction.Windup || ActionState == FighterAction.Recovery || IsSpinActive;
        public bool IsCharging => ActionState == FighterAction.Charging || ActionState == FighterAction.FullyCharged;
        public bool CanRunWithCharge => !IsCharging || (chargeMove == SwordMove.Wave && ActionState == FighterAction.FullyCharged);
        public float Charge01 => IsCharging ? Mathf.Clamp01(chargeElapsed / chargeSettings.ChargeSeconds) : 0f;
        public float ActiveCharge01 { get; private set; }
        public int ActiveDamage { get; private set; }
        public bool IsAirborne { get; private set; }
        public float JumpHeight { get; private set; }
        public bool IsStunned => StunRemaining > 0f;
        public float StunRemaining { get; private set; }
        public float Elapsed { get; private set; }
        public int CastCount { get; private set; }
        public int ActiveWaveCount => waves.Count;
        public SwordMove SelectedMove { get; private set; }
        public SwordMove ActiveMove { get; private set; }
        public SwordMove PreviewMove => IsPosePreview ? SelectedMove : IsCasting ? ActiveMove
            : IsCharging ? chargeMove : SelectedMove;
        public SlashSettings PreviewSettings => IsPosePreview ? Settings : IsCasting ? ActiveSettings
            : IsCharging ? chargeSettings : Settings;
        public SlashSettings ActiveSettings { get; private set; }
        public IReadOnlyList<string> RecentEvents => events;

        public void Initialize(Transform fighter, Transform dummy, Camera camera, FighterArt fighterArt,
            DummyArt dummyArt, SlashDefinition definition, bool enableCombatAudio = true)
        {
            this.fighter = fighter;
            this.dummy = dummy;
            aimCamera = camera;
            this.fighterArt = fighterArt;
            this.dummyArt = dummyArt;
            fighterStart = fighter.position;
            dummyStart = dummy.position;
            InitializeSettings(definition);
            sector = new SectorPreview(transform);
            waveEffects = new SwordWaveEffects(transform);
            Encounter = new SlimeEncounter(transform);
            if (enableCombatAudio)
            {
                combatAudio = new CombatAudio(transform);
                Encounter.Sound = PlayCombatAudio;
            }
            onSlimeHit = ReceiveSlimeHit;
            ResetTrial();
        }

        private void Update()
        {
            if (fighter == null)
                return;

            if (Input.GetKeyDown(KeyCode.P))
            {
                if (IsPosePreview)
                {
                    EndPosePreview();
                    Paused = false;
                }
                else Paused = !Paused;
            }
            if (Paused)
            {
                gunTriggerHeld = false;
                CancelJumpHold();
            }
            if (Input.GetKeyDown(KeyCode.M))
            {
                SetMonstersEnabled(!MonstersEnabled);
                return;
            }
            ReadMoveSelection();
            if (Input.GetKeyDown(KeyCode.Alpha6)) SelectGun(GunKind.Pistol);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) SelectGun(GunKind.MachineGun);
            if (Input.GetKeyDown(KeyCode.R))
            {
                ResetTrial();
                return;
            }
            if (UpdateGunTrial()) return;

            Vector2 pointer = Input.mousePosition;
            if (IsPosePreview)
            {
                if (Input.GetKeyDown(KeyCode.Period)) Step();
                return;
            }
            bool overHud = PointerOverHud?.Invoke(pointer) ?? false;
            bool onField = !overHud && aimCamera.pixelRect.Contains(pointer);
            bool hasAim = TryGetAim(pointer, onField, out Vector3 aim);
            Vector3 direction = hasAim ? aim : fighter.forward;
            float dt = Time.unscaledDeltaTime * Speed;
            Vector3 movement = ReadMovement();
            currentMovementInput = movement;
            if (SelectedGun != GunKind.None) ReadGunPointers(onField, hasAim, aim);
            else if (hasAim && !Paused) AimDuringAction(aim);
            if (Input.GetKeyDown(KeyCode.H))
            {
                Interrupt();
            }
            else if (Input.GetKeyDown(KeyCode.E) && hasAim && !IsCharging)
            {
                TryDashTo(Ground(fighter.position) + aim);
            }
            else if (SelectedGun != GunKind.None)
            {
                ReadGunInput(onField);
            }
            else
            {
                bool releasedRight = Input.GetMouseButtonUp(1);
                if (mouseCharge && (releasedRight || !Input.GetMouseButton(1)))
                {
                    if (releasedRight && onField)
                    {
                        ReleaseCharge(direction);
                    }
                    else
                    {
                        CancelCharge();
                    }
                }
                else if (onField && Input.GetMouseButtonDown(1))
                {
                    mouseCharge = BeginCharge();
                    if (mouseCharge)
                        Face(direction);
                }
                else if (Input.GetKeyDown(KeyCode.Q) || (onField && Input.GetMouseButtonDown(0)))
                {
                    RequestAttack(direction);
                }

            }

            if (!Paused)
            {
                if (Input.GetKeyDown(KeyCode.Space)) PressJump(movement);
                if (Input.GetKeyUp(KeyCode.Space)) ReleaseJump(movement);
            }
            if (Input.GetKeyDown(KeyCode.Period))
                Step();
            else if (!Paused && UnityEngine.Rendering.SplashScreen.isFinished)
                Advance(dt, movement, false, Held(KeyCode.LeftShift, KeyCode.RightShift));
        }

        private void LateUpdate()
        {
            if (fighter != null)
                UpdateSector();
        }

        private void OnDestroy()
        {
            if (dashMaterial != null) Destroy(dashMaterial);
            DisposeGunKit();
            sector?.Dispose();
            ClearWaves();
            Encounter?.Dispose();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                CancelJumpHold();
                ClearGunInput();
                CancelGunTrial();
                if (!IsPosePreview) CancelCharge();
            }
        }

        public bool TryCast(Vector3 direction)
        {
            return TryStartMove(direction, SelectedMove);
        }

        private bool TryStartMove(Vector3 direction, SwordMove move)
        {
            if (move == SwordMove.Spin)
            {
                if (!BeginCharge(move))
                    return false;
                Face(direction);
                spinAutoCharge = true;
                AddEvent("旋风斩蓄力 · 蓄满自动起转");
                return true;
            }
            if (!CanStartAttack())
                return false;

            StartCast(direction, move, SettingsFor(move), 0f, false);
            return true;
        }

        public bool BeginCharge()
        {
            return BeginCharge(SelectedMove);
        }

        private bool BeginCharge(SwordMove move)
        {
            if (!CanStartAttack() || ((move == SwordMove.Wave || move == SwordMove.Spin) && IsAirborne)
                || (move == SwordMove.Spin && Stamina <= .01f))
                return false;

            CancelJumpHold();
            chargeElapsed = 0f;
            chargeSettings = SettingsFor(move);
            chargeMove = move;
            spinAutoCharge = false;
            contactFlash = 0f;
            ActionState = FighterAction.Charging;
            Pose(0f, 0f);
            return true;
        }

        public bool ReleaseCharge(Vector3 direction)
        {
            if (!IsCharging || IsPosePreview)
                return false;

            float fraction = Charge01;
            if (chargeMove == SwordMove.Spin)
            {
                if (ActionState != FighterAction.FullyCharged)
                {
                    ClearCharge();
                    AddEvent("旋风斩未蓄满 · 已取消");
                    Pose(0f, 0f);
                    return false;
                }
                ClearCharge();
                return StartSpin(direction, chargeSettings);
            }
            ClearCharge();
            StartCast(direction, chargeMove, chargeSettings, fraction, true);
            return true;
        }

        public void CancelCharge()
        {
            if (!IsCharging)
                return;

            ClearCharge();
            AddEvent("蓄力取消");
            Pose(0f, 0f);
        }

        private void ClearCharge()
        {
            if (IsCharging) ActionState = FighterAction.Free;
            mouseCharge = false;
            spinAutoCharge = false;
            chargeElapsed = 0f;
        }

        private bool CanStartAttack()
        {
            return fighter != null && SelectedGun == GunKind.None && PlayerHealth > 0
                && !IsPosePreview && !IsCasting && !IsCharging && !IsStunned;
        }

        private void StartCast(Vector3 direction, SwordMove move, SlashSettings sample, float charge, bool charged)
        {
            CancelJumpHold();
            attackBuffer = 0f;
            Face(direction);
            castOrigin = Ground(fighter.position);
            castForward = fighter.forward;
            ResetSwordStep();
            ActiveSettings = sample;
            ActiveMove = move;
            ActiveCharge01 = charge;
            ActiveDamage = Mathf.RoundToInt(sample.Damage * Mathf.Lerp(1f, sample.FullChargeMultiplier, charge));
            ActionState = FighterAction.Windup;
            movementAtCastStart = currentMovementInput.normalized;
            checkedHit = false;
            contactFlash = 0f;
            Elapsed = 0f;
            playedBladeSound = false;
            CastCount++;
            string start = charged ? $"蓄力释放 {Mathf.RoundToInt(charge * 100f)}% · {ActiveDamage} 伤害" : "起手";
            string action = ActiveMove == SwordMove.Wave ? "发出" : "结算";
            AddEvent($"#{CastCount} {SwordMoves.Label(ActiveMove)}{start} · {Milliseconds(ActiveSettings.Windup)} ms {action}");
            Pose(0f, 0f);
        }

        public bool CastForward()
        {
            return fighter != null && TryCast(fighter.forward);
        }

        public void SelectMove(SwordMove move)
        {
            if (move < SwordMove.Horizontal || move > SwordMove.Spin) return;
            CancelGunTrial();
            if (SelectedGun != GunKind.None) SelectGun(GunKind.None);
            if (move == SelectedMove) return;
            SelectedMove = move;
            if (IsPosePreview) BeginPosePreview(0f);
        }

        private void ReadMoveSelection()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1))
                SelectMove(SwordMove.Horizontal);
            else if (Input.GetKeyDown(KeyCode.Alpha2))
                SelectMove(SwordMove.Vertical);
            else if (Input.GetKeyDown(KeyCode.Alpha3))
                SelectMove(SwordMove.Thrust);
            else if (Input.GetKeyDown(KeyCode.Alpha4))
                SelectMove(SwordMove.Wave);
            else if (Input.GetKeyDown(KeyCode.Alpha5))
                SelectMove(SwordMove.Spin);
        }

        public void Interrupt()
        {
            if (fighter == null || PlayerHealth == 0 || IsPosePreview || IsStunned)
                return;
            CancelGunTrial();
            CancelGunUse();
            StopGunPush();

            if (IsCasting)
                EndCast($"被眩晕打断 · {Milliseconds(Elapsed)} ms");
            else if (IsCharging)
            {
                ClearCharge();
                AddEvent("蓄力被眩晕打断");
            }
            else
                AddEvent($"眩晕 · {Milliseconds(StunSeconds)} ms");
            StunRemaining = StunSeconds;
            ActionState = FighterAction.HitStun;
            ClearBufferedInput();
            Pose(0f, 0f);
        }

        public void Step()
        {
            if (IsPosePreview)
            {
                BeginPosePreview(PreviewTime + StepSeconds);
                return;
            }
            Paused = true;
            if (IsGunTrialActive) AdvanceGunTrial(StepSeconds);
            else Simulate(StepSeconds, Vector3.zero);
        }

        public void Simulate(float dt, Vector3 movement, bool sprint = false)
        {
            if (fighter != null && !IsPosePreview)
                Advance(dt, movement, true, sprint);
        }

        public void ResetTrial()
        {
            if (fighter == null)
                return;

            CancelGunTrial();
            EndPosePreview();
            combatAudio?.Stop();
            ResetMobility();
            ClearCharge();
            ClearWaves();
            ResetGunCombat();
            ActionState = FighterAction.Free;
            SpinStartingStamina = 0f;
            spinLanded = false;
            spinHits.Clear();
            currentMovementInput = Vector3.zero;
            ClearBufferedInput();
            IsAirborne = false;
            JumpHeight = 0f;
            jumpElapsed = 0f;
            checkedHit = false;
            contactFlash = 0f;
            dummyRefillRemaining = 0f;
            StunRemaining = 0f;
            Elapsed = 0f;
            CastCount = 0;
            Health = MaxHealth;
            ActiveMove = SelectedMove;
            ActiveSettings = Settings;
            ActiveCharge01 = 0f;
            ActiveDamage = ActiveSettings.Damage;
            events.Clear();
            fighter.position = fighterStart;
            dummy.SetPositionAndRotation(dummyStart, Quaternion.identity);
            ResetEncounter();
            Face((MonstersEnabled ? Encounter[0].Position : dummy.position) - fighter.position);
            if (SelectedGun != GunKind.None)
                gunHandling[(int)SelectedGun].BaseYaw = fighter.eulerAngles.y;
            dummyArt.ResetPose();
            Pose(0f, 0f);
            UpdateSector();
        }

        public void PositionDummy(float distance, float angleDegrees)
        {
            if (fighter == null || IsCasting || MonstersEnabled)
                return;

            Vector3 direction = Quaternion.AngleAxis(angleDegrees, Vector3.up) * fighter.forward;
            Vector3 desired = Ground(fighter.position) + direction * Mathf.Max(distance, 0f);
            if (SelectedGun != GunKind.None || SelectedMove == SwordMove.Wave)
            {
                // Ranged presets use the full 64 m floor without moving the player outside their arena.
                const float floorInset = 31.4f;
                dummy.position = new Vector3(Mathf.Clamp(desired.x, -floorInset, floorInset), 0f,
                    Mathf.Clamp(desired.z, -floorInset, floorInset));
                if (SelectedGun != GunKind.None)
                {
                    gunAimPoint = dummy.position;
                    gunHasAimPoint = true;
                }
            }
            else
            {
                Vector3 inside = KeepInsideArena(desired);
                // Slide both actors equally so an edge-of-arena sword preset keeps its test geometry.
                fighter.position += inside - desired;
                dummy.position = inside;
            }
            dummyArt.ResetPose();
            contactFlash = 0f;
        }

        private void Advance(float dt, Vector3 movement, bool faceMovement, bool sprint)
        {
            if (dt <= 0f) return;
            float frameDuration = dt;
            movement = Vector3.ClampMagnitude(Ground(movement), 1f);
            currentMovementInput = movement;
            if (SelectedGun == GunKind.None && !IsCasting && faceMovement && !IsStunned) Face(movement);
            while (dt > .0000001f)
            {
                ConsumeBufferedInput();
                TryFireHeldGun();
                bool wantsCancel = WantsMoveCancel(movement);
                if (IsCasting && wantsCancel && InsideCancelWindow())
                    EndCast($"移动取消后摇 · {Milliseconds(Elapsed)} ms");
                // Give a render frame evenly sized physics slices, including at non-integer refresh rates.
                // An exact gameplay event below can still end a slice early.
                float slice = dt / Mathf.Ceil(dt * 120f);
                if (IsSpinActive)
                {
                    SplitAtSpinBoundary(ref slice);
                }
                else if (IsCasting)
                {
                    SplitAt(ref slice, StrikeStart - Elapsed);
                    SplitAt(ref slice, ActiveSettings.Windup - Elapsed);
                    SplitAt(ref slice, StrikeEnd - Elapsed);
                    SplitAt(ref slice, ActiveSettings.Duration - Elapsed);
                    if (wantsCancel && ActiveSettings.AllowMoveCancel)
                        SplitAt(ref slice, ActiveSettings.Windup + ActiveSettings.CancelDelay - Elapsed);
                }
                if (IsCharging) SplitAt(ref slice, chargeSettings.ChargeSeconds - chargeElapsed);
                if (SelectedGun != GunKind.None)
                {
                    SplitAt(ref slice, ReloadRemaining);
                    SplitAt(ref slice, GunFireCooldown);
                }
                if (IsAirborne) SplitAt(ref slice, TimeToLand);
                if (IsStunned) SplitAt(ref slice, StunRemaining);
                AdvanceSlice(slice, movement, sprint, wantsCancel);
                dt -= slice;
            }
            TryFireHeldGun();
            // Only the final pose of this render frame is visible.
            Pose(Mathf.Clamp01(WorldVelocity.magnitude / MotionSettings.WalkSpeed), frameDuration);
        }

        private static void SplitAt(ref float span, float until)
        {
            if (until > .000001f && until < span) span = until;
        }

        private void AdvanceSlice(float dt, Vector3 movement, bool sprint, bool wantsCancel)
        {
            if (JumpHoldActive)
                jumpHoldTime = Mathf.Min(jumpHoldTime + dt, MotionSettings.JumpChargeSeconds);
            combatAudioClock += dt;
            hurtRemaining = Mathf.Max(0f, hurtRemaining - dt);
            immunityRemaining = Mathf.Max(0f, immunityRemaining - dt);
            AdvanceGunAim(dt);
            if (PlayerHealth == 0)
            {
                AdvanceGunProjectiles(dt);
                if (IsAirborne) AdvanceJump(dt);
                respawnRemaining -= dt;
                if (respawnRemaining <= 0f) ResetTrial();
                return;
            }
            Vector3 before = fighter.position;
            Vector3 previousVelocity = WorldVelocity;
            bool staggered = IsStunned;
            bool spinning = IsSpinActive;
            bool ordinaryCast = IsCasting && !spinning;
            SpinPoseSample spinBefore = SpinPose;
            float scale = spinning ? (spinBefore.Stage == SpinStage.Rotating ? ActiveSettings.StrikeMobility : 0f)
                : ordinaryCast ? MobilityAt(ActiveSettings, Elapsed + .5f * dt) : 1f;
            if (SelectedGun != GunKind.None)
                scale *= Mathf.Lerp(1f, GunAimMoveScale, CurrentGunHandling.AimWeight);
            AdvanceMotor(dt, movement, sprint, staggered ? 0f : scale,
                !staggered && !spinning && CanRunWithCharge);
            SwordFootprint footprint = ordinaryCast || spinning ? ActiveFootprint : default;
            if (!swordStepBlocked && footprint.Step != 0f)
            {
                float from = ActiveSwordStepAt(footprint, Elapsed);
                float to = ActiveSwordStepAt(footprint, Elapsed + dt);
                if (to != from) AdvanceSwordStep(to - from, castForward, dt);
            }
            // The motor reacts immediately. Let the torso settle over about three 60 Hz frames
            // after acceleration ends, including when several steps occur in the same render frame.
            const float leanResponse = .045f;
            float retain = Mathf.Exp(-dt / leanResponse);
            worldAcceleration = worldAcceleration * retain + (WorldVelocity - previousVelocity) * ((1f - retain) / dt);
            if (IsAirborne)
                AdvanceJump(dt);
            if (IsCharging) AccumulateCharge(dt);
            if (staggered)
            {
                StunRemaining = Mathf.Max(0f, StunRemaining - dt);
                if (StunRemaining <= .000001f)
                {
                    StunRemaining = 0f;
                    ActionState = FighterAction.Free;
                }
            }
            AdvanceWorld(dt);
            AdvanceGunProjectiles(dt);
            if (spinning)
                AdvanceSpin(dt, Ground(before));
            else if (ordinaryCast)
                AdvanceCast(dt, wantsCancel);
            if (MonstersEnabled)
                Encounter.Tick(dt, before + Vector3.up * spinBefore.Height,
                    fighter.position + Vector3.up * SpinPose.Height, onSlimeHit);
            TickGunClocks(dt);
            TickBufferedInput(dt);
        }

        private void AccumulateCharge(float dt)
        {
            chargeElapsed = Mathf.Min(chargeElapsed + dt, chargeSettings.ChargeSeconds);
            if (Reached(chargeElapsed, chargeSettings.ChargeSeconds))
            {
                chargeElapsed = chargeSettings.ChargeSeconds;
                ActionState = FighterAction.FullyCharged;
                if (spinAutoCharge)
                    ReleaseCharge(fighter.forward);
            }
        }

        private void AdvanceCast(float dt, bool wantsCancel)
        {
            Elapsed = Mathf.Min(Elapsed + dt, ActiveSettings.Duration);
            PlayBladePass();
            if (!checkedHit && Reached(Elapsed, ActiveSettings.Windup))
            {
                checkedHit = true;
                ActionState = FighterAction.Recovery;
                if (!IsAdvancingThrust(ActiveMove, ActiveFootprint)) castOrigin = Ground(fighter.position);
                castForward = fighter.forward;
                if (ActiveMove == SwordMove.Wave)
                    LaunchWave(Elapsed);
                else
                    ResolveMelee(Elapsed);
            }
            if (wantsCancel && InsideCancelWindow()) EndCast($"移动取消后摇 · {Milliseconds(Elapsed)} ms");
            else if (Reached(Elapsed, ActiveSettings.Duration)) EndCast($"收招 · {Milliseconds(Elapsed)} ms");
        }

        private void LaunchWave(float sampleTime)
        {
            SyncMotorPose();
            fighterArt.SetHitReaction(fighter.InverseTransformDirection(recoilDirection), HurtFraction);
            Vector3 muzzle = fighterArt.SampleWaveRelease();
            waves.Add(new SwordWave(waveEffects, castOrigin, castForward, muzzle, ActiveSettings,
                ActiveCharge01, CastCount, ActiveDamage));
            PlayCombatAudio(CombatCue.Wave, muzzle);
            AdvanceWorld(0f);
            AddEvent($"#{CastCount} 剑气发出 · {Milliseconds(sampleTime)} ms");
        }

        private void AdvanceWorld(float dt)
        {
            // Process crossings in chronological order across concurrent waves and the dummy's refill timer.
            while (waves.Count > 0)
            {
                int eventIndex = -1;
                float eventTime = float.PositiveInfinity;
                bool impact = false;
                for (int index = 0; index < waves.Count; index++)
                {
                    SwordWave wave = waves[index];
                    float hitTime = MonstersEnabled ? float.PositiveInfinity : wave.TimeToContact(dummy.position);
                    bool wouldHit = Reached(wave.RemainingSeconds, hitTime);
                    float candidate = wouldHit ? hitTime : wave.RemainingSeconds;
                    if (!Reached(dt, candidate) || candidate >= eventTime)
                        continue;

                    eventIndex = index;
                    eventTime = candidate;
                    impact = wouldHit;
                }

                float span = Mathf.Min(dt, eventTime);
                AdvanceTarget(span);
                foreach (SwordWave wave in waves)
                {
                    if (MonstersEnabled) StrikeSlimesWithWave(wave, span);
                    wave.Advance(span);
                }
                if (eventIndex < 0)
                    return;

                dt -= span;
                SwordWave resolved = waves[eventIndex];
                if (impact)
                {
                    resolved.Contacted = true;
                    if (Health > 0) resolved.ShowImpact(dummy.position);
                    ApplyHit(resolved.CastId, resolved.Damage, $"剑气飞行 {Milliseconds(resolved.TravelSeconds)} ms", resolved.SlimeKnockback);
                }
                else
                {
                    if (!resolved.Contacted && !resolved.HitAnySlime)
                        AddEvent($"#{resolved.CastId} 剑气消散 · {resolved.Range:F2} m");
                    resolved.Expire();
                    waves.RemoveAt(eventIndex);
                }
            }
            AdvanceTarget(dt);
        }

        private void ClearWaves()
        {
            foreach (SwordWave wave in waves)
                wave.Dispose();
            waves.Clear();
            waveEffects?.Clear();
        }

        private void AdvanceTarget(float dt)
        {
            if (dt <= 0f)
                return;

            waveEffects.Tick(dt);
            dummyArt.Tick(dt);
            contactFlash = Mathf.Max(0f, contactFlash - dt);
            if (dummyRefillRemaining <= 0f)
                return;

            if (!Reached(dt, dummyRefillRemaining))
            {
                dummyRefillRemaining -= dt;
                return;
            }

            dummyRefillRemaining = 0f;
            Health = MaxHealth;
            AddEvent($"木桩生命补满 · {Health} HP");
        }

        private void ResolveMelee(float sampleTime)
        {
            Vector3 offset = dummy.position - castOrigin;
            offset.y = 0f;
            contactFlash = ContactFlashSeconds;
            if (MonstersEnabled)
            {
                landedHit = StrikeSlimesWithBlade();
                if (!landedHit) AddEvent($"#{CastCount} 挥空 · 刃路内没有史莱姆");
                return;
            }
            landedHit = TryMeleeContact(offset, out string reason);
            string timing = $"{Milliseconds(ActiveSettings.Windup)} → {Milliseconds(sampleTime)} ms";
            if (!landedHit)
            {
                AddEvent($"#{CastCount} 挥空 · {reason} · {timing}");
                return;
            }

            ApplyHit(CastCount, ActiveDamage, timing, MeleeKnockback(offset));
        }

        private bool TryMeleeContact(Vector3 offset, out string reason)
        {
            const float tolerance = 0.0001f;
            reason = string.Empty;
            SwordFootprint footprint = ActiveFootprint;
            float reach = footprint.Reach;
            if (ActiveMove == SwordMove.Horizontal)
            {
                float distance = offset.magnitude;
                float angle = distance < tolerance ? 0f : Vector3.Angle(castForward, offset);
                if (distance > reach + tolerance)
                    reason = $"超出距离 {distance:F2} m";
                else if (angle > footprint.Angle * 0.5f + tolerance)
                    reason = $"偏出角度 {angle:F0}°";
            }
            else
            {
                float lengthwise = Vector3.Dot(castForward, offset);
                float sideways = Mathf.Abs(Vector3.Cross(castForward, offset).y);
                float width = footprint.HalfWidth;
                float capDistance = lengthwise - Mathf.Clamp(lengthwise, width, reach - width);
                float allowed = width + tolerance;
                if (lengthwise < -tolerance)
                    reason = "目标在身后";
                else if (lengthwise > reach + tolerance)
                    reason = $"超出距离 {lengthwise:F2} m";
                else if (capDistance * capDistance + sideways * sideways > allowed * allowed)
                    reason = $"偏出刃路 {sideways:F2} m";
            }
            return reason.Length == 0;
        }

        private void ApplyHit(int castId, int damage, string timing, Vector3 impact, bool gun = false)
        {
            if (Health == 0)
            {
                AddEvent($"#{castId} 触及木桩 · 等待补满 · {timing}");
                return;
            }

            int previousHealth = Health;
            Health = Mathf.Max(0, Health - damage);
            if (Health == 0)
                dummyRefillRemaining = DummyRefillDelay;
            dummyArt.Strike(impact);
            PlayCombatAudio(gun ? CombatCue.BulletWood : IsHeavyImpact(damage, impact)
                ? CombatCue.WoodHeavy : CombatCue.WoodLight, dummy.position);
            AddEvent($"#{castId} 命中 · {timing} · HP {previousHealth} → {Health}");
        }

        private void EndCast(string outcome)
        {
            ActionState = FighterAction.Free;
            AddEvent($"#{CastCount} {outcome}");
        }

        private void SyncMotorPose()
        {
            fighterArt.SetJumpPreparation(JumpCharge01);
            fighterArt.SetAirborne(IsAirborne, JumpHeight);
            Vector3 velocity = LocalVelocity, acceleration = LocalAcceleration;
            Vector3 driven = fighter.InverseTransformDirection(motorVelocity);
            fighterArt.SetLocomotion(new Vector2(velocity.x, velocity.z), new Vector2(acceleration.x, acceleration.z),
                GaitPhase, JumpProgress01, Landing01, DashFlash01, MotionSettings.RunBlend(new Vector2(driven.x, driven.z)));
        }

        private void Pose(float moveAmount, float dt)
        {
            lastMoveAmount = moveAmount;
            SyncMotorPose();
            fighterArt.SetSwordPreviewStep(0f);
            fighterArt.SetStunned(IsStunned && hurtRemaining <= 0f);
            fighterArt.SetHitReaction(fighter.InverseTransformDirection(recoilDirection), HurtFraction);
            fighterArt.SetDowned(PlayerHealth > 0 ? 0f : Mathf.Clamp01((RespawnDelay - respawnRemaining) / .25f));
            fighterArt.SetCharge(Charge01, IsCharging, IsCasting ? ActiveCharge01 : 0f);
            fighterArt.SetSpin(SpinPose, ActiveFootprint.Reach, ActiveSettings.Recovery);
            SyncGunPose();
            SwordMove move = PreviewMove;
            float visualContact = move == SwordMove.Wave ? ActiveSettings.Windup : ActiveSettings.VisualContact;
            fighterArt.Pose(Elapsed, visualContact, ActiveSettings.Duration - visualContact, IsCasting, moveAmount, dt, move,
                ActiveSettings.PoseOffset);
        }

        private void UpdateSector()
        {
            UpdateGunPreview();
            if (SelectedGun != GunKind.None)
            {
                sector.Draw(false, Ground(fighter.position), fighter.forward, SelectedMove, default,
                    dummy.position, false, 0f, false, !MonstersEnabled);
                sector.DrawStep(false, default, default);
                sector.DrawImpact(false, default, default, default, 0f, 0f, false);
                return;
            }
            bool showCast = !IsPosePreview && (IsCasting || contactFlash > 0f);
            SwordMove move = showCast ? ActiveMove : PreviewMove;
            SwordFootprint footprint = SwordGuideFootprint;
            Vector3 origin = SwordGuideOrigin;
            Vector3 forward = showCast ? castForward : fighter.forward;
            sector.Draw(ShowSector, origin, forward, move, footprint, dummy.position,
                IsPosePreview || IsCasting || IsCharging, IsPosePreview ? 0f : contactFlash, landedHit, !MonstersEnabled);
            Vector3 actor = Ground(fighter.position);
            float requestedStep = showCast && IsCasting ? ActiveRemainingSwordStep(footprint) : footprint.Step;
            Vector3 stepTarget = actor + forward * LimitSwordStep(actor, forward, requestedStep);
            sector.DrawStep(ShowSector && (IsPosePreview || IsCharging || IsCasting), actor, stepTarget);
            bool meleeImpact = showCast && checkedHit && contactFlash > 0f && ActiveCharge01 > 0f
                && move != SwordMove.Wave && move != SwordMove.Spin;
            sector.DrawImpact(meleeImpact, origin, forward, footprint, ActiveCharge01,
                contactFlash / ContactFlashSeconds, landedHit);
        }

        private bool TryGetAim(Vector2 pointer, bool onField, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (!onField)
                return false;

            Ray ray = aimCamera.ScreenPointToRay(pointer);
            if (!aimPlane.Raycast(ray, out float distance))
                return false;

            Vector3 point = ray.GetPoint(distance);
            direction = point - fighter.position;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.01f;
        }

        private void Face(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                fighter.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        private static Vector3 Ground(Vector3 point)
        {
            point.y = 0f;
            return point;
        }

        private Vector3 Move(Vector3 delta)
        {
            Vector3 position = fighter.position;
            Vector3 intended = position + delta;
            Vector3 target = KeepInsideArena(intended);
            Vector3 fromDummy = target - dummy.position;
            fromDummy.y = 0f;
            if (!MonstersEnabled && fromDummy.sqrMagnitude < DummyClearance * DummyClearance)
            {
                Vector3 previousOffset = position - dummy.position;
                previousOffset.y = 0f;
                Vector3 normal = previousOffset.sqrMagnitude > 0.001f ? previousOffset.normalized : -delta.normalized;
                if (Vector3.Dot(delta, normal) < 0f)
                    target = KeepInsideArena(target + normal * (DummyClearance - Vector3.Dot(fromDummy, normal)));
            }
            fighter.position = target;
            // Preserve the integrated local displacement on unconstrained axes. Subtracting two
            // rounded world positions loses precision when a gameplay event splits a tiny interval.
            return new Vector3(target.x == intended.x ? delta.x : target.x - position.x, 0f,
                target.z == intended.z ? delta.z : target.z - position.z);
        }

        private static Vector3 KeepInsideArena(Vector3 point)
        {
            point.x = Mathf.Clamp(point.x, -ArenaHalfWidth, ArenaHalfWidth);
            point.z = Mathf.Clamp(point.z, -ArenaHalfDepth, ArenaHalfDepth);
            return point;
        }

        private static Vector3 ReadMovement()
        {
            float x = (Held(KeyCode.D, KeyCode.RightArrow) ? 1f : 0f) -
                (Held(KeyCode.A, KeyCode.LeftArrow) ? 1f : 0f);
            float z = (Held(KeyCode.W, KeyCode.UpArrow) ? 1f : 0f) -
                (Held(KeyCode.S, KeyCode.DownArrow) ? 1f : 0f);
            return new Vector3(x, 0f, z);
        }

        private static bool Held(KeyCode primary, KeyCode alternate)
        {
            return Input.GetKey(primary) || Input.GetKey(alternate);
        }

        private void AddEvent(string text)
        {
            if (events.Count == 9)
                events.RemoveAt(0);
            events.Add(text);
        }

        private static bool Reached(float elapsed, float threshold)
        {
            return elapsed + 0.00001f >= threshold;
        }

        private static int Milliseconds(float value)
        {
            return Mathf.RoundToInt(value * 1000f);
        }
    }
}
