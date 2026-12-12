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
        private readonly Func<CombatPresentation> presentation;
        private readonly List<SlimeOrb> orbs = new List<SlimeOrb>(3);
        private readonly List<SlimeImpact> impacts = new List<SlimeImpact>(3);
        private readonly List<SlimeShot> launches = new List<SlimeShot>(1);
        private Vector3 lastPlayer;
        private int revision;
        private bool disposed;
        private PracticeEnvironment environment;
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

        internal void SetWorkbenchSlimes(WorkbenchSlimeGroup group)
        {
            slimes[0].SetWorkbenchIncluded(group != WorkbenchSlimeGroup.Spitter);
            slimes[1].SetWorkbenchIncluded(group != WorkbenchSlimeGroup.Hopper);
        }

        public SlimeEncounter(Transform parent, Func<CombatPresentation> presentation = null,
            IReadOnlyList<LevelElement> authoredSpawns = null)
        {
            this.presentation = presentation ?? (() => CombatPresentation.Current);
            root = new GameObject("Slime encounter").transform;
            root.SetParent(parent, false);
            slimes = new SlimeAgent[authoredSpawns?.Count ?? 2];
            for (int i = 0; i < slimes.Length; i++)
            {
                LevelElement? spawn = authoredSpawns == null ? null : authoredSpawns[i];
                slimes[i] = new SlimeAgent(root, i, spawn?.EnemyKind ?? (SlimeKind)i, this.presentation, spawn);
            }
            Reset(Vector3.zero);
        }

        public void Reset(Vector3 playerGround) => Reset(playerGround, false);

        internal void Reset(Vector3 playerGround, bool keepRange)
        {
            if (disposed)
                return;

            revision++;
            lastPlayer = playerGround;
            ClearOrbs();
            foreach (SlimeAgent slime in slimes)
                if (!keepRange || !slime.IsRangeTarget) slime.Reset(playerGround);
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
            => Hurt(index, damage, knockback, null);

        internal bool Hurt(int index, int damage, Vector3 knockback, HitFeedback feedback)
        {
            return Enabled && index >= 0 && index < slimes.Length && slimes[index].Hurt(damage, knockback, feedback);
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

        internal void TickTimed(float dt, Vector3 playerStart, Vector3 playerEnd, Action<int, Vector3, float> damagePlayer,
            PracticeGame game = null, Action<SlimeImpact, float> deferred = null)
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
                TickSlice((float)(end - elapsed), from, to, game);
                if (impacts.Count > 1)
                    impacts.Sort(ImpactOrder);
                foreach (SlimeImpact impact in impacts)
                {
                    float time = (float)elapsed + impact.Time;
                    if (deferred != null)
                    {
                        deferred(impact, time);
                        continue;
                    }
                    int before = game ? game.PlayerHealth : -1;
                    if (impact.Blocker == null) damagePlayer?.Invoke(impact.Damage, impact.Source, time);
                    if (game) game.TraceEnemyImpact(impact, before, time);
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

        private void TickSlice(float dt, Vector3 playerStart, Vector3 playerEnd, PracticeGame game)
        {
            impacts.Clear();
            launches.Clear();
            foreach (SlimeAgent slime in slimes)
            {
                if (!slime.InWorkbenchGroup) continue;
                SlimePhase previous = slime.Phase;
                float progress = slime.PhaseProgress;
                slime.Tick(dt * (game ? game.MagicSpeed(slime) : 1), playerStart, playerEnd, impacts, launches, game);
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
                CombatPresentation settings = presentation();
                orbs.Add(new SlimeOrb(root, shot, shot.Tuning ?? settings.Spitter, settings.Effects.GooSplash, environment));
                Sound?.Invoke(CombatCue.SlimeSpit, shot.Origin);
            }

            for (int index = orbs.Count - 1; index >= 0; index--)
            {
                SlimeOrb orb = orbs[index];
                if (orb.Tick(dt, playerStart, playerEnd, impacts, Sound, game))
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

        internal void SetEnvironment(PracticeEnvironment value, bool authoredLevel)
        {
            environment = authoredLevel ? value : null;
            foreach (SlimeAgent slime in slimes) slime.Environment = value;
        }
    }

    internal readonly struct SlimeImpact
    {
        public readonly float Time;
        public readonly int Damage;
        public readonly Vector3 Source;
        public readonly string SourceId, Action, Attack, Hurtbox, Blocker;
        public readonly CombatShapeContact Contact;

        public SlimeImpact(float time, int damage, Vector3 source, string sourceId = null, string action = null,
            string attack = null, string hurtbox = null, string blocker = null, CombatShapeContact contact = default)
        {
            Time = time;
            Damage = damage;
            Source = source;
            SourceId = sourceId;
            Action = action;
            Attack = attack;
            Hurtbox = hurtbox;
            Blocker = blocker;
            Contact = contact;
        }
    }

    internal readonly struct SlimeShot
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Forward;
        public readonly float Range;
        public readonly float DelayInSlice;
        public readonly float GroundHeight;
        public readonly SlimeTuning Tuning;
        public readonly GameObject ProjectilePrefab;
        public readonly int Damage;
        public readonly string SourceId;
        public readonly CombatShape Collision;

        public SlimeShot(Vector3 origin, Vector3 forward, float range, float delayInSlice, float groundHeight = 0f,
            SlimeTuning tuning = null, GameObject projectilePrefab = null, int damage = 0, string sourceId = null,
            CombatShape collision = default)
        {
            Origin = origin;
            Forward = forward;
            Range = range;
            DelayInSlice = delayInSlice;
            GroundHeight = groundHeight;
            Tuning = tuning;
            ProjectilePrefab = projectilePrefab;
            Damage = damage;
            SourceId = sourceId;
            Collision = collision;
        }
    }
}
