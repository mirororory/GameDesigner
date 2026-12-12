using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName="Blade Lab/魔法模块/生成")]
    public class SpellEmission : SpellModuleDefinition
    {
        [InspectorName("生成原点")] public SpellOrigin Origin;
        [InspectorName("分布")] public SpellPattern Pattern;
        [InspectorName("蓄力成长")] public SpellScaleMode Growth;
        [Range(1,128),InspectorName("每组数量")] public int Copies=1;
        [InspectorName("引导期可见")] public bool ShowCharging=true;
        [Range(0,360),InspectorName("展开角")] public float Arc=90;
        [InspectorName("起始角")] public float Angle;
        [Min(0),InspectorName("离地高度")] public float Altitude=1;
        [Min(0),InspectorName("地下深度")] public float Depth=.3f;
        [InspectorName("局部点 / 半径")] public Vector2[] Points={Vector2.zero};
        public override string Check()=>Pattern==SpellPattern.自定点 && Points.Length==0?"自定点需要至少一个点":null;
        public override void Configure(SpellRecipe recipe)
        {
            recipe.Origin=Origin;
            recipe.Pattern=Pattern;
            recipe.Growth=Growth;
            recipe.Copies=Copies;
            recipe.ShowCharging=ShowCharging;
            recipe.Arc=Arc;
            recipe.Angle=Angle;
            recipe.Altitude=Altitude;
            recipe.Depth=Depth;
            recipe.Points=Points;
        }
    }
}
