using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable] public sealed class MagicLayer
    {
        [InspectorName("显示")] public bool Visible = true;
        [InspectorName("名称")] public string Name;
        [InspectorName("图片")] public Texture2D Texture;
        [InspectorName("精灵")] public Sprite Sprite;
        [InspectorName("材质")] public Material Material;
        [InspectorName("颜色与透明度")] public Color Tint = Color.white;
        [InspectorName("中心偏移")] public Vector2 Offset;
        [InspectorName("宽高比例")] public Vector2 Size = Vector2.one;
        [InspectorName("旋转角度")] public float Angle;
        [InspectorName("转速 °/秒")] public float Speed;
        [Min(0), InspectorName("发光")] public float Glow = 1;
        [Min(0), InspectorName("脉冲频率")] public float Pulse;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/样式")]
    public sealed class MagicCircleStyle : MagicAsset
    {
        [Range(3,24),InspectorName("阵纹边数")] public int Sides = 6;
        [Range(1,8),InspectorName("星纹步长")] public int Step = 2;
        [InspectorName("绘制基础阵纹")] public bool DrawBase = true;
        [InspectorName("图层（从下至上）")] public MagicLayer[] Layers = Array.Empty<MagicLayer>();
    }
}
