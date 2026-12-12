using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/符文")]
    public sealed class RuneDefinition : MagicAsset
    {
        [InspectorName("类型")] public RuneClass Kind;
        [InspectorName("专属阵营")] public MagicFactionDefinition Faction;
        [InspectorName("符形着色")] public Color Tint = Color.white;
        [Range(.02f,.7f),InspectorName("半尺寸")] public float Radius = .12f;
        [InspectorName("占用轮廓")] public Vector2[] Outline = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
        [InspectorName("对称倍率")] public AnimationCurve Power = AnimationCurve.Linear(1,1,16,16);
        [InspectorName("互斥")] public RuneDefinition[] Excludes = Array.Empty<RuneDefinition>();
        [InspectorName("效果")] public MagicEffectDefinition[] Effects = Array.Empty<MagicEffectDefinition>();
    }
}
