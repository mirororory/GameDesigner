using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private float lastMoveAmount;
        private WaveArt previewWave;
        private GameObject previewArrow, previewArrowSource;
        internal (Vector3 From, Vector3 To, float HalfWidth)? WorkbenchFlightGuide { get; private set; }
        internal bool WorkbenchPreviewArrow => Presentation.SwordEquipment && Presentation.SwordEquipment.FiresArrow(SelectedMove);
        internal bool TryWorkbenchArrowPose(out Vector3 position, out Quaternion rotation)
        {
            if (previewArrow && previewArrow.activeSelf)
            {
                position = previewArrow.transform.position;
                rotation = previewArrow.transform.rotation;
                return true;
            }
            position = default;
            rotation = Quaternion.identity;
            return false;
        }
        internal void ShowWorkbenchPreviewArrow(bool visible)
        {
            if (!previewArrow) return;
            foreach (var view in previewArrow.GetComponentsInChildren<Renderer>(true)) view.forceRenderingOff = !visible;
        }

        internal bool WorkbenchMeleeOverlap()
        {
            var footprint = SwordGuideFootprint;
            var origin = SwordGuideOrigin;
            if (SelectedMove == SwordMove.Spin)
                return Ground(dummy.position - origin).sqrMagnitude <= footprint.Reach * footprint.Reach;
            var settings = PreviewSettings;
            var forward = Quaternion.AngleAxis(settings.HitYaw, Vector3.up) * fighter.forward;
            Vector3 offset = Ground(dummy.position - origin - settings.HitOffset(fighter.forward));
            return ContainsMeleeTarget(SelectedMove, footprint, forward, offset, out _);
        }
        private readonly WaveArt[] previewImpacts = new WaveArt[2];
        private int previewSide = 1;
        public PreviewGait PreviewGaitMode { get; private set; }
        public void SetPreviewGait(PreviewGait gait)
        {
            PreviewGaitMode = gait;
            BeginPosePreview(IsPosePreview ? PreviewTime : 0f);
        }
        public bool IsPosePreview { get; private set; }
        public bool IsRollPreview { get; private set; }
        public float PreviewTime { get; private set; }
        internal static float RollStandTime(RollSettings roll) => roll.StandTime;
        internal float SpinPreviewStamina => IsSpinActive ? SpinStartingStamina
            : IsCharging && chargeMove == SwordMove.Spin ? Stamina : MaxStamina;

        internal float PosePreviewDuration(SwordMove move, SlashSettings sample)
        {
            if (move == SwordMove.Spin)
                return sample.ChargeSeconds + SpinDuration(sample, SpinPreviewStamina);
            if (UsesFlight(move))
            {
                float range = SwordMoves.Footprint(SwordMove.Wave, sample, SwordPreviewCharge01).Reach;
                if (WorkbenchPreviewArrow)
                    return Mathf.Max(sample.Duration, sample.Windup + range / sample.WaveSpeed);
                float remainingRange = Mathf.Max(0f, range - FighterArt.WaveReleaseTip(sample.ContactPose).z);
                TimedEffect tail = Presentation.Effects.WaveTail;
                return Mathf.Max(sample.Duration, sample.Windup + remainingRange / sample.WaveSpeed
                    + (tail.Enabled ? tail.Duration : 0f));
            }
            return sample.Duration;
        }

        // Sample the same rig as a real cast. Elapsed, cast snapshots and the world clock stay untouched.
        public void BeginPosePreview(float seconds) => BeginPosePreview(seconds, true);

        private void BeginPosePreview(float seconds, bool sampleEffects)
        {
            if (fighter == null) return;
            if (swordButton != null) ClearHeldControls();
            if (IsRollPreview) EndPosePreview();
            CancelJumpHold();
            fighterArt.SetJumpPreparation(0f);
            fighterArt.SetAirFlip(default, false);
            fighterArt.SetGroundRoll(false, 0f, false);
            if (!IsPosePreview) combatAudio?.Stop();
            if (SelectedGun != GunKind.None)
            {
                BeginGunPosePreview(seconds);
                return;
            }
            SlashSettings sample = Settings;
            if (!IsPosePreview) SetCombatWaveVisibility(false);
            IsPosePreview = true;
            PreviewTime = Mathf.Clamp(seconds, 0f, PosePreviewDuration(SelectedMove, sample));
            fighterArt.SetStunned(false);
            fighterArt.SetHitReaction(Vector3.zero, 0f);
            fighterArt.SetDowned(0f);
            float charge = SelectedMove == SwordMove.Spin ? 0f : SwordPreviewCharge01;
            fighterArt.SetCharge(0f, false, charge);
            fighterArt.SetAirborne(false, 0f);
            Vector3 origin = Ground(fighter.position), forward = fighter.forward;
            SwordFootprint footprint = PreviewFootprint;
            fighterArt.SetPosePreviewTravel(PreviewSwordStep(sample, footprint));
            if (SelectedMove == SwordMove.Spin)
            {
                SampleSpinPreview(sample);
            }
            else
            {
                fighterArt.SetSpin(default);
                float poseTime = Mathf.Min(PreviewTime, sample.Duration);
                SamplePreviewGait(sample, poseTime);
                float visualContact = SelectedMove == SwordMove.Wave ? sample.Windup : sample.VisualContact;
                fighterArt.Pose(poseTime, visualContact, sample.Duration - visualContact,
                    PreviewTime <= sample.Duration, 0f, 0f, SelectedMove, sample.PoseOffset, sample);
            }
            if (sampleEffects)
            {
                SampleWavePreview(sample, footprint, charge, origin, forward);
                UpdateSector();
            }
        }

        public void BeginRollPreview(float seconds)
        {
            if (fighter == null) return;
            if (swordButton != null) ClearHeldControls();
            if (!IsRollPreview)
            {
                EndPosePreview();
                CancelJumpHold();
                combatAudio?.Stop();
                SetCombatWaveVisibility(false);
                IsPosePreview = IsRollPreview = true;
            }
            RollSettings roll = MotionSettings.Roll;
            PreviewTime = Mathf.Clamp(seconds, 0f, roll.Duration);
            float phase = PreviewTime / roll.Duration;
            float travel = LimitTravel(Ground(fighter.position), fighter.forward, roll.Distance * RollTravel(phase), false);
            fighterArt.SetPosePreviewTravel(travel, fighterStart.y - fighter.position.y);
            fighterArt.SetGroundRoll(PreviewTime < roll.Duration, roll.PosePhase(PreviewTime), roll.ProtectsAt(PreviewTime));
            fighterArt.SetAirFlip(default, false);
            fighterArt.SetAirborne(false, 0f);
            fighterArt.SetJumpPreparation(0f);
            fighterArt.SetStunned(false);
            fighterArt.SetHitReaction(Vector3.zero, 0f);
            fighterArt.SetDowned(0f);
            fighterArt.SetCharge(0f, false, 0f);
            fighterArt.SetSpin(default);
            fighterArt.SetLocomotion(Vector2.zero, Vector2.zero, 0f);
            fighterArt.Pose(0f, 0f, 0f, false, 0f, 0f, SelectedMove);
            UpdateSector();
        }

        internal void StepRollPreview(int frames)
            => BeginRollPreview((IsRollPreview ? PreviewTime : 0f) + frames * StepSeconds);

        private void RefreshPosePreview(float seconds)
        {
            if (IsRollPreview) BeginRollPreview(seconds);
            else BeginPosePreview(seconds);
        }

        private void SampleWavePreview(SlashSettings sample, SwordFootprint footprint, float charge, Vector3 origin, Vector3 forward)
        {
            WorkbenchFlightGuide = null;
            var weapon=Presentation.SwordEquipment;
            bool arrow=weapon && weapon.FiresArrow(SelectedMove);
            if(previewArrow && (!arrow || previewArrowSource!=weapon.ArrowPrefab))
            { ArenaArtParts.DestroyOwned(previewArrow); previewArrow=null; }
            bool released = UsesFlight(SelectedMove) && PreviewTime >= sample.Windup;
            Vector3 releaseOrigin = released ? SwordGuideOrigin : origin;
            Vector3 muzzle = released ? fighterArt.SampleWaveRelease(releaseOrigin - origin, sample.ContactPose,sample.Score?.SamplePose(sample.Windup)??default) : origin;
            if(arrow)
            {
                if(previewWave) previewWave.gameObject.SetActive(false);
                for(int i=0;i<previewImpacts.Length;i++) ReleasePreviewImpact(i);
                float range=SwordMoves.Footprint(SwordMove.Wave,sample,charge).Reach;
                var shape = weapon.ProjectileCollision;
                bool authored = !string.IsNullOrEmpty(shape.Id) || HasAuthoredTargets || HasAuthoredBlockers;
                if (authored && string.IsNullOrEmpty(shape.Id))
                    shape = new CombatShape { Id = "arrow", Kind = CombatShapeKind.Sphere, Radius = weapon.ArrowHalfWidth };
                var rotation = Quaternion.LookRotation(forward);
                if (released && authored && !shape.Disabled && shape.Validate(out _) &&
                    ClosestFlightShape(shape, muzzle, muzzle + forward * range, rotation, rotation, out var flightHit) != NoGunContact)
                    range *= flightHit.Contact.Fraction;
                if (environment && !authored) range = Mathf.Min(range, environment.Sweep(muzzle, forward, range));
                if (released) WorkbenchFlightGuide = (muzzle, muzzle + forward * range, weapon.ArrowHalfWidth);
                float distanceAlong=(PreviewTime-sample.Windup)*sample.WaveSpeed;
                var originXZ=new Vector3(muzzle.x,origin.y,muzzle.z);
                if(!authored && !MonstersEnabled && SwordWave.ContactInterval(originXZ,forward,range,weapon.ArrowHalfWidth,dummy.position,0,out var entry,out _,out _))
                    range=Mathf.Min(range,entry);
                if(!authored && MonstersEnabled && Encounter!=null) for(int i=0;i<Encounter.Count;i++)
                    if(Encounter[i].Alive && SwordWave.ContactInterval(originXZ,forward,range,weapon.ArrowHalfWidth,Encounter[i].Position,Encounter[i].BodyRadius,out var hit,out _,out _))
                        range=Mathf.Min(range,hit);
                bool visible=released && distanceAlong<range;
                if(visible && !previewArrow)
                { previewArrowSource=weapon.ArrowPrefab; previewArrow=Instantiate(previewArrowSource,transform); }
                if(previewArrow)
                {
                    previewArrow.SetActive(visible);
                    if(visible) previewArrow.transform.SetPositionAndRotation(muzzle+forward*distanceAlong,rotation);
                }
                return;
            }
            float waveRange = footprint.Reach;
            float launchDistance = SwordWave.LaunchDistance(releaseOrigin, muzzle, forward, waveRange);
            if (released) WorkbenchFlightGuide = (muzzle, releaseOrigin + forward * waveRange + Vector3.up * (muzzle.y - releaseOrigin.y), footprint.HalfWidth);
            float distance = (PreviewTime - sample.Windup) * sample.WaveSpeed;
            float tailAge = (distance + launchDistance - waveRange) / sample.WaveSpeed;
            CombatEffectsSettings effects = Presentation.Effects;
            bool showWave = released && (tailAge < 0f ? effects.WaveFlight && !fighterArt.ReplacesEffect(BuiltinWorkbenchEffect.WaveFlight)
                : effects.WaveTail.Enabled && !fighterArt.ReplacesEffect(BuiltinWorkbenchEffect.WaveTail) && tailAge < effects.WaveTail.Duration - .00001f);
            if (showWave && previewWave == null)
            {
                previewWave = ArenaArtParts.Child(transform, "Timeline wave preview").AddComponent<WaveArt>();
                previewWave.Initialize();
            }
            if (previewWave != null)
            {
                previewWave.gameObject.SetActive(showWave);
                if (showWave && tailAge < 0f)
                    SwordWave.SampleFlightArt(previewWave, releaseOrigin, forward, muzzle, launchDistance, distance,
                        waveRange, sample.WaveSpeed, charge, effects);
                else if (showWave)
                    previewWave.SampleTail(releaseOrigin + forward * launchDistance, forward, waveRange - launchDistance,
                        sample.WaveSpeed, charge, tailAge, effects.WaveTail.Duration, effects.WaveTail.Size, effects);
            }
            for (int i = 0; i < previewImpacts.Length; i++)
            {
                bool targetExists = MonstersEnabled ? i < Encounter.Count && Encounter[i].Alive : i == 0;
                if (released && targetExists && effects.WaveImpact.Enabled && !fighterArt.ReplacesEffect(BuiltinWorkbenchEffect.WaveImpact))
                {
                    Vector3 target = MonstersEnabled ? Encounter[i].Position : dummy.position;
                    float bodyRadius = MonstersEnabled ? Encounter[i].BodyRadius : 0f;
                    if (SwordWave.ContactInterval(releaseOrigin, forward, waveRange, footprint.HalfWidth,
                        target, bodyRadius, out float entry, out _, out Vector3 point))
                    {
                        float age = PreviewTime - sample.Windup - Mathf.Max(0f, entry - launchDistance) / sample.WaveSpeed;
                        if (age >= 0f && age < effects.WaveImpact.Duration)
                        {
                            if (previewImpacts[i] == null) previewImpacts[i] = waveEffects.Rent();
                            previewImpacts[i].SampleImpact(SwordWaveEffects.ImpactAnchor(effects.WaveAnchor, point, target),
                                forward, age, charge, effects.WaveImpact.Duration, effects.WaveImpact.Size);
                            continue;
                        }
                    }
                }
                ReleasePreviewImpact(i);
            }
        }

        private void SampleSpinPreview(SlashSettings sample)
        {
            float released = Mathf.Max(0f, PreviewTime - sample.ChargeSeconds);
            bool charging = PreviewTime < sample.ChargeSeconds;
            SpinPoseSample spin = charging ? default : SampleSpinPose(released, sample, SpinPreviewStamina);
            Vector2 walk = PreviewGaitVelocity(false);
            Vector2 rotating = walk * sample.StrikeMobility;
            Vector2 velocity = charging ? walk : spin.Stage == SpinStage.Rotating ? rotating : Vector2.zero;
            float phase = Mathf.Min(PreviewTime, sample.ChargeSeconds) * MotionSettings.GaitCyclesPerSecond(walk)
                + Mathf.Min(released, SpinRotationSeconds(sample, SpinPreviewStamina)) * MotionSettings.GaitCyclesPerSecond(rotating);
            fighterArt.SetLocomotion(velocity, Vector2.zero, phase, runBlend: MotionSettings.RunBlend(velocity));
            fighterArt.SetCharge(charging ? PreviewTime / sample.ChargeSeconds : 0f, charging, 0f);
            fighterArt.SetSpin(spin, PreviewFootprint.Reach, sample.Recovery);
            fighterArt.Pose(released, sample.VisualContact, sample.Duration - sample.VisualContact,
                !charging && spin.Stage != SpinStage.None, 0f, 0f, SelectedMove, sample.PoseOffset, sample);
        }

        private void SamplePreviewGait(SlashSettings sample, float time)
        {
            float start = StrikeBegin(sample), end = StrikeFinish(sample);
            Vector2 sideVelocity = PreviewGaitVelocity(PreviewGaitMode == PreviewGait.SideRun);
            float phase = Mathf.Min(time, start) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.WindupMobility)
                + Mathf.Clamp(time - start, 0f, end - start) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.StrikeMobility)
                + Mathf.Max(0f, time - end) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.RecoveryMobility);
            Vector2 velocity = sideVelocity * MobilityAt(sample, time);
            fighterArt.SetLocomotion(velocity, Vector2.zero, phase, runBlend: MotionSettings.RunBlend(velocity));
        }

        private Vector2 PreviewGaitVelocity(bool run)
        {
            if (PreviewGaitMode == PreviewGait.Standing) return Vector2.zero;
            Vector2 direction = PreviewGaitMode == PreviewGait.Backward ? Vector2.down : Vector2.right * previewSide;
            MovementSettings motion = MotionSettings;
            return direction * motion.DirectionalScale(direction) * (run ? motion.SprintSpeed : motion.WalkSpeed);
        }

        private void ReleasePreviewImpact(int i)
        {
            if (previewImpacts[i] == null) return;
            waveEffects.Release(previewImpacts[i]);
            previewImpacts[i] = null;
        }

        private void SetCombatWaveVisibility(bool visible)
        {
            foreach (SwordWave wave in waves) wave.SetVisible(visible);
            waveEffects.SetResidueVisible(visible);
        }

        public void EndPosePreview()
        {
            if (!IsPosePreview) return;
            EndGunPosePreview();
            IsPosePreview = IsRollPreview = false;
            PreviewTime = 0f;
            if (previewArrow) previewArrow.SetActive(false);
            if (previewWave != null) previewWave.gameObject.SetActive(false);
            for (int i = 0; i < previewImpacts.Length; i++) ReleasePreviewImpact(i);
            SetCombatWaveVisibility(true);
            if (fighterArt == null || dummy == null) return;
            Pose(lastMoveAmount, 0f);
            UpdateSector();
        }

        public bool TestSelectedMove()
        {
            if (fighter == null) return false;
            bool testingSpin = SelectedMove == SwordMove.Spin;
            float spinStamina = SpinPreviewStamina;
            EndPosePreview();
            if (PlayerHealth <= 0) ResetTrial();
            if (IsCasting) EndCast("结束上次试招", interrupted: true);
            ClearCharge();
            ClearBufferedInput();
            ActionState = FighterAction.Free;
            ClearWaves();
            StunRemaining = hurtRemaining = 0f;
            StopMotor();
            currentMovementInput = Vector3.zero;
            if (testingSpin)
                Stamina = spinStamina;
            Paused = false;
            if (!testingSpin && SwordPreviewCharge01 > 0f && BeginCharge())
            {
                AccumulateCharge(chargeSettings.ChargeSeconds * SwordPreviewCharge01);
                return ReleaseCharge(fighter.forward);
            }
            return CastForward();
        }
    }
}
