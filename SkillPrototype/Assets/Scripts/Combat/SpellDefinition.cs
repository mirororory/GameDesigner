using System;
using UnityEngine;

namespace BladeLab
{
    public enum SpellSpread { 均匀圆盘, 随机, 环形, 螺旋 }
    [Serializable] public class SpellCastSequence
    {
        [Min(.01f),InspectorName("举杖秒数")] public float Raise=.3f;
        [Min(.01f),InspectorName("每圈秒数")] public float Period=.75f;
        [Min(.01f),InspectorName("松手至出手秒数")] public float Launch=.22f;
        [Min(.01f),InspectorName("收招秒数")] public float Recover=.38f;
        [InspectorName("人形举杖动画")] public AnimationClip RaiseClip;
        [InspectorName("人形引导循环")] public AnimationClip LoopClip;
        [InspectorName("人形释放动画")] public AnimationClip LaunchClip;
        [InspectorName("人形收招动画")] public AnimationClip RecoverClip;
        [InspectorName("圆心")]
        public Vector3 Center = new Vector3(.32f,1.54f,.35f);
        [InspectorName("画圈半径")] public Vector2 Radius = new Vector2(.19f,.13f);
        [InspectorName("画圈平面")] public Vector3 Tilt = new Vector3(58,0,0);
        [InspectorName("反向画圈")] public bool Reverse;
        [InspectorName("圈内进度")] public AnimationCurve Phase = AnimationCurve.Linear(0,0,1,1);
        [InspectorName("出手方向偏移")] public Vector3 ReleaseEuler;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/法术")]
    public sealed class SpellDefinition : MagicAsset
    {
        [HideInInspector] public SpellKind Kind;
        [InspectorName("法术装配")] public SpellAssembly Modules=new();
        [InspectorName("轨道")] public SpellScore Score=new();
        [InspectorName("开放参数")] public MagicStat[] Modifiers={
            MagicStat.伤害百分比,MagicStat.半径百分比,MagicStat.凝聚加速百分比,MagicStat.节省法力百分比,
            MagicStat.数量上限,MagicStat.强化上限,MagicStat.尺寸百分比,MagicStat.落速百分比,MagicStat.散布缩小百分比,
            MagicStat.引导移速百分比,MagicStat.低血增伤百分比,MagicStat.暴击率,MagicStat.暴击伤害百分比,MagicStat.状态延长百分比,
            MagicStat.按种类增伤百分比,MagicStat.唯一符文增伤百分比};
        public bool Allows(MagicStat stat)=>Array.IndexOf(Modifiers,stat)>=0;
        [InspectorName("魔法阵搭配")] public MagicCircleBuild Build;
        [InspectorName("阵营克制表")] public MagicAffinityTable Affinity;
        [InspectorName("法杖与握点")] public WeaponActionSet Staff;
        [InspectorName("默认配装")] public StaffLoadout Loadout;
        [InspectorName("试验备用配装")] public StaffLoadout[] Alternatives=Array.Empty<StaffLoadout>();
        [InspectorName("法杖磨损")] public StaffWearProfile WearProfile;
        [InspectorName("施法动作")] public SpellCastSequence Sequence = new SpellCastSequence();
        [Header("法力与引导")]
        [Min(1),InspectorName("法力上限")] public float MaxMana = 100;
        [Min(0),InspectorName("每秒回蓝")] public float Regen=8;
        [Min(0),InspectorName("恢复延迟")] public float RegenDelay=1.5f;
        [Range(0,1),InspectorName("引导移速比例")] public float Walk = .4f;
        [Min(.025f),InspectorName("凝聚间隔")] public float Interval = .5f;
        [Min(.1f),InspectorName("每档法力")] public float Cost = 10;
        [Range(1,128),InspectorName("档位上限")] public int Limit = 5;
        [Header("弹体与落区")]
        [InspectorName("弹体预制体")] public GameObject ProjectilePrefab;
        [InspectorName("落地预制体")] public GameObject ImpactPrefab;
        [InspectorName("火焰颜色")] public Color Flame = new Color(1,.28f,.04f);
        [Min(.1f),InspectorName("施法距离")] public float Range=14;
        [Min(.1f),InspectorName("飞行速度")] public float Speed=12;
        [Min(.1f),InspectorName("生成高度")] public float Height=7;
        [Min(.1f),InspectorName("落区半径")] public float Area=3;
        [Min(0),InspectorName("落下间隔")] public float Stagger = .09f;
        [HideInInspector] public SpellSpread Spread;
        [Range(1,32),InspectorName("每批数量")] public int Batch = 1;
        [Min(0),InspectorName("击退距离")] public float Knockback = .25f;
        [InspectorName("伤害（横轴为等级）")] public AnimationCurve Damage = new AnimationCurve(new Keyframe(1,30),new Keyframe(2,55),new Keyframe(3,85),new Keyframe(4,120),new Keyframe(5,160));
        [InspectorName("爆炸半径")] public AnimationCurve Blast = AnimationCurve.Linear(1,.8f,5,2.5f);
        [InspectorName("法术效果")] public MagicEffectDefinition[] Effects = Array.Empty<MagicEffectDefinition>();
        public bool Rain => Modules?.Emission?Modules.Emission.Growth==SpellScaleMode.增量:Kind==SpellKind.区域降落;
    }
}
