using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable] public struct StaffBonus
    {
        [InspectorName("威力 %")] public float Power;
        [InspectorName("节能 %")] public float Economy;
        [InspectorName("引导加速 %")] public float Channel;
        [InspectorName("每秒回蓝")] public float Recovery;
        [InspectorName("每类符文威力 %")] public float Resonance;
        public void Add(StaffBonus other,float scale)
        {
            Power+=other.Power*scale; Economy+=other.Economy*scale; Channel+=other.Channel*scale;
            Recovery+=other.Recovery*scale; Resonance+=other.Resonance*scale;
        }
        public static StaffBonus Convert(MagicEffectDefinition[] old)
        {
            var result=new StaffBonus();
            foreach(var effect in old)
                if(effect)foreach(var r in effect.Rules)
                    switch(r.Stat)
                    {
                        case MagicStat.伤害百分比:result.Power+=r.Value;break;
                        case MagicStat.节省法力百分比:result.Economy+=r.Value;break;
                        case MagicStat.凝聚加速百分比:result.Channel+=r.Value;break;
                        case MagicStat.按种类增伤百分比:result.Resonance+=r.Value;break;
                        case MagicStat.回魔:case MagicStat.回复生命:result.Recovery+=r.Value;break;
                        case MagicStat.伤害转化法力百分比:result.Economy+=r.Value;break;
                    }
            return result;
        }
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/宝石")]
    public sealed class GemDefinition : MagicAsset
    {
        [InspectorName("系列")] public GemFamily Family;
        [InspectorName("切型")] public GemCut Cut;
        [Range(1,5),InspectorName("品质")] public int Tier=1;
        [Min(.01f),InspectorName("直径")] public float Size=.075f;
        [InspectorName("颜色")] public Color Color=Color.cyan;
        [InspectorName("自定义模型")] public GameObject Model;
        [Min(0),InspectorName("储能容量")] public float Capacity;
        [Min(.01f),InspectorName("注入速度")] public float Rate=15;
        [Min(0),InspectorName("重量")] public float Mass;
        [Min(0),InspectorName("附加耐久")] public float Toughness;
        [Range(0,.9f),InspectorName("磨损减免")] public float Protection;
        [Min(0),InspectorName("稳定加分")] public float Stability;
        [Min(0),InspectorName("法力恢复加成 / 秒")] public float Regen;
        [InspectorName("偏好杖型")] public StaffKind[] Staves=Array.Empty<StaffKind>();
        [InspectorName("偏好材质")] public StaffMaterial[] Materials=Array.Empty<StaffMaterial>();
        [InspectorName("亲和阵营")] public MagicFactionDefinition Faction;
        [InspectorName("协同宝石")] public GemDefinition[] Allies=Array.Empty<GemDefinition>();
        [InspectorName("排斥宝石")] public GemDefinition[] Rivals=Array.Empty<GemDefinition>();
        [InspectorName("法杖增益")] public StaffBonus Bonus;
        [InspectorName("冲突代价")] public StaffBonus Penalty;
        [HideInInspector] public MagicEffectDefinition[] Effects=Array.Empty<MagicEffectDefinition>();
        [HideInInspector] public MagicEffectDefinition[] Penalties=Array.Empty<MagicEffectDefinition>();
        public void ConvertLegacy()
        {
            if(Effects.Length>0)Bonus=StaffBonus.Convert(Effects);
            if(Penalties.Length>0)Penalty=StaffBonus.Convert(Penalties);
            Effects=Penalties=Array.Empty<MagicEffectDefinition>();
        }
    }
}
