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
        Stagger,
        Guard,
        Patrol,
        Retreat
    }

    public sealed partial class SlimeAgent
    {
        internal PracticeEnvironment Environment;
        internal delegate void MovementContact(string source, string action, LevelCollisionHit hit, bool penetration,
            Vector3 origin, Vector3 planned, Vector3 actual);
        internal MovementContact EnvironmentContact;
        private const float LungeMaxFootHeight = 0.48f;

        private readonly SlimeArt art;
        private readonly DummyArt scarecrow;
        private double trackTime;
        public RangeTarget Target => authoredSpawn?.Target ?? default;
        public bool IsRangeTarget => Target.Life > 0;
        private readonly Transform root;
        private readonly System.Func<CombatPresentation> presentation;
        private readonly LevelElement? authoredSpawn;
        internal SlimeTuning Tuning => Archetype && Archetype.Tuning != null ? Archetype.Tuning : presentation().SlimeFor(Kind);
        private readonly SlashSettings? attack;
        private float AttackRecovery => attack?.Recovery ?? Tuning.Recovery;
        private int AttackDamage => attack?.Damage ?? Tuning.Damage;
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
        public EnemyArchetype Archetype { get; }
        public string DisplayName => IsRangeTarget ? authoredSpawn.Value.Label : Archetype ? Archetype.Label : Kind == SlimeKind.Hopper ? "冲撞怪" : "吐球怪";
        public SlimePhase Phase { get; private set; }
        public int Health { get; private set; }
        public int MaxHealth => IsRangeTarget ? Target.Life : Mathf.Max(1, Tuning.Health);
        public bool Alive => InWorkbenchGroup && Health > 0;
        internal bool InWorkbenchGroup { get; private set; } = true;
        public CombatBody CollisionBody => authoredSpawn.HasValue ? authoredSpawn.Value.ConfiguredActorCollision
            : Archetype ? Archetype.Collision : default;
        public float BodyRadius => CollisionBody.Enabled ? CollisionBody.Radius : Tuning.BodyRadius;
        private float BodyHeight => CollisionBody.Enabled ? CollisionBody.Height : Mathf.Max(1f, BodyRadius * 2f);
        public float DetectionRange => Tuning.DetectionRange;
        public float AttackTriggerRange => Tuning.AttackRange;
        internal Transform VisualRoot => root;
        internal Transform CollisionAnchor(string key) => IsRangeTarget ? root : art.CollisionAnchor(key);
        public Vector3 Position => root.position;
        public Vector3 HealthAnchor => root.position + Vector3.up * (2.05f * (Archetype ? Archetype.VisualScale : 1f) + HopHeight);
        public float HopHeight { get; private set; }
        public float PhaseProgress => holdingGraphState ? 1f : Mathf.Clamp01(phaseElapsed / phaseDuration);
        public Vector3 AttackForward { get; private set; } = Vector3.forward;
        public float AttackLength { get; private set; }

        internal SlimeAgent(Transform parent, int index, SlimeKind kind, System.Func<CombatPresentation> presentation,
            LevelElement? authoredSpawn = null)
        {
            Id = index;
            Archetype = authoredSpawn?.Enemy;
            Kind = Archetype ? Archetype.Kind : kind;
            attack = Archetype ? Archetype.EffectiveAttack?.Settings : null;
            this.presentation = presentation;
            this.authoredSpawn = authoredSpawn;
            if (IsRangeTarget)
            {
                scarecrow = new GameObject(DisplayName).AddComponent<DummyArt>();
                root = scarecrow.transform;
                root.SetParent(parent, false);
                scarecrow.Build(true);
                return;
            }
            art = new GameObject(DisplayName).AddComponent<SlimeArt>();
            root = art.transform;
            root.SetParent(parent, false);
            art.Build(Kind, Archetype);
        }

        internal void Reset(Vector3 playerPosition)
        {
            castingDemo=false;
            SpawnGeneration++;
            if (IsRangeTarget)
            {
                Health = MaxHealth;
                trackTime = 0;
                root.position = authoredSpawn.Value.Position;
                root.gameObject.SetActive(InWorkbenchGroup);
                Enter(SlimePhase.Idle, float.MaxValue);
                scarecrow.ResetPose();
                return;
            }
            bool hopper = Kind == SlimeKind.Hopper;
            Vector3 offset = hopper ? new Vector3(-2.80f, 0f, 2.55f) : new Vector3(2.75f, 0f, 4.98f);
            if (playerPosition.z > (hopper ? 4.0f : 1.5f))
                offset.z = -offset.z;
            if ((playerPosition.x > 4.25f && !hopper) || (playerPosition.x < -4.25f && hopper))
                offset.x = -offset.x;
            root.position = authoredSpawn?.Position ?? SlimeMotion.ClampBody(playerPosition + offset);
            RecoverEnvironmentOverlap();
            Vector3 towardPlayer = SlimeMotion.Ground(playerPosition - root.position);
            AttackForward = towardPlayer.normalized;
            if (authoredSpawn.HasValue) root.rotation = Quaternion.Euler(0f, authoredSpawn.Value.Rotation.y, 0f);
            else Face(AttackForward);
            AttackLength = 0f;
            Health = MaxHealth;
            HopHeight = 0f;
            knockbackDuration = knockbackElapsed = wallPressure = 0f;
            lungeContacted = false;
            Enter(SlimePhase.Idle, Tuning.InitialWait);
            ResetPatrol();
            ResetGraphState(playerPosition);
            art.ResetPose();
            Present(0f);
        }

        internal int HealSkillTarget(int amount)
        {
            if (Alive && amount > 0) Health = Mathf.Min(MaxHealth, Health + amount);
            return Health;
        }

        internal bool Hurt(int damage, Vector3 knockback, HitFeedback feedback)
        {
            if (!Alive || damage <= 0)
                return false;

            if (IsRangeTarget)
            {
                Health = Mathf.Max(0, Health - Target.DamageAfterDefense(damage));
                scarecrow.Strike(Vector3.back * .12f);
                if (Health == 0)
                {
                    Enter(SlimePhase.Dead, Target.Respawn);
                    root.gameObject.SetActive(false);
                }
                return true;
            }
            knockback = SlimeMotion.Ground(knockback);
            float incomingDistance = knockback.magnitude;
            if (feedback != null) knockback = feedback.AdjustPush(knockback);
            float distance = knockback.magnitude;
            Health = Mathf.Max(0, Health - damage);
            float staggerScale = feedback?.StunMultiplier ?? 1f;
            if (incomingDistance > .0001f && (distance > .0001f || Alive && staggerScale > 0f))
            {
                float weight = Mathf.InverseLerp(.35f, 1.5f, distance > .0001f ? distance : incomingDistance);
                knockbackStart = root.position;
                knockbackTravel = knockback;
                knockbackStartHeight = HopHeight;
                knockbackDuration = Mathf.Lerp(.23f, .35f, weight);
                knockbackElapsed = wallPressure = 0f;
                float stagger = knockbackDuration * staggerScale;
                if (!Alive || stagger > 0f) AttackLength = 0f;
                art.Hit(knockback.normalized, distance > .0001f ? Mathf.Lerp(.66f, 1f, weight) : 0f,
                    feedback?.FlashAmount ?? 1f);
                if (Alive && stagger > 0f) EnterHardInterrupt(SlimePhase.Stagger, stagger);
            }
            else if (Alive)
                art.Hit(flashAmount: feedback?.FlashAmount ?? 1f);

            if (!Alive)
            {
                if (knockbackElapsed >= knockbackDuration) HopHeight = 0f;
                EnterHardInterrupt(SlimePhase.Dead, Tuning.Respawn);
                art.Defeat(knockbackElapsed < knockbackDuration);
            }
            Present(0f);
            return true;
        }

        bool castingDemo;
        internal void PlaceWorkbenchCaster(Vector3 anchor,Vector3 player)
        {
            castingDemo=true;
            root.position=anchor;
            HopHeight=0;
            Face(player-anchor);
            Enter(SlimePhase.Idle,float.MaxValue);
            Present(0);
        }

        internal void BeginWorkbenchRush(Vector3 player, Vector3 forward)
        {
            // Start just inside contact so the real swept collision is sampled on the next slice.
            root.position = player + forward * (BodyRadius + SlimeMotion.FighterRadius - .01f);
            attackOrigin = root.position;
            AttackForward = -forward;
            AttackLength = 1.8f;
            HopHeight = 0f;
            knockbackDuration = knockbackElapsed = wallPressure = 0f;
            lungeContacted = false;
            Face(AttackForward);
            Enter(SlimePhase.Lunge, AttackLength / Mathf.Max(.15f, Tuning.Speed));
        }

        internal void SetWorkbenchIncluded(bool included)
        {
            InWorkbenchGroup = included;
            root.gameObject.SetActive(included && (!IsRangeTarget || Health > 0));
        }

        internal void Tick(float dt, Vector3 playerStart, Vector3 playerEnd,
            List<SlimeImpact> impacts, List<SlimeShot> launches, PracticeGame game = null)
        {
            if(castingDemo && Alive && Phase==SlimePhase.Idle)
            {
                Face(playerEnd-root.position);
                Present(dt);
                return;
            }
            if (IsRangeTarget)
            {
                if (!Alive)
                {
                    phaseElapsed += dt;
                    if (phaseElapsed >= phaseDuration) Reset(playerEnd);
                    return;
                }
                trackTime += dt;
                if (Target.Travel > 0)
                {
                    float offset = Mathf.PingPong((float)(trackTime * Target.Speed) + Target.Travel, 2 * Target.Travel) - Target.Travel;
                    root.position = authoredSpawn.Value.Position + Vector3.right * offset;
                }
                scarecrow.Tick(dt);
                return;
            }
            if (dt > 0f) ReactToBehaviorSignals(playerStart, launches);
            for (float advanced = 0f; advanced < dt;)
            {
                float untilTransition = phaseDuration - phaseElapsed;
                float span = Mathf.Min(dt - advanced, untilTransition);
                float next = advanced + span;
                Vector3 playerFrom = Vector3.Lerp(playerStart, playerEnd, advanced / dt);
                Vector3 playerTo = Vector3.Lerp(playerStart, playerEnd, next / dt);
                phaseElapsed += span;
                if (GraphOwnsPhase()) logicStateElapsed += span;
                bool knockbackActive = knockbackElapsed < knockbackDuration;
                bool knockbackOnly = knockbackActive && (Phase == SlimePhase.Stagger || Phase == SlimePhase.Dead);
                if (knockbackOnly)
                    AdvanceKnockback(span);
                else if (!holdingGraphState && Phase is SlimePhase.Approach or SlimePhase.Patrol or SlimePhase.Retreat)
                {
                    Vector3 destination = Vector3.Lerp(motionStart, motionEnd, Mathf.SmoothStep(0f, 1f, PhaseProgress));
                    root.position = authoredSpawn.HasValue ? WalkTo(root.position, destination, true) : destination;
                    HopHeight = HopArc(PhaseProgress, Tuning.HopHeight);
                }
                else if (!holdingGraphState && Phase == SlimePhase.Lunge)
                {
                    AdvanceLunge(advanced, span, playerFrom, playerTo, impacts, game);
                }
                if (knockbackActive && !knockbackOnly) SlideWhileActing(span);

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
            Vector3 allowed = WalkTo(root.position, desired, true);
            root.position = allowed;
            wallPressure = Mathf.Clamp01((desired - allowed).magnitude / .22f);
            // An interrupted hop lands from its current height, even if the hit pins it against a wall.
            HopHeight = knockbackStartHeight * remaining * remaining;
        }

        private void SlideWhileActing(float dt)
        {
            float before = 1f - knockbackElapsed / knockbackDuration;
            knockbackElapsed = Mathf.Min(knockbackDuration, knockbackElapsed + dt);
            float after = 1f - knockbackElapsed / knockbackDuration;
            Vector3 displacement = knockbackTravel * (before * before * before - after * after * after);
            Vector3 old = root.position;
            root.position = WalkTo(old, old + displacement, true);
            Vector3 applied = root.position - old;
            motionStart = WalkTo(motionStart, motionStart + applied);
            motionEnd = WalkTo(motionEnd, motionEnd + applied);
            attackOrigin = WalkTo(attackOrigin, attackOrigin + applied);
            if (Phase == SlimePhase.Telegraph || Phase == SlimePhase.Lunge)
                AttackLength = Travel(attackOrigin, AttackForward, AttackLength, Kind == SlimeKind.Hopper);
            wallPressure = Mathf.Clamp01((displacement - applied).magnitude / .22f);
        }

        private void AdvanceLunge(float timeOffset, float dt, Vector3 playerFrom, Vector3 playerTo,
            List<SlimeImpact> impacts, PracticeGame game)
        {
            Vector3 from = root.position;
            float hopBefore = HopHeight;
            Vector3 destination = attackOrigin + AttackForward * (AttackLength * PhaseProgress);
            root.position = authoredSpawn.HasValue ? WalkTo(from, destination, true) : destination;
            HopHeight = HopArc(PhaseProgress, 0.20f);
            if (lungeContacted) return;
            if (game && (game.UsesEnemyShapeCollision || attack?.Score?.UseAttackShapes == true))
            {
                AdvanceLungeShapes(game, from + Vector3.up * hopBefore, root.position + Vector3.up * HopHeight,
                    playerFrom, playerTo, timeOffset, dt, impacts);
                return;
            }
            if (lungeContacted || !SlimeMotion.SweptContact(from, root.position, playerFrom, playerTo,
                    BodyRadius + SlimeMotion.FighterRadius, LungeMaxFootHeight, out float at))
                return;

            lungeContacted = true;
            Vector3 hit = Vector3.Lerp(from, root.position, at);
            impacts.Add(new SlimeImpact(timeOffset + dt * at, AttackDamage, hit - AttackForward * 0.25f));
        }

        private void AdvanceLungeShapes(PracticeGame game, Vector3 from, Vector3 to, Vector3 playerFrom, Vector3 playerTo,
            float timeOffset, float dt, List<SlimeImpact> impacts)
        {
            var score = attack?.Score;
            if (score?.UseAttackShapes != true)
            {
                var body = new CombatShape { Id = "lunge-body", Kind = CombatShapeKind.Sphere, Radius = BodyRadius,
                    Center = Vector3.up * (BodyRadius + .015f) };
                if (TryLungeShape(body, from, to, playerFrom, playerTo, timeOffset, dt, game, out var impact))
                {
                    lungeContacted = true;
                    impacts.Add(impact);
                }
                return;
            }
            if (!score.RowEnabled(2) || score.Hits == null) return;
            SlimeImpact first = default;
            float begin = phaseElapsed - dt + attack.Value.Windup;
            foreach (var window in score.Hits)
            {
                if (window == null || !window.Enabled || window.AttackShapes == null) continue;
                float start = Mathf.Max(begin, window.From(attack.Value));
                float end = Mathf.Min(begin + dt, window.Until(attack.Value));
                if (end < start) continue;
                float a = Mathf.InverseLerp(begin, begin + dt, start), b = Mathf.InverseLerp(begin, begin + dt, end);
                foreach (var shape in window.AttackShapes)
                {
                    if (!TryLungeShape(shape, Vector3.Lerp(from, to, a), Vector3.Lerp(from, to, b),
                        Vector3.Lerp(playerFrom, playerTo, a), Vector3.Lerp(playerFrom, playerTo, b),
                        timeOffset + (start - begin), end - start, game, out var hit)) continue;
                    if (first.Attack == null || hit.Time < first.Time) first = hit;
                }
            }
            if (first.Attack != null)
            {
                lungeContacted = true;
                impacts.Add(first);
            }
        }

        private bool TryLungeShape(CombatShape shape, Vector3 from, Vector3 to, Vector3 playerFrom, Vector3 playerTo,
            float timeOffset, float dt, PracticeGame game, out SlimeImpact impact)
        {
            impact = default;
            if (shape.Disabled || !shape.Validate(out _)) return false;
            if (!game.QueryEnemyAttack(shape, from, to, root.rotation, playerFrom, playerTo, LevelCollisionChannel.Melee, timeOffset, dt,
                out string hurtbox, out string blocker, out var contact)) return false;
            Vector3 source = Vector3.Lerp(from, to, contact.Fraction) - AttackForward * .25f;
            impact = new SlimeImpact(timeOffset + dt * contact.Fraction, AttackDamage, source,
                SpawnId, "Lunge", shape.Id, hurtbox, blocker, contact);
            return true;
        }

        private void Transition(Vector3 target, float timeOffset, List<SlimeShot> launches)
        {
            HopHeight = 0f;
            if (TransitionGraph(target, timeOffset, launches))
                return;
            switch (Phase)
            {
                case SlimePhase.Dead:
                    if (authoredSpawn.HasValue) Enter(SlimePhase.Dead, 1f);
                    else Reset(target);
                    break;
                case SlimePhase.Telegraph:
                    EndBehaviorTask("完成");
                    if (Kind == SlimeKind.Hopper)
                    {
                        lungeContacted = false;
                        Enter(SlimePhase.Lunge, Mathf.Max(0.11f, AttackLength / Mathf.Max(.15f, Tuning.Speed)));
                    }
                    else
                    {
                        LaunchOrb(timeOffset, launches);
                        Enter(SlimePhase.Recover, AttackRecovery);
                    }
                    break;
                case SlimePhase.Lunge:
                    Enter(SlimePhase.Recover, AttackRecovery);
                    break;
                case SlimePhase.Stagger:
                    ResetGraphState(target);
                    if (logicGraph == null) Plan(target);
                    break;
                default:
                    Plan(target);
                    break;
            }
        }

        private void Plan(Vector3 target)
        {
            Vector3 offset = SlimeMotion.Ground(target - root.position);
            float distance = offset.magnitude;
            SlimeTuning tuning = Tuning;
            if (logicGraph != null && !GraphOwnsPhase())
            {
                ResetGraphState(target);
                return;
            }
            if (RunBehaviorGraph(target, distance)) return;
            if (distance > tuning.DetectionRange)
            {
                Enter(SlimePhase.Idle, .16f);
                return;
            }
            Vector3 forward = distance > 0.0001f ? offset / distance : root.forward;
            float triggerRange = tuning.AttackRange;
            if (distance > triggerRange && TryApproach(forward, distance)) return;

            BeginTelegraph(forward, distance);
        }

        private bool TryApproach(Vector3 forward, float distance, float duration = 0f)
        {
            SlimeTuning tuning = Tuning;
            float hopLength = Mathf.Min(tuning.HopDistance, Mathf.Max(0f, distance - tuning.AttackRange + 0.42f));
            motionStart = root.position;
            motionEnd = WalkTo(motionStart, motionStart + forward * hopLength);
            if ((motionEnd - motionStart).sqrMagnitude <= 0.015f) return false;
            Face(motionEnd - motionStart);
            Enter(SlimePhase.Approach, duration > 0f ? duration : tuning.HopDuration);
            return true;
        }

        private void BeginTelegraph(Vector3 forward, float distance, float duration = 0f)
        {
            bool hopper = Kind == SlimeKind.Hopper;
            SlimeTuning tuning = Tuning;
            attackOrigin = root.position;
            AttackForward = forward;
            float desiredLength = hopper
                ? Mathf.Clamp(distance + 1.12f, Mathf.Min(1.8f, tuning.Reach), tuning.Reach)
                : Mathf.Clamp(distance + 1.4f, 1.2f, tuning.Reach);
            AttackLength = Travel(attackOrigin, forward, desiredLength, hopper);
            Face(forward);
            Enter(SlimePhase.Telegraph, duration > 0f ? duration : attack?.Windup ?? tuning.Telegraph);
        }

        private void LaunchOrb(float timeOffset, List<SlimeShot> launches)
        {
            Vector3 muzzle = art.MouthPosition;
            float travelled = Mathf.Clamp(Vector3.Dot(muzzle - attackOrigin, AttackForward), 0f, AttackLength);
            Vector3 launch = attackOrigin + AttackForward * travelled;
            launch.y = muzzle.y;
            launches.Add(new SlimeShot(launch, AttackForward, AttackLength - travelled, timeOffset, attackOrigin.y, Tuning,
                Archetype ? Archetype.EffectiveProjectile : null, AttackDamage, SpawnId,
                Archetype ? Archetype.ProjectileCollision : default));
        }

        private void Enter(SlimePhase phase, float duration)
        {
            Phase = phase;
            holdingGraphState = false;
            phaseElapsed = 0f;
            phaseDuration = Mathf.Max(.025f, duration);
        }

        private float Travel(Vector3 start, Vector3 direction, float length, bool hopper)
        {
            if (!authoredSpawn.HasValue) return SlimeMotion.TravelInsideArena(start, direction, length, hopper);
            return hopper ? SlimeMotion.Ground(WalkTo(start, start + direction * length, straight: true) - start).magnitude : length;
        }

        internal void RecoverEnvironmentOverlap()
        {
            if (!Environment || !authoredSpawn.HasValue) return;
            Vector3 origin = root.position;
            root.position = Environment.ResolveOverlap(origin, BodyRadius, BodyHeight, out var contact);
            if (contact.BlockerId != null)
                EnvironmentContact?.Invoke(authoredSpawn.Value.Id, "出生校正", contact, true, origin, Vector3.zero, root.position - origin);
        }

        private Vector3 WalkTo(Vector3 start, Vector3 destination, bool moving = false, bool straight = false)
        {
            if (!authoredSpawn.HasValue) return SlimeMotion.ClampBody(destination);
            if (!Environment) return destination;
            Vector3 delta = SlimeMotion.Ground(destination - start);
            bool slide = !straight && (!moving || Phase != SlimePhase.Lunge);
            Vector3 feet = Environment.MoveCapsule(start, delta, BodyRadius, BodyHeight, true, true, slide, out var contact);
            if (moving && contact.BlockerId != null)
                EnvironmentContact?.Invoke(authoredSpawn.Value.Id, Phase.ToString(), contact, false, start, delta, feet - start);
            return feet;
        }

        private void Face(Vector3 forward)
        {
            if (forward.sqrMagnitude > 0.0001f)
                root.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        private void Present(float dt)
        {
            if(Environment&&Environment.GroundForCapsule(root.position,BodyRadius,out var ground))
            {
                var position=root.position;position.y=ground.point.y;root.position=position;
            }
            float reaction = knockbackDuration > 0f ? Mathf.Clamp01(knockbackElapsed / knockbackDuration) : 1f;
            art.Pose(Phase, PhaseProgress, HopHeight, AttackForward, dt, reaction, wallPressure);
            float halfWidth = Kind == SlimeKind.Hopper ? BodyRadius + SlimeMotion.FighterRadius
                : Tuning.ProjectileRadius + SlimeMotion.FighterRadius;
            art.SetTelegraph(attackOrigin, AttackForward, AttackLength, halfWidth,
                Phase == SlimePhase.Telegraph && presentation().Effects.EnemyWarning);
        }

        internal static float HopArc(float progress, float peak)
        {
            return 4f * peak * progress * (1f - progress);
        }
    }
}
