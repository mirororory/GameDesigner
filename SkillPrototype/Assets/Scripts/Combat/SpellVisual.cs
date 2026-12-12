using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName="Blade Lab/魔法模块/表现")]
    public class SpellVisual : SpellModuleDefinition
    {
        [InspectorName("形体")] public SpellForm Form;
        [Min(.01f),InspectorName("粗细")] public float Thickness=.2f;
        [Min(.01f),InspectorName("消散时长")] public float Fade=.2f;
        [Min(0),InspectorName("拖尾秒数")] public float Trail;
        [Range(0,16),InspectorName("生长分枝")] public int Branches;
        [Range(0,128),InspectorName("喷流粒子数")] public int Sparks=48;
        [InspectorName("材质")] public Material Material;
        [InspectorName("粒子预制体")] public GameObject Particle;

        public override void Configure(SpellRecipe recipe)
        {
            recipe.Form=Form;
            recipe.Branches=Branches;recipe.Sparks=Sparks;
            recipe.Thickness=Thickness;
            recipe.Fade=Fade;
            recipe.Trail=Trail;
            recipe.Material=Material;
            recipe.Particle=Particle;
        }
    }
}
