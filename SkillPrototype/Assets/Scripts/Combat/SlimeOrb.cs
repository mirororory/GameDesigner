using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class SlimeOrb
    {
        private const float Height = 0.52f;

        private readonly SlimeOrbArt art;
        private readonly Vector3 origin;
        private readonly Vector3 forward;
        private readonly float range;
        private readonly float speed, radius, impactDuration, splashSize;
        private readonly int damage;
        private readonly PracticeEnvironment environment;
        private readonly float flightHeight;
        private readonly CombatShape collision;
        private readonly string sourceId;
        private float delay;
        private float distance;
        private float impactAge;

        public bool IsFlying { get; private set; } = true;

        public SlimeOrb(Transform parent, SlimeShot shot, SlimeTuning tuning, TimedEffect splash,
            PracticeEnvironment environment = null)
        {
            origin = shot.Origin;
            forward = shot.Forward;
            range = shot.Range;
            speed = Mathf.Max(.15f, tuning.Speed);
            radius = tuning.ProjectileRadius;
            damage = shot.Damage > 0 ? shot.Damage : tuning.Damage;
            impactDuration = splash.Enabled ? Mathf.Max(.02f, splash.Duration) : 0f;
            splashSize = splash.Size;
            delay = shot.DelayInSlice;
            this.environment = environment;
            sourceId = shot.SourceId;
            collision = shot.Collision;
            flightHeight = Height + (environment ? shot.GroundHeight : 0f);
            art = new GameObject("Slime goo orb").AddComponent<SlimeOrbArt>();
            art.transform.SetParent(parent, false);
            art.Build(shot.ProjectilePrefab);
            art.Track(origin, forward, 0f);
        }

        public bool Tick(float dt, Vector3 playerStart, Vector3 playerEnd, List<SlimeImpact> impacts,
            System.Action<CombatCue, Vector3> sound, PracticeGame game = null)
        {
            if (!IsFlying)
                return AdvanceImpact(dt);

            float start = Mathf.Min(dt, delay);
            delay = 0f;
            float flight = Mathf.Min(dt - start, (range - distance) / speed);
            Vector3 from = PositionAt(distance);
            Vector3 to = PositionAt(distance + flight * speed);
            Vector3 travel = to - from;
            float length = travel.magnitude;
            bool obstruction = false;
            bool touched;
            if (game && (game.UsesEnemyShapeCollision || !string.IsNullOrEmpty(collision.Id)))
            {
                var shape = string.IsNullOrEmpty(collision.Id)
                    ? new CombatShape { Id = "slime-orb", Kind = CombatShapeKind.Sphere, Radius = radius } : collision;
                touched = false;
                if (!shape.Disabled && shape.Validate(out _) &&
                    game.QueryEnemyAttack(shape, from, to, Quaternion.LookRotation(forward),
                        Vector3.Lerp(playerStart, playerEnd, start / dt), Vector3.Lerp(playerStart, playerEnd, (start + flight) / dt),
                        LevelCollisionChannel.Projectile, start, flight, out string hurtbox, out string blocker, out var contact))
                {
                    flight *= contact.Fraction;
                    obstruction = blocker != null;
                    touched = !obstruction;
                    impacts.Add(new SlimeImpact(start + flight, damage, from + forward * (flight * speed - .25f),
                        sourceId, "Spit", shape.Id, hurtbox, blocker, contact));
                }
            }
            else
            {
                if (environment && length > .0001f && Physics.SphereCast(from, radius, travel / length,
                    out RaycastHit hit, length, environment.ObstacleLayers, QueryTriggerInteraction.Ignore))
                {
                    obstruction = true;
                    flight *= hit.distance / length;
                    to = PositionAt(distance + flight * speed);
                }
                Vector3 playerFrom = Vector3.Lerp(playerStart, playerEnd, start / dt);
                Vector3 playerTo = Vector3.Lerp(playerStart, playerEnd, (start + flight) / dt);
                // Sweep in the falling orb's frame of reference as it settles out of the mouth.
                playerFrom.y += Height - from.y;
                playerTo.y += Height - to.y;
                touched = SlimeMotion.SweptContact(from, to, playerFrom, playerTo,
                    radius + SlimeMotion.FighterRadius, Height + radius, out float fraction);
                if (touched)
                {
                    flight *= fraction;
                    impacts.Add(new SlimeImpact(start + flight, damage, from + forward * (flight * speed - .25f)));
                }
            }
            distance = Mathf.Min(range, distance + speed * flight);
            art.Track(PositionAt(distance), forward, distance / speed);
            if (!touched && !obstruction && distance + 0.00001f < range)
                return true;

            IsFlying = false;
            if (impactDuration > 0f) art.Impact(impactDuration, splashSize);
            sound?.Invoke(CombatCue.GooImpact, PositionAt(distance));
            return impactDuration > 0f && AdvanceImpact(dt - start - flight);
        }

        private Vector3 PositionAt(float travelled)
        {
            Vector3 position = origin + forward * travelled;
            position.y = Mathf.Lerp(origin.y, flightHeight, travelled / .85f);
            return position;
        }

        private bool AdvanceImpact(float dt)
        {
            impactAge += dt;
            art.TickImpact(dt);
            return impactAge < impactDuration;
        }

        public void Dispose()
        {
            if (art == null)
                return;

            art.gameObject.SetActive(false);
            Object.Destroy(art.gameObject);
        }
    }
}
