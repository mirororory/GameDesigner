using System;
using UnityEngine;

namespace BladeLab
{
    public abstract class MagicAsset : ScriptableObject
    {
        [InspectorName("名称")] public string Title;
        [TextArea, InspectorName("说明")] public string Description;
        [InspectorName("图标")] public Texture2D Icon;
        [InspectorName("标签")] public string[] Tags = Array.Empty<string>();
        public string Label => string.IsNullOrEmpty(Title) ? name : Title;
    }
    public enum SpellKind { 单发火球, 区域降落 }
    public enum RuneClass { 通用, 专属, 稀有 }
    public enum MagicOrder { 自由 = 1, 对半 = 2, 四分 = 4, 八分 = 8, 十六分 = 16 }
    public enum MagicStat
    {
        伤害百分比, 半径百分比, 凝聚加速百分比, 节省法力百分比, 数量上限, 强化上限, 尺寸百分比, 落速百分比,
        散布缩小百分比, 引导移速百分比, 回魔, 回复生命, 回复耐力, 追加伤害, 吸血百分比, 护盾,
        低血增伤百分比, 暴击率, 暴击伤害百分比, 伤害转化法力百分比, 反伤, 燃烧地面, 分裂伤害,
        状态延长百分比, 消耗生命, 按种类增伤百分比, 唯一符文增伤百分比, 弹射伤害, 消耗状态, 施加状态, 净化, 延时回响
    }
    public enum MagicEvent { 常驻, 起手, 凝聚, 出手, 命中, 击杀, 受击, 状态施加, 周期, 满层, 到期, 驱散, 消耗 }
    public enum MagicScale { 固定, 实际伤害百分比, 状态层数, 符文种类数, 已损生命比例, 法术基础伤害百分比 }
    [Serializable] public class MagicRule
    {
        [InspectorName("触发")] public MagicEvent When = MagicEvent.命中;
        [InspectorName("作用于自身")] public bool Self;
        [InspectorName("需要状态")] public SkillStatusDefinition Requires;
        [Min(1), InspectorName("所需层数")] public int Stacks = 1;
        [Range(0,100), InspectorName("目标生命上限 %")] public float Health = 100;
        [InspectorName("效果")] public MagicStat Stat;
        [InspectorName("数值")] public float Value = 1;
        [InspectorName("计算依据")] public MagicScale Scale;
        [InspectorName("施加或消耗状态")] public SkillStatusDefinition Status;
        [InspectorName("受对称强化")] public bool Amplify = true;
        [Min(0), InspectorName("强化后上限，0 不限")] public float Cap;
        [Min(0), InspectorName("冷却秒数")] public float Cooldown;
        [Min(0), InspectorName("每次施法每目标次数，0 不限")] public int Limit;
    }
}
