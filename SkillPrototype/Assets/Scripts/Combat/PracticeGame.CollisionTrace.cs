using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal enum CombatContactOutcome { Hit, Occluded, Immune, Duplicate, Filtered, Miss, MovementBlocked, Penetration }

    [Serializable]
    internal struct CombatContactRecord
    {
        public string Action, Source, Target, Attack, Hurt, Blocker, Revision;
        public string AttackLabel, HurtLabel;
        public CombatContactOutcome Outcome;
        public Vector3 Point;
        public Vector3 MovementOrigin, PlannedMovement, ActualMovement;
        public bool HasMovement;
        public float Timeline, Time;
        public int Cast, HpBefore, HpAfter;
    }

    public sealed partial class PracticeGame
    {
        private const int CollisionTraceCapacity = 2048;
        private readonly List<CombatContactRecord> collisionTrace = new List<CombatContactRecord>();
        private readonly Dictionary<(string source, string blocker), float> movementContacts =
            new Dictionary<(string source, string blocker), float>();
        internal IReadOnlyList<CombatContactRecord> CollisionTrace => collisionTrace;
        internal bool CollisionTraceTruncated { get; private set; }

        private void ResetCollisionTrace()
        {
            collisionTrace.Clear();
            movementContacts.Clear();
            CollisionTraceTruncated = false;
        }

        internal void RecordCollision(string action, string source, string target, string attack, string hurt,
            string blocker, Vector3 point, float timeline, float fraction, int cast, CombatContactOutcome outcome,
            int hpBefore = -1, int hpAfter = -1, Vector3? movementOrigin = null,
            Vector3 plannedMovement = default, Vector3 actualMovement = default)
        {
            if (workbenchTrial == null || outcome == CombatContactOutcome.Duplicate &&
                collisionTrace.Count > 0 && SameDuplicate(collisionTrace[collisionTrace.Count - 1])) return;
            float time = Mathf.Lerp(workbenchSliceStart, workbenchClock, Mathf.Clamp01(fraction));
            if (outcome == CombatContactOutcome.MovementBlocked)
            {
                var key = (source, blocker);
                bool continuous = movementContacts.TryGetValue(key, out float last) && time - last < .06f;
                movementContacts[key] = time;
                if (continuous) return;
            }
            if (collisionTrace.Count == CollisionTraceCapacity)
            {
                CollisionTraceTruncated = true;
                return;
            }
            collisionTrace.Add(new CombatContactRecord
            {
                Action = action, Source = source, Target = target, Attack = attack, Hurt = hurt, Blocker = blocker,
                AttackLabel = AttackShapeLabel(action, source, attack), HurtLabel = HurtShapeLabel(target, hurt),
                Revision = TrialDraftRevision, Point = point, Timeline = Mathf.Max(0f, timeline),
                Time = time,
                Cast = cast, Outcome = outcome, HpBefore = hpBefore, HpAfter = hpAfter, HasMovement = movementOrigin.HasValue,
                MovementOrigin = movementOrigin.GetValueOrDefault(), PlannedMovement = plannedMovement, ActualMovement = actualMovement
            });

            bool SameDuplicate(CombatContactRecord previous) => previous.Outcome == outcome && previous.Cast == cast &&
                previous.Source == source && previous.Target == target && previous.Attack == attack && previous.Hurt == hurt;
        }

        private string HurtShapeLabel(string target, string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            CombatBody body = target == "Player" ? PlayerCollisionBody : ContactActor(target)?.CollisionBody ?? default;
            return ShapeLabel(body.Hurtboxes, id) ?? id;
        }

        private string AttackShapeLabel(string action, string source, string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            if (source == "Player" && Enum.TryParse(action, out GunKind gun) && gun is GunKind.Pistol or GunKind.MachineGun)
            {
                var bullet = GunSettingsFor(gun).ProjectileCollision;
                return bullet.Id == id ? bullet.DisplayName : "弹丸";
            }
            var enemy = ContactActor(source)?.Archetype;
            var arrow = source == "Player" && Presentation.SwordEquipment
                ? Presentation.SwordEquipment.ProjectileCollision : enemy ? enemy.ProjectileCollision : default;
            if (arrow.Id == id) return arrow.DisplayName;
            var score = source == "Player" ? ActiveSettings.Score : enemy && enemy.EffectiveAttack ? enemy.EffectiveAttack.Settings.Score : null;
            foreach (var window in score?.Hits ?? Array.Empty<ActionHitWindow>())
            {
                string label = ShapeLabel(window?.AttackShapes, id);
                if (label != null) return label;
            }
            return id;
        }

        private SlimeAgent ContactActor(string id)
        {
            if (string.IsNullOrEmpty(id) || Encounter == null) return null;
            for (int i = 0; i < Encounter.Count; i++)
                if (Encounter[i].SpawnId == id) return Encounter[i];
            return null;
        }

        private static string ShapeLabel(CombatShape[] shapes, string id)
        {
            foreach (var shape in shapes ?? Array.Empty<CombatShape>())
                if (shape.Id == id) return shape.DisplayName;
            return null;
        }
    }
}
