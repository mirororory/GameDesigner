using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private RollSettings activeRoll;
        private Vector3 rollDirection;
        private float rollElapsed;
        private const float RollAbortSeconds = .12f;
        private float abortPoseRemaining, abortPosePhase;

        public bool IsRolling => ActionState == FighterAction.Rolling;
        public float RollElapsed => IsRolling ? rollElapsed : 0f;
        public RollSettings CurrentRoll => IsRolling ? activeRoll : MotionSettings.Roll;
        public bool RollInvulnerable => IsRolling && activeRoll.ProtectsAt(rollElapsed);
        public int RollAvoidedHits { get; private set; }
        private bool CanStartRoll => !Rest.Active && Stance == PlayerStance.Standing && fighter != null && !IsAirborne && PlayerHealth > 0 && !IsStunned
            && !IsRolling && !IsSpinActive && ActionState != FighterAction.Windup;
        internal bool CanTestRoll => CanStartRoll && Stamina >= MotionSettings.Roll.StaminaCost;

        public bool TryRoll(Vector3 movement)
        {
            if (Vaulting || IsPosePreview || !CanStartRoll)
                return false;
            RollSettings settings = MotionSettings.Roll;
            if (Stamina < settings.StaminaCost)
            {
                AddEvent($"翻滚需要 {settings.StaminaCost:0} 耐力");
                return false;
            }

            CancelSpell();
            if (IsCasting) EndCast("翻滚取消后摇", interrupted: true);
            if (IsCharging) ClearCharge();
            ClearBufferedInput();
            CancelGunTrial();
            StopGunPush();
            StopPlanarMotor();
            landingRemaining = 0f;
            rollDirection = Ground(movement).sqrMagnitude > .001f ? Ground(movement).normalized : fighter.forward;
            Face(rollDirection);
            activeRoll = settings;
            rollElapsed = 0f;
            abortPoseRemaining = 0f;
            Stamina -= settings.StaminaCost;
            regenWait = RegenDelay;
            ActionState = FighterAction.Rolling;
            AddEvent("翻滚起手");
            Pose(0f, 0f);
            return true;
        }

        internal bool TestRoll()
        {
            if (!CanTestRoll) return false;
            EndPosePreview();
            if (!TryRoll(ReadMovement())) return false;
            Paused = false;
            return true;
        }

        private void AdvanceRollMotion(float dt)
        {
            TickStreak(dt);
            DesiredWorldDirection = rollDirection;
            float from = rollElapsed / activeRoll.Duration;
            float to = Mathf.Min(1f, (rollElapsed + dt) / activeRoll.Duration);
            float distance = activeRoll.Distance * (RollTravel(to) - RollTravel(from));
            // The arena and the practice dummy stop travel. A slime's attack is resolved by the swept encounter.
            distance = LimitTravel(Ground(fighter.position), rollDirection, distance, false, out _, "翻滚");
            Vector3 delta = rollDirection * distance;
            fighter.position = environment ? MoveOnEnvironment(fighter.position, delta, false) : fighter.position + delta;
            WorldVelocity = rollDirection * (distance / dt);
        }

        private static float RollTravel(float t)
        {
            float left = 1f - t;
            return Mathf.Lerp(Mathf.SmoothStep(0f, 1f, t), 1f - left * left * left, .5f);
        }

        private void EndRoll(bool interrupted = false)
        {
            if (IsRolling)
            {
                if (interrupted)
                {
                    abortPosePhase = rollElapsed / activeRoll.Duration;
                    abortPoseRemaining = RollAbortSeconds;
                }
                StopPlanarMotor();
                ActionState = FighterAction.Free;
            }
            if (!interrupted) abortPoseRemaining = 0f;
            rollElapsed = 0f;
        }

        private void SyncRollPose()
        {
            float blend = Mathf.SmoothStep(0f, 1f, abortPoseRemaining / RollAbortSeconds);
            float upright = abortPosePhase < .455f ? .12f : .79f;
            float phase = IsRolling ? activeRoll.PosePhase(rollElapsed) : Mathf.Lerp(upright, abortPosePhase, blend);
            fighterArt.SetGroundRoll(IsRolling, phase, RollInvulnerable, blend);
        }
    }
}
