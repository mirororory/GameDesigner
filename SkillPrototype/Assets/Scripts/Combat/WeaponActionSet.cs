using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public sealed class WeaponActionBinding
    {
        public SwordMove InputSlot;
        public SlashDefinition Action;
    }

    [CreateAssetMenu(fileName = "WeaponActionSet", menuName = "Blade Lab/武器与动作集")]
    public sealed class WeaponActionSet : ScriptableObject
    {
        public GameObject Model;
        public Vector3 LocalPosition, LocalEuler, LocalScale = Vector3.one;
        public Vector3 SupportHand;
        public bool UseSupportHand;
        public WeaponMarkers Markers;
        public GameObject ArrowPrefab;
        [Min(.01f)] public float ArrowHalfWidth = .065f;
        public CombatShape ProjectileCollision;
        public SwordMove[] ArrowSlots = Array.Empty<SwordMove>();
        public bool FiresArrow(SwordMove move) => ArrowPrefab && Array.IndexOf(ArrowSlots ?? Array.Empty<SwordMove>(), move)>=0;
        public WeaponActionBinding[] Actions = Array.Empty<WeaponActionBinding>();
        public SlashDefinition For(SwordMove slot)
        {
            foreach (var binding in Actions ?? Array.Empty<WeaponActionBinding>())
            {
                if (binding == null || binding.InputSlot != slot || !binding.Action) continue;
                if (binding.Action.Template == slot) return binding.Action;
                var library = Resources.Load<CombatLibrary>("CombatLibrary");
                if (library && library.swords != null && library.swords.Length > (int)slot && library.swords[(int)slot] == binding.Action)
                    return binding.Action;
            }
            return null;
        }
    }
}
