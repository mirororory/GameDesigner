using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/效果")]
    public sealed class MagicEffectDefinition : MagicAsset
    {
        [InspectorName("规则")] public MagicRule[] Rules = Array.Empty<MagicRule>();
        [HideInInspector] public SkillDefinition FlowSkill;
        [HideInInspector] public MagicEvent FlowEvent = MagicEvent.命中;
    }
}
