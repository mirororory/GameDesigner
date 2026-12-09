using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum SlimeKind
    {
        Hopper,
        Spitter
    }

    public enum SlimePhase
    {
        Idle,
        Approach,
        Telegraph,
        Lunge,
        Recover,
        Dead,
        Stagger
    }

    public sealed class SlimeAgent
    {
        private const float HopperAttackRange = 2.70f;
        private const float SpitterAttackRange = 5.45f;
        private const float HopperTelegraphSeconds = 0.62f;
        private const float SpitterTelegraphSeconds = 0.84f;
        private const float LungeSpeed = 14f;
        private const float LungeMaxLength = 3.8f;
        private const float LungeMaxFootHeight = 0.48f;
        private const int LungeDamage = 18;

        private readonly SlimeArt art;
        private readonly Transform root;
        private float phaseElapsed;
        private float phaseDuration;
        private bool lungeContacted;
        private Vector3 motionStart;
        private Vector3 motionEnd;
        private Vector3 attackOrigin;
        private Vector3 knockbackStart;
        private Vector3 knockbackTravel;
        private float knockbackDuration, knockbackElapsed, knockbackStartHeight, wallPressure;

        public int Id { get; }
        public SlimeKind Kind { get; }
        public SlimePhase Phase { get; private set; }
        public int Health { get; private set; }
        public int MaxHealth => Kind == SlimeKind.Hopper ? 90 : 75;
        public bool Alive => Health > 0;
        public float BodyRadius => Kind == SlimeKind.Hopper ? 0.62f : 0.69f;
        public Vector3 Position => root.position;
        public Vector3 HealthAnchor => root.position + Vector3.up * (2.05f + HopHeight);
        public float HopHeight { get; private set; }
        public float PhaseProgress => Mathf.Clamp01(phaseElapsed / phaseDuration);
        public Vector3 AttackForward { get; private set; } = Vector3.forward;
        public float AttackLength { get; private set; }

        internal SlimeAgent(Transform parent, int index, SlimeKind kind)
        {
            Id = index;
            Kind = kind;
            art = new GameObject(kind == SlimeKind.Hopper ? "Hopper slime" : "Spitter slime").AddComponent<SlimeArt>();
            root = art.transform;
            root.SetParent(parent, false);
            art.Build(kind);
        }

        internal void Reset(Vector3 playerPosition)
        {
            bool hopper = Kind == SlimeKind.Hopper;
            Vector3 offset = hopper ? new Vector3(-2.80f, 0f, 2.55f) : new Vector3(2.75f, 0f, 4.98f);
            if (playerPosition.z > (hopper ? 4.0f : 1.5f))
                offset.z = -offset.z;
            if ((playerPosition.x > 4.25f && !hopper) || (playerPosition.x < -4.25f && hopper))
                offset.x = -offset.x;
            root.position = SlimeMotion.ClampBody(playerPosition + offset);
            Vector3 towardPlayer = SlimeMotion.Ground(playerPosition - root.position);
            AttackForward = towardPlayer.normalized;
            Face(AttackForward);
            AttackLength = 0f;
            Health = MaxHealth;
            HopHeight = 0f;
            knockbackDuration = knockbackElapsed = wallPressure = 0f;
            lungeContacted = false;
            Enter(SlimePhase.Idle, hopper ? 0.37f : 0.80f);
            art.ResetPose();
            Present(0f);
        }

        internal bool Hurt(int damage, Vector3 knockback)
        {
            if (!Alive || damage <= 0)
                return false;

            knockback = SlimeMotion.Ground(knockback);
            float distance = knockback.magnitude;
            Health = Mathf.Max(0, Health - damage);
            if (distance > .0001f)
            {
                float weight = Mathf.InverseLerp(.35f, 1.5f, distance);
                knockbackStart = root.position;
                knockbackTravel = knockback;
                knockbackStartHeight = HopHeight;
                knockbackDuration = Mathf.Lerp(.23f, .35f, weight);
                knockbackElapsed = wallPressure = 0f;
                AttackLength = 0f;
                art.Hit(knockback / distance, Mathf.Lerp(.66f, 1f, weight));
                if (Alive) Enter(SlimePhase.Stagger, knockbackDuration);
            }
            else if (Alive)
                art.Hit();

            if (!Alive)
            {
                if (knockbackElapsed >= knockbackDuration) HopHeight = 0f;
                Enter(SlimePhase.Dead, Kind == SlimeKind.Hopper ? 4.2f : 5.2f);
                art.Defeat(knockbackElapsed < knockbackDuration);
            }
            Present(0f);
            return true;
        }

        internal void Tick(float dt, Vector3 playerStart, Vector3 playerEnd,
            List<SlimeImpact> impacts, List<SlimeShot> launches)
        {
            for (float advanced = 0f; advanced < dt;)
            {
                float untilTransition = phaseDuration - phaseElapsed;
                float span = Mathf.Min(dt - advanced, untilTransition);
                float next = advanced + span;
                Vector3 playerFrom = Vector3.Lerp(playerStart, playerEnd, advanced / dt);
                Vector3 playerTo = Vector3.Lerp(playerStart, playerEnd, next / dt);
                phaseElapsed += span;
                if (knockbackElapsed < knockbackDuration)
                    AdvanceKnockback(span);
                else if (Phase == SlimePhase.Approach)
                {
                    root.position = Vector3.Lerp(motionStart, motionEnd, Mathf.SmoothStep(0f, 1f, PhaseProgress));
                    HopHeight = HopArc(PhaseProgress, Kind == SlimeKind.Hopper ? 0.57f : 0.33f);
                }
                else if (Phase == SlimePhase.Lunge)
                {
                    AdvanceLunge(advanced, span, playerFrom, playerTo, impacts);
                }

                if (span >= untilTransition)
                    Transition(playerTo, next, launches);
                advanced = next;
            }
            Present(dt);
        }

        private void AdvanceKnockback(float dt)
        {
            knockbackElapsed = Mathf.Min(knockbackDuration, knockbackElapsed + dt);
            float remaining = 1f - knockbackElapsed / knockbackDuration;
            Vector3 desired = knockbackStart + knockbackTravel * (1f - remaining * remaining * remaining);
            Vector3 allowed = SlimeMotion.ClampBody(desired);
            root.position = allowed;
            wallPressure = Mathf.Clamp01((desired - allowed).magnitude / .22f);
            // An interrupted hop lands from its current height, even if the hit pins it against a wall.
            HopHeight = knockbackStartHeight * remaining * remaining;
        }

        private void AdvanceLunge(float timeOffset, float dt, Vector3 playerFrom, Vector3 playerTo,
            List<SlimeImpact> impacts)
        {
            Vector3 from = root.position;
            root.position = attackOrigin + AttackForward * (AttackLength * PhaseProgress);
            HopHeight = HopArc(PhaseProgress, 0.20f);
            if (lungeContacted || !SlimeMotion.SweptContact(from, root.position, playerFrom, playerTo,
                    BodyRadius + SlimeMotion.FighterRadius, LungeMaxFootHeight, out float at))
                return;

            lungeContacted = true;
            Vector3 hit = Vector3.Lerp(from, root.position, at);
            impacts.Add(new SlimeImpact(timeOffset + dt * at, LungeDamage, hit - AttackForward * 0.25f));
        }

        private void Transition(Vector3 target, float timeOffset, List<SlimeShot> launches)
        {
            HopHeight = 0f;
            switch (Phase)
            {
                case SlimePhase.Dead:
                    Reset(target);
                    break;
                case SlimePhase.Telegraph:
                    if (Kind == SlimeKind.Hopper)
                    {
                        lungeContacted = false;
                        Enter(SlimePhase.Lunge, Mathf.Max(0.11f, AttackLength / LungeSpeed));
                    }
                    else
                    {
                        Vector3 muzzle = art.MouthPosition;
                        float travelled = Mathf.Clamp(Vector3.Dot(muzzle - attackOrigin, AttackForward), 0f, AttackLength);
                        Vector3 launch = attackOrigin + AttackForward * travelled;
                        launch.y = muzzle.y;
                        launches.Add(new SlimeShot(launch, AttackForward, AttackLength - travelled, timeOffset));
                        Enter(SlimePhase.Recover, 1.08f);
                    }
                    break;
                case SlimePhase.Lunge:
                    Enter(SlimePhase.Recover, 0.79f);
                    break;
                default:
                    Plan(target);
                    break;
            }
        }

        private void Plan(Vector3 target)
        {
            bool hopper = Kind == SlimeKind.Hopper;
            Vector3 offset = SlimeMotion.Ground(target - root.position);
            float distance = offset.magnitude;
            Vector3 forward = distance > 0.0001f ? offset / distance : root.forward;
            float triggerRange = hopper ? HopperAttackRange : SpitterAttackRange;
            if (distance > triggerRange)
            {
                float hopLength = Mathf.Min(hopper ? 1.46f : 1.10f, distance - triggerRange + 0.42f);
                motionStart = root.position;
                motionEnd = SlimeMotion.ClampBody(motionStart + forward * hopLength);
                if ((motionEnd - motionStart).sqrMagnitude > 0.015f)
                {
                    Face(motionEnd - motionStart);
                    Enter(SlimePhase.Approach, hopper ? 0.47f : 0.56f);
                    return;
                }
            }

            attackOrigin = root.position;
            AttackForward = forward;
            float desiredLength = hopper
                ? Mathf.Clamp(distance + 1.12f, 1.8f, LungeMaxLength)
                : Mathf.Clamp(distance + 1.4f, 1.2f, SlimeOrb.MaxRange);
            AttackLength = SlimeMotion.TravelInsideArena(attackOrigin, forward, desiredLength, hopper);
            Face(forward);
            Enter(SlimePhase.Telegraph, hopper ? HopperTelegraphSeconds : SpitterTelegraphSeconds);
        }

        private void Enter(SlimePhase phase, float duration)
        {
            Phase = phase;
            phaseElapsed = 0f;
            phaseDuration = duration;
        }

        private void Face(Vector3 forward)
        {
            if (forward.sqrMagnitude > 0.0001f)
                root.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        private void Present(float dt)
        {
            float reaction = knockbackDuration > 0f ? Mathf.Clamp01(knockbackElapsed / knockbackDuration) : 1f;
            art.Pose(Phase, PhaseProgress, HopHeight, AttackForward, dt, reaction, wallPressure);
            float halfWidth = Kind == SlimeKind.Hopper ? BodyRadius + SlimeMotion.FighterRadius
                : SlimeOrb.Radius + SlimeMotion.FighterRadius;
            art.SetTelegraph(attackOrigin, AttackForward, AttackLength, halfWidth, Phase == SlimePhase.Telegraph);
        }

        private static float HopArc(float progress, float peak)
        {
            return 4f * peak * progress * (1f - progress);
        }
    }
}
