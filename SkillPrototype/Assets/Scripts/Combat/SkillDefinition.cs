using System;
using UnityEngine;

namespace BladeLab
{
    public enum SkillTrigger
    {
        Input, CastStart, Hit, CastEnd, Timeline, Interrupted, WindowEnd, DamageDealt, DamageBlocked, DamageTaken,
        Kill, Healed, StatusApplied, StatusStackCapped, StatusExpired, StatusDispelled, StatusConsumed
    }
    public enum SkillConditionKind
    {
        Always, HasTag, BuffStacks, Stamina, HitConfirmed, InWindow, InputConfirmed, Health, Attribute, DamageCause
    }
    public enum SkillAtomKind
    {
        PlayAction, DealDamage, AddBuff, RemoveBuff, SetTag, ClearTag, SpendStamina, EmitEvent, ConsumeInput, Registered,
        Heal, GrantStamina, ModifyAttribute, ConsumeBuff
    }
    public enum SkillAtomTarget { HitTarget, Caster }
    public enum SkillConditionMode { All, Any }
    public enum SkillComparison { AtLeast, AtMost, Equal, NotEqual, Greater, Less }
    public enum SkillDamageCause { Applied, Defeated, RollImmunity, HitImmunity, StatusImmunity, SuperArmor, TargetDown, Healed, FullHealth }

    [Serializable]
    public sealed class SkillCondition
    {
        public SkillConditionKind Kind;
        public SkillAtomTarget Target;
        public string Key;
        public float Value;
        public SkillStatusDefinition Status;
        public string StatusSourceSkillId;
        public SkillComparison Comparison;
        public SkillDamageCause Cause;
    }

    [Serializable]
    public sealed partial class SkillAtom
    {
        public SkillAtomKind Kind;
        public SkillAtomTarget Target;
        public string Key;
        public string ResolverId;
        public string StatusSourceSkillId;
        public float Value;
        public float Duration;
        public float Radius;
        public SwordMove Move;
    }

    [Serializable]
    public sealed class SkillRule
    {
        public string Id = Guid.NewGuid().ToString("N");
        public bool Enabled = true;
        public SkillTrigger Trigger;
        public string EventId;
        public bool CaptureDuringCast;
        public bool MatchMove;
        public SwordMove Move;
        public SkillCondition Condition = new SkillCondition();
        public SkillConditionMode ConditionMode;
        public SkillCondition[] Conditions = Array.Empty<SkillCondition>();
        public SkillAtom[] Atoms = Array.Empty<SkillAtom>();
    }

    [CreateAssetMenu(menuName = "Blade Lab/技能")]
    public sealed class SkillDefinition : ScriptableObject
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string DisplayName;
        public SwordMove EntryMove;
        public SlashDefinition EntryAction;
        public bool Passive;
        public SpellDefinition Spell;
        [Min(0f)] public float StaminaCost;
        [Min(0f)] public float Cooldown;
        public bool RefundOnInterrupt;
        [Min(0.01f)] public float BaseDamageScale = 1f;
        public string RequiredTag, BlockedTag;
        public SkillRule[] Rules = Array.Empty<SkillRule>();
        public ActionGameplayEvent[] EntryEvents = Array.Empty<ActionGameplayEvent>();
        public WorkbenchGraph Flow;
        public SkillTrigger FlowTrigger;
        public string FlowEventId;

        public bool Validate(out string error)
        {
            error = null;
            if (EntryAction && EntryAction.Template != EntryMove)
            {
                error = "技能入场动作的模板需要与技能招式一致。";
                return false;
            }
            if (Passive && Flow && FlowTrigger == SkillTrigger.Input)
            {
                error = "被动技能流程需要订阅战斗事件。";
                return false;
            }
            if (!Flow) return true;
            if (Flow.Kind != WorkbenchGraphKind.SkillFlow)
            {
                error = "技能需引用技能流程图。";
                return false;
            }
            if (!Flow.Validate(out error)) return false;
            foreach (var node in Flow.Nodes)
            {
                if (node.Kind != WorkbenchGraphNodeKind.SkillCondition &&
                    (node.Kind != WorkbenchGraphNodeKind.SkillAction || string.IsNullOrEmpty(node.Key))) continue;
                int matches = 0;
                if (!string.IsNullOrWhiteSpace(node.Key)) foreach (var rule in Rules ?? Array.Empty<SkillRule>())
                    if (rule != null && rule.Enabled && rule.Id == node.Key) matches++;
                if (matches == 1) continue;
                error = $"节点「{node.Title ?? node.Id}」需要引用唯一且已启用的技能规则。";
                return false;
            }
            return true;
        }
    }

    [Serializable]
    public sealed class ActionGameplayEvent
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string EventId;
        public bool Enabled = true;
        public bool FollowWindup;
        [Min(0f)] public float Time;
        [Min(0f)] public float Duration;

        internal float Start(float windup) => Mathf.Max(0f, Time + (FollowWindup ? windup : 0f));
    }

    public readonly struct SkillDamageReceipt
    {
        public readonly string SkillId, Target, Source;
        public readonly string RuleId;
        public readonly int TargetId, CastId, Requested, Applied, Before, After;
        public readonly float Time, ActionTime;
        public readonly SkillDamageCause Cause;
        public int Healed => Mathf.Max(0, After - Before);

        internal SkillDamageReceipt(string skillId, string target, string source, int castId, int requested,
            int before, int after, float time, float actionTime, SkillDamageCause cause = SkillDamageCause.Applied,
            int targetId = -2, string ruleId = null)
        {
            SkillId = skillId;
            Target = target;
            Source = source;
            CastId = castId;
            Requested = requested;
            Applied = Mathf.Max(0, before - after);
            Before = before;
            After = after;
            Time = time;
            ActionTime = actionTime;
            Cause = cause;
            TargetId = targetId;
            RuleId = ruleId;
        }
    }

    public readonly struct SkillEventRecord
    {
        public readonly string SkillId, Key, Target;
        public readonly SkillTrigger Trigger;
        public readonly SwordMove Move;
        public readonly int CastId;
        public readonly int TargetId, CasterId;
        public readonly float Time, ActionTime;

        internal SkillEventRecord(string skillId, SkillTrigger trigger, string key, SwordMove move, string target,
            int castId, float time, float actionTime, int targetId, int casterId)
        {
            SkillId = skillId;
            Trigger = trigger;
            Key = key;
            Move = move;
            Target = target;
            CastId = castId;
            Time = time;
            ActionTime = actionTime;
            TargetId = targetId;
            CasterId = casterId;
        }
    }
}
