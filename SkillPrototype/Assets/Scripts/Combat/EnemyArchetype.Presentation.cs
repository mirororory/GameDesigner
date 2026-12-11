using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class EnemyArchetype
    {
        public GameObject ModelPrefab;
        public WeaponActionSet WeaponSet;
        public SwordMove AttackSlot;
        public SlashDefinition AttackAction;
        public AnimationClip AttackClip;
        public GameObject ProjectilePrefab;

        internal SlashDefinition EffectiveAttack => AttackAction ? AttackAction : WeaponSet ? WeaponSet.For(AttackSlot) : null;
        internal GameObject EffectiveProjectile => Kind != SlimeKind.Spitter ? null :
            ProjectilePrefab ? ProjectilePrefab : WeaponSet && WeaponSet.FiresArrow(AttackSlot) ? WeaponSet.ArrowPrefab : null;

        private bool ValidatePresentation(out string error)
        {
            error = null;
            if (WeaponSet && !Enum.IsDefined(typeof(SwordMove), AttackSlot))
                error = "敌人选择了无效的装备动作槽。";
            else if (Kind == SlimeKind.Spitter && WeaponSet && !ProjectilePrefab && !WeaponSet.ArrowPrefab &&
                Array.IndexOf(WeaponSet.ArrowSlots ?? Array.Empty<SwordMove>(), AttackSlot) >= 0)
                error = "装备槽声明发射箭矢，缺少弹体。";
            return error == null;
        }
    }
}
