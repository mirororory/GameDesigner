using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName="Blade Lab/魔法模块/运动")]
    public class SpellMotion : SpellModuleDefinition
    {
        [InspectorName("轨迹")] public SpellTrajectory Path;
        [InspectorName("进度")] public AnimationCurve Progress=AnimationCurve.Linear(0,0,1,1);
        [InspectorName("转速 °/秒")] public float Spin=160;
        [Min(0),InspectorName("环绕半径")] public float Orbit=.8f;
        [Min(0),InspectorName("扩展距离")] public float Expansion=5;
        [InspectorName("抛物线顶高")] public float ArcHeight=2;
        [InspectorName("路径控制点 / 米")] public Vector3[] Curve={Vector3.zero,new(.3f,1,0),new(0,2,.5f)};
        public override string Check()=>Path==SpellTrajectory.自由曲线 && Curve.Length<2?"曲线至少需要两个点":null;
        public override void Configure(SpellRecipe recipe)
        {
            recipe.Path=Path;
            recipe.Progress=Progress;
            recipe.Spin=Spin;
            recipe.Orbit=Orbit;
            recipe.Expansion=Expansion;
            recipe.ArcHeight=ArcHeight;
            recipe.Curve=Curve;
        }
    }
}
