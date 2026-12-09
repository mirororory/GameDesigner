using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const float HurtDuration = .30f;
        private const float RespawnDelay = 1.25f;
        private float hurtRemaining;
        private float immunityRemaining;
        private float respawnRemaining;
        private Vector3 recoilDirection;
        private Action<int, Vector3, float> onSlimeHit;

        internal SlimeEncounter Encounter { get; private set; }
        public bool MonstersEnabled { get; private set; } = true;
        public int PlayerHealth { get; private set; } = MaxHealth;
        public float HurtFraction => Mathf.Clamp01(hurtRemaining / HurtDuration);

        public void SetMonstersEnabled(bool enabled)
        {
            if (MonstersEnabled == enabled) return;
            MonstersEnabled = enabled;
            ResetTrial();
        }

        private void ResetEncounter()
        {
            PlayerHealth = MaxHealth;
            hurtRemaining = immunityRemaining = respawnRemaining = 0f;
            recoilDirection = Vector3.zero;
            dummy.gameObject.SetActive(!MonstersEnabled);
            Encounter.SetEnabled(MonstersEnabled);
            Encounter.Reset(fighterStart);
        }

        private void ReceiveSlimeHit(int damage, Vector3 source, float timeInSlice)
        {
            if (PlayerHealth <= 0 || damage <= 0) return;
            if (IsRolling && activeRoll.ProtectsAt(rollElapsed + timeInSlice))
            {
                RollAvoidedHits++;
                AddEvent("翻滚闪避 · 攻击擦过");
                return;
            }
            if (immunityRemaining > 0f) return;
            EndRoll(true);
            CancelGunTrial();
            CancelGunUse();
            StopGunPush();
            recoilDirection = Ground(fighter.position - source).normalized;
            if (recoilDirection.sqrMagnitude < .001f) recoilDirection = -fighter.forward;
            if (IsCasting) EndCast("受击打断");
            if (IsCharging)
            {
                ClearCharge();
                AddEvent("蓄力被打断");
            }
            hurtRemaining = HurtDuration;
            immunityRemaining = .45f;
            StunRemaining = Mathf.Max(StunRemaining, .22f);
            PlayerHealth = Mathf.Max(0, PlayerHealth - damage);
            PlayCombatAudio(PlayerHealth == 0 || damage >= 18 ? CombatCue.BodyHeavy : CombatCue.BodyLight, fighter.position);
            ActionState = PlayerHealth == 0 ? FighterAction.Down : FighterAction.HitStun;
            ClearBufferedInput();
            AddEvent($"玩家受击 −{damage} · 生命 {PlayerHealth}");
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
                if (!slime.Alive) continue;
                Vector3 offset = Ground(slime.Position) - castOrigin;
                if (IsAdvancingThrust(ActiveMove, ActiveFootprint) && swordStepBody >= 0 && i != swordStepBody
                    && Vector3.Dot(offset, castForward) > swordStepBodyDepth + .0001f)
                    continue;
                float reach = ActiveFootprint.Reach;
                Vector3 closest;
                float allowed = slime.BodyRadius;
                if (ActiveMove == SwordMove.Horizontal)
                {
                    float halfAngle = .5f * ActiveFootprint.Angle;
                    float yaw = Mathf.Clamp(Vector3.SignedAngle(castForward, offset, Vector3.up), -halfAngle, halfAngle);
                    Vector3 ray = Quaternion.AngleAxis(yaw, Vector3.up) * castForward;
                    closest = ray * Mathf.Clamp(Vector3.Dot(offset, ray), 0f, reach);
                }
                else
                {
                    float bladeWidth = ActiveFootprint.HalfWidth;
                    closest = castForward * Mathf.Clamp(Vector3.Dot(offset, castForward), bladeWidth, reach - bladeWidth);
                    allowed += bladeWidth;
                }
                if ((offset - closest).sqrMagnitude > allowed * allowed) continue;

                hit |= DamageSlime(i, ActiveDamage, CastCount, MeleeKnockback(offset));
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

        private bool DamageSlime(int index, int damage, int castId, Vector3 knockback = default)
        {
            if (!Encounter.Hurt(index, damage, knockback)) return false;
            var slime = Encounter[index];
            PlayCombatAudio(IsHeavyImpact(damage, knockback) ? CombatCue.GelHeavy : CombatCue.GelLight, slime.Position);
            if (!slime.Alive) PlayCombatAudio(CombatCue.SlimeDefeat, slime.Position);
            AddEvent($"#{castId} 命中{(index == 0 ? "冲撞怪" : "吐球怪")} · 生命 {slime.Health}");
            return true;
        }

        private void StrikeSlimesWithWave(SwordWave wave, float span)
        {
            for (int i = 0; i < Encounter.Count; i++)
            {
                var slime = Encounter[i];
                if (slime.Alive && wave.CrossesSlime(i, slime.Position, slime.BodyRadius, span) &&
                    DamageSlime(i, wave.Damage, wave.CastId, wave.SlimeKnockback))
                    wave.ShowImpact(slime.Position, slime.BodyRadius);
            }
        }
    }
}
