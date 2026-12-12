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
        private readonly HashSet<int> meleeContacts = new HashSet<int>();
        private readonly Dictionary<string,HashSet<int>> scoreHitGroups = new Dictionary<string,HashSet<int>>();
        private readonly HashSet<string> scoreDummyGroups = new HashSet<string>();
        private Vector3 MeleeOrigin => castOrigin + ActiveSettings.HitOffset(castForward);
        private Vector3 MeleeForward => Quaternion.AngleAxis(ActiveSettings.HitYaw, Vector3.up) * castForward;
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
            DummyArt dummyArt, SlashDefinition definition, bool enableCombatAudio = true, PracticeLevel level = null)
        {
            practiceLevel = level;
            if (level) levelSpawnYaw = level.Spawn.Rotation.y;
            InitializeSettings(definition);
            MouseSwordControls = PlayerPrefs.GetInt(ControlPresetKey, 0) == 1;
            InitializeWorld(fighter, dummy, camera, fighterArt, dummyArt, enableCombatAudio, true);
            var library = Resources.Load<CombatLibrary>("CombatLibrary");
            if (library)
            {
                if (library.skills != null) foreach (var skill in library.skills) if (skill) SetSkill(skill);
                if (library.behavior || library.logic || library.animationGraph)
                    SetWorkbenchGraphs(library.behavior, library.logic, library.animationGraph);
                else SetEncounterGraphs();
            }
            else SetEncounterGraphs();
            RefreshSpell();
        }

        private void InitializeWorld(Transform fighter, Transform dummy, Camera camera, FighterArt fighterArt,
            DummyArt dummyArt, bool enableCombatAudio, bool createEncounter)
        {
            this.fighter = fighter;
            this.dummy = dummy;
            aimCamera = camera;
            this.fighterArt = fighterArt;
            this.dummyArt = dummyArt;
            fighterArt.TrajectoryTarget = dummy;
            fighterArt.CombatEffects = presentationOverride != null ? presentationOverride.Effects : null;
            fighterArt.SetEquipment(Presentation.SwordEquipment);
            fighterStart = fighter.position;
            dummyStart = dummy.position;
            sector = new SectorPreview(transform);
            waveEffects = new SwordWaveEffects(transform, () => Presentation);
            if (createEncounter) Encounter = new SlimeEncounter(transform, () => Presentation, practiceLevel?.Enemies);
            if (enableCombatAudio)
            {
                combatAudio = new CombatAudio(transform);
                Encounter.Sound = PlayCombatAudio;
            }
            Exploring=requestedExploration=Tuning.StartExploring;
            onSlimeHit = ReceiveSlimeHit;
            ResetTrial();
        }

        private void Update() => TickControls(Time.unscaledDeltaTime * Speed);

        private void LateUpdate()
        {
            if (fighter != null)
                UpdateSector();
        }

        private void OnDestroy() => ReleaseWorld();

        private void ReleaseWorld()
        {
            ResetSpellActors();
            ClearMagic();
            spellResources=null; selectedStaff=null; infuseHeld=false;
            ArenaArtParts.DestroyOwned(dashMaterial);
            dashMaterial = null;
            DisposeGunKit();
            courseArt?.Release();
            courseArt=null;
            sector?.Dispose();
            sector = null;
            ClearWaves();
            Encounter?.Dispose();
            workbenchObstacleArt?.Release();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || workbenchAutomatic) return;
            ClearHeldControls();
            CancelGunTrial();
        }

        public bool TryCast(Vector3 direction)
        {
            return TryStartMove(direction, SelectedMove);
        }

        private bool TryStartMove(Vector3 direction, SwordMove move, bool signalInput = true)
        {
            if (signalInput && IsCasting)
            {
                if (SignalSkillInput(move)) return true;
                if (CapturesSkillInput(move)) return false;
            }
            var skill = EquippedSkill(move);
            if (skill) return StartSkill(skill, direction);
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

            EndPreviousActionForChain();
            StartCast(direction, move, SettingsFor(move), 0f, false);
            return true;
        }

        public bool BeginCharge()
        {
            return BeginCharge(SelectedMove);
        }

        private bool BeginCharge(SwordMove move, bool skillFollowup = false, SlashSettings? skillSettings = null)
        {
            var skill = skillFollowup ? null : EquippedSkill(move);
            if (!CanStartAttack() || ((move == SwordMove.Wave || move == SwordMove.Spin) && IsAirborne)
                || (move == SwordMove.Spin && Stamina <= .01f) || skill && !CanPaySkill(skill))
                return false;

            EndPreviousActionForChain();
            CancelJumpHold();
            chargeElapsed = 0f;
            chargingSkill = null;
            chargeSettings = skillSettings ?? SkillSettingsFor(skill, move);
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
            var queuedSkill = chargingSkill;
            var equipped = EquippedSkill(chargeMove);
            if (chargeMove == SwordMove.Spin)
            {
                if (ActionState != FighterAction.FullyCharged)
                {
                    ClearCharge();
                    AddEvent("旋风斩未蓄满 · 已取消");
                    Pose(0f, 0f);
                    return false;
                }
                ClearCharge(releasing: true);
                if (queuedSkill != null)
                {
                    if (StartSpin(direction, chargeSettings, queuedSkill)) return true;
                    CancelQueuedSkill(queuedSkill);
                    return false;
                }
                return equipped ? StartSkillCore(equipped, direction, chargeSettings, fraction) : StartSpin(direction, chargeSettings);
            }
            ClearCharge(releasing: true);
            if (equipped) return StartSkillCore(equipped, direction, chargeSettings, fraction);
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

        private void ClearCharge(bool releasing = false)
        {
            if (IsCharging) ActionState = FighterAction.Free;
            ForgetSwordInput();
            spinAutoCharge = false;
            if (!releasing) CancelQueuedSkill(chargingSkill);
            chargingSkill = null;
            chargeElapsed = 0f;
        }

        private bool CanStartAttack()
        {
            return !Rest.Active && !Vaulting && fighter != null && SelectedGun == GunKind.None && PlayerHealth > 0
                && !IsPosePreview && (!IsCasting || (ActionState == FighterAction.Recovery && ActiveSettings.CanChainAt(Elapsed)))
                && !IsCharging && !IsStunned && (!IsRolling || rollElapsed >= activeRoll.ChainTime);
        }

        private void EndPreviousActionForChain()
        {
            if (IsRolling) EndRoll();
            if (IsCasting) EndCast("衔接下一招", interrupted: true);
        }

        private void StartCast(Vector3 direction, SwordMove move, SlashSettings sample, float charge, bool charged, SkillRun skill = null)
        {
            CancelJumpHold();
            attackBuffer = 0f;
            Face(direction);
            castOrigin = Ground(fighter.position);
            castForward = fighter.forward;
            ResetSwordStep();
            ActiveSettings = PrepareSkillSettings(skill, move, sample);
            ActiveMove = move;
            ActiveCharge01 = charge;
            ActiveDamage = SkillBaseDamage(skill, Mathf.RoundToInt(sample.Damage * Mathf.Lerp(1f, sample.FullChargeMultiplier, charge)));
            ActionState = FighterAction.Windup;
            movementAtCastStart = currentMovementInput.normalized;
            checkedHit = false;
            landedHit = false;
            meleeContacts.Clear();
            scoreHitGroups.Clear();
            scoreDummyGroups.Clear();
            contactFlash = 0f;
            Elapsed = 0f;
            playedBladeSound = false;
            CastCount++;
            BeginSkillCast(skill);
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
            if (swordButton != null) ClearHeldControls();
            SelectedMove = move;
            RefreshSpell();
            if (IsPosePreview && !IsRollPreview) BeginPosePreview(0f);
        }

        public void Interrupt()
        {
            if (fighter == null || PlayerHealth == 0 || IsPosePreview || IsStunned)
                return;
            CancelSpell();
            if (IsCasting && ActiveSettings.ResistsInterrupt(Elapsed)) { AddEvent("霸体 · 抵抗打断"); return; }
            CancelGunTrial();
            CancelGunUse();
            StopGunPush();
            EndRoll(true);

            if (IsCasting)
                EndCast($"被眩晕打断 · {Milliseconds(Elapsed)} ms", interrupted: true);
            else if (IsCharging)
            {
                ClearCharge();
                AddEvent("蓄力被眩晕打断");
            }
            else
                AddEvent($"眩晕 · {Milliseconds(StunSeconds)} ms");
            StunRemaining = StunSeconds;
            ActionState = StunRemaining > 0f ? FighterAction.HitStun : FighterAction.Free;
            ClearBufferedInput();
            Pose(0f, 0f);
        }

        public void Step()
        {
            if (IsPosePreview)
            {
                RefreshPosePreview(PreviewTime + StepSeconds);
                return;
            }
            Paused = true;
            if (workbenchAutomatic) AdvanceWorkbenchTrial(StepSeconds);
            else if (IsGunTrialActive) AdvanceGunTrial(StepSeconds);
            else Simulate(StepSeconds, Vector3.zero);
        }

        public void Simulate(float dt, Vector3 movement, bool sprint = false)
        {
            if (fighter != null && !IsPosePreview)
                Advance(dt, movement, true, sprint);
        }

        public void ResetTrial() => ResetTrial(false);

        private void ResetTrial(bool keepRange)
        {
            if (fighter == null)
                return;

            Stance = PlayerStance.Standing;
            measuring = false;
            testZone = -1;
            PeakHeight = JumpDistance = fallHeight = 0;
            CourseResult = RangeHit = null;
            ResetSpellActors();
            ClearMagic();
            spellResources=null; selectedStaff=null; infuseHeld=false;
            CancelGunTrial();
            EndPosePreview();
            combatAudio?.Stop();
            hitStopRemaining = shakeRemaining = 0f;
            ResetMobility();
            RollAvoidedHits = 0;
            ClearCharge();
            ClearWaves();
            ResetGunCombat();
            ResetEffectContact();
            ResetSkillState();
            fighterArt.ResetAnimationGraph();
            visualClock = 0;
            visualAction = visualCastAction = null;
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
            RecoverPlayerOverlap();
            dummy.SetPositionAndRotation(dummyStart, Quaternion.identity);
            ResetEncounter(keepRange);
            if (practiceLevel) fighter.rotation = Quaternion.Euler(0f, levelSpawnYaw, 0f);
            else Face((MonstersEnabled ? Encounter[0].Position : dummy.position) - fighter.position);
            if (SelectedGun != GunKind.None)
                gunHandling[(int)SelectedGun].BaseYaw = fighter.eulerAngles.y;
            dummyArt.ResetPose();
            RefreshSpell();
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
            if (hitStopRemaining <= 0f && SelectedGun == GunKind.None && !IsCasting && !IsRolling && faceMovement && !IsStunned && !Exploring && !Rest.Active && !traversal.Active)
                Face(movement);
            while (dt > .0000001f)
            {
                if (hitStopRemaining > 0f)
                {
                    dt -= ConsumeHitStop(dt);
                    if (dt <= .0000001f) break;
                }
                ConsumeBufferedInput();
                TryFireHeldGun();
                bool wantsCancel = WantsMoveCancel(movement);
                if (IsCasting && wantsCancel && InsideCancelWindow())
                    EndCast($"移动取消后摇 · {Milliseconds(Elapsed)} ms", interrupted: true);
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
                    SplitAt(ref slice, ActiveSettings.HitEnd - Elapsed);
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
                if (IsRolling) SplitAt(ref slice, activeRoll.Duration - rollElapsed);
                if (IsStunned) SplitAt(ref slice, StunRemaining);
                SplitAtSkillBoundary(ref slice);
                AdvanceSlice(slice, movement, sprint, wantsCancel);
                dt -= slice;
            }
            if (hitStopRemaining <= 0f) TryFireHeldGun();
            // Only the final pose of this render frame is visible.
            Pose(Mathf.Clamp01(WorldVelocity.magnitude / MotionSettings.WalkSpeed), frameDuration);
            PauseAfterDecisionFrame();
        }

        private static void SplitAt(ref float span, float until)
        {
            if (until > .000001f && until < span) span = until;
        }

        private void AdvanceSlice(float dt, Vector3 movement, bool sprint, bool wantsCancel)
        {
            shakeRemaining = Mathf.Max(0f, shakeRemaining - dt);
            BeginWorkbenchSlice(dt);
            playerHurtboxWindows = IsCasting ? ActiveSettings.Score?.HurtboxWindows : null;
            playerHurtboxWindowTime = Elapsed;
            BeginEnemyDecisionStep();
            skillClock += dt;
            TickMagicStatuses();
            ExpireSkillBuffs();
            abortPoseRemaining = Mathf.Max(0f, abortPoseRemaining - dt);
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
            BeginCharacterSlice(dt, movement);
            bool staggered = IsStunned;
            bool spinning = IsSpinActive;
            bool ordinaryCast = IsCasting && !spinning;
            SpinPoseSample spinBefore = SpinPose;
            float scale = spinning ? (spinBefore.Stage == SpinStage.Rotating ? ActiveSettings.StrikeMobility : 0f)
                : ordinaryCast ? MobilityAt(ActiveSettings, Elapsed + .5f * dt) : 1f;
            if (SelectedGun != GunKind.None)
                scale *= Mathf.Lerp(1f, GunAimMoveScale, CurrentGunHandling.AimWeight);
            scale*=PlayerMagicSpeed();
            if (SpellCast?.Busy == true) scale *= SpellCast.Aiming ? SpellCast.Stats.Walk : 0;
            if (Stance != PlayerStance.Standing)
            {
                scale *= Stance == PlayerStance.Prone ? .28f : .56f;
                sprint = false;
            }
            if (traversal.Active) AdvanceVault(dt);
            else if (IsRolling) AdvanceRollMotion(dt);
            else if (!AdvancePosture(dt,movement,sprint)) AdvanceMotor(dt, movement, sprint, staggered ? 0f : scale,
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
            bool relativeCombatTargets = NeedsRelativeCombatTargets();
            Vector3 enemyPlayerFrom = before + Vector3.up * spinBefore.Height;
            Vector3 enemyPlayerTo = fighter.position + Vector3.up * SpinPose.Height;
            if (relativeCombatTargets) BeginRelativeCombatTargets(dt, enemyPlayerFrom, enemyPlayerTo);
            AdvanceMagic(dt);
            AdvanceWorld(dt);
            AdvanceGunProjectiles(dt);
            if (spinning)
                AdvanceSpin(dt, before);
            else if (ordinaryCast)
                AdvanceCast(dt, wantsCancel, before);
            if (relativeCombatTargets) EndRelativeCombatTargets();
            else if (MonstersEnabled)
                Encounter.TickTimed(dt, enemyPlayerFrom,
                    fighter.position + Vector3.up * SpinPose.Height, onSlimeHit, this);
            if (IsRolling)
            {
                rollElapsed += dt;
                if (Reached(rollElapsed, activeRoll.Duration)) EndRoll();
            }
            TickGunClocks(dt);
            TickBufferedInput(dt);
            TickSkillRuntime();
            SettleOnEnvironment(dt);
            practiceLevel?.UpdateProgress(this, fighter.position);
            if (Course != null) TrackCourse(before);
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

        private bool UsesFlight(SwordMove move) => move==SwordMove.Wave || Presentation.SwordEquipment && Presentation.SwordEquipment.FiresArrow(move);

        private void AdvanceCast(float dt, bool wantsCancel, Vector3 feetBefore)
        {
            float previous = Elapsed;
            Elapsed = Mathf.Min(Elapsed + dt, ActiveSettings.Duration);
            SampleSkillTimeline(previous, Elapsed);
            PlayAuthoredSounds(previous,Elapsed);
            PlayBladePass();
            if (!checkedHit && Reached(Elapsed, ActiveSettings.Windup))
            {
                checkedHit = true;
                ActionState = FighterAction.Recovery;
                if (!IsAdvancingThrust(ActiveMove, ActiveFootprint)) castOrigin = Ground(fighter.position);
                castForward = fighter.forward;
                if (UsesFlight(ActiveMove))
                {
                    if(ActionScore.Enabled(ActiveSettings.Score,2)) LaunchWave(Elapsed);
                }
                else if(ActiveSettings.Score == null || !ActiveSettings.Score.CustomHits && !ActiveSettings.Score.UseAttackShapes)
                    ResolveMelee(Elapsed);
            }
            else if (checkedHit && !UsesFlight(ActiveMove) &&
                (ActiveSettings.Score == null || !ActiveSettings.Score.CustomHits && !ActiveSettings.Score.UseAttackShapes)
                && previous + .000001f < ActiveSettings.HitEnd)
                ResolveMelee(Elapsed);
            if (!UsesFlight(ActiveMove) && ActiveSettings.Score != null && ActiveSettings.Score.RowEnabled(2))
            {
                if (ActiveSettings.Score.UseAttackShapes) AdvanceShapeHits(previous, Elapsed, feetBefore);
                else if (ActiveSettings.Score.CustomHits) AdvanceScoreHits(previous, Elapsed);
            }
            if (wantsCancel && InsideCancelWindow()) EndCast($"移动取消后摇 · {Milliseconds(Elapsed)} ms", interrupted: true);
            else if (Reached(Elapsed, ActiveSettings.Duration)) EndCast($"收招 · {Milliseconds(Elapsed)} ms");
        }

        private void LaunchWave(float sampleTime)
        {
            SyncMotorPose();
            fighterArt.SetHitReaction(fighter.InverseTransformDirection(recoilDirection), HurtFraction, playerFlash);
            Vector3 muzzle = fighterArt.SampleWaveRelease(default, ActiveSettings.ContactPose,ActiveSettings.Score?.SamplePose(ActiveSettings.Windup)??default);
            Vector3 waveOrigin=castOrigin;
            if(environment) waveOrigin.y=fighter.position.y;
            waves.Add(new SwordWave(waveEffects, waveOrigin, castForward, muzzle, ActiveSettings,
                ActiveCharge01, CastCount, ActiveDamage,environment,ActiveSettings.AllowedHeight,
                Presentation.FindVisuals(EffectActionKey(ActiveMove)),Presentation.SwordEquipment,ActiveMove,
                HasAuthoredTargets || HasCustomBlockerChannels));
            if (activeSkillCast != null) waveSkills[CastCount] = activeSkillCast;
            PlayCombatAudio(CombatCue.Wave, muzzle);
            AdvanceWorld(0f);
            AddEvent($"#{CastCount} 剑气发出 · {Milliseconds(sampleTime)} ms");
        }

        private void AdvanceWorld(float dt)
        {
            // Process crossings in chronological order across concurrent waves and the dummy's refill timer.
            float start = workbenchClock - dt;
            while (waves.Count > 0)
            {
                int eventIndex = -1;
                float eventTime = float.PositiveInfinity;
                bool impact = false;
                int shapeTarget = NoGunContact;
                ShapeImpact shapeContact = default;
                for (int index = 0; index < waves.Count; index++)
                {
                    SwordWave wave = waves[index];
                    int target = NoGunContact;
                    ShapeImpact contact = default;
                    float hitTime;
                    if (wave.UsesCollisionShape)
                    {
                        float flight = Mathf.Min(dt, wave.RemainingSeconds);
                        var shape = wave.CollisionShape;
                        if (!shape.Disabled && shape.Validate(out _))
                            target = ClosestFlightShape(shape, wave.FlightPosition(), wave.FlightPosition(flight),
                                wave.FlightRotation, wave.FlightRotation, out contact, CombatSliceFraction(dt),
                                CombatSliceFraction(dt - flight));
                        hitTime = target == NoGunContact ? float.PositiveInfinity : flight * contact.Contact.Fraction;
                    }
                    else hitTime = MonstersEnabled ? float.PositiveInfinity : wave.TimeToContact(dummy.position);
                    bool wouldHit = Reached(wave.RemainingSeconds, hitTime);
                    float candidate = wouldHit ? hitTime : wave.RemainingSeconds;
                    if (!Reached(dt, candidate) || candidate >= eventTime)
                        continue;

                    eventIndex = index;
                    eventTime = candidate;
                    impact = wouldHit;
                    shapeTarget = target;
                    shapeContact = contact;
                }

                float span = Mathf.Min(dt, eventTime);
                AdvanceTarget(span);
                foreach (SwordWave wave in waves)
                {
                    if (MonstersEnabled && !wave.UsesCollisionShape) StrikeSlimesWithWave(wave, span);
                    wave.Advance(span);
                }
                if (eventIndex < 0)
                    return;

                dt -= span;
                SwordWave resolved = waves[eventIndex];
                if (resolved.UsesCollisionShape)
                {
                    string action = resolved.Move.ToString();
                    float timeline = resolved.Windup + resolved.TravelSeconds;
                    if (shapeTarget == BlockedCombatContact)
                    {
                        TraceImpact(action, shapeTarget, shapeContact, timeline, resolved.CastId, CombatContactOutcome.Occluded);
                        RecordWorkbench(WorkbenchResult.Miss, action, timeline, "箭矢被障碍物拦截", start + span);
                    }
                    else if (impact)
                        SettleShapeImpact(shapeTarget, resolved.Damage, resolved.CastId, resolved.SlimeKnockback,
                            action, timeline, shapeContact, "Arrow", start + span);
                    else
                    {
                        TraceImpact(action, BlockedCombatContact, new ShapeImpact(resolved.CollisionShape.Id, null, null,
                            new CombatShapeContact(1f, resolved.FlightPosition())), timeline, resolved.CastId, CombatContactOutcome.Miss);
                        RecordWorkbench(WorkbenchResult.Miss, action, timeline, "箭矢超出射程", start + span);
                    }
                    resolved.Expire();
                    waveSkills.Remove(resolved.CastId);
                    waves.RemoveAt(eventIndex);
                }
                else if (impact)
                {
                    resolved.Contacted = true;
                    if (Health > 0) resolved.ShowImpact(dummy);
                    ApplyHit(resolved.CastId, resolved.Damage, $"{resolved.Label}飞行 {Milliseconds(resolved.TravelSeconds)} ms", resolved.SlimeKnockback,
                        workbenchActionName: resolved.Move.ToString(), workbenchTime: resolved.Windup + resolved.TravelSeconds,
                        workbenchActual: start + span, skillSource: resolved.Arrow ? "Arrow" : "Wave");
                }
                else
                {
                    if (!resolved.Contacted && !resolved.HitAnySlime)
                    {
                        AddEvent($"#{resolved.CastId} 剑气消散 · {resolved.Range:F2} m");
                        RecordWorkbench(WorkbenchResult.Miss, resolved.Move.ToString(), resolved.Windup + resolved.TravelSeconds,
                            $"{resolved.Label}超出射程（{resolved.Range:F2} m）", start + span);
                    }
                    resolved.Expire();
                    waveSkills.Remove(resolved.CastId);
                    waves.RemoveAt(eventIndex);
                }
                start += span;
            }
            AdvanceTarget(dt);
        }

        private void ClearWaves()
        {
            foreach (SwordWave wave in waves)
                wave.Dispose();
            waves.Clear();
            waveSkills.Clear();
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

        private void AdvanceScoreHits(float before,float after)
        {
            foreach(var hit in ActiveSettings.Score.Hits)
            {
                float start=hit.From(ActiveSettings), end=hit.Until(ActiveSettings);
                if(!hit.Enabled || after+.000001f<start || before>=end+.000001f) continue;
                string group=string.IsNullOrEmpty(hit.Group)?hit.Id:hit.Group;
                if(!scoreHitGroups.TryGetValue(group,out var contacts))
                    scoreHitGroups[group]=contacts=new HashSet<int>();
                meleeContacts.Clear();
                meleeContacts.UnionWith(contacts);
                landedHit=scoreDummyGroups.Contains(group);
                ResolveMelee(Mathf.Max(start,Mathf.Min(after,end)),after>=end);
                contacts.UnionWith(meleeContacts);
                if(landedHit) scoreDummyGroups.Add(group);
            }
        }

        private void ResolveMelee(float sampleTime,bool? closingOverride=null)
        {
            if (!ActionScore.Enabled(ActiveSettings.Score,2)) return;
            Vector3 offset = dummy.position - MeleeOrigin;
            offset.y = 0f;
            bool closing = closingOverride ?? Reached(sampleTime, ActiveSettings.HitEnd);
            if(environment&&!MonstersEnabled&&Mathf.Abs(dummy.position.y-fighter.position.y)>ActiveSettings.AllowedHeight)
            {
                if(closing) RecordWorkbench(WorkbenchResult.Miss,ActiveMove.ToString(),sampleTime,"超出攻击高差");
                return;
            }
            if(environment&&!MonstersEnabled&&environment.LineBlocked(fighter.position+Vector3.up*.7f,dummy.position+Vector3.up*.7f))
            {if(closing) RecordWorkbench(WorkbenchResult.Miss,ActiveMove.ToString(),sampleTime,"障碍物阻挡");return;}
            if (closing || !landedHit) contactFlash = ContactFlashSeconds;
            if (MonstersEnabled)
            {
                landedHit |= StrikeSlimesWithBlade();
                if (!landedHit && closing)
                {
                    AddEvent($"#{CastCount} 挥空 · 刃路内没有史莱姆");
                    RecordWorkbench(WorkbenchResult.Miss, ActiveMove.ToString(), sampleTime, "刃路内没有史莱姆");
                }
                return;
            }
            if (landedHit) return;
            landedHit = TryMeleeContact(offset, out string reason);
            string timing = $"{Milliseconds(ActiveSettings.Windup)} → {Milliseconds(sampleTime)} ms";
            if (!landedHit)
            {
                if (!closing) return;
                AddEvent($"#{CastCount} 挥空 · {reason} · {timing}");
                RecordWorkbench(WorkbenchResult.Miss, ActiveMove.ToString(), sampleTime, reason);
                return;
            }

            ApplyHit(CastCount, ActiveDamage, timing, MeleeKnockback(offset), workbenchTime: sampleTime);
        }

        private bool TryMeleeContact(Vector3 offset, out string reason)
        {
            if (ActiveMove == SwordMove.Thrust && swordStepBody == WorkbenchSwordStepBody &&
                Vector3.Dot(dummy.position - castOrigin, castForward) > swordStepBodyDepth + .0001f)
            {
                reason = "快刺被训练障碍挡住";
                return false;
            }
            return ContainsMeleeTarget(ActiveMove, ActiveFootprint, MeleeForward, offset, out reason);
        }

        private static bool ContainsMeleeTarget(SwordMove move, SwordFootprint footprint, Vector3 forward, Vector3 offset, out string reason)
        {
            const float tolerance = .0001f;
            reason = string.Empty;
            float reach = footprint.Reach;
            if (move == SwordMove.Horizontal)
            {
                float distance = offset.magnitude;
                float angle = distance < tolerance ? 0f : Vector3.Angle(forward, offset);
                if (distance > reach + tolerance)
                    reason = $"超出距离 {distance:F2} m";
                else if (angle > footprint.Angle * 0.5f + tolerance)
                    reason = $"偏出角度 {angle:F0}°";
            }
            else
            {
                float lengthwise = Vector3.Dot(forward, offset);
                float sideways = Mathf.Abs(Vector3.Cross(forward, offset).y);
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

        private void ApplyHit(int castId, int damage, string timing, Vector3 impact, bool gun = false,
            string workbenchActionName = null, float workbenchTime = -1f, float workbenchActual = -1f,
            Vector3? effectPoint = null, float effectTime = -1f, string skillSource = null, SkillRun skillRun = null)
        {
            if (Health == 0)
            {
                AddEvent($"#{castId} 触及木桩 · 等待补满 · {timing}");
                ReportWorkbenchContact(WorkbenchResult.Hit, "接触木桩 · 等待生命补满", workbenchActionName, workbenchTime, workbenchActual);
                RecordSkillDamage(castId, DummySkillTarget, damage, 0, 0, workbenchTime, gun, skillSource, skillRun);
                return;
            }

            int previousHealth = Health;
            if (ReadSkillTag(DummySkillTarget, SkillImmunityTag))
            {
                RecordSkillDamage(castId, DummySkillTarget, damage, Health, Health, workbenchTime, gun, skillSource, skillRun,
                    SkillDamageCause.StatusImmunity);
                ReportWorkbenchContact(WorkbenchResult.Avoided, "状态免疫 · 未扣除生命", workbenchActionName, workbenchTime, workbenchActual);
                return;
            }
            bool armored = previousHealth > damage && ReadSkillTag(DummySkillTarget, SkillArmorTag);
            Health = Mathf.Max(0, Health - damage);
            if (Health == 0)
                dummyRefillRemaining = Mathf.Max(.01f, Presentation.Feedback.DummyRefill);
            bool heavy = IsHeavyImpact(damage, impact);
            HitFeedback feedback = FeedbackFor(heavy);
            RecordEffectContact(castId, gun, workbenchActionName, effectTime >= 0f ? effectTime : workbenchTime,
                effectPoint ?? dummy.position, impact);
            dummyArt.Strike(armored ? Vector3.zero : feedback.AdjustPush(impact), feedback.FlashAmount, DummyChipEffect(gun, workbenchActionName), feedback.Knockback);
            BeginImpactFeedback(feedback);
            PlayCombatAudio(gun ? CombatCue.BulletWood : heavy
                ? CombatCue.WoodHeavy : CombatCue.WoodLight, dummy.position);
            AddEvent($"#{castId} 命中 · {timing} · HP {previousHealth} → {Health}");
            ReportWorkbenchContact(WorkbenchResult.Hit, $"木桩 HP {previousHealth} → {Health}", workbenchActionName,
                workbenchTime, workbenchActual, "木桩", castId);
            RecordSkillDamage(castId, DummySkillTarget, damage, previousHealth, Health, workbenchTime, gun, skillSource, skillRun,
                armored ? SkillDamageCause.SuperArmor : SkillDamageCause.Applied);
        }

        private void EndCast(string outcome, bool interrupted = false)
        {
            ActionState = FighterAction.Free;
            AddEvent($"#{CastCount} {outcome}");
            FinishSkillCast(interrupted);
        }

        private void SyncMotorPose()
        {
            fighterArt.Stance = Stance;
            ConfigureContacts();
            fighterArt.SetJumpPreparation(JumpCharge01);
            fighterArt.SetAirborne(IsAirborne, JumpHeight);
            fighterArt.SetAirFlip(CurrentAirFlip, IsAirborne && usedDoubleJump, secondJumpTakeoffPhase);
            SyncRollPose();
            Vector3 velocity = LocalVelocity, acceleration = LocalAcceleration;
            Vector3 driven = fighter.InverseTransformDirection(motorVelocity);
            if (IsRolling) velocity = acceleration = Vector3.zero;
            fighterArt.SetLocomotion(new Vector2(velocity.x, velocity.z), new Vector2(acceleration.x, acceleration.z),
                GaitPhase, JumpProgress01, Landing01, DashFlash01, MotionSettings.RunBlend(new Vector2(driven.x, driven.z)));
        }

        private string visualAction;
        private string visualCastAction;
        private float visualClock;
        private int previousShotCount;
        private void SampleVisualClock(SwordMove move, float dt)
        {
            if (fighterArt.ExternalVisualClock) return;
            string key = traversal.Active ? "Vault" : IsCasting ? ActiveSettings.VisualKey ?? move.ToString() : IsRolling ? "Roll" : DashFlash01 > 0 ? "Dash"
                : JumpHoldActive ? "ChargeJump" : IsAirborne ? usedDoubleJump ? "DoubleJump" : visualAction == "ChargeJump" ? "ChargeJump" : "Jump"
                : SelectedGun != GunKind.None ? SelectedGun.ToString() : IsSprinting ? "Run" : WorldVelocity.sqrMagnitude > .0025f ? "Walk" : "";
            if (IsCasting && string.IsNullOrEmpty(ActiveSettings.VisualKey)) key = move.ToString();
            float t = IsCasting ? Elapsed : IsRolling ? RollElapsed : (key == visualAction ? visualClock + dt : 0);
            if (Rest.Active)
            {
                key=Postures.Keys[(int)Posture];
                // The final second belongs exclusively to getting up. Keep idle motion on its own clock.
                t=Rest.Phase==PostureTransition.Exit ? 3+Rest.Progress : Mathf.Min(Rest.Time,179f/60f);
            }
            if (traversal.Active) t = traversal.Time;
            if (SelectedGun != GunKind.None && key == SelectedGun.ToString())
            {
                if (GunShotCount != previousShotCount) t = 0;
                if (IsReloading) t = ReloadTotal - ReloadRemaining;
            }
            previousShotCount = GunShotCount;
            if (IsCasting) visualCastAction = key;
            if (!Rest.Active && !IsCasting && !IsRolling && SelectedGun == GunKind.None && visualAction == visualCastAction && !string.IsNullOrEmpty(visualAction))
            {
                var previous = Presentation.FindVisuals(visualAction);
                if (previous != null && visualClock + dt < previous.EffectEnd())
                { key = visualAction; t = visualClock + dt; }
            }
            if (workbenchAutomatic)
            {
                key = workbenchAction;
                if (Enum.TryParse(key, out SwordMove sword) && !string.IsNullOrEmpty(SettingsFor(sword).VisualKey)) key = SettingsFor(sword).VisualKey;
                t = workbenchClock;
            }
            var sequence = Presentation.FindVisuals(key);
            if (sequence != null && dt > 0f && Application.isPlaying)
                foreach (var clip in sequence.Clips)
                    if (clip.Sound && clip.First / 60f > (key == visualAction && t >= visualClock ? visualClock : -.0001f) && clip.First / 60f <= t)
                        AudioSource.PlayClipAtPoint(clip.Sound, fighter.position);
            visualAction = key; visualClock = t;
            bool gunAction = SelectedGun != GunKind.None && key == SelectedGun.ToString();
            CopyLiveEffectContacts(key, t, gunAction ? GunShotCount : CastCount);
            fighterArt.VisualEffectMove = move;
            fighterArt.VisualEffectGun = gunAction ? SelectedGun : GunKind.Pistol;
            fighterArt.SetVisualTime(Presentation, key, t);
        }
        private void Pose(float moveAmount, float dt)
        {
            lastMoveAmount = moveAmount;
            SyncMotorPose();
            fighterArt.SetPosePreviewTravel(0f);
            fighterArt.SetStunned(IsStunned && hurtRemaining <= 0f);
            fighterArt.SetHitReaction(fighter.InverseTransformDirection(recoilDirection), HurtFraction, playerFlash);
            fighterArt.SetDowned(PlayerHealth > 0 ? 0f : Mathf.Clamp01((RespawnDelay - respawnRemaining) / .25f));
            fighterArt.SetCharge(Charge01, IsCharging, IsCasting ? ActiveCharge01 : 0f);
            fighterArt.SetSpin(SpinPose, ActiveFootprint.Reach, ActiveSettings.Recovery);
            SyncGunPose();
            SwordMove move = PreviewMove;
            SampleVisualClock(move, dt);
            float visualContact = move == SwordMove.Wave ? ActiveSettings.Windup : ActiveSettings.VisualContact;
            fighterArt.Pose(Elapsed, visualContact, ActiveSettings.Duration - visualContact, IsCasting, moveAmount, dt, move,
                ActiveSettings.PoseOffset, IsCharging ? chargeSettings : ActiveSettings);
            PresentSpell();
        }

        private void UpdateSector()
        {
            UpdateGunPreview();
            if (Rest.Active || SelectedGun != GunKind.None || MagicActive)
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
            Vector3 travelDirection = forward;
            if (move != SwordMove.Wave && move != SwordMove.Spin)
            {
                var settings = showCast ? ActiveSettings : PreviewSettings;
                origin += settings.HitOffset(forward);
                forward = Quaternion.AngleAxis(settings.HitYaw, Vector3.up) * forward;
            }
            sector.Draw(ShowSector && !IsRollPreview, origin, forward, move, footprint, dummy.position,
                IsPosePreview || IsCasting || IsCharging, IsPosePreview ? 0f : contactFlash, landedHit, !MonstersEnabled);
            Vector3 actor = Ground(fighter.position);
            float requestedStep = showCast && IsCasting ? ActiveRemainingSwordStep(footprint) : footprint.Step;
            Vector3 stepTarget = actor + travelDirection * LimitSwordStep(actor, travelDirection, requestedStep);
            sector.DrawStep(ShowSector && !IsRollPreview && (IsPosePreview || IsCharging || IsCasting), actor, stepTarget);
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
            if(environment&&environment.Aim(ray,out var groundPoint))
            {
                environmentAimPoint=groundPoint;
                direction=Ground(groundPoint-fighter.position);
                return direction.sqrMagnitude>.01f;
            }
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
            if (environment)
                target = MoveOnEnvironment(position, delta, true, IsCasting ? ActiveMove.ToString() : MotorState.ToString());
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

        private Vector3 KeepInsideArena(Vector3 point)
        {
            if (practiceLevel) return point;
            point.x = Mathf.Clamp(point.x, -ArenaHalfWidth, ArenaHalfWidth);
            point.z = Mathf.Clamp(point.z, -ArenaHalfDepth, ArenaHalfDepth);
            return point;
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
