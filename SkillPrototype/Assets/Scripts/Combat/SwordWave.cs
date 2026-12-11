using UnityEngine;

namespace BladeLab
{
    internal sealed class SwordWave
    {
        private const float EdgeTolerance = 0.0001f;

        private readonly WaveArt art;
        private readonly GameObject arrow;
        public bool Arrow { get; }
        internal bool UsesCollisionShape { get; }
        internal CombatShape CollisionShape { get; }
        internal Quaternion FlightRotation => Quaternion.LookRotation(forward);
        public SwordMove Move { get; }
        public string Label => Arrow ? "箭矢" : "剑气";
        private readonly SwordWaveEffects effects;
        private readonly ActionVisuals authoredEffects;
        private readonly Vector3 muzzle;
        private readonly Vector3 origin;
        private readonly Vector3 forward;
        private readonly float range;
        private readonly float speed;
        private readonly float charge;
        private readonly float halfWidth;
        private float distance;
        private readonly float launchDistance;
        private bool launching = true;
        private readonly bool terrainHeight;
        private readonly float heightTolerance;
        private int slimeMask;
        public bool HitAnySlime => slimeMask != 0;

        public int CastId { get; }
        public int Damage { get; }
        public float Windup { get; }
        public bool Contacted { get; set; }
        public float TravelSeconds => (distance - launchDistance) / speed;
        public float RemainingSeconds => Arrow && (Contacted || HitAnySlime) ? 0f : (range - distance) / speed;
        public float Range => range;
        public Vector3 SlimeKnockback => forward * Mathf.Lerp(.56f, 1.65f, charge);
        public void SetVisible(bool visible)
        {
            if (arrow) arrow.SetActive(visible);
            if (art) art.gameObject.SetActive(visible && effects.Settings.WaveFlight && authoredEffects?.ReplacesEffect(BuiltinWorkbenchEffect.WaveFlight)!=true);
        }

        public SwordWave(SwordWaveEffects effects, Vector3 origin, Vector3 forward, Vector3 muzzle, SlashSettings sample,
            float charge, int castId, int damage,PracticeEnvironment environment=null,float heightTolerance=1.2f,
            ActionVisuals authoredEffects = null, WeaponActionSet weapon = null, SwordMove move = SwordMove.Wave,
            bool useCollisionShape = false)
        {
            Move=move;
            Arrow=weapon && weapon.FiresArrow(move);
            UsesCollisionShape = Arrow && (useCollisionShape || !string.IsNullOrEmpty(weapon.ProjectileCollision.Id));
            if (UsesCollisionShape)
                CollisionShape = string.IsNullOrEmpty(weapon.ProjectileCollision.Id)
                    ? new CombatShape { Id = "arrow", Kind = CombatShapeKind.Sphere, Radius = Mathf.Max(.01f, weapon.ArrowHalfWidth) }
                    : weapon.ProjectileCollision;
            if (Arrow) origin=new Vector3(muzzle.x,origin.y,muzzle.z);
            this.origin = origin;
            this.forward = forward;
            this.charge = charge;
            this.muzzle = muzzle;
            this.effects = effects;
            this.authoredEffects = authoredEffects;
            SwordFootprint footprint = SwordMoves.Footprint(SwordMove.Wave, sample, charge);
            range = footprint.Reach;
            terrainHeight=environment;
            this.heightTolerance=heightTolerance;
            if (environment && !UsesCollisionShape)
            {
                if (environment.AuthoredBlockers.Count == 0) range = Mathf.Min(range, environment.Sweep(origin, forward, range));
                else if (environment.Contact(muzzle, muzzle + forward * range, 0f, LevelCollisionChannel.Projectile, out var wall))
                    range *= wall.Fraction;
            }
            speed = sample.WaveSpeed;
            halfWidth = Arrow ? Mathf.Max(.01f,weapon.ArrowHalfWidth) : footprint.HalfWidth;
            CastId = castId;
            Damage = damage;
            Windup = sample.Windup;

            distance = launchDistance = LaunchDistance(origin, muzzle, forward, range);
            if(Arrow) arrow=UnityEngine.Object.Instantiate(weapon.ArrowPrefab,effects.Root);
            else art = effects.Rent();
            SetVisible(true);
            UpdateArt();
        }

        internal static float LaunchDistance(Vector3 origin, Vector3 muzzle, Vector3 forward, float range)
            => Mathf.Clamp(Vector3.Dot(muzzle - origin, forward), 0f, range);

        internal Vector3 FlightPosition(float after = 0f) => muzzle + forward * (distance - launchDistance + after * speed);

        public void ShowImpact(Transform body, float radius = 0f)
        {
            if (Arrow) return;
            if (authoredEffects?.ReplacesEffect(BuiltinWorkbenchEffect.WaveImpact) == true) return;
            Vector3 target = body.position;
            if (ContactInterval(origin, forward, range, halfWidth, target, radius, out _, out _, out Vector3 point))
                effects.ImpactAt(point, target, body, forward, charge);
        }

        public void Expire()
        {
            if (Arrow) { Dispose(); return; }
            if (authoredEffects?.ReplacesEffect(BuiltinWorkbenchEffect.WaveTail) == true) effects.Release(art);
            else effects.LeaveTail(art, origin + forward * launchDistance, forward, range - launchDistance, speed, charge);
        }

        public float TimeToContact(Vector3 target)
        {
            return Contacted ? float.PositiveInfinity : TimeToBody(target, 0f);
        }

        public bool CrossesSlime(int index, Vector3 target, float radius, float dt)
        {
            int bit = 1 << index;
            if ((slimeMask & bit) != 0 || TimeToBody(target, radius) > dt + .00001f) return false;
            slimeMask |= bit;
            return true;
        }

        internal float TimeToBody(Vector3 target, float radius)
        {
            if(terrainHeight&&Mathf.Abs(target.y-origin.y)>heightTolerance) return float.PositiveInfinity;
            if (!ContactInterval(origin, forward, range, halfWidth, target, radius, out float entry, out float exit, out _)
                || exit < (launching ? 0f : distance) - EdgeTolerance)
                return float.PositiveInfinity;
            return Mathf.Max(0f, entry - distance) / speed;
        }

        internal static bool ContactInterval(Vector3 origin, Vector3 forward, float range, float halfWidth,
            Vector3 target, float radius, out float entry, out float exit, out Vector3 point)
        {
            Vector3 offset = target - origin;
            offset.y = 0f;
            float forwardDistance = Vector3.Dot(offset, forward);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float side = Vector3.Dot(offset, right);
            float lateralGap = Mathf.Max(0f, Mathf.Abs(side) - halfWidth);
            float depth = Mathf.Sqrt(Mathf.Max(0f, radius * radius - lateralGap * lateralGap));
            entry = Mathf.Clamp(forwardDistance - depth, 0f, range);
            exit = forwardDistance + depth;
            point = origin + forward * entry + right * Mathf.Clamp(side, -halfWidth, halfWidth);
            return lateralGap <= radius + EdgeTolerance && exit >= -EdgeTolerance && forwardDistance - depth <= range + EdgeTolerance;
        }

        public void Advance(float dt)
        {
            if (dt > 0f) launching = false;
            distance = Mathf.Min(range, distance + speed * dt);
            UpdateArt();
        }

        private void UpdateArt()
        {
            if(arrow)
            {
                arrow.transform.SetPositionAndRotation(muzzle+forward*(distance-launchDistance),Quaternion.LookRotation(forward));
                return;
            }
            if (!art || !art.gameObject.activeSelf) return;
            SampleFlightArt(art, origin, forward, muzzle, launchDistance, distance - launchDistance, range, speed, charge,
                effects.Settings);
        }

        internal static void SampleFlightArt(WaveArt art, Vector3 origin, Vector3 forward, Vector3 muzzle,
            float launchDistance, float travelled, float range, float speed, float charge, CombatEffectsSettings settings = null) =>
            art.Sample(origin + forward * launchDistance, forward, travelled, range - launchDistance, speed,
                charge, muzzle, launchDistance, settings);

        public void Dispose()
        {
            if(arrow) ArenaArtParts.DestroyOwned(arrow);
            else effects.Release(art);
        }
    }
}
