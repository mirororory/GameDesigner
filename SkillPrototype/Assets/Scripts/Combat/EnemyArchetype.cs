using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/敌人原型", fileName = "Enemy Archetype")]
    public sealed partial class EnemyArchetype : ScriptableObject
    {
        public string DisplayName;
        public MagicFactionDefinition MagicFaction;
        [InspectorName("自动施放法术")] public SkillDefinition MagicSkill;
        [Min(0),InspectorName("引导时间")] public float MagicHold=1.5f;
        [Min(.05f),InspectorName("施放间隔")] public float MagicInterval=4;
        public SlimeKind Kind;
        public SlimeTuning Tuning = SlimeTuning.Default(SlimeKind.Hopper);
        [ColorUsage(false)] public Color BodyColor = new Color(.52f, .34f, .25f);
        [ColorUsage(false)] public Color WarningColor = new Color(1f, .60f, .28f);
        [Range(.5f, 2f)] public float VisualScale = 1f;
        public WorkbenchGraph Behavior;
        public WorkbenchGraph Logic;
        public bool OverrideRetreatRange;
        [Min(0f)] public float RetreatRange;
        public CombatBody Collision;
        public CombatShape ProjectileCollision;

        public float EffectiveRetreatRange => ResolveRetreatRange(Tuning?.AttackRange ?? 0f, this);

        internal static float ResolveRetreatRange(float attackRange, EnemyArchetype archetype = null,
            LevelElement? spawn = null)
        {
            if (spawn is LevelElement instance && instance.OverrideRetreatRange) return instance.RetreatRange;
            return archetype && archetype.OverrideRetreatRange ? archetype.RetreatRange : attackRange * .58f;
        }

        internal static bool ValidRetreatRange(float value) => value >= 0f && !float.IsInfinity(value);

        public string Label => string.IsNullOrWhiteSpace(DisplayName) ? name : DisplayName;

        public bool Validate(out string error)
        {
            error = null;
            if (!Enum.IsDefined(typeof(SlimeKind), Kind)) error = "敌人行动类型无效。";
            else if (OverrideRetreatRange && !ValidRetreatRange(RetreatRange)) error = "后跳距离必须为有限的非负米数。";
            else if (!Collision.Validate(out error)) return false;
            else if (!string.IsNullOrEmpty(ProjectileCollision.Id) && !ProjectileCollision.Validate(out error)) return false;
            else if (MagicSkill && !MagicSkill.Spell) error="请为敌人选择绑定法术的技能。";
            else if (Behavior && Behavior.Kind != WorkbenchGraphKind.BehaviorTree) error = "决策需要行为树。";
            else if (Logic && Logic.Kind != WorkbenchGraphKind.LogicStateMachine) error = "阶段需要逻辑状态机。";
            else if (Behavior && !Behavior.Validate(out error) || Logic && !Logic.Validate(out error)) return false;
            else if (Tuning == null || Tuning.Health < 1 || Tuning.Damage < 1 ||
                !(Tuning.Speed > 0f && Tuning.BodyRadius > 0f && Tuning.ProjectileRadius > 0f && Tuning.Reach >= 1.2f &&
                    Tuning.DetectionRange > 0f && Tuning.AttackRange > 0f && Tuning.Telegraph > 0f &&
                    Tuning.Recovery > 0f && Tuning.InitialWait > 0f && Tuning.Respawn > 0f &&
                    Tuning.HopDuration > 0f && Tuning.HopDistance > 0f && Tuning.HopHeight >= 0f))
                error = "敌人的生命、伤害、距离、时间或移动参数无效。";
            return error == null && ValidatePresentation(out error);
        }
    }
}
