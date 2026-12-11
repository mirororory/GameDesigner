using System;
using UnityEngine;

namespace BladeLab.Editor
{
    [CreateAssetMenu(menuName="Blade Lab/技能试招用例")]
    public sealed class WorkbenchSkillCase : ScriptableObject
    {
        public SkillDefinition Skill;
        public WorkbenchGraph Behavior,Logic,Animation;
        [Min(.25f)] public float Distance=1.35f;
        [Min(1)] public int DurationFrames=150;
        public int[] ExtraAttackFrames=Array.Empty<int>();
        public SkillStatusDefinition StartingStatus;
        public int StartingStacks, StatusTarget=-1;
        public string ExpectedNode;
        [Min(0)] public int NodeVisits=1;
        [TextArea] public string Notes;
    }
}
