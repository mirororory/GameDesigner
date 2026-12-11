using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private readonly List<(int Target, ShapeImpact Impact)> shapeMeleeCandidates =
            new List<(int Target, ShapeImpact Impact)>();
        private CombatShapePose[] shapeMeleeStarts = Array.Empty<CombatShapePose>();
        private CombatShapePose[] shapeMeleeEnds = Array.Empty<CombatShapePose>();
        private ShapeImpact[] shapeMeleeBarriers = Array.Empty<ShapeImpact>();
        private bool[] shapeMeleeValid = Array.Empty<bool>();

        private void AdvanceShapeHits(float before, float after, Vector3 feetBefore)
        {
            var visuals = Presentation.FindVisuals(EffectActionKey(ActiveMove));
            var feetAfter = fighter.position;
            var score = ActiveSettings.Score;
            foreach (var window in score.Hits ?? Array.Empty<ActionHitWindow>())
            {
                if (window == null || !window.Enabled || window.AttackShapes == null || window.AttackShapes.Length == 0) continue;
                float start = window.From(ActiveSettings), end = window.Until(ActiveSettings);
                if (after < start || before >= end || end <= start) continue;
                float from = Mathf.Max(start, before), to = Mathf.Min(end, after);
                bool closing = after >= end && before < end;
                string group = string.IsNullOrEmpty(window.Group) ? window.Id ?? string.Empty : window.Group;
                if (!scoreHitGroups.TryGetValue(group, out var contacts)) scoreHitGroups[group] = contacts = new HashSet<int>();

                SyncMotorPose();
                fighterArt.SetCharge(Charge01, false, ActiveCharge01);
                try
                {
                    if (shapeMeleeStarts.Length < window.AttackShapes.Length)
                    {
                        Array.Resize(ref shapeMeleeStarts, window.AttackShapes.Length);
                        Array.Resize(ref shapeMeleeEnds, window.AttackShapes.Length);
                        Array.Resize(ref shapeMeleeBarriers, window.AttackShapes.Length);
                        Array.Resize(ref shapeMeleeValid, window.AttackShapes.Length);
                    }
                    fighter.position = Vector3.Lerp(feetBefore, feetAfter, Mathf.InverseLerp(before, after, from));
                    if (IsSpinActive) fighterArt.SetSpin(SampleSpinPose(from, ActiveSettings, SpinStartingStamina),
                        ActiveFootprint.Reach, ActiveSettings.Recovery);
                    fighterArt.SampleCollisionPose(from, ActiveMove, ActiveSettings, visuals);
                    for (int index = 0; index < window.AttackShapes.Length; index++)
                    {
                        var shape = window.AttackShapes[index];
                        var anchor = shape.Disabled || !shape.Validate(out _) ? null : fighterArt.CollisionAnchor(shape.Anchor);
                        shapeMeleeValid[index] = anchor;
                        if (anchor) shapeMeleeStarts[index] = new CombatShapePose(shape, anchor);
                    }
                    fighter.position = Vector3.Lerp(feetBefore, feetAfter, Mathf.InverseLerp(before, after, to));
                    if (IsSpinActive) fighterArt.SetSpin(SampleSpinPose(to, ActiveSettings, SpinStartingStamina),
                        ActiveFootprint.Reach, ActiveSettings.Recovery);
                    fighterArt.SampleCollisionPose(to, ActiveMove, ActiveSettings, visuals);
                    for (int index = 0; index < window.AttackShapes.Length; index++)
                    {
                        if (!shapeMeleeValid[index]) continue;
                        var shape = window.AttackShapes[index];
                        var anchor = fighterArt.CollisionAnchor(shape.Anchor);
                        shapeMeleeValid[index] = anchor;
                        if (!anchor) continue;
                        shapeMeleeEnds[index] = new CombatShapePose(shape, anchor);
                        FirstBlocker(environment, LevelCollisionChannel.Melee, shapeMeleeStarts[index],
                            shapeMeleeEnds[index], shape.Id, out shapeMeleeBarriers[index]);
                    }
                    CollectMeleeShapeHits(window.AttackShapes, contacts, closing, from, to,
                        Mathf.InverseLerp(before, after, from), Mathf.InverseLerp(before, after, to));
                }
                finally { fighter.position = feetAfter; }

                shapeMeleeCandidates.Sort((left, right) =>
                {
                    int time = left.Impact.Contact.Fraction.CompareTo(right.Impact.Contact.Fraction);
                    return time != 0 ? time : left.Target.CompareTo(right.Target);
                });
                foreach (var candidate in shapeMeleeCandidates)
                {
                    int target = candidate.Target;
                    if (!contacts.Add(target)) continue;
                    Vector3 feet = target < 0 ? dummy.position : Encounter[target].Position;
                    float time = Mathf.Lerp(from, to, candidate.Impact.Contact.Fraction);
                    landedHit = true;
                    contactFlash = ContactFlashSeconds;
                    SettleShapeImpact(target, ActiveDamage, CastCount, MeleeKnockback(Ground(feet) - MeleeOrigin),
                        ActiveMove.ToString(), time, candidate.Impact, "MeleeShape");
                }
                if (closing && contacts.Count == 0)
                {
                    RecordCollision(ActiveMove.ToString(), "Player", null, window.Id, null, null,
                        fighter.position, end, 1f, CastCount, CombatContactOutcome.Miss);
                    RecordWorkbench(WorkbenchResult.Miss, ActiveMove.ToString(), end, "攻击体未接触有效目标");
                }
            }
        }

        private void CollectMeleeShapeHits(CombatShape[] shapes, HashSet<int> contacts, bool closing, float from, float to,
            float targetStart, float targetEnd)
        {
            shapeMeleeCandidates.Clear();
            int count = MonstersEnabled ? Encounter.Count : 1;
            string action = ActiveMove.ToString();
            for (int index = 0; index < count; index++)
            {
                int target = MonstersEnabled ? index : DummySkillTarget;
                if (target >= 0 && !Encounter[target].Alive || target < 0 && Health <= 0) continue;
                ShapeImpact first = default, blocked = default;
                float firstFraction = float.PositiveInfinity, blockedFraction = float.PositiveInfinity;
                for (int shapeIndex = 0; shapeIndex < shapes.Length; shapeIndex++)
                {
                    if (!shapeMeleeValid[shapeIndex]) continue;
                    var shape = shapes[shapeIndex];
                    var start = shapeMeleeStarts[shapeIndex];
                    var end = shapeMeleeEnds[shapeIndex];
                    if (!HitTarget(target, start, end, shape.Id, out var candidate, targetStart, targetEnd)) continue;
                    var barrier = shapeMeleeBarriers[shapeIndex];
                    if (barrier.Blocker != null && barrier.Contact.Fraction <= candidate.Contact.Fraction + ContactTie)
                    {
                        if (barrier.Contact.Fraction < blockedFraction)
                        {
                            blocked = new ShapeImpact(shape.Id, candidate.Hurtbox, barrier.Blocker, barrier.Contact);
                            blockedFraction = barrier.Contact.Fraction;
                        }
                        continue;
                    }
                    if (environment && environment.Contact(fighter.position + Vector3.up * .7f, candidate.Contact.Point, 0f,
                        LevelCollisionChannel.Melee, out var wall))
                    {
                        if (candidate.Contact.Fraction < blockedFraction)
                        {
                            blocked = new ShapeImpact(shape.Id, candidate.Hurtbox, wall.BlockerId,
                                new CombatShapeContact(candidate.Contact.Fraction, wall.Point));
                            blockedFraction = candidate.Contact.Fraction;
                        }
                        continue;
                    }
                    if (candidate.Contact.Fraction >= firstFraction) continue;
                    first = candidate;
                    firstFraction = candidate.Contact.Fraction;
                }

                if (firstFraction < float.PositiveInfinity)
                {
                    if (!contacts.Contains(target)) shapeMeleeCandidates.Add((target, first));
                    else if (closing) TraceImpact(action, target, first, Mathf.Lerp(from, to, firstFraction),
                        CastCount, CombatContactOutcome.Duplicate);
                }
                else if (blockedFraction < float.PositiveInfinity)
                    TraceImpact(action, target, blocked, Mathf.Lerp(from, to, blockedFraction), CastCount, CombatContactOutcome.Occluded);
            }
        }
    }
}
