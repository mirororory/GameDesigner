using System;
using UnityEngine;

namespace BladeLab
{
    public enum SkillRefreshMode { Restart, Extend, KeepExpiry }
    [CreateAssetMenu(menuName="Blade Lab/状态效果",fileName="SkillStatus")]
    public sealed class SkillStatusDefinition : ScriptableObject
    {
        [Tooltip("跨技能引用的稳定键")] public string Key;
        [Min(1)] public int MaxStacks = 3;
        [Min(0)] public float Duration = 5;
        public SkillRefreshMode Refresh;
        public bool Dispellable = true;
        public bool SeparateBySkill;
        public bool SeparateByCaster;
        public string[] GrantedTags = Array.Empty<string>();
    }
    public sealed partial class SkillAtom
    {
        public SkillStatusDefinition Status;
    }
}
