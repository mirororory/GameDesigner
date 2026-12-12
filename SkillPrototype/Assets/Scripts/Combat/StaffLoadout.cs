using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable] public struct StaffSlot
    {
        [InspectorName("宝石")] public GemDefinition Gem;
        [Min(0),InspectorName("初始储能")] public float Charge;
    }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/镶嵌方案")]
    public sealed class StaffLoadout : MagicAsset
    {
        [InspectorName("法杖")] public StaffDefinition Staff;
        [InspectorName("孔位配置")] public StaffSlot[] Slots=Array.Empty<StaffSlot>();
        [Range(0,1),InspectorName("初始耐久比例")] public float Condition=1;
        public GemDefinition At(int i)=>i>=0 && i<Slots.Length ? Slots[i].Gem:null;
    }
}
