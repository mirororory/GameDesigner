using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace BladeLab
{
    // Each sword asset has its own Git identity. The library holds their references and shared locomotion.
    public sealed class CombatLibrary : ScriptableObject
    {
        [SerializeField] internal SkillDefinition[] skills;
        [SerializeField] internal WorkbenchGraph behavior, logic, animationGraph;
        [SerializeField] internal SlashDefinition[] swords;
        [SerializeField] internal MovementSettings movement;
        [SerializeField] internal float dashRange;
        [SerializeField] internal GunSettings pistol, machineGun;

        internal PracticeSettingsData Read(SlashSettings fallback)
        {
            var data = PracticeSettingsData.FromShared(fallback, false);
            for (int i = 0; swords != null && i < swords.Length && i <= (int)SwordMove.Spin; i++)
                if (swords[i] != null) data.Set((SwordMove)i, swords[i].Settings);
            var presentation=Resources.Load<CombatPresentation>("CombatPresentation");
            if(presentation && presentation.SwordEquipment)
                for(int i=0;i<=4;i++)
                {
                    var definition=presentation.SwordEquipment.For((SwordMove)i);
                    if(definition) data.Set((SwordMove)i,definition.Settings);
                }
            data.Motion = movement.Clamped();
            data.DashRange = SlashSettings.ClampFinite(dashRange, 1f, 6f, data.DashRange);
            data.SetGun(GunKind.Pistol, pistol);
            data.SetGun(GunKind.MachineGun, machineGun);
            return data;
        }
    }
}
