using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum SpinStage { None, Rotating, Rising, Slamming, Recovery }

    public readonly struct SpinPoseSample
    {
        public readonly SpinStage Stage;
        public readonly float Angle;
        public readonly float Progress01;
        public readonly float Height;

        public SpinPoseSample(SpinStage stage, float angle, float progress01, float height)
        {
            Stage = stage;
            Angle = angle;
            Progress01 = progress01;
            Height = height;
        }
    }

    public sealed partial class PracticeGame
    {
        private const float SpinApex = .74f;
        private const int SpinDummyId = -1;
        private const float MinimumPassSeparation = 270f;
        private readonly Dictionary<int, SpinHit> spinHits = new Dictionary<int, SpinHit>(3);
        private bool spinAutoCharge;
        private bool spinLanded;

        public bool IsSpinActive => ActionState == FighterAction.Spinning;
        public float SpinStartingStamina { get; private set; }
        public SpinPoseSample SpinPose => IsSpinActive
            ? SampleSpinPose(Elapsed, ActiveSettings, SpinStartingStamina) : default;
        public SpinStage SpinPhase => SpinPose.Stage;
        public float SpinProgress01 => SpinPose.Progress01;
        public float SpinAngle => SpinPose.Angle;

        public static float SpinRotationSeconds(SlashSettings settings, float stamina = MaxStamina)
            => Mathf.Clamp(stamina, 0f, MaxStamina) / settings.SpinStaminaPerSecond;

        public static float SpinRiseSeconds(SlashSettings settings) => .6f * settings.Windup;
        public static float SpinSlamSeconds(SlashSettings settings) => settings.Windup - SpinRiseSeconds(settings);
        public static float SpinLandingSeconds(SlashSettings settings, float stamina = MaxStamina)
            => SpinRotationSeconds(settings, stamina) + settings.Windup;
        public static float SpinDuration(SlashSettings settings, float stamina = MaxStamina)
        {
            float minimum = SpinLandingSeconds(settings, stamina) + settings.Recovery;
            if (settings.Score?.UseAttackShapes == true || settings.Score?.HurtboxWindows?.Length > 0)
                return settings.Score.Duration(minimum, settings.VisualContact, settings.Windup);
            return settings.Score?.GameplayEnd(minimum, settings.Windup) ?? minimum;
        }
        public static int SpinSlamDamage(SlashSettings settings) => Mathf.RoundToInt(settings.Damage * settings.FullChargeMultiplier);
        public static int SpinRevolutionDamage(SlashSettings settings) => Mathf.Max(1, Mathf.RoundToInt(SpinSlamDamage(settings) * .25f));

        public static SpinPoseSample SampleSpinPose(float time, SlashSettings settings, float stamina = MaxStamina)
        {
            if (time < 0f || time > SpinDuration(settings, stamina))
                return default;

            float rotationSeconds = SpinRotationSeconds(settings, stamina);
            float revolutions = Mathf.Min(time, rotationSeconds) / settings.SpinRevolutionSeconds;
            float angle = revolutions * 360f;
            if (time < rotationSeconds)
                return new SpinPoseSample(SpinStage.Rotating, angle, Mathf.Repeat(revolutions, 1f), 0f);

            float airborneTime = time - rotationSeconds;
            float riseSeconds = SpinRiseSeconds(settings);
            if (time < rotationSeconds + riseSeconds)
            {
                float progress = Mathf.Clamp01(airborneTime / riseSeconds);
                float height = SpinApex * progress * (2f - progress);
                return new SpinPoseSample(SpinStage.Rising, angle + 90f * progress, progress, height);
            }

            float fallTime = airborneTime - riseSeconds;
            if (time < SpinLandingSeconds(settings, stamina))
            {
                float progress = Mathf.Clamp01(fallTime / SpinSlamSeconds(settings));
                return new SpinPoseSample(SpinStage.Slamming, angle + 90f + 110f * progress,
                    progress, SpinApex * (1f - progress * progress));
            }

            float recovery = (time - SpinLandingSeconds(settings, stamina)) / settings.Recovery;
            return new SpinPoseSample(SpinStage.Recovery, angle + 200f, Mathf.Clamp01(recovery), 0f);
        }

        private bool StartSpin(Vector3 direction, SlashSettings settings, SkillRun skill = null)
        {
            if (Stamina <= .01f || IsAirborne)
                return false;

            Face(direction);
            castForward = fighter.forward;
            castOrigin = Ground(fighter.position);
            ResetSwordStep();
            ActiveMove = SwordMove.Spin;
            ActiveSettings = PrepareSkillSettings(skill, SwordMove.Spin, settings);
            ActiveCharge01 = 1f;
            ActiveDamage = SkillBaseDamage(skill, SpinSlamDamage(settings));
            SpinStartingStamina = Stamina;
            ActionState = FighterAction.Spinning;
            attackBuffer = 0f;
            checkedHit = false;
            spinLanded = false;
            spinHits.Clear();
            scoreHitGroups.Clear();
            contactFlash = 0f;
            Elapsed = 0f;
            CastCount++;
            BeginSkillCast(skill);
            AddEvent($"#{CastCount} 旋风斩起转 · 耐力 {Stamina:0.#}");
            PlayCombatAudio(CombatCue.SpinTurn, fighter.position);
            Pose(0f, 0f);
            return true;
        }

        private void SplitAtSpinBoundary(ref float span)
        {
            float rotationEnd = SpinRotationSeconds(ActiveSettings, SpinStartingStamina);
            SplitAt(ref span, rotationEnd - Elapsed);
            SplitAt(ref span, rotationEnd + SpinRiseSeconds(ActiveSettings) - Elapsed);
            SplitAt(ref span, SpinLandingSeconds(ActiveSettings, SpinStartingStamina) - Elapsed);
            SplitAt(ref span, SpinDuration(ActiveSettings, SpinStartingStamina) - Elapsed);
            if (Elapsed < rotationEnd)
            {
                float period = ActiveSettings.SpinRevolutionSeconds;
                float nextTurn = (SpinRevolution(Elapsed, period) + 1) * period;
                SplitAt(ref span, nextTurn - Elapsed);
            }
        }

        private void AdvanceSpin(float dt, Vector3 originBeforeMove)
        {
            float rotationEnd = SpinRotationSeconds(ActiveSettings, SpinStartingStamina);
            float recoveryEnd = SpinDuration(ActiveSettings, SpinStartingStamina);
            float next = Mathf.Min(Elapsed + dt, recoveryEnd);
            bool authoredHits = ActiveSettings.Score?.UseAttackShapes == true;
            SampleSkillTimeline(Elapsed, next);
            if (Elapsed < rotationEnd)
            {
                float until = Mathf.Min(next, rotationEnd);
                if (!authoredHits) SweepSpin(Ground(originBeforeMove), Ground(fighter.position), Elapsed, until);
                float period = ActiveSettings.SpinRevolutionSeconds;
                if (until < rotationEnd && SpinRevolution(until, period) > SpinRevolution(Elapsed, period))
                    PlayCombatAudio(CombatCue.SpinTurn, fighter.position);
                Stamina = Mathf.Max(0f, SpinStartingStamina - until * ActiveSettings.SpinStaminaPerSecond);
                regenWait = RegenDelay;
                if (Reached(next, rotationEnd))
                {
                    next = Mathf.Max(next, rotationEnd);
                    Stamina = 0f;
                    AddEvent($"#{CastCount} 耐力耗尽 · 腾起");
                }
            }

            float descent = rotationEnd + SpinRiseSeconds(ActiveSettings);
            if (Elapsed < descent && Reached(next, descent))
            {
                next = Mathf.Max(next, descent);
                PlayCombatAudio(CombatCue.Vertical, fighter.position);
            }
            float landing = SpinLandingSeconds(ActiveSettings, SpinStartingStamina);
            if (!spinLanded && Reached(next, landing))
            {
                next = Mathf.Max(next, landing);
                spinLanded = true;
                if (authoredHits) PlayCombatAudio(CombatCue.SpinSlam, fighter.position);
                else SlamSpin();
            }

            if (authoredHits && ActiveSettings.Score.RowEnabled(2)) AdvanceShapeHits(Elapsed, next, originBeforeMove);
            Elapsed = next;
            if (Reached(Elapsed, recoveryEnd))
            {
                Elapsed = recoveryEnd;
                EndCast($"旋风收招 · {Milliseconds(Elapsed)} ms");
            }
        }

        private void SweepSpin(Vector3 start, Vector3 end, float from, float to)
        {
            float period = ActiveSettings.SpinRevolutionSeconds;
            int turn = SpinRevolution(from, period);
            float angleFrom = from / period * 360f;
            float angleTo = to / period * 360f;
            int damage = SkillBaseDamage(activeSkillCast?.Run, SpinRevolutionDamage(ActiveSettings));
            if (!MonstersEnabled)
            {
                if (SpinPass(SpinDummyId, dummy.position, 0f, start, end, turn, angleFrom, angleTo))
                    ApplyHit(CastCount, damage, $"旋风第 {turn + 1} 圈", SwordKnockback(dummy.position - end, .34f), workbenchTime: to);
                return;
            }

            for (int i = 0; i < Encounter.Count; i++)
            {
                SlimeAgent slime = Encounter[i];
                if (slime.Alive && SpinPass(i, slime.Position, slime.BodyRadius, start, end, turn, angleFrom, angleTo))
                    DamageSlime(i, damage, CastCount, SwordKnockback(Ground(slime.Position - end), .34f), workbenchTime: to);
            }
        }

        private bool SpinPass(int id, Vector3 target, float bodyRadius, Vector3 start, Vector3 end,
            int turn, float angleFrom, float angleTo)
        {
            // A single sweep can overlap the point where the revolution counter rolls over.
            if (spinHits.TryGetValue(id, out SpinHit hit)
                && (turn == hit.Turn || angleTo - hit.Angle < MinimumPassSeparation))
                return false;

            float reach = ActiveFootprint.Reach;
            if (!WithinSpinArc(Ground(target - start), reach, bodyRadius, angleFrom, angleTo)
                && !WithinSpinArc(Ground(target - end), reach, bodyRadius, angleFrom, angleTo))
                return false;

            spinHits[id] = new SpinHit(turn, angleTo);
            return true;
        }

        private bool WithinSpinArc(Vector3 offset, float reach, float bodyRadius, float angleFrom, float angleTo)
        {
            const float tolerance = .0001f;
            float distance = offset.magnitude;
            if (distance > reach + bodyRadius + tolerance)
                return false;
            if (distance <= bodyRadius + tolerance)
                return true;

            float tangent = Mathf.Sqrt(distance * distance - bodyRadius * bodyRadius);
            float margin = tangent <= reach
                ? Mathf.Asin(bodyRadius / distance) * Mathf.Rad2Deg
                : Mathf.Acos(Mathf.Clamp((distance * distance + reach * reach - bodyRadius * bodyRadius)
                    / (2f * distance * reach), -1f, 1f)) * Mathf.Rad2Deg;
            float angle = Vector3.SignedAngle(castForward, offset, Vector3.up);
            float relative = Mathf.Repeat(angle - angleFrom, 360f);
            return relative <= angleTo - angleFrom + margin + tolerance || relative >= 360f - margin - tolerance;
        }

        private void SlamSpin()
        {
            Vector3 origin = Ground(fighter.position);
            PlayCombatAudio(CombatCue.SpinSlam, origin);
            float radius = ActiveFootprint.Reach;
            bool hit = false;
            if (MonstersEnabled)
            {
                for (int i = 0; i < Encounter.Count; i++)
                {
                    SlimeAgent slime = Encounter[i];
                    if (slime.Alive && Ground(slime.Position - origin).magnitude <= radius + slime.BodyRadius + .0001f)
                        hit |= DamageSlime(i, ActiveDamage, CastCount, SwordKnockback(Ground(slime.Position - origin), 1.24f));
                }
            }
            else if (Ground(dummy.position - origin).magnitude <= radius + .0001f)
            {
                ApplyHit(CastCount, ActiveDamage, "旋风砸地", SwordKnockback(dummy.position - origin, 1.24f),
                    workbenchTime: SpinLandingSeconds(ActiveSettings, SpinStartingStamina));
                hit = true;
            }

            contactFlash = ContactFlashSeconds;
            landedHit = hit;
            if (!hit)
            {
                AddEvent($"#{CastCount} 旋风砸地 · 范围内无目标");
                RecordWorkbench(WorkbenchResult.Miss, "Spin", ActiveSettings.ChargeSeconds + SpinLandingSeconds(ActiveSettings, SpinStartingStamina),
                    "旋风砸地范围内无目标");
            }
        }

        private static int SpinRevolution(float time, float period) => Mathf.FloorToInt(time / period + .00001f);

        private readonly struct SpinHit
        {
            public readonly int Turn;
            public readonly float Angle;
            public SpinHit(int turn, float angle)
            {
                Turn = turn;
                Angle = angle;
            }
        }
    }
}
