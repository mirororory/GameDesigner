using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable] public class MagicAffinity
    {
        public MagicFactionDefinition Source, Target;
        [Min(0),InspectorName("伤害倍率")] public float Damage = 1;
        [Min(0),InspectorName("状态时长倍率")] public float Duration = 1;
        [InspectorName("免疫状态")] public SkillStatusDefinition[] Immunity = Array.Empty<SkillStatusDefinition>();
        [InspectorName("附加效果")] public MagicEffectDefinition Effect;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/克制表")]
    public sealed class MagicAffinityTable : MagicAsset
    {
        [InspectorName("克制关系")] public MagicAffinity[] Entries = Array.Empty<MagicAffinity>();
        [InspectorName("反应列表")] public MagicReactionDefinition[] Reactions = Array.Empty<MagicReactionDefinition>();
        public MagicAffinity Find(MagicFactionDefinition a, MagicFactionDefinition b) =>
            a && b ? Array.Find(Entries, e => e != null && e.Source && e.Target && e.Source.Id == a.Id && e.Target.Id == b.Id) : null;
    }
}
