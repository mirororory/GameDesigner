using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private PracticeEnvironment environment;
        private float environmentBase, environmentY;
        private bool environmentFall;
        private Vector3 environmentAimPoint;
        public CombatBody PlayerCollisionBody => practiceLevel ? practiceLevel.Spawn.ConfiguredActorCollision : default;

        private void PlayerCapsule(out float radius, out float height)
        {
            CombatBody body = PlayerCollisionBody;
            radius = body.Enabled ? body.Radius : environment.PlayerRadius;
            height = body.Enabled ? body.Height : environment.PlayerHeight;
        }

        public void SetEnvironment(PracticeEnvironment value)
        {
            environment = value;
            if (fighter == null) return;
            fighterArt.Environment = value;
            Encounter?.SetEnvironment(value, practiceLevel);
            ConfigureEnemyMovementTrace();
            if (value && Encounter != null)
                for (int i = 0; i < Encounter.Count; i++) Encounter[i].RecoverEnvironmentOverlap();
            RecoverPlayerOverlap();
        }

        private void ConfigureEnemyMovementTrace()
        {
            if (Encounter == null) return;
            for (int i = 0; i < Encounter.Count; i++)
                Encounter[i].EnvironmentContact = RecordMovement;
        }

        private void RecordMovement(string source, string action, LevelCollisionHit contact, bool penetration,
            Vector3 origin, Vector3 planned, Vector3 actual)
        {
            if (contact.BlockerId == null) return;
            RecordCollision(action, source, null, null, null, contact.BlockerId, contact.Point, Elapsed,
                contact.Fraction, CastCount, penetration ? CombatContactOutcome.Penetration : CombatContactOutcome.MovementBlocked,
                movementOrigin: origin, plannedMovement: planned, actualMovement: actual);
        }

        private void RecoverPlayerOverlap()
        {
            if (environment)
            {
                PlayerCapsule(out float radius, out float height);
                Vector3 origin = fighter.position;
                fighter.position = environment.ResolveOverlap(origin, radius, height, out var contact);
                RecordMovement("玩家", "出生校正", contact, true, origin, Vector3.zero, fighter.position - origin);
            }
            environmentBase = fighter.position.y;
        }

        private Vector3 MoveOnEnvironment(Vector3 position, Vector3 delta, bool slide, string action = null)
        {
            PlayerCapsule(out float radius, out float height);
            Vector3 candidate = environment.MoveCapsule(position, delta, radius, height, !IsAirborne, false, slide, out var contact);
            if (action != null) RecordMovement("玩家", action, contact, false, position, delta, candidate - position);
            return candidate;
        }

        private void SettleOnEnvironment(float dt)
        {
            if (!environment || IsPosePreview) return;
            Vector3 position = fighter.position;
            PlayerCapsule(out float radius, out _);
            bool grounded = environment.GroundForCapsule(position, radius, out var surface);
            if (IsAirborne && !environmentFall)
            {
                if (VerticalVelocity <= 0 && grounded && position.y <= surface.point.y + .02f)
                { LandOnEnvironment(surface.point.y); return; }
                if (!IsAirborne) return;
            }
            if (IsAirborne) return;
            if (grounded && Mathf.Abs(position.y - surface.point.y) <= environment.StepHeight + .02f)
            {
                position.y = surface.point.y; fighter.position = position; environmentBase = position.y;
                return;
            }
            environmentFall = true; environmentY = position.y; VerticalVelocity = 0;
            flight = MotionSettings; usedDoubleJump = false; IsAirborne = true; jumpElapsed = 0; firstLegTime = 0;
        }
        private void AdvanceEnvironmentFall(float dt)
        {
            float gravity = MotionSettings.FallGravity;
            environmentY += VerticalVelocity * dt - .5f * gravity * dt * dt;
            VerticalVelocity -= gravity * dt;
            jumpElapsed += dt; JumpHeight = Mathf.Max(0, environmentY - environmentBase);
            Vector3 position = MoveOnEnvironment(fighter.position, Vector3.up * (environmentY - fighter.position.y), false, "下落");
            fighter.position = position;
            PlayerCapsule(out float radius, out _);
            if (environment.GroundForCapsule(position, radius, out var surface) && position.y <= surface.point.y + .035f)
                LandOnEnvironment(surface.point.y);
            else if (environmentY < fighterStart.y - 25f) ResetTrial();
        }
        private void LandOnEnvironment(float y)
        {
            Vector3 position = fighter.position; position.y = y; fighter.position = position;
            environmentBase = y; environmentFall = false; IsAirborne = false;
            JumpHeight = 0; VerticalVelocity = 0; landingRemaining = LandingDuration;
        }
    }
}
