using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        public const float MaxStamina = 100f;
        public const float ArenaHalfWidth = 8.5f;
        public const float ArenaHalfDepth = 7.5f;
        public const float DashCost = 25f;
        private const float SprintDrain = 24f;
        private const float RegenRate = 20f;
        private const float RegenDelay = .6f;
        internal const float StreakDuration = .18f;
        private float regenWait;
        private bool sprintExhausted;
        private LineRenderer dashStreak;
        private Material dashMaterial;
        private float streakRemaining;

        public float Stamina { get; private set; }
        public bool IsSprinting { get; private set; }
        public float LastDashDistance { get; private set; }
        public float BestDashDistance { get; private set; }
        public float DashRange
        {
            get => moveSettings.DashRange;
            set => moveSettings.DashRange = SlashSettings.ClampFinite(value, 1f, 6f, 3f);
        }

        private void ResetMobility()
        {
            StopMotor();
            EndRoll();
            Stamina = MaxStamina;
            LastDashDistance = 0f;
            GaitPhase = 0f;
            sprintExhausted = false;
            regenWait = 0f;
        }

        public bool TryDashTo(Vector3 destination)
        {
            if (Rest.Active || Vaulting || Stance != PlayerStance.Standing || fighter == null || PlayerHealth == 0 || Paused || IsPosePreview || ActionState != FighterAction.Free)
                return false;
            if (Stamina < DashCost)
            {
                AddEvent("瞬移需要 25 耐力");
                return false;
            }

            Vector3 start = Ground(fighter.position);
            Vector3 offset = Vector3.ClampMagnitude(Ground(destination) - start, DashRange);
            Vector3 dir = offset.normalized;
            float distance = LimitTravel(start, dir, offset.magnitude, false, out _, "瞬移");
            if (!(distance >= .05f)) return false;

            CancelJumpHold();
            Vector3 previous = fighter.position;
            fighter.position = environment ? MoveOnEnvironment(previous, dir * distance, false) : previous + dir * distance;
            if (SelectedGun == GunKind.None) Face(dir);
            StopPlanarMotor();
            Stamina -= DashCost;
            regenWait = RegenDelay;
            LastDashDistance = distance;
            BestDashDistance = Mathf.Max(BestDashDistance, distance);
            DrawDash(previous, fighter.position);
            AddEvent($"瞬移 {distance:F2} m · 最远 {BestDashDistance:F2} m");
            return true;
        }

        private float LimitTravel(Vector3 start, Vector3 direction, float distance, bool stopAtSlimes)
            => LimitTravel(start, direction, distance, stopAtSlimes, out _);

        private float LimitTravel(Vector3 start, Vector3 direction, float distance, bool stopAtSlimes, out int obstacle,
            string environmentAction = null)
        {
            obstacle = NoSwordStepBody;
            Vector3 offset = direction * distance;
            Vector3 end = KeepInsideArena(start + offset);
            // Clip the straight segment at the first boundary along the intended direction.
            float fraction = 1f;
            if (Mathf.Abs(offset.x) > .0001f) fraction = Mathf.Min(fraction, (end.x - start.x) / offset.x);
            if (Mathf.Abs(offset.z) > .0001f) fraction = Mathf.Min(fraction, (end.z - start.z) / offset.z);
            distance *= Mathf.Clamp01(fraction);
            if (environment)
            {
                Vector3 feet = fighter.position;
                Vector3 limit = MoveOnEnvironment(feet, direction * distance, false, environmentAction);
                distance = Mathf.Clamp(Vector3.Dot(limit - feet, direction), 0f, distance);
            }

            if (stopAtSlimes && workbenchObstacle != null && workbenchObstacle.gameObject.activeSelf)
            {
                float limit = LimitAtBody(start, direction, distance, workbenchObstacle.position, .38f + SlimeMotion.FighterRadius);
                if (limit < distance) obstacle = WorkbenchSwordStepBody;
                distance = limit;
            }

            if (!MonstersEnabled)
            {
                float limit = LimitAtBody(start, direction, distance, dummy.position, DummyClearance);
                if (limit < distance) obstacle = DummySwordStepBody;
                return limit;
            }
            if (stopAtSlimes)
            {
                CombatBody body = PlayerCollisionBody;
                float radius = body.Enabled ? body.Radius : SlimeMotion.FighterRadius;
                for (int i = 0; i < Encounter.Count; i++)
                {
                    SlimeAgent slime = Encounter[i];
                    if (!slime.Alive) continue;
                    float limit = LimitAtBody(start, direction, distance, slime.Position,
                        slime.BodyRadius + radius);
                    if (limit >= distance) continue;
                    distance = limit;
                    obstacle = i;
                }
            }
            return distance;
        }

        private static float LimitAtBody(Vector3 start, Vector3 direction, float distance, Vector3 center, float radius)
        {
            Vector3 toBody = Ground(center) - start;
            float projected = Vector3.Dot(toBody, direction);
            float perpendicularSq = Mathf.Max(0f, toBody.sqrMagnitude - projected * projected);
            float radiusSq = radius * radius;
            if (projected <= 0f || perpendicularSq >= radiusSq)
                return distance;

            float entry = projected - Mathf.Sqrt(radiusSq - perpendicularSq);
            return Mathf.Min(distance, Mathf.Max(0f, entry));
        }

        private void RecoverStamina(float seconds)
        {
            if (IsSpinActive || IsCharging && chargeMove == SwordMove.Spin)
                return;
            float wait = Mathf.Min(regenWait, Mathf.Max(0f, seconds));
            regenWait -= wait;
            Stamina = Mathf.Min(MaxStamina, Stamina + Mathf.Max(0f, seconds - wait) * RegenRate);
        }

        private void DrawDash(Vector3 start, Vector3 end)
        {
            if (dashStreak == null)
            {
                dashStreak = ArenaArtParts.Child(transform, "Dash trail").AddComponent<LineRenderer>();
                dashMaterial = new Material(Resources.Load<Shader>("PracticeSector"));
                dashStreak.sharedMaterial = dashMaterial;
                dashStreak.shadowCastingMode = ShadowCastingMode.Off;
                dashStreak.receiveShadows = false;
                dashStreak.positionCount = 2;
                dashStreak.useWorldSpace = true;
                dashStreak.numCapVertices = 2;
            }
            dashStreak.SetPosition(0, start + Vector3.up * .55f);
            dashStreak.SetPosition(1, end + Vector3.up * .55f);
            streakRemaining = StreakDuration;
            dashStreak.enabled = true;
            TickStreak(0f);
        }

        private void TickStreak(float dt)
        {
            if (streakRemaining <= 0f) return;
            streakRemaining = Mathf.Max(0f, streakRemaining - dt);
            float fade = streakRemaining / StreakDuration;
            dashStreak.startWidth = .03f * fade;
            dashStreak.endWidth = .18f * fade;
            dashMaterial.color = new Color(.52f, .97f, 1f, .75f * fade);
            dashStreak.enabled = streakRemaining > 0f;
        }
    }
}
