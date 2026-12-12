using System;
using UnityEngine;

namespace BladeLab
{
    public enum StaffKind { 魔棒, 短杖, 标准, 长杖, 重杖, 仪式杖 }
    public enum StaffMaterial { 木质, 金属, 水晶, 骨质, 黑曜 }
    public enum GemFamily { 储能, 增幅, 节能, 恢复, 耐久, 稳定, 引导, 特殊 }
    public enum GemCut { 圆形, 菱形, 棱柱 }
    [Serializable] public sealed class StaffSocketDefinition
    {
        [InspectorName("孔名")] public string Label="镶嵌孔";
        [Range(0,1), InspectorName("轴向位置")] public float Along=.8f;
        [InspectorName("偏移与旋转")] public Vector3 Offset, Euler;
        [Min(.01f), InspectorName("最大直径")] public float Size=.12f;
        [InspectorName("允许的切型（空为通用）")] public GemCut[] Cuts=Array.Empty<GemCut>();
        [InspectorName("偏好类型")] public GemFamily Preferred;
        [InspectorName("通用孔")] public bool Universal;
        [Range(0,3),InspectorName("效果倍率")] public float Gain=1;
        [InspectorName("能量优先级（小优先）")] public int Priority;
        public bool Fits(GemDefinition gem)=>!gem || gem.Size<=Size && (Cuts.Length==0 || Array.IndexOf(Cuts,gem.Cut)>=0);
    }
    [Serializable] public sealed class StaffTuning
    {
        [InspectorName("孔位、杖型、材质、阵营权重")] public Vector4 Weights=new(35,25,15,15);
        [Min(0),InspectorName("宝石关系权重")] public float Relation=10;
        [InspectorName("各档起始分数")] public float[] Bands={0,30,50,70,90};
        [InspectorName("各档正面效果")] public float[] Gain={0,.4f,.75f,1,1.2f};
        [InspectorName("各档磨损倍率")] public float[] Wear={2,1.5f,1.15f,1,.85f};
        [Range(0,1),InspectorName("严重冲突额外耗蓝")] public float Penalty=.15f;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/法杖")]
    public sealed class StaffDefinition : MagicAsset
    {
        [InspectorName("杖型")] public StaffKind Kind = StaffKind.标准;
        [InspectorName("材质")] public StaffMaterial Surface;
        [InspectorName("亲和阵营")] public MagicFactionDefinition Faction;
        [InspectorName("外部模型与校准")] public WeaponActionSet Model;
        [InspectorName("握持动作")] public StaffPoseProfile Pose;
        [Min(.15f),InspectorName("长度（米）")] public float Length=1.25f;
        [Range(.01f,.16f),InspectorName("杖身直径")] public float Width=.048f;
        [Min(.05f),InspectorName("重量（千克）")] public float Mass=1.6f;
        [Range(0,1),InspectorName("重心")] public float Balance=.48f;
        [Range(0,1),InspectorName("主握点")] public float Grip=.42f;
        [Range(0,1),InspectorName("副握点")] public float Support=.65f;
        [Range(.03f,.3f),InspectorName("杖头大小")] public float Crown=.15f;
        [InspectorName("杖身颜色")] public Color Wood=new Color(.28f,.115f,.055f);
        [InspectorName("饰件颜色")] public Color Trim=new Color(1,.64f,.2f);
        [Min(1),InspectorName("基础耐久")] public float Durability=120;
        [Min(0),InspectorName("储能承载上限")] public float Capacity=80;
        [Min(0),InspectorName("材质磨损倍率")] public float Wear=1;
        [InspectorName("宝石孔")] public StaffSocketDefinition[] Sockets=Array.Empty<StaffSocketDefinition>();
        [InspectorName("适配规则")] public StaffTuning Tuning=new();
        [InspectorName("起手倍率 / 重量")] public AnimationCurve Raise=Timing(.65f,.8f,1,1.15f,1.4f,1.8f);
        [InspectorName("收招倍率 / 重量")] public AnimationCurve Recover=Timing(.65f,.8f,1,1.2f,1.5f,2);
        [InspectorName("威力 / 剩余耐久比例")] public AnimationCurve Power=WearCurve(.6f,.8f,.95f);
        [InspectorName("耗蓝 / 剩余耐久比例")] public AnimationCurve Cost=WearCurve(1.25f,1.12f,1);
        static AnimationCurve WearCurve(float zero,float low,float mid)=>new(new Keyframe(0,zero),new Keyframe(.15f,low),new Keyframe(.4f,mid),new Keyframe(.7f,1),new Keyframe(1,1));
        static AnimationCurve Timing(float a,float b,float c,float d,float e,float f)=>new(new Keyframe(.3f,a),new Keyframe(.8f,b),new Keyframe(1.6f,c),new Keyframe(2.8f,d),new Keyframe(4.5f,e),new Keyframe(7,f));
    }
}
