using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/阵营")]
    public sealed class MagicFactionDefinition : MagicAsset
    {
        [HideInInspector] public string Id=Guid.NewGuid().ToString("N");
        [InspectorName("主色")] public Color Primary = new Color(1,.28f,.08f);
        [InspectorName("高光")] public Color Accent = new Color(1,.89f,.47f);
        [InspectorName("默认效果")] public MagicEffectDefinition[] Effects = Array.Empty<MagicEffectDefinition>();
    }
}
