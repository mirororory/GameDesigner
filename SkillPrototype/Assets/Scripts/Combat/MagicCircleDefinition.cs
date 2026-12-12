using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/阵底")]
    public sealed class MagicCircleDefinition : MagicAsset
    {
        [InspectorName("阵营")] public MagicFactionDefinition Faction;
        [InspectorName("样式")] public MagicCircleStyle Style;
        [Range(0,.9f),InspectorName("中心禁区")] public float Inner = .19f;
        [Range(.1f,1),InspectorName("摆放外径比例")] public float Outer = .92f;
        [InspectorName("边界多边形（空为圆）")] public Vector2[] Boundary = Array.Empty<Vector2>();
        [InspectorName("内部禁区")] public Vector2[] Blocked = Array.Empty<Vector2>();
        [InspectorName("固定效果")] public MagicEffectDefinition[] Effects = Array.Empty<MagicEffectDefinition>();
    }
}
