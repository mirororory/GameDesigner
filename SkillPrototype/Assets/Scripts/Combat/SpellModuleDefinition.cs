using System;
using UnityEngine;

namespace BladeLab
{
    public enum SpellOrigin { 杖尖, 施法者, 落点, 上空, 地下 }
    public enum SpellPattern { 单点, 圆盘, 圆周, 直线, 扇形, 螺旋, 自定点, 随机 }
    public enum SpellTrajectory { 直线, 抛物线, 下降, 上升, 环绕, 旋转扩散, 自由曲线, 静止 }
    public enum SpellContactMode { 抵达爆发, 首次接触爆发, 每目标一次, 周期, 持续接触 }
    public enum SpellVolume { 球, 胶囊, 盒, 圆柱 }
    public enum SpellForm { 光球, 尖锥, 生长路径, 喷流, 几何体 }
    public enum SpellInputMode { 按住释放, 瞬发, 持续引导 }
    public enum SpellDisc { 杖尖, 落点, 脚下 }
    public enum SpellScaleMode { 强化, 增量 }
    public enum SpellActorKind { 玩家, 敌人, 机关 }

    // Each asset configures a single slot. No module owns a cast, has access to the game or mutates its source.
    public abstract class SpellModuleDefinition : MagicAsset
    {
        public abstract void Configure(SpellRecipe recipe);
        public virtual string Check()=>null;
    }

    [Serializable]
    public sealed class SpellAssembly
    {
        [InspectorName("施法")] public SpellCasting Casting;
        [InspectorName("生成与分布")] public SpellEmission Emission;
        [InspectorName("运动")] public SpellMotion Motion;
        [InspectorName("判定")] public SpellHit Hit;
        [InspectorName("表现")] public SpellVisual Visual;
        public SpellModuleDefinition[] Modules=>new SpellModuleDefinition[]{Casting,Emission,Motion,Hit,Visual};
        public void Clear(int index)
        {
            switch(index)
            {
                case 0:Casting=null;break;
                case 1:Emission=null;break;
                case 2:Motion=null;break;
                case 3:Hit=null;break;
                case 4:Visual=null;break;
            }
        }
        public void Set(SpellModuleDefinition item)
        {
            switch(item)
            {
                case SpellCasting c:Casting=c;break;
                case SpellEmission e:Emission=e;break;
                case SpellMotion m:Motion=m;break;
                case SpellHit h:Hit=h;break;
                case SpellVisual v:Visual=v;break;
            }
        }
    }

    [Serializable]
    public sealed class SpellTrack
    {
        [Min(0),InspectorName("起点秒数")] public float Start;
        [Min(0),InspectorName("时长，0 跟随")] public float Length;
        public bool Contains(float t)=>t+.00001f>=Start && (Length<=0 || t<Start+Length-.00001f);
    }

    [Serializable]
    public sealed class SpellScore
    {
        [InspectorName("法杖轨")] public SpellTrack Staff=new();
        [InspectorName("阵图轨")] public SpellTrack Disc=new();
        [InspectorName("生成延迟")] [Min(0)] public float Delay;
        [InspectorName("运动轨")] public SpellTrack Travel=new();
        [InspectorName("命中轨")] public SpellTrack Contact=new();
        [InspectorName("表现轨")] public SpellTrack Effect=new();
        [InspectorName("杖尖动作关键帧")] public BladeTrajectory Gesture=new();
        [InspectorName("附加特效与声音")] public ActionVisuals Layers=new();
    }

    public sealed class SpellRecipe
    {
        public readonly SpellDefinition Spell;
        public SpellInputMode Input;
        public SpellDisc Disc;
        public SpellScaleMode Growth;
        public SpellOrigin Origin;
        public SpellPattern Pattern;
        public SpellTrajectory Path;
        public SpellContactMode Contact=SpellContactMode.首次接触爆发;
        public SpellVolume Volume;
        public SpellForm Form;
        public bool Lift,ShowCharging=true,Grow,OverrideGesture;
        public StaffRelease Gesture;
        public int Copies=1,MaxHits,Branches,Sparks=48;
        public float Arc=360,Angle,Spin,Orbit=1,Expansion=4,Altitude=1,Depth=1,ArcHeight=2;
        public float HitRadius=.13f,HitHeight=1,Period=.3f,Stay,Fade=.2f,Thickness=.2f;
        public Vector3 HitSize=Vector3.one;
        public Vector2[] Points=Array.Empty<Vector2>();
        public Vector3[] Curve=Array.Empty<Vector3>();
        public AnimationCurve Progress;
        public Material Material;
        public GameObject Particle;
        public float Trail;
        public Func<int,int,float,Vector2> Placement;
        public Func<SpellRoute,float,Vector3> Position;
        public bool Multiple=>Growth==SpellScaleMode.增量;
        public int Count(int paid)=>paid<=0?0:Mathf.Min(256,Copies*(Multiple?paid:1));
        public int TotalCount(int paid)=>Input==SpellInputMode.持续引导?Count(1)*paid:Count(paid);
        public int Level(int paid)=>Multiple?1:Mathf.Max(1,paid);
        public bool Burst=>Contact is SpellContactMode.首次接触爆发 or SpellContactMode.抵达爆发;
        public SpellRecipe(SpellDefinition s)
        {
            Spell=s;
            // Older files have no assembly. Translate once at the boundary, then use the same pipeline.
            if(s.Modules?.Emission==null && s.Kind==SpellKind.区域降落)
            {
                Growth=SpellScaleMode.增量;Origin=SpellOrigin.上空;
                Pattern=s.Spread switch {SpellSpread.随机=>SpellPattern.随机,SpellSpread.环形=>SpellPattern.圆周,
                    SpellSpread.螺旋=>SpellPattern.螺旋,_=>SpellPattern.圆盘};
                if(!s.Modules?.Motion)Path=SpellTrajectory.下降;
                if(!s.Modules?.Hit)Contact=SpellContactMode.抵达爆发;
                if(!s.Modules?.Casting){Lift=true;Disc=SpellDisc.落点;}
            }
            if(s.Modules!=null)foreach(var module in s.Modules.Modules)if(module)module.Configure(this);
        }
        public Vector2 Offset(int i,int count,float seed)
        {
            if(Placement!=null)return Placement(i,count,seed);
            float t=count==1?.5f:i/(count-1f);
            float angle=Angle+360f*i/count,r=1;
            switch(Pattern)
            {
                case SpellPattern.单点:return Vector2.zero;
                case SpellPattern.圆盘:angle=Angle+i*137.50776f+seed*36;r=Mathf.Sqrt((i+seed)/count);break;
                case SpellPattern.随机:angle=Angle+seed*360;r=Mathf.Sqrt(Mathf.Repeat(seed*233,1));break;
                case SpellPattern.螺旋:r=(i+.5f)/count;angle=Angle+1080*r;break;
                case SpellPattern.直线:return MagicLayout.Rotate(new Vector2(0,2*t-1),Angle);
                case SpellPattern.扇形:angle=Angle+(t-.5f)*Arc;break;
                case SpellPattern.自定点:return Points.Length==0?Vector2.zero:Points[i%Points.Length];
            }
            return MagicLayout.Rotate(Vector2.up,angle)*r;
        }
    }

    public struct SpellRoute
    {
        public SpellRecipe Recipe;
        public Vector3 From,To,Center,Radial;
        public Quaternion Facing;
        public float Duration;
        public Vector3 At(float t)
        {
            var r=Recipe;
            t=Mathf.Clamp01(t);
            if(r.Progress!=null && r.Progress.length>0)t=Mathf.Clamp01(r.Progress.Evaluate(t));
            if(r.Position!=null)return r.Position(this,t);
            switch(r.Path)
            {
                case SpellTrajectory.下降:return Vector3.Lerp(From,To,t*t);
                case SpellTrajectory.抛物线:return Vector3.Lerp(From,To,t)+Vector3.up*(4*r.ArcHeight*t*(1-t));
                case SpellTrajectory.环绕:
                case SpellTrajectory.旋转扩散:
                    return Center+Quaternion.AngleAxis(r.Spin*t*Duration,Vector3.up)*Radial*
                        (r.Orbit+(r.Path==SpellTrajectory.环绕?0:r.Expansion*t));
                case SpellTrajectory.静止:return From;
                case SpellTrajectory.自由曲线:
                    if(r.Curve.Length>=2)
                    {
                        float f=t*(r.Curve.Length-1);int i=Mathf.Min((int)f,r.Curve.Length-2);
                        var a=r.Curve[Mathf.Max(i-1,0)];var b=r.Curve[i];var c=r.Curve[i+1];var d=r.Curve[Mathf.Min(i+2,r.Curve.Length-1)];
                        float u=f-i;
                        return From+Facing*(b+.5f*u*((c-a)+u*((2*a-5*b+4*c-d)+u*(3*(b-c)+d-a))));
                    }
                    break;
            }
            return Vector3.Lerp(From,To,t);
        }
    }
}
