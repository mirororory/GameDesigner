using UnityEngine;

namespace BladeLab
{
    // ArcHeight is the extra midpoint lift above the line from the muzzle to the far endpoint.
    public readonly struct GunTrajectory
    {
        public readonly float EndHeight;
        private const float ProjectileRadius = .055f;
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly float Range;
        private readonly float arcHeight;

        public GunTrajectory(Vector3 origin, Vector3 direction, float range, float arcHeight,float endHeight=.10f)
        {
            Origin = origin;
            Direction = direction;
            Range = range;
            this.arcHeight = arcHeight;
            EndHeight=endHeight;
        }

        public Vector3 Position(float distance)
        {
            Vector3 point = Origin + Direction * distance;
            point.y = HeightAt(distance);
            return point;
        }

        public Vector3 Tangent(float distance)
        {
            float progress = distance / Range;
            float slope = (EndHeight - Origin.y + 4f * arcHeight * (1f - 2f * progress)) / Range;
            return (Direction + Vector3.up * slope).normalized;
        }

        private float HeightAt(float distance)
        {
            float progress = distance / Range;
            return Mathf.LerpUnclamped(Origin.y, EndHeight, progress) + 4f * arcHeight * progress * (1f - progress);
        }

        public bool Contact(Vector3 feet, float radius, float height, float from, float to, out float distance)
        {
            distance = float.PositiveInfinity;
            Vector3 offset = feet - Origin;
            offset.y = 0f;
            float along = Vector3.Dot(offset, Direction);
            float perpendicular = Mathf.Max(0f, offset.sqrMagnitude - along * along);
            float expandedRadius = radius + ProjectileRadius;
            float rootSquared = expandedRadius * expandedRadius - perpendicular;
            if (rootSquared < 0f)
                return false;

            float halfWidth = Mathf.Sqrt(rootSquared);
            float entry = Mathf.Max(from, along - halfWidth);
            float exit = Mathf.Min(to, along + halfWidth);
            if (exit < entry)
                return false;

            float low = feet.y - ProjectileRadius;
            float high = feet.y + height + ProjectileRadius;
            float atEntry = HeightAt(entry);
            if (atEntry >= low && atEntry <= high)
            {
                distance = entry;
                return true;
            }

            // The vertical curve is concave. Below the target, use its rising span up to the crest;
            // above the target, the first valid intersection is its falling crossing of the top.
            bool rising = atEntry < low;
            if (rising && arcHeight > .00001f)
            {
                float apex = (EndHeight - Origin.y + 4f * arcHeight) / (8f * arcHeight) * Range;
                exit = Mathf.Clamp(apex, entry, exit);
            }

            float threshold = rising ? low : high;
            float atExit = HeightAt(exit);
            if (rising ? atExit < threshold : atExit > threshold)
                return false;

            for (int i = 0; i < 16; i++)
            {
                float mid = (entry + exit) * .5f;
                bool entered = rising ? HeightAt(mid) >= threshold : HeightAt(mid) <= threshold;
                if (entered) exit = mid;
                else entry = mid;
            }
            distance = exit;
            return true;
        }
    }

    internal sealed class GunProjectile
    {
        private readonly CombatEffectsSettings effects;
        private readonly bool replacesTracer, replacesImpact;
        private float impactDuration;
        private float impactAge;

        public GunKind Kind { get; }
        public GunShotArt Art { get; }
        public GunTrajectory Path { get; }
        public float Speed { get; }
        public int Damage { get; }
        public int ShotId { get; }
        public CombatShape Collision { get; }
        public float Distance { get; private set; }
        public bool Flying { get; private set; } = true;
        public bool Expired => !Flying && impactAge >= impactDuration;
        public Vector3 Position => Path.Position(Distance);

        public GunProjectile(GunShotArt art, GunKind kind, GunTrajectory path, GunSettings settings, int shotId,
            CombatEffectsSettings effects, ActionVisuals authoredEffects = null)
        {
            Kind = kind;
            Art = art;
            Path = path;
            Speed = settings.BulletSpeed;
            Damage = settings.Damage;
            Collision = settings.ProjectileCollision;
            ShotId = shotId;
            this.effects = effects;
            replacesTracer = authoredEffects?.ReplacesEffect(BuiltinWorkbenchEffect.Tracer) == true;
            replacesImpact = authoredEffects?.ReplacesEffect(BuiltinWorkbenchEffect.GunImpact) == true;
            SampleArt();
        }

        public void Advance(float dt)
        {
            if (dt <= 0f) return;
            if (Flying)
            {
                Distance = Mathf.Min(Path.Range, Distance + Speed * dt);
                SampleArt();
            }
            else
            {
                impactAge += dt;
                Art.TickImpact(dt);
            }
        }

        public void Impact(float distance, bool hit)
        {
            Distance = distance;
            Flying = false;
            impactDuration = effects.GunImpact.Enabled && !replacesImpact ? Mathf.Max(.02f, effects.GunImpact.Duration) : 0f;
            if (replacesImpact) { Art.gameObject.SetActive(false); return; }
            SampleArt();
            Art.Impact(Position, Path.Tangent(Distance), hit, effects.GunImpact);
        }

        private void SampleArt()
        {
            bool visible = effects.Tracer && !replacesTracer;
            Art.Track(Position, Path.Tangent(Distance), Distance / Speed, visible, effects.TracerSize);
        }
    }
}
