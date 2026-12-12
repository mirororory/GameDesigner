using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/魔法/磨损方案")]
    public sealed class StaffWearProfile : MagicAsset
    {
        [Min(0),InspectorName("起手磨损")] public float Start=.1f;
        [Min(0),InspectorName("每档磨损")] public float Step=.15f;
        [Min(0),InspectorName("出手磨损")] public float Launch=.3f;
        [Min(0),InspectorName("负荷倍率")] public float Load=1;
    }
}
