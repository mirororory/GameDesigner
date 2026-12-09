using UnityEngine;

namespace BladeLab
{
    internal sealed class SwordWave
    {
        private const float EdgeTolerance = 0.0001f;

        private readonly WaveArt art;
        private readonly SwordWaveEffects effects;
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
        private int slimeMask;
        public bool HitAnySlime => slimeMask != 0;

        public int CastId { get; }
        public int Damage { get; }
        public bool Contacted { get; set; }
        public float TravelSeconds => (distance - launchDistance) / speed;
        public float RemainingSeconds => (range - distance) / speed;
        public float Range => range;
        public Vector3 SlimeKnockback => forward * Mathf.Lerp(.56f, 1.65f, charge);
        public void SetVisible(bool visible) => art.gameObject.SetActive(visible);

        public SwordWave(SwordWaveEffects effects, Vector3 origin, Vector3 forward, Vector3 muzzle, SlashSettings sample,
            float charge, int castId, int damage)
        {
            this.origin = origin;
            this.forward = forward;
            this.charge = charge;
            this.muzzle = muzzle;
            this.effects = effects;
            SwordFootprint footprint = SwordMoves.Footprint(SwordMove.Wave, sample, charge);
            range = footprint.Reach;
            speed = sample.WaveSpeed;
            halfWidth = footprint.HalfWidth;
            CastId = castId;
            Damage = damage;

            distance = launchDistance = LaunchDistance(origin, muzzle, forward, range);
            art = effects.Rent();
            UpdateArt();
        }

        internal static float LaunchDistance(Vector3 origin, Vector3 muzzle, Vector3 forward, float range)
            => Mathf.Clamp(Vector3.Dot(muzzle - origin, forward), 0f, range);

        public void ShowImpact(Vector3 target, float radius = 0f)
        {
            if (ContactInterval(origin, forward, range, halfWidth, target, radius, out _, out _, out Vector3 point))
                effects.ImpactAt(point, forward, charge);
        }

        public void Expire() => effects.LeaveTail(art, origin + forward * launchDistance,
            forward, range - launchDistance, speed, charge);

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

        private float TimeToBody(Vector3 target, float radius)
        {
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
            SampleFlightArt(art, origin, forward, muzzle, launchDistance, distance - launchDistance, range, speed, charge);
        }

        internal static void SampleFlightArt(WaveArt art, Vector3 origin, Vector3 forward, Vector3 muzzle,
            float launchDistance, float travelled, float range, float speed, float charge) =>
            art.Sample(origin + forward * launchDistance, forward, travelled, range - launchDistance, speed,
                charge, muzzle, launchDistance);

        public void Dispose()
        {
            effects.Release(art);
        }
    }
}
