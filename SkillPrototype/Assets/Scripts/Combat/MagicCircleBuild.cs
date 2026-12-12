using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable] public struct RunePlacement
    {
        public RuneDefinition Rune;
        public Vector2 Position;
        public float Angle;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/构筑")]
    public sealed class MagicCircleBuild : MagicAsset
    {
        [InspectorName("阵底")] public MagicCircleDefinition Circle;
        [InspectorName("对称")] public MagicOrder Order = MagicOrder.自由;
        [InspectorName("符文组")] public RunePlacement[] Groups = Array.Empty<RunePlacement>();
    }
}
