using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/反应")]
    public sealed class MagicReactionDefinition : MagicAsset
    {
        [InspectorName("来源阵营")] public MagicFactionDefinition Source;
        [InspectorName("已有状态")] public SkillStatusDefinition Requires;
        [Min(0),InspectorName("消耗层数，0 保留")] public int Consume = 1;
        [InspectorName("优先级")] public int Priority;
        [InspectorName("反应效果")] public MagicEffectDefinition Effect;
    }
}
