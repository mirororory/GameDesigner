using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed class SlimeEncounter : IDisposable
    {
        private const float MaxStep = 1f / 120f;
        private static readonly Comparison<SlimeImpact> ImpactOrder = (left, right) => left.Time.CompareTo(right.Time);
        private readonly Transform root;
        private readonly SlimeAgent[] slimes;
        private readonly List<SlimeOrb> orbs = new List<SlimeOrb>(3);
        private readonly List<SlimeImpact> impacts = new List<SlimeImpact>(3);
        private readonly List<SlimeShot> launches = new List<SlimeShot>(1);
        private Vector3 lastPlayer;
        private int revision;
        private bool disposed;
        internal Action<CombatCue, Vector3> Sound { get; set; }

        public bool Enabled { get; private set; } = true;
        public int Count => slimes.Length;
        public int OrbCount
        {
            get
            {
                int flying = 0;
                foreach (SlimeOrb orb in orbs)
                    if (orb.IsFlying) flying++;
                return flying;
            }
        }
        public SlimeAgent this[int index] => slimes[index];

        public SlimeEncounter(Transform parent)
        {
            root = new GameObject("Slime encounter").transform;
            root.SetParent(parent, false);
            slimes = new[]
            {
                new SlimeAgent(root, 0, SlimeKind.Hopper),
                new SlimeAgent(root, 1, SlimeKind.Spitter)
            };
            Reset(Vector3.zero);
        }

        public void Reset(Vector3 playerGround)
        {
            if (disposed)
                return;

            revision++;
            lastPlayer = playerGround;
            ClearOrbs();
            foreach (SlimeAgent slime in slimes)
                slime.Reset(playerGround);
        }

        public void SetEnabled(bool enabled)
        {
            if (disposed || Enabled == enabled)
                return;

            Enabled = enabled;
            if (root != null)
                root.gameObject.SetActive(enabled);
            if (enabled)
                Reset(lastPlayer);
            else
            {
                revision++;
                ClearOrbs();
            }
        }

        public bool Hurt(int index, int damage, Vector3 knockback = default)
        {
            return Enabled && index >= 0 && index < slimes.Length && slimes[index].Hurt(damage, knockback);
        }

        public void Tick(float dt, Vector3 playerPosition, Action<int, Vector3> damagePlayer)
        {
            Tick(dt, lastPlayer, playerPosition, damagePlayer);
        }

        public void Tick(float dt, Vector3 playerStart, Vector3 playerEnd, Action<int, Vector3> damagePlayer)
        {
            TickTimed(dt, playerStart, playerEnd, damagePlayer == null ? null
                : (damage, source, _) => damagePlayer(damage, source));
        }

        internal void TickTimed(float dt, Vector3 playerStart, Vector3 playerEnd, Action<int, Vector3, float> damagePlayer)
        {
            lastPlayer = playerEnd;
            if (!Enabled || dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                return;

            int currentRevision = revision;
            for (double elapsed = 0; elapsed < dt;)
            {
                double end = Math.Min(dt, elapsed + MaxStep);
                Vector3 from = Vector3.Lerp(playerStart, playerEnd, (float)(elapsed / dt));
                Vector3 to = Vector3.Lerp(playerStart, playerEnd, (float)(end / dt));
                TickSlice((float)(end - elapsed), from, to);
                if (impacts.Count > 1)
                    impacts.Sort(ImpactOrder);
                foreach (SlimeImpact impact in impacts)
                {
                    damagePlayer?.Invoke(impact.Damage, impact.Source, (float)elapsed + impact.Time);
                    if (revision != currentRevision)
                        return;
                }
                elapsed = end;
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;

            SetEnabled(false);
            disposed = true;
            if (root != null)
                UnityEngine.Object.Destroy(root.gameObject);
        }

        private void TickSlice(float dt, Vector3 playerStart, Vector3 playerEnd)
        {
            impacts.Clear();
            launches.Clear();
            foreach (SlimeAgent slime in slimes)
            {
                SlimePhase previous = slime.Phase;
                float progress = slime.PhaseProgress;
                slime.Tick(dt, playerStart, playerEnd, impacts, launches);
                bool nextHop = previous == SlimePhase.Approach && slime.Phase == SlimePhase.Approach
                    && slime.PhaseProgress < progress;
                if (previous == slime.Phase && !nextHop) continue;
                if (previous == SlimePhase.Approach || previous == SlimePhase.Lunge)
                    Sound?.Invoke(CombatCue.SlimeLand, slime.Position);
                if (slime.Phase == SlimePhase.Approach) Sound?.Invoke(CombatCue.SlimeHop, slime.Position);
                if (slime.Phase == SlimePhase.Telegraph) Sound?.Invoke(CombatCue.SlimeWarn, slime.Position);
                if (slime.Phase == SlimePhase.Lunge) Sound?.Invoke(CombatCue.SlimeRush, slime.Position);
            }
            foreach (SlimeShot shot in launches)
            {
                orbs.Add(new SlimeOrb(root, shot));
                Sound?.Invoke(CombatCue.SlimeSpit, shot.Origin);
            }

            for (int index = orbs.Count - 1; index >= 0; index--)
            {
                SlimeOrb orb = orbs[index];
                if (orb.Tick(dt, playerStart, playerEnd, impacts, Sound))
                    continue;
                orb.Dispose();
                orbs.RemoveAt(index);
            }
        }

        private void ClearOrbs()
        {
            foreach (SlimeOrb orb in orbs)
                orb.Dispose();
            orbs.Clear();
        }

    }

    internal readonly struct SlimeImpact
    {
        public readonly float Time;
        public readonly int Damage;
        public readonly Vector3 Source;

        public SlimeImpact(float time, int damage, Vector3 source)
        {
            Time = time;
            Damage = damage;
            Source = source;
        }
    }

    internal readonly struct SlimeShot
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Forward;
        public readonly float Range;
        public readonly float DelayInSlice;

        public SlimeShot(Vector3 origin, Vector3 forward, float range, float delayInSlice)
        {
            Origin = origin;
            Forward = forward;
            Range = range;
            DelayInSlice = delayInSlice;
        }
    }
}
