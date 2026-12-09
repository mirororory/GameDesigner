using UnityEngine;

namespace BladeLab
{
    internal readonly struct GunSequenceSeed
    {
        public readonly GunHandlingState Handling;
        public readonly float GaitPhase;
        public readonly Vector3 DummyPosition, AimPoint;

        public GunSequenceSeed(GunHandlingState handling, float gaitPhase, Vector3 dummyPosition, Vector3 aimPoint)
        {
            Handling = handling;
            GaitPhase = gaitPhase;
            DummyPosition = dummyPosition;
            AimPoint = aimPoint;
        }
    }

    public sealed partial class PracticeGame
    {
        private GunSequence liveGunSequence;
        private Vector3 liveGunTarget;
        private float liveGunCursor, liveGunElapsed;
        public bool IsGunTrialActive => liveGunSequence != null;
        internal GunSequenceSeed CaptureGunSequenceSeed()
        {
            Vector3 trainingPoint = MonstersEnabled ? Ground(fighter.position + fighter.forward * 6f) : Ground(dummy.position);
            return new GunSequenceSeed(CurrentGunHandling, GaitPhase, trainingPoint, gunHasAimPoint ? gunAimPoint : trainingPoint);
        }

        internal void PrepareGunSequence(GunKind gun, Vector3 start, Quaternion facing, Vector3 target,
            Vector3 movement, GunPreviewOptions options, GunSequenceSeed seed, bool liveTrial)
        {
            SetMonstersEnabled(false);
            SelectGun(gun);
            if (liveTrial)
            {
                ClearCharge();
                ClearBufferedInput();
                ClearWaves();
                foreach (GunProjectile shot in gunProjectiles) RecycleGunView(shot);
                gunProjectiles.Clear();
                gunShotCount = 0;
                ActionState = FighterAction.Free;
                StunRemaining = hurtRemaining = 0f;
                ResetMobility();
                currentMovementInput = Vector3.zero;
            }
            else ResetTrial();
            fighter.SetPositionAndRotation(Ground(start), facing);
            dummy.position = seed.DummyPosition;
            GaitPhase = seed.GaitPhase;
            fighterArt.ResetGunFootwork();
            RestoreGunSequenceState(seed.Handling, options.StartAmmo);
            SetGunAimInput(target, options.Aim);
            int startingHealth = Health;
            float startingRefill = dummyRefillRemaining;
            // Begin the take in stride; the real trial and the isolated inspection character pre-roll identically.
            if (movement.sqrMagnitude > .01f)
            {
                bool run = options.Gait == GunPreviewGait.SideRun;
                float speed = (run ? MotionSettings.SprintSpeed : MotionSettings.WalkSpeed) *
                    DirectionalScale(movement, MotionSettings) * (options.Aim ? GunAimMoveScale : 1f);
                var local = fighter.InverseTransformDirection(movement * speed);
                float frequency = MotionSettings.GaitCyclesPerSecond(new Vector2(local.x, local.z));
                float warmup = Mathf.Min(.5f, .5f / Mathf.Max(.1f, frequency));
                for (float remaining = warmup; remaining > .000001f;)
                {
                    float step = Mathf.Min(1f / 120f, remaining);
                    SimulateGunInput(step, target, false, false, movement, run, options.Aim);
                    remaining -= step;
                }
                Vector3 correction = Ground(start) - fighter.position;
                fighterArt.TranslateGunFootContacts(correction);
                fighter.position = Ground(start);
            }
            Health = startingHealth;
            dummyRefillRemaining = startingRefill;
            // The warm-up only establishes the stride. Shot one uses the captured recoil reserve and sway clock.
            var warm = CurrentGunHandling;
            var initial = seed.Handling;
            initial.BaseYaw = warm.BaseYaw;
            initial.AimWeight = warm.AimWeight;
            RestoreGunSequenceState(initial, options.StartAmmo);
            SetGunAimInput(target, options.Aim);
            Pose(lastMoveAmount, 0f);
        }

        public bool TestGunPreviewSegment()
        {
            if (SelectedGun == GunKind.None || MonstersEnabled || !IsPosePreview) return false;
            var sequence = new GunSequence(GunPreviewOptions, SelectedGunSettings, SelectedGun);
            var seed = GunPreviewSeed;
            Vector3 start = GunPreviewStartPosition;
            Quaternion facing = GunPreviewStartRotation;
            Vector3 target = GunPreviewTarget;
            EndPosePreview();
            sequence.Prepare(this, start, facing, target, seed, true);
            liveGunSequence = sequence;
            liveGunTarget = target;
            liveGunCursor = -1f;
            liveGunElapsed = 0f;
            Paused = false;
            sequence.PlayTo(this, target, ref liveGunCursor, 0f);
            return true;
        }

        internal void AdvanceGunTrial(float dt)
        {
            if (liveGunSequence == null) return;
            liveGunElapsed += Mathf.Max(0f, dt);
            liveGunSequence.PlayTo(this, liveGunTarget, ref liveGunCursor, liveGunElapsed);
            if (liveGunCursor >= liveGunSequence.Duration) CancelGunTrial();
        }

        private void CancelGunTrial()
        {
            if (liveGunSequence == null) return;
            liveGunSequence = null;
            SetGunAimInput(liveGunTarget, false);
        }

        private bool UpdateGunTrial()
        {
            if (!IsGunTrialActive) return false;
            bool clickedField = Input.GetMouseButtonDown(0) && !(PointerOverHud?.Invoke(Input.mousePosition) ?? false);
            if (IsPosePreview || ReadMovement().sqrMagnitude > .01f || clickedField || Input.GetMouseButtonDown(1)
                || Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.E)
                || Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.Space))
            {
                CancelGunTrial();
                return false;
            }
            if (!Paused) AdvanceGunTrial(Time.unscaledDeltaTime * Speed);
            else if (Input.GetKeyDown(KeyCode.Period)) AdvanceGunTrial(StepSeconds);
            return true;
        }
    }
}
