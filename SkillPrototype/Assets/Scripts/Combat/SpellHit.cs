using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName="Blade Lab/魔法模块/判定")]
    public class SpellHit : SpellModuleDefinition
    {
        [InspectorName("命中策略")] public SpellContactMode Contact;
        [InspectorName("形状")] public SpellVolume Volume;
        [Min(.01f),InspectorName("接触半径")] public float HitRadius=.15f;
        [Min(.01f),InspectorName("判定高度")] public float HitHeight=1;
        [InspectorName("盒体尺寸")] public Vector3 HitSize=Vector3.one;
        [Min(.025f),InspectorName("命中间隔")] public float Period=.3f;
        [Min(0),InspectorName("每目标上限，0 不限")] public int MaxHits;
        [Min(0),InspectorName("抵达后停留")] public float Stay;
        [InspectorName("随生长路径判定")] public bool Grow;
        public override string Check()=>HitSize.x<=0 || HitSize.y<=0 || HitSize.z<=0?"判定尺寸必须为正":null;
        public override void Configure(SpellRecipe recipe)
        {
            recipe.Contact=Contact;
            recipe.Volume=Volume;
            recipe.HitRadius=HitRadius;
            recipe.HitHeight=HitHeight;
            recipe.HitSize=HitSize;
            recipe.Period=Period;
            recipe.MaxHits=MaxHits;
            recipe.Stay=Stay;
            recipe.Grow=Grow;
        }
    }
}
