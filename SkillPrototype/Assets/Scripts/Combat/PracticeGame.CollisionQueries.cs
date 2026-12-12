using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const int BlockedCombatContact = -3;
        private const float ContactTie = .00001f;
        private Vector3[] shapeTargetStarts = Array.Empty<Vector3>();
        private Quaternion[] shapeTargetRotations = Array.Empty<Quaternion>();
        private readonly List<(SlimeImpact Impact, float Time)> shapeEnemyImpacts =
            new List<(SlimeImpact Impact, float Time)>();
        private bool movingTargetSlice;
        private float shapeSliceDuration;
        private ActionHurtboxWindow[] playerHurtboxWindows;
        private float playerHurtboxWindowTime;

        private bool NeedsRelativeCombatTargets()
        {
            if (!MonstersEnabled || Encounter == null) return false;
            if (playerMagic?.Flights.Count>0 || HasAuthoredTargets || HasCustomBlockerChannels || IsCasting && ActiveSettings.Score?.UseAttackShapes == true)
                return true;
            foreach (var shot in gunProjectiles)
                if (shot.Flying && !string.IsNullOrEmpty(shot.Collision.Id)) return true;
            foreach (var wave in waves)
                if (wave.UsesCollisionShape) return true;
            return false;
        }

        private void BeginRelativeCombatTargets(float dt, Vector3 playerFrom, Vector3 playerTo)
        {
            if (shapeTargetStarts.Length < Encounter.Count)
            {
                Array.Resize(ref shapeTargetStarts, Encounter.Count);
                Array.Resize(ref shapeTargetRotations, Encounter.Count);
            }
            for (int index = 0; index < Encounter.Count; index++)
            {
                shapeTargetStarts[index] = Encounter[index].Position + Vector3.up * Encounter[index].HopHeight;
                shapeTargetRotations[index] = Encounter[index].VisualRoot.rotation;
            }
            shapeEnemyImpacts.Clear();
            movingTargetSlice = true;
            shapeSliceDuration = dt;
            Encounter.TickTimed(dt, playerFrom, playerTo, null, this, QueueEnemyImpact);
        }

        private void QueueEnemyImpact(SlimeImpact impact, float time) => shapeEnemyImpacts.Add((impact, time));

        private void EndRelativeCombatTargets()
        {
            movingTargetSlice = false;
            foreach (var entry in shapeEnemyImpacts)
            {
                int before = PlayerHealth;
                if (entry.Impact.Blocker == null) ReceiveSlimeHit(entry.Impact.Damage, entry.Impact.Source, entry.Time);
                TraceEnemyImpact(entry.Impact, before, entry.Time);
            }
            shapeEnemyImpacts.Clear();
        }

        private float CombatSliceFraction(float remaining) =>
            movingTargetSlice ? Mathf.Clamp01(1f - remaining / shapeSliceDuration) : 1f;

        private readonly struct ShapeImpact
        {
            internal readonly string Attack, Hurtbox, Blocker;
            internal readonly CombatShapeContact Contact;

            internal ShapeImpact(string attack, string hurtbox, string blocker, CombatShapeContact contact)
            {
                Attack = attack;
                Hurtbox = hurtbox;
                Blocker = blocker;
                Contact = contact;
            }
        }

        private bool UsesAuthoredTarget(int target) => target >= 0 && Encounter[target].CollisionBody.Enabled;
        private bool HasAuthoredTargets
        {
            get
            {
                if (!MonstersEnabled || Encounter == null) return false;
                for (int index = 0; index < Encounter.Count; index++)
                    if (UsesAuthoredTarget(index)) return true;
                return false;
            }
        }

        private bool HasAuthoredBlockers => environment && environment.AuthoredBlockers.Count > 0;
        private bool HasCustomBlockerChannels
        {
            get
            {
                if (!environment) return false;
                foreach (var blocker in environment.AuthoredBlockers)
                    if (blocker.Channels != LevelCollisionChannel.All) return true;
                return false;
            }
        }

        private int ClosestFlightShape(CombatShape shape, Vector3 from, Vector3 to, Quaternion rotationFrom,
            Quaternion rotationTo, out ShapeImpact impact, float targetStart = 1f, float targetEnd = 1f)
        {
            var start = new CombatShapePose(shape, from, rotationFrom);
            var end = new CombatShapePose(shape, to, rotationTo);
            int target = NoGunContact;
            impact = default;
            float first = float.PositiveInfinity;
            if (FirstBlocker(environment, LevelCollisionChannel.Projectile, start, end, shape.Id, out var barrier))
            {
                first = barrier.Contact.Fraction;
                target = BlockedCombatContact;
                impact = barrier;
            }
            else if (environment && !HasAuthoredBlockers && environment.Contact(start.Center, end.Center, start.Bound,
                LevelCollisionChannel.Projectile, out var obstacle))
            {
                first = obstacle.Fraction;
                target = BlockedCombatContact;
                impact = new ShapeImpact(shape.Id, null, obstacle.BlockerId, new CombatShapeContact(first, obstacle.Point));
            }
            int count = MonstersEnabled ? Encounter.Count : 1;
            for (int index = 0; index < count; index++)
            {
                int candidate = MonstersEnabled ? index : DummyGunContact;
                if (candidate >= 0 && !Encounter[candidate].Alive || candidate < 0 && Health <= 0) continue;
                if (!HitTarget(candidate, start, end, shape.Id, out var hit, targetStart, targetEnd) ||
                    hit.Contact.Fraction >= first - ContactTie) continue;
                target = candidate;
                first = hit.Contact.Fraction;
                impact = hit;
            }
            return target;
        }

        private static CombatShape LegacyHurtbox(string id, float radius, float height) => new CombatShape
        {
            Id = id, Kind = CombatShapeKind.Capsule, Center = Vector3.up * (height * .5f),
            Radius = radius, Height = Mathf.Max(height, radius * 2f)
        };

        private bool HitTarget(int target, CombatShapePose from, CombatShapePose to, string attack,
            out ShapeImpact impact, float targetStart = 1f, float targetEnd = 1f)
        {
            if (target < 0)
                return HitBody(default, LegacyHurtbox("legacy-dummy", .52f, 1.72f), dummy.position, dummy.position,
                    dummy, from, to, attack, out impact);

            SlimeAgent slime = Encounter[target];
            Vector3 feet = slime.Position + Vector3.up * slime.HopHeight;
            Vector3 before = movingTargetSlice ? shapeTargetStarts[target] : feet;
            Quaternion rotation = slime.VisualRoot.rotation;
            Quaternion previousRotation = movingTargetSlice ? shapeTargetRotations[target] : rotation;
            return HitBody(slime.CollisionBody, LegacyHurtbox("legacy-enemy", slime.BodyRadius,
                slime.Kind == SlimeKind.Hopper ? 1.42f : 1.59f), Vector3.Lerp(before, feet, targetStart),
                Vector3.Lerp(before, feet, targetEnd), slime.VisualRoot, from, to, attack, out impact,
                anchorResolver: slime.CollisionAnchor,
                targetRotationFrom: Quaternion.Slerp(previousRotation, rotation, targetStart),
                targetRotationTo: Quaternion.Slerp(previousRotation, rotation, targetEnd));
        }

        private static bool HitBody(CombatBody body, CombatShape fallback, Vector3 feetFrom, Vector3 feetTo,
            Transform root, CombatShapePose from, CombatShapePose to, string attack, out ShapeImpact impact,
            Func<string, Transform> anchorResolver = null, ActionHurtboxWindow[] disabledWindows = null,
            float timelineFrom = 0f, float timelineTo = 0f,
            Quaternion? targetRotationFrom = null, Quaternion? targetRotationTo = null)
        {
            impact = default;
            var rotation = root ? root.rotation : Quaternion.identity;
            Quaternion rotationFrom = targetRotationFrom ?? rotation, rotationTo = targetRotationTo ?? rotation;
            if (!body.Enabled)
            {
                if (!CombatShapeQuery.Sweep(from, to, new CombatShapePose(fallback, feetFrom, rotationFrom),
                    new CombatShapePose(fallback, feetTo, rotationTo), out var contact)) return false;
                impact = new ShapeImpact(attack, fallback.Id, null, contact);
                return true;
            }
            float first = float.PositiveInfinity;
            foreach (var hurtbox in body.Hurtboxes ?? Array.Empty<CombatShape>())
            {
                if (hurtbox.Disabled || !hurtbox.Validate(out _)) continue;
                bool useAnchor = root && !string.IsNullOrEmpty(hurtbox.Anchor) && hurtbox.Anchor != "Root";
                var anchor = useAnchor ? (anchorResolver != null ? anchorResolver(hurtbox.Anchor)
                    : root.Find(hurtbox.Anchor)) : null;
                if (useAnchor && !anchor) continue;
                Quaternion inverse = Quaternion.Inverse(rotation);
                Vector3 offset = anchor ? inverse * (anchor.position - root.position) : Vector3.zero;
                Quaternion orientation = anchor ? inverse * anchor.rotation : Quaternion.identity;
                if (!SweepHurtbox(from, to, new CombatShapePose(hurtbox, feetFrom + rotationFrom * offset, rotationFrom * orientation),
                    new CombatShapePose(hurtbox, feetTo + rotationTo * offset, rotationTo * orientation), hurtbox.Id, disabledWindows,
                    timelineFrom, timelineTo, out var contact)
                    || contact.Fraction >= first) continue;
                first = contact.Fraction;
                impact = new ShapeImpact(attack, hurtbox.Id, null, contact);
            }
            return first < float.PositiveInfinity;
        }

        private static bool SweepHurtbox(CombatShapePose from, CombatShapePose to, CombatShapePose targetFrom,
            CombatShapePose targetTo, string hurtbox, ActionHurtboxWindow[] windows, float start, float end,
            out CombatShapeContact contact)
        {
            if (windows == null || windows.Length == 0)
                return CombatShapeQuery.Sweep(from, to, targetFrom, targetTo, out contact);
            for (float time = start; ;)
            {
                float next = end;
                bool enabled = true;
                foreach (var window in windows)
                {
                    if (window == null || !window.Enabled || window.HurtboxId != hurtbox || window.End <= window.Start)
                        continue;
                    if (time >= window.Start && time < window.End) enabled = false;
                    if (window.Start > time && window.Start < next) next = window.Start;
                    if (window.End > time && window.End < next) next = window.End;
                }
                if (enabled)
                {
                    float left = Mathf.InverseLerp(start, end, time), right = Mathf.InverseLerp(start, end, next);
                    if (CombatShapeQuery.Sweep(CombatShapePose.Lerp(from, to, left), CombatShapePose.Lerp(from, to, right),
                        CombatShapePose.Lerp(targetFrom, targetTo, left), CombatShapePose.Lerp(targetFrom, targetTo, right),
                        out var hit))
                    {
                        float fraction = Mathf.Lerp(left, right, hit.Fraction);
                        float sampled = Mathf.Lerp(start, end, fraction);
                        bool disabledAtBoundary = false;
                        foreach (var window in windows)
                            if (window != null && window.Enabled && window.HurtboxId == hurtbox &&
                                sampled >= window.Start && sampled < window.End)
                            {
                                disabledAtBoundary = true;
                                break;
                            }
                        if (!disabledAtBoundary)
                        {
                            contact = new CombatShapeContact(fraction, hit.Point);
                            return true;
                        }
                    }
                }
                if (time == end) break;
                time = next;
            }
            contact = default;
            return false;
        }

        private static bool FirstBlocker(PracticeEnvironment world, LevelCollisionChannel channel,
            CombatShapePose from, CombatShapePose to, string attack, out ShapeImpact impact)
        {
            impact = default;
            if (!world) return false;
            float first = float.PositiveInfinity;
            // Large courses have many stair treads. Reject distant boxes before sampling their transforms.
            var swept = new Bounds(from.Center, Vector3.zero);
            swept.Encapsulate(to.Center);
            swept.Expand(2f * (Mathf.Max(from.Bound,to.Bound) + .001f));
            foreach (var blocker in world.AuthoredBlockers)
            {
                if ((blocker.Channels & channel) == 0 || !blocker.Collider || !blocker.Collider.enabled ||
                    !blocker.Collider.gameObject.activeInHierarchy) continue;
                if (world.AuthoredBlockers.Count > 32 && !swept.Intersects(blocker.Collider.bounds)) continue;
                var box = new CombatShape { Kind = CombatShapeKind.Box, Center = blocker.Collider.center, Size = blocker.Collider.size };
                var pose = new CombatShapePose(box, blocker.Collider.transform);
                if (!CombatShapeQuery.Sweep(from, to, pose, pose, out var contact) || contact.Fraction > first ||
                    contact.Fraction == first && string.CompareOrdinal(blocker.BlockerId, impact.Blocker) >= 0) continue;
                impact = new ShapeImpact(attack, null, blocker.BlockerId, contact);
                first = contact.Fraction;
            }
            return first < float.PositiveInfinity;
        }

        internal bool UsesEnemyShapeCollision => PlayerCollisionBody.Enabled || HasCustomBlockerChannels;

        internal bool QueryEnemyAttack(CombatShape attack, Vector3 attackFrom, Vector3 attackTo, Quaternion rotation,
            Vector3 playerFrom, Vector3 playerTo, LevelCollisionChannel channel, float sliceTime, float span,
            out string hurtbox, out string blocker, out CombatShapeContact contact)
        {
            var from = new CombatShapePose(attack, attackFrom, rotation);
            var to = new CombatShapePose(attack, attackTo, rotation);
            bool touched = HitBody(PlayerCollisionBody, LegacyHurtbox("legacy-player", SlimeMotion.FighterRadius, 1.7f),
                playerFrom, playerTo, fighter, from, to, attack.Id, out var target, fighterArt.CollisionAnchor,
                playerHurtboxWindows, playerHurtboxWindowTime + sliceTime, playerHurtboxWindowTime + sliceTime + span);
            bool blocked = FirstBlocker(environment, channel, from, to, attack.Id, out var wall);
            if (!blocked && environment && !HasAuthoredBlockers && environment.Contact(from.Center, to.Center, 0f,
                channel, out var legacyWall))
            {
                blocked = true;
                wall = new ShapeImpact(attack.Id, null, legacyWall.BlockerId,
                    new CombatShapeContact(legacyWall.Fraction, legacyWall.Point));
            }
            if (blocked && (!touched || wall.Contact.Fraction <= target.Contact.Fraction + ContactTie))
            {
                hurtbox = target.Hurtbox;
                blocker = wall.Blocker;
                contact = wall.Contact;
                return true;
            }
            hurtbox = target.Hurtbox;
            blocker = null;
            contact = target.Contact;
            return touched;
        }

        internal void TraceEnemyImpact(SlimeImpact impact, int before, float timeline)
        {
            if (impact.Attack == null) return;
            RecordCollision(impact.Action, impact.SourceId, "Player", impact.Attack, impact.Hurtbox, impact.Blocker,
                impact.Contact.Point, timeline, impact.Contact.Fraction, 0, impact.Blocker != null ?
                    CombatContactOutcome.Occluded : PlayerHealth < before ? CombatContactOutcome.Hit :
                    before > 0 ? CombatContactOutcome.Immune : CombatContactOutcome.Filtered, before, PlayerHealth);
        }

        private string CombatTargetId(int target) => target < 0 ? SkillTargetLabel(DummySkillTarget) : Encounter[target].SpawnId;
        private int CombatTargetHealth(int target) => target < 0 ? Health : Encounter[target].Health;

        private void TraceImpact(string action, int target, ShapeImpact impact, float timeline, int cast,
            CombatContactOutcome outcome, int hpBefore = -1, int hpAfter = -1)
        {
            RecordCollision(action, "Player", target == BlockedCombatContact ? null : CombatTargetId(target),
                impact.Attack, impact.Hurtbox, impact.Blocker, impact.Contact.Point, timeline, impact.Contact.Fraction,
                cast, outcome, hpBefore, hpAfter);
        }

        private void SettleShapeImpact(int target, int damage, int cast, Vector3 push, string action, float time,
            ShapeImpact impact, string skillSource, float actual = -1f, bool gun = false, float effectTime = -1f,
            Vector3 effectDirection = default)
        {
            int before = CombatTargetHealth(target);
            if (target < 0)
                ApplyHit(cast, damage, $"{action} · {Milliseconds(time)} ms", push, gun, action, time, actual,
                    impact.Contact.Point, effectTime, skillSource);
            else
                DamageSlime(target, damage, cast, push, action, time, actual, impact.Contact.Point, effectTime,
                    effectDirection, gun, skillSource);
            int after = CombatTargetHealth(target);
            TraceImpact(action, target, impact, time, cast, after < before ? CombatContactOutcome.Hit :
                before > 0 ? CombatContactOutcome.Immune : CombatContactOutcome.Filtered, before, after);
        }
    }
}
