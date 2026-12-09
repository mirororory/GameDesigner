using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class SlimeOrb
    {
        public const float Radius = 0.16f;
        public const float MaxRange = 6.8f;
        private const float Height = 0.52f;
        private const float Speed = 7.1f;
        private const float ImpactDuration = 0.24f;
        private const int Damage = 13;

        private readonly SlimeOrbArt art;
        private readonly Vector3 origin;
        private readonly Vector3 forward;
        private readonly float range;
        private float delay;
        private float distance;
        private float impactAge;

        public bool IsFlying { get; private set; } = true;

        public SlimeOrb(Transform parent, SlimeShot shot)
        {
            origin = shot.Origin;
            forward = shot.Forward;
            range = shot.Range;
            delay = shot.DelayInSlice;
            art = new GameObject("Slime goo orb").AddComponent<SlimeOrbArt>();
            art.transform.SetParent(parent, false);
            art.Build();
            art.Track(origin, forward, 0f);
        }

        public bool Tick(float dt, Vector3 playerStart, Vector3 playerEnd, List<SlimeImpact> impacts,
            System.Action<CombatCue, Vector3> sound)
        {
            if (!IsFlying)
                return AdvanceImpact(dt);

            float start = Mathf.Min(dt, delay);
            delay = 0f;
            float flight = Mathf.Min(dt - start, (range - distance) / Speed);
            Vector3 from = PositionAt(distance);
            Vector3 to = PositionAt(distance + flight * Speed);
            Vector3 playerFrom = Vector3.Lerp(playerStart, playerEnd, start / dt);
            Vector3 playerTo = Vector3.Lerp(playerStart, playerEnd, (start + flight) / dt);
            // Sweep in the falling orb's frame of reference as it settles out of the mouth.
            playerFrom.y += Height - from.y;
            playerTo.y += Height - to.y;
            bool touched = SlimeMotion.SweptContact(from, to, playerFrom, playerTo,
                Radius + SlimeMotion.FighterRadius, Height + Radius, out float fraction);
            if (touched)
            {
                flight *= fraction;
                impacts.Add(new SlimeImpact(start + flight, Damage, from + forward * (flight * Speed - 0.25f)));
            }
            distance = Mathf.Min(range, distance + Speed * flight);
            art.Track(PositionAt(distance), forward, distance / Speed);
            if (!touched && distance + 0.00001f < range)
                return true;

            IsFlying = false;
            art.Impact();
            sound?.Invoke(CombatCue.GooImpact, PositionAt(distance));
            return AdvanceImpact(dt - start - flight);
        }

        private Vector3 PositionAt(float travelled)
        {
            Vector3 position = origin + forward * travelled;
            position.y = Mathf.Lerp(origin.y, Height, travelled / .85f);
            return position;
        }

        private bool AdvanceImpact(float dt)
        {
            impactAge += dt;
            art.TickImpact(dt);
            return impactAge < ImpactDuration;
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
