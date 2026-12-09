using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private float lastMoveAmount;
        private WaveArt previewWave;
        private readonly WaveArt[] previewImpacts = new WaveArt[2];
        public PreviewGait PreviewGaitMode { get; private set; }
        public void SetPreviewGait(PreviewGait gait)
        {
            PreviewGaitMode = gait;
            BeginPosePreview(IsPosePreview ? PreviewTime : 0f);
        }
        public bool IsPosePreview { get; private set; }
        public bool IsRollPreview { get; private set; }
        public float PreviewTime { get; private set; }
        internal static float RollStandTime(RollSettings roll) => roll.Duration * FighterArt.RollStandPhase;
        internal float SpinPreviewStamina => IsSpinActive ? SpinStartingStamina
            : IsCharging && chargeMove == SwordMove.Spin ? Stamina : MaxStamina;

        internal float PosePreviewDuration(SwordMove move, SlashSettings sample)
        {
            if (move == SwordMove.Spin)
                return sample.ChargeSeconds + SpinDuration(sample, SpinPreviewStamina);
            if (move == SwordMove.Wave)
            {
                float range = SwordMoves.Footprint(move, sample, SwordPreviewCharge01).Reach;
                float remainingRange = Mathf.Max(0f, range - FighterArt.WaveReleaseReach);
                return Mathf.Max(sample.Duration, sample.Windup + remainingRange / sample.WaveSpeed + WaveArt.TailDuration);
            }
            return sample.Duration;
        }

        // Sample the same rig as a real cast. Elapsed, cast snapshots and the world clock stay untouched.
        public void BeginPosePreview(float seconds)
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
                    PreviewTime <= sample.Duration, 0f, 0f, SelectedMove, sample.PoseOffset);
            }
            SampleWavePreview(sample, footprint, charge, origin, forward);
            UpdateSector();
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
            fighterArt.SetGroundRoll(PreviewTime < roll.Duration, phase, roll.ProtectsAt(PreviewTime));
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
            bool released = SelectedMove == SwordMove.Wave && PreviewTime >= sample.Windup;
            Vector3 releaseOrigin = released ? SwordGuideOrigin : origin;
            Vector3 muzzle = released ? fighterArt.SampleWaveRelease(releaseOrigin - origin) : origin;
            float waveRange = footprint.Reach;
            float launchDistance = SwordWave.LaunchDistance(releaseOrigin, muzzle, forward, waveRange);
            float distance = (PreviewTime - sample.Windup) * sample.WaveSpeed;
            float tailAge = (distance + launchDistance - waveRange) / sample.WaveSpeed;
            bool showWave = released && tailAge < WaveArt.TailDuration - .00001f;
            if (showWave && previewWave == null)
            {
                previewWave = new GameObject("Timeline wave preview").AddComponent<WaveArt>();
                previewWave.transform.SetParent(transform, false);
                previewWave.Initialize();
            }
            if (previewWave != null)
            {
                previewWave.gameObject.SetActive(showWave);
                if (showWave && tailAge < 0f)
                    SwordWave.SampleFlightArt(previewWave, releaseOrigin, forward, muzzle, launchDistance, distance,
                        waveRange, sample.WaveSpeed, charge);
                else if (showWave)
                    previewWave.SampleTail(releaseOrigin + forward * launchDistance, forward, waveRange - launchDistance,
                        sample.WaveSpeed, charge, tailAge);
            }
            for (int i = 0; i < previewImpacts.Length; i++)
            {
                bool targetExists = MonstersEnabled ? i < Encounter.Count && Encounter[i].Alive : i == 0;
                if (released && targetExists)
                {
                    Vector3 target = MonstersEnabled ? Encounter[i].Position : dummy.position;
                    float bodyRadius = MonstersEnabled ? Encounter[i].BodyRadius : 0f;
                    if (SwordWave.ContactInterval(releaseOrigin, forward, waveRange, footprint.HalfWidth,
                        target, bodyRadius, out float entry, out _, out Vector3 point))
                    {
                        float age = PreviewTime - sample.Windup - Mathf.Max(0f, entry - launchDistance) / sample.WaveSpeed;
                        if (age >= 0f && age < WaveArt.ImpactDuration)
                        {
                            if (previewImpacts[i] == null) previewImpacts[i] = waveEffects.Rent();
                            previewImpacts[i].SampleImpact(point, forward, age, charge);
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
            Vector2 walk = PreviewGaitMode == PreviewGait.Standing
                ? Vector2.zero : Vector2.right * (MotionSettings.SideSpeed * MotionSettings.WalkSpeed);
            Vector2 rotating = walk * sample.StrikeMobility;
            Vector2 velocity = charging ? walk : spin.Stage == SpinStage.Rotating ? rotating : Vector2.zero;
            float phase = Mathf.Min(PreviewTime, sample.ChargeSeconds) * MotionSettings.GaitCyclesPerSecond(walk)
                + Mathf.Min(released, SpinRotationSeconds(sample, SpinPreviewStamina)) * MotionSettings.GaitCyclesPerSecond(rotating);
            fighterArt.SetLocomotion(velocity, Vector2.zero, phase, runBlend: MotionSettings.RunBlend(velocity));
            fighterArt.SetCharge(charging ? PreviewTime / sample.ChargeSeconds : 0f, charging, 0f);
            fighterArt.SetSpin(spin, PreviewFootprint.Reach, sample.Recovery);
            fighterArt.Pose(released, sample.VisualContact, sample.Duration - sample.VisualContact,
                !charging && spin.Stage != SpinStage.None, 0f, 0f, SelectedMove);
        }

        private void SamplePreviewGait(SlashSettings sample, float time)
        {
            bool run = PreviewGaitMode == PreviewGait.SideRun;
            float speed = PreviewGaitMode == PreviewGait.Standing ? 0f :
                MotionSettings.SideSpeed * (run ? MotionSettings.SprintSpeed : MotionSettings.WalkSpeed);
            float start = StrikeBegin(sample), end = StrikeFinish(sample);
            Vector2 sideVelocity = Vector2.right * speed;
            float phase = Mathf.Min(time, start) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.WindupMobility)
                + Mathf.Clamp(time - start, 0f, end - start) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.StrikeMobility)
                + Mathf.Max(0f, time - end) * MotionSettings.GaitCyclesPerSecond(sideVelocity * sample.RecoveryMobility);
            Vector2 velocity = sideVelocity * MobilityAt(sample, time);
            fighterArt.SetLocomotion(velocity, Vector2.zero, phase, runBlend: MotionSettings.RunBlend(velocity));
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
            if (IsCasting) EndCast("结束上次试招");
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
