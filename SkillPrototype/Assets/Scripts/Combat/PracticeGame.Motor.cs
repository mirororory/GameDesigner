using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        internal const float LandingDuration = .14f;
        private float graceLeft, apexTime;
        private bool canCutJump, releasedBuffer, walkedOff;
        private CharacterTuning Tuning => MotionSettings.Character.Configured ? MotionSettings.Character : CharacterTuning.Default;
        private Vector3 motorVelocity;
        private Vector3 worldAcceleration;
        private bool sprintMomentum;
        private float landingRemaining;
        private MovementSettings flight;
        private float legStartHeight, legDuration, firstLegTime;
        private bool usedDoubleJump;
        private Vector3 doubleJumpRollAxis;
        private float secondJumpTakeoffPhase;
        private float jumpHoldTime;
        public bool JumpHoldActive { get; private set; }
        public float JumpCharge01 => JumpHoldActive
            ? Mathf.InverseLerp(MovementSettings.JumpChargeTapSeconds, MotionSettings.JumpChargeSeconds, jumpHoldTime) : 0f;
        private bool JumpAllowed => !Rest.Active && !traversal.Active && Stance == PlayerStance.Standing && fighter != null && PlayerHealth > 0 && !IsPosePreview && !IsCasting && !IsRolling && CanRunWithCharge && !IsStunned;
        public bool CanDoubleJump => IsAirborne && !walkedOff && !usedDoubleJump && JumpAllowed && jumpElapsed <= flight.DoubleJumpWindow + .00001f;

        public MovementSettings MotionSettings
        {
            get => moveSettings.Motion;
            set
            {
                moveSettings.Motion = value.Clamped();
                if (IsRollPreview) BeginRollPreview(PreviewTime);
            }
        }

        public Vector3 WorldVelocity { get; private set; }
        public Vector3 LocalVelocity => fighter == null ? Vector3.zero : fighter.InverseTransformDirection(WorldVelocity);
        public Vector3 LocalAcceleration => fighter == null ? Vector3.zero : fighter.InverseTransformDirection(worldAcceleration);
        public Vector3 DesiredWorldDirection { get; private set; }
        public float GaitPhase { get; private set; }
        public float VerticalVelocity { get; private set; }
        public Vector3 JumpDirection { get; private set; }
        public float AirTime => firstLegTime + jumpElapsed;
        public float TimeToLand => environmentFall ? float.PositiveInfinity : IsAirborne ? Mathf.Max(0f, legDuration - jumpElapsed) : 0f;
        public float JumpProgress01 => IsAirborne ? (legDuration > .0001f ? Mathf.Clamp01(jumpElapsed / legDuration) : 1f) : 0f;
        private float DoubleJumpTurn01 => usedDoubleJump && IsAirborne
            ? Mathf.Clamp01(jumpElapsed / Mathf.Min(.44f, legDuration * .76f)) : 0f;
        private AirFlipPose CurrentAirFlip => new AirFlipPose(DoubleJumpTurn01,
            fighter.InverseTransformDirection(doubleJumpRollAxis));
        public float Landing01 => Mathf.Clamp01(landingRemaining / LandingDuration);
        public float DashFlash01 => Mathf.Clamp01(streakRemaining / StreakDuration);

        public LocomotionState MotorState => IsRolling ? LocomotionState.Roll
            : DashFlash01 > 0f ? LocomotionState.Dash
            : IsAirborne ? (VerticalVelocity > 0f ? LocomotionState.Rise : LocomotionState.Fall)
            : Landing01 > 0f ? LocomotionState.Landing
            : IsSprinting ? LocomotionState.Sprint
            : WorldVelocity.sqrMagnitude > .0025f ? LocomotionState.Walk : LocomotionState.Idle;

        public bool TryJump()
        {
            return TryJump(ReadMovement());
        }

        public bool TryJump(Vector3 movement)
        {
            if (!JumpAllowed) return false;
            if (walkedOff && graceLeft > 0 && IsAirborne)
            {
                StartGroundJump(movement, MotionSettings.JumpApex);
                return true;
            }
            if (IsAirborne)
            {
                if (!CanDoubleJump) return false;
                Vector3 travel = Ground(WorldVelocity);
                if (travel.sqrMagnitude < .09f) travel = Ground(movement);
                if (travel.sqrMagnitude < .01f) travel = fighter.forward;
                doubleJumpRollAxis = Vector3.Cross(Vector3.up, travel.normalized);
                secondJumpTakeoffPhase = JumpProgress01;
                usedDoubleJump = true;
                firstLegTime = jumpElapsed;
                StartJumpLeg(flight.DoubleJumpApex);
                return true;
            }
            StartGroundJump(movement, MotionSettings.JumpApex);
            return true;
        }

        public void PressJump(Vector3 movement)
        {
            if (!JumpAllowed || JumpHoldActive) return;
            releasedBuffer = false;
            if (!IsAirborne && TryVault(movement)) return;
            bool first = !IsAirborne || walkedOff;
            if (RequestJump(movement)) canCutJump = first;
        }

        public void ReleaseJump(Vector3 movement)
        {
            if (jumpBuffer > 0) releasedBuffer = true;
            if (!canCutJump || !IsAirborne || usedDoubleJump || VerticalVelocity <= 0 || environmentFall) return;
            canCutJump = false;
            // Keep position continuous. Change the remaining arc, not the elapsed double-jump window.
            float remaining = Mathf.Min(VerticalVelocity, Mathf.Sqrt(2 * flight.RiseGravity * flight.Character.ShortJump));
            apexTime = jumpElapsed + remaining / flight.RiseGravity;
            flight.JumpApex = JumpHeight + remaining * remaining / (2 * flight.RiseGravity);
            legDuration = apexTime + Mathf.Sqrt(2 * flight.JumpApex / flight.FallGravity);
            VerticalVelocity = remaining;
        }

        public void BeginChargedJump(Vector3 movement)
        {
            if (!JumpAllowed || JumpHoldActive) return;
            if (IsAirborne) return;
            jumpHoldTime = 0f;
            JumpHoldActive = true;
        }

        public void ReleaseChargedJump(Vector3 movement)
        {
            if (!JumpHoldActive) return;
            float height = Mathf.Lerp(MotionSettings.JumpApex, MotionSettings.ChargedJumpApex, JumpCharge01);
            CancelJumpHold();
            if (JumpAllowed && !IsAirborne) StartGroundJump(movement, height);
        }

        private void CancelJumpHold()
        {
            JumpHoldActive = false;
            jumpHoldTime = 0f;
        }

        private void StartGroundJump(Vector3 movement, float height)
        {
            if(environment) environmentBase=fighter.position.y;
            canCutJump = walkedOff = false;
            graceLeft = 0;
            CancelJumpHold();
            usedDoubleJump = false;
            firstLegTime = 0f;
            flight = MotionSettings;
            JumpDirection = Ground(movement).normalized;
            if (JumpDirection.sqrMagnitude < .001f)
                StopPlanarMotor();
            else
            {
                float inherit = Vector3.Dot(motorVelocity, JumpDirection);
                float launchSpeed = DirectionalScale(JumpDirection, flight) * flight.WalkSpeed;
                float inputStrength = Mathf.Clamp01(Ground(movement).magnitude);
                motorVelocity = JumpDirection * Mathf.Max(inherit, launchSpeed * inputStrength * .85f);
                WorldVelocity = motorVelocity;
                worldAcceleration = Vector3.zero;
            }

            IsSprinting = false;
            DesiredWorldDirection = JumpDirection;
            landingRemaining = 0f;
            LaunchFromPlatform(ref height);
            StartJumpLeg(height);
        }

        private void StartJumpLeg(float height)
        {
            if(environmentFall)
            {
                environmentBase=fighter.position.y;
                JumpHeight=0;environmentFall=false;
            }
            legStartHeight = JumpHeight;
            flight.JumpApex = height;
            apexTime = flight.RiseSeconds;
            legDuration = apexTime + Mathf.Sqrt(2f * (legStartHeight + height) / flight.FallGravity);
            jumpElapsed = 0f;
            VerticalVelocity = flight.RiseGravity * flight.RiseSeconds;
            IsAirborne = true;
            Pose(0f, 0f);
        }

        private void AdvanceJump(float dt)
        {
            if(environmentFall) {AdvanceEnvironmentFall(dt);return;}
            float riseTime = apexTime;
            float duration = legDuration;
            jumpElapsed = Mathf.Min(duration, jumpElapsed + dt);
            float timeFromApex = jumpElapsed - riseTime;
            float gravity = timeFromApex < 0f ? flight.RiseGravity : flight.FallGravity;
            JumpHeight = Mathf.Max(0f, legStartHeight + flight.JumpApex - .5f * gravity * timeFromApex * timeFromApex);
            VerticalVelocity = -gravity * timeFromApex;
            if (Reached(jumpElapsed, duration))
            {
                jumpElapsed = duration;
                if(environment)
                {
                    environmentFall=true;
                    environmentY=environmentBase+JumpHeight;
                }
                else
                {
                    IsAirborne = false;
                    JumpHeight = 0f;
                    VerticalVelocity = 0f;
                    landingRemaining = LandingDuration;
                }
            }

            Vector3 position = fighter.position;
            position.y = (environment?environmentBase:fighterStart.y) + JumpHeight;
            if (!environment)
            {
                fighter.position = position;
                return;
            }
            Vector3 reached = MoveOnEnvironment(fighter.position, position - fighter.position, false, "跳跃");
            if (position.y > fighter.position.y && reached.y < position.y - .0001f)
            {
                environmentFall = true;
                environmentY = reached.y;
                VerticalVelocity = 0f;
                JumpHeight = Mathf.Max(0f, reached.y - environmentBase);
            }
            fighter.position = reached;
        }

        private void StopMotor()
        {
            ResetCharacterMotion();
            environmentFall=false;
            if(fighter) environmentBase=fighterStart.y;
            StopPlanarMotor();
            CancelJumpHold();
            firstLegTime = 0f;
            usedDoubleJump = false;
            IsAirborne = false;
            JumpHeight = 0f;
            VerticalVelocity = 0f;
            jumpElapsed = 0f;
            landingRemaining = 0f;
            JumpDirection = Vector3.zero;
            streakRemaining = 0f;
            if (dashStreak != null) dashStreak.enabled = false;
            if (fighter != null)
            {
                Vector3 position = fighter.position;
                position.y = fighterStart.y;
                fighter.position = position;
            }
        }

        private void StopPlanarMotor()
        {
            motorVelocity = Vector3.zero;
            WorldVelocity = Vector3.zero;
            worldAcceleration = Vector3.zero;
            DesiredWorldDirection = Vector3.zero;
            IsSprinting = false;
            sprintMomentum = false;
        }

        private void AdvanceMotor(float dt, Vector3 movement, bool sprint, float actionScale, bool allowSprint)
        {
            if (dt <= 0f)
                return;

            TickStreak(dt);
            MovementSettings tuning = MotionSettings;
            Vector3 input = Vector3.ClampMagnitude(Ground(movement), 1f);
            DesiredWorldDirection = input.normalized;
            Vector3 motorStart = fighter.position;
            Vector3 beforeActive = motorVelocity;
            float startGait = GaitPhase;

            if (!sprint)
                sprintExhausted = false;
            else if (Stamina <= .01f)
                sprintExhausted = true;

            IsSprinting = false;
            if (!IsAirborne && !allowSprint)
            {
                float cap = tuning.WalkSpeed * DirectionalScale(motorVelocity.normalized, tuning);
                motorVelocity = Vector3.ClampMagnitude(motorVelocity, cap);
            }
            bool keepAirSpeed = IsAirborne && sprint && allowSprint && sprintMomentum
                && Vector3.Dot(JumpDirection, DesiredWorldDirection) > .95f;
            // The simulation splits the frame at touchdown before driving the ground span.
            DriveSpans(dt, input, actionScale, sprint && allowSprint && !IsAirborne, IsAirborne, keepAirSpeed, tuning);
            if (!IsAirborne)
                landingRemaining = Mathf.Max(0f, landingRemaining - dt);

            Vector3 push = ApplyGunPush(dt, actionScale > 0f);
            if (push.sqrMagnitude > 0f)
            {
                Vector3 local = fighter.InverseTransformDirection(Ground(fighter.position - motorStart) / dt);
                GaitPhase = Mathf.Repeat(startGait + dt * tuning.GaitCyclesPerSecond(new Vector2(local.x, local.z)), 1f);
            }
            if (SelectedGun != GunKind.None)
            {
                float motionRetain = Mathf.Exp(-dt / .15f);
                gunActiveAcceleration = gunActiveAcceleration * motionRetain
                    + (motorVelocity - beforeActive) * ((1f - motionRetain) / dt);
            }
            WorldVelocity = motorVelocity + push / dt;
        }

        private void DriveSpans(float dt, Vector3 input, float actionScale, bool sprint, bool airborne,
            bool keepAirSpeed, MovementSettings tuning)
        {
            if (actionScale <= 0f)
            {
                motorVelocity = Vector3.zero;
                sprintMomentum = false;
                RecoverStamina(dt);
                return;
            }

            bool hasInput = input.sqrMagnitude > .0001f;
            float scale = actionScale * (hasInput ? DirectionalScale(input.normalized, tuning) : 1f);
            float run = sprint && !sprintExhausted && hasInput ? Mathf.Min(dt, Stamina / SprintDrain) : 0f;
            if (run > 0f)
                Drive(run, input, scale, actionScale, airborne, true, false, tuning);
            if (dt > run)
                Drive(dt - run, input, scale, actionScale, airborne, false, keepAirSpeed, tuning);
        }

        private void Drive(float dt, Vector3 input, float speedScale, float actionScale, bool airborne, bool sprint,
            bool keepAirSpeed, MovementSettings tuning)
        {
            float speed = sprint ? tuning.SprintSpeed : tuning.WalkSpeed;
            if (actionScale < 1f)
                motorVelocity = Vector3.ClampMagnitude(motorVelocity, speed * actionScale);

            Vector3 target = input * (speed * speedScale);
            if (keepAirSpeed && motorVelocity.sqrMagnitude > target.sqrMagnitude)
                target = input.normalized * motorVelocity.magnitude;
            Vector3 displacement;
            if (target.sqrMagnitude < .0001f)
            {
                float brake = Exploring ? Tuning.Stop : sprintMomentum ? tuning.SprintBraking : tuning.WalkBraking;
                displacement = airborne ? motorVelocity * dt : CharacterMotor.Brake(ref motorVelocity, dt, brake, tuning.GroundFriction);
            }
            else
            {
                var profile = tuning.Character;
                float rate = Exploring ? (sprint ? profile.RunAcceleration : profile.WalkAcceleration)
                    : sprint ? tuning.SprintAcceleration : tuning.WalkAcceleration;
                float brake = Exploring ? profile.Stop : sprint || sprintMomentum ? tuning.SprintBraking : tuning.WalkBraking;
                float drag = Exploring ? (sprint ? profile.RunDrag : profile.WalkDrag)
                    : sprint ? profile.CombatRunDrag : profile.CombatWalkDrag;
                float control = airborne ? (Exploring ? profile.Air : tuning.AirControl) : 1;
                if (Exploring && !airborne && supportNormal.y > 0)
                    target *= CharacterMotor.Grade(input, supportNormal);
                displacement = CharacterMotor.Steer(ref motorVelocity, target, rate*control, brake*control, drag*control, dt);
            }

            Vector3 actual = displacement.sqrMagnitude > 0f ? Move(displacement) : Vector3.zero;
            if (actual.x != displacement.x) motorVelocity.x = actual.x / dt;
            if (actual.z != displacement.z) motorVelocity.z = actual.z / dt;

            bool moved = actual.sqrMagnitude > 0f;
            IsSprinting = sprint && moved;
            if (IsSprinting)
            {
                Stamina = Mathf.Max(0f, Stamina - dt * SprintDrain);
                regenWait = RegenDelay;
                if (Stamina < .01f)
                {
                    Stamina = 0f;
                    sprintExhausted = true;
                    IsSprinting = false;
                }
                sprintMomentum = true;
            }
            else
            {
                RecoverStamina(dt);
                if (motorVelocity.sqrMagnitude <= tuning.WalkSpeed * tuning.WalkSpeed)
                    sprintMomentum = false;
            }

            if (!airborne)
            {
                Vector3 local = fighter.InverseTransformDirection(actual / dt);
                GaitPhase = Mathf.Repeat(GaitPhase + dt * tuning.GaitCyclesPerSecond(new Vector2(local.x, local.z)), 1f);
            }
        }

        private float DirectionalScale(Vector3 worldDirection, MovementSettings tuning)
        {
            if (Exploring) return 1;
            Vector3 local = fighter.InverseTransformDirection(worldDirection);
            return tuning.DirectionalScale(new Vector2(local.x, local.z));
        }

        private void AdvanceSwordStep(float distance, Vector3 direction, float dt)
        {
            float limit = LimitSwordStep(Ground(fighter.position), direction, distance, out int obstacle, ActiveMove.ToString());
            if (limit != 0f)
                WorldVelocity += Move(direction * limit) / dt;
            if (Mathf.Abs(distance - limit) > .000001f)
            {
                swordStepBlocked = true;
                swordStepBody = obstacle;
                if (obstacle != NoSwordStepBody)
                    swordStepBodyDepth = SwordObstacleDepth(obstacle, castOrigin, direction);
            }
        }
    }
}
