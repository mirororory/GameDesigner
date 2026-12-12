using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private float hurtRemaining;
        private float immunityRemaining;
        private float respawnRemaining;
        private Vector3 recoilDirection;
        private Action<int, Vector3, float> onSlimeHit;

        public SlimeEncounter Encounter { get; private set; }
        public bool MonstersEnabled { get; private set; } = true;
        public int PlayerHealth { get; private set; } = MaxHealth;
        public float HurtFraction => Mathf.Clamp01(hurtRemaining / HurtDuration);

        public void SetMonstersEnabled(bool enabled)
        {
            if (practiceLevel || MonstersEnabled == enabled) return;
            MonstersEnabled = enabled;
            ResetTrial();
        }

        private void ResetEncounter(bool keepRange)
        {
            PlayerHealth = MaxHealth;
            hurtRemaining = immunityRemaining = respawnRemaining = 0f;
            recoilDirection = Vector3.zero;
            playerFlash = 1f;
            dummy.gameObject.SetActive(!MonstersEnabled && !practiceLevel);
            Encounter?.SetEnabled(MonstersEnabled);
            Encounter?.Reset(fighterStart, keepRange);
            if (practiceLevel) practiceLevel.ResetProgress(Encounter);
        }

        private void ReceiveSlimeHit(int damage, Vector3 source, float timeInSlice)
        {
            if (PlayerHealth <= 0 || damage <= 0) return;
            int previousHealth = PlayerHealth;
            var affectedCast = activeSkillCast;
            if (IsRolling && activeRoll.ProtectsAt(rollElapsed + timeInSlice))
            {
                RollAvoidedHits++;
                AddEvent("翻滚闪避 · 攻击擦过");
                RecordWorkbench(WorkbenchResult.Avoided, "Roll", rollElapsed + timeInSlice, "碰撞时处于无敌窗口",
                    workbenchSliceStart + timeInSlice);
                RecordPlayerDamage(damage, previousHealth, rollElapsed + timeInSlice, affectedCast, SkillDamageCause.RollImmunity);
                return;
            }
            if (ReadSkillTag(CasterSkillTarget, SkillImmunityTag))
            {
                RecordPlayerDamage(damage, previousHealth, Elapsed, affectedCast, SkillDamageCause.StatusImmunity);
                return;
            }
            if (immunityRemaining > 0f)
            {
                RecordPlayerDamage(damage, previousHealth, Elapsed, affectedCast, SkillDamageCause.HitImmunity);
                return;
            }
            if(SpellCast!=null)
            {
                int absorbed=Mathf.Min(Mathf.FloorToInt(SpellShield),damage);
                SpellShield-=absorbed; damage-=absorbed;
                if(damage<=0)return;
                if(incantation!=null)MagicEventAt(MagicEvent.受击,incantation,CasterSkillTarget,damage);
            }
            if (PlayerHealth > damage && (ReadSkillTag(CasterSkillTarget, SkillArmorTag) || IsCasting && ActiveSettings.ResistsInterrupt(Elapsed)))
            {
                PlayerHealth -= damage;
                immunityRemaining = Presentation.Feedback.PlayerImmunity;
                PlayCombatAudio(CombatCue.BodyLight, fighter.position);
                AddEvent($"霸体受击 −{damage} · 动作继续");
                ReportWorkbenchContact(WorkbenchResult.Hit, "霸体承伤，动作继续");
                RecordPlayerDamage(damage, previousHealth, Elapsed, affectedCast, SkillDamageCause.SuperArmor);
                return;
            }
            CloseRestWheel();
            if (Rest.Active)
            {
                if (environment && !environment.CanOccupy(fighter.position,environment.PlayerRadius,environment.PlayerHeight))
                    Stance=PlayerStance.Prone;
                StopRest();
            }
            CancelSpell();
            bool heavy = PlayerHealth <= damage || damage >= 18;
            HitFeedback feedback = FeedbackFor(heavy);
            bool duringRoll = IsRolling || workbenchTrial?.Scenario == WorkbenchScenario.RollBoundary;
            float contactTime = workbenchSliceStart + timeInSlice;
            float actionTime = IsRolling ? rollElapsed + timeInSlice : duringRoll ? contactTime - workbenchRollStart : Elapsed;
            if (workbenchTrial != null)
            {
                string action = duringRoll ? "Roll" : IsCasting ? ActiveMove.ToString() : IsCharging ? chargeMove.ToString() :
                    SelectedGun != GunKind.None ? SelectedGun.ToString() : workbenchAction;
                RecordWorkbench(WorkbenchResult.Hit, action, actionTime,
                    duringRoll ? $"碰撞时无无敌保护 · 失去 {damage} 生命" : $"玩家受击 · 失去 {damage} 生命", contactTime);
            }
            EndRoll(true);
            CancelGunTrial();
            CancelGunUse();
            StopGunPush();
            recoilDirection = Ground(fighter.position - source).normalized;
            if (recoilDirection.sqrMagnitude < .001f) recoilDirection = -fighter.forward;
            if (IsCasting) EndCast("受击打断", interrupted: true);
            if (IsCharging)
            {
                ClearCharge();
                AddEvent("蓄力被打断");
            }
            hurtRemaining = HurtDuration;
            playerFlash = feedback.FlashAmount;
            immunityRemaining = Presentation.Feedback.PlayerImmunity;
            StunRemaining = Mathf.Max(StunRemaining, Presentation.Feedback.PlayerStun * feedback.StunMultiplier);
            PlayerHealth = Mathf.Max(0, PlayerHealth - damage);
            PlayCombatAudio(heavy ? CombatCue.BodyHeavy : CombatCue.BodyLight, fighter.position);
            BeginImpactFeedback(feedback);
            ActionState = PlayerHealth == 0 ? FighterAction.Down : StunRemaining > 0f ? FighterAction.HitStun : FighterAction.Free;
            ClearBufferedInput();
            AddEvent($"玩家受击 −{damage} · 生命 {PlayerHealth}");
            RecordPlayerDamage(damage, previousHealth, actionTime, affectedCast,
                PlayerHealth == 0 ? SkillDamageCause.Defeated : SkillDamageCause.Applied);
            if (PlayerHealth == 0)
            {
                StopPlanarMotor();
                respawnRemaining = RespawnDelay;
                AddEvent("倒下了 · 稍后重新入场");
            }
        }

        private bool StrikeSlimesWithBlade()
        {
            bool hit = false;
            for (int i = 0; i < Encounter.Count; i++)
            {
                var slime = Encounter[i];
                if (!slime.Alive || meleeContacts.Contains(i)) continue;
                if(environment&&Mathf.Abs(slime.Position.y-fighter.position.y)>ActiveSettings.AllowedHeight) continue;
                if(environment&&environment.LineBlocked(fighter.position+Vector3.up*.7f,slime.Position+Vector3.up*.7f)) continue;
                Vector3 offset = Ground(slime.Position) - MeleeOrigin;
                if (IsAdvancingThrust(ActiveMove, ActiveFootprint) && swordStepBody >= 0 && i != swordStepBody
                    && Vector3.Dot(offset, castForward) > swordStepBodyDepth + .0001f)
                    continue;
                float reach = ActiveFootprint.Reach;
                Vector3 closest;
                float allowed = slime.BodyRadius;
                if (ActiveMove == SwordMove.Horizontal)
                {
                    float halfAngle = .5f * ActiveFootprint.Angle;
                    float yaw = Mathf.Clamp(Vector3.SignedAngle(MeleeForward, offset, Vector3.up), -halfAngle, halfAngle);
                    Vector3 ray = Quaternion.AngleAxis(yaw, Vector3.up) * MeleeForward;
                    closest = ray * Mathf.Clamp(Vector3.Dot(offset, ray), 0f, reach);
                }
                else
                {
                    float bladeWidth = ActiveFootprint.HalfWidth;
                    closest = MeleeForward * Mathf.Clamp(Vector3.Dot(offset, MeleeForward), bladeWidth, reach - bladeWidth);
                    allowed += bladeWidth;
                }
                if ((offset - closest).sqrMagnitude > allowed * allowed) continue;

                meleeContacts.Add(i);
                hit = true;
                DamageSlime(i, ActiveDamage, CastCount, MeleeKnockback(offset));
            }
            return hit;
        }

        private Vector3 MeleeKnockback(Vector3 offset)
        {
            Vector3 direction = castForward;
            if (ActiveMove == SwordMove.Horizontal)
            {
                Vector3 radial = offset.sqrMagnitude > .0001f ? offset.normalized : castForward;
                // The horizontal blade travels from the fighter's right to left at contact.
                // Carry the target across the swing while still creating space in front of the fighter.
                direction = radial * .78f + Vector3.Cross(radial, Vector3.up) * .62f;
            }
            return SwordKnockback(direction, ActiveMove == SwordMove.Thrust ? .58f : .48f, ActiveCharge01);
        }

        private Vector3 SwordKnockback(Vector3 direction, float distance, float charge = 0f)
        {
            Vector3 away = direction.sqrMagnitude > .0001f ? direction.normalized : castForward;
            return away * (distance * Mathf.Lerp(1f, 2.9f, charge));
        }

        private bool DamageSlime(int index, int damage, int castId, Vector3 knockback = default,
            string workbenchActionName = null, float workbenchTime = -1f, float workbenchActual = -1f,
            Vector3? effectPoint = null, float effectTime = -1f, Vector3 effectDirection = default, bool gun = false,
            string skillSource = null, SkillRun skillRun = null)
        {
            int before = Encounter[index].Health;
            if (before <= 0 || ReadSkillTag(index, SkillImmunityTag))
            {
                RecordSkillDamage(castId, index, damage, before, before, workbenchTime, gun, skillSource, skillRun,
                    before <= 0 ? SkillDamageCause.TargetDown : SkillDamageCause.StatusImmunity);
                if (before > 0)
                    ReportWorkbenchContact(WorkbenchResult.Avoided, "状态免疫 · 未扣除生命", workbenchActionName, workbenchTime, workbenchActual);
                return false;
            }
            bool armored = before > damage && ReadSkillTag(index, SkillArmorTag);
            bool heavy = IsHeavyImpact(damage, knockback);
            HitFeedback feedback = FeedbackFor(heavy);
            if (!Encounter.Hurt(index, damage, armored ? Vector3.zero : knockback, feedback)) return false;
            var slime = Encounter[index];
            RecordEffectContact(castId, gun, workbenchActionName, effectTime >= 0f ? effectTime : workbenchTime,
                effectPoint ?? slime.Position, gun ? effectDirection : knockback);
            PlayCombatAudio(slime.IsRangeTarget ? CombatCue.WoodLight : heavy ? CombatCue.GelHeavy : CombatCue.GelLight, slime.Position);
            if (slime.IsRangeTarget)
                RangeHit = $"{slime.DisplayName}  防御 {slime.Target.Defense}%   原始 {damage}  减免 {damage-slime.Target.DamageAfterDefense(damage)}  扣血 {before-slime.Health}  剩余 {slime.Health}";
            BeginImpactFeedback(feedback);
            if (!slime.IsRangeTarget && !slime.Alive) PlayCombatAudio(CombatCue.SlimeDefeat, slime.Position);
            string enemy = slime.DisplayName;
            AddEvent($"#{castId} 命中{enemy} · 生命 {slime.Health}");
            ReportWorkbenchContact(WorkbenchResult.Hit, $"{enemy}剩余生命 {slime.Health}",
                workbenchActionName, workbenchTime, workbenchActual, SkillTargetLabel(index), castId);
            RecordSkillDamage(castId, index, damage, before, slime.Health, workbenchTime, gun, skillSource, skillRun,
                armored ? SkillDamageCause.SuperArmor : SkillDamageCause.Applied);
            return true;
        }

        private void StrikeSlimesWithWave(SwordWave wave, float span)
        {
            if(wave.Arrow)
            {
                if(wave.HitAnySlime) return;
                float first=float.PositiveInfinity; int nearest=-1;
                for(int i=0;i<Encounter.Count;i++)
                {
                    var target=Encounter[i];
                    if(!target.Alive) continue;
                    float time=wave.TimeToBody(target.Position,target.BodyRadius);
                    if(time<=span+.00001f && time<first) {first=time;nearest=i;}
                }
                if(nearest>=0)
                {
                    var target=Encounter[nearest];
                    if(wave.CrossesSlime(nearest,target.Position,target.BodyRadius,span))
                        DamageSlime(nearest,wave.Damage,wave.CastId,wave.SlimeKnockback,wave.Move.ToString(),wave.Windup+wave.TravelSeconds+first,
                            skillSource: "Arrow");
                }
                return;
            }
            for (int i = 0; i < Encounter.Count; i++)
            {
                var slime = Encounter[i];
                if (slime.Alive && wave.CrossesSlime(i, slime.Position, slime.BodyRadius, span) &&
                    DamageSlime(i, wave.Damage, wave.CastId, wave.SlimeKnockback,
                        "Wave", wave.Windup + wave.TravelSeconds))
                    wave.ShowImpact(slime.VisualRoot, slime.BodyRadius);
            }
        }
    }
}
