using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName="Blade Lab/魔法模块/施法")]
    public class SpellCasting : SpellModuleDefinition
    {
        [InspectorName("输入")] public SpellInputMode Input;
        [InspectorName("阵图锚点")] public SpellDisc Disc;
        [InspectorName("向上借力")] public bool Lift;
        [InspectorName("指定释放动作")] public bool OverrideGesture;
        [InspectorName("释放动作")] public StaffRelease Gesture;

        public override void Configure(SpellRecipe recipe)
        {
            recipe.Input=Input;
            recipe.Disc=Disc;
            recipe.Lift=Lift;
            recipe.OverrideGesture=OverrideGesture;
            recipe.Gesture=Gesture;
        }
    }
}
