using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed class WorkbenchDraft : ScriptableObject
    {
        public PracticeSettingsData Data;
        internal const string LibraryPath = "Assets/Resources/CombatLibrary.asset";
        internal const string PresentationPath = "Assets/Resources/CombatPresentation.asset";
        internal static CombatLibrary Library => AssetDatabase.LoadAssetAtPath<CombatLibrary>(LibraryPath);
        internal static CombatPresentation Presentation => AssetDatabase.LoadAssetAtPath<CombatPresentation>(PresentationPath);
        internal static SlashSettings Seed => AssetDatabase.LoadAssetAtPath<SlashDefinition>("Assets/Settings/Slash.asset")?.Settings ?? SlashSettings.Default;

        internal static void InstallAssets()
        {
            if (!Library)
            {
                var asset = CreateInstance<CombatLibrary>();
                var data = PracticeSettingsData.FromShared(Seed, false);
                const string folder = "Assets/Settings/CombatActions";
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Settings", "CombatActions");
                asset.swords = new SlashDefinition[5];
                foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
                {
                    string path = folder + "/" + move + ".asset";
                    var sword = AssetDatabase.LoadAssetAtPath<SlashDefinition>(path);
                    if (!sword)
                    {
                        sword = CreateInstance<SlashDefinition>();
                        sword.SetAuthoredSettings(data.Get(move));
                        AssetDatabase.CreateAsset(sword, path);
                    }
                    asset.swords[(int)move] = sword;
                }
                asset.dashRange = data.DashRange;
                asset.movement = data.Motion;
                asset.pistol = data.Pistol;
                asset.machineGun = data.MachineGun;
                AssetDatabase.CreateAsset(asset, LibraryPath);
            }
            if (!Presentation) AssetDatabase.CreateAsset(CreateInstance<CombatPresentation>(), PresentationPath);
        }

        internal static PracticeSettingsData Load() => Library ? Library.Read(Seed) : PracticeSettingsData.FromShared(Seed, false);

        internal static string Save(PracticeSettingsData data, CombatPresentation presentation, SlashDefinition selected=null,int selectedSlot=-1,
            Predicate<SlashDefinition> preserve = null)
        {
            InstallAssets();
            return WriteAssets(data, presentation, Library, Presentation,selected,selectedSlot,preserve);
        }

        internal static string WriteAssets(PracticeSettingsData data, CombatPresentation presentation, CombatLibrary lib, CombatPresentation output,
            SlashDefinition selected=null,int selectedSlot=-1,Predicate<SlashDefinition> preserve=null)
        {
            if (!PracticeSettingsData.TryRead(JsonUtility.ToJson(data), out var valid))
                throw new InvalidOperationException("请检查招式时长、伤害与移动参数。");
            var equipmentSource = presentation ? presentation.SwordEquipment : null;
            var equipment = equipmentSource ? WorkbenchDocumentStore.ExistingDraft(equipmentSource) ?? equipmentSource : null;
            SlashDefinition Destination(SwordMove move)
            {
                if ((int)move == selectedSlot && selected) return selected;
                var mapped = equipment ? equipment.For(move) : null;
                return mapped ? mapped : lib.swords[(int)move];
            }
            foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
            {
                var sword = Destination(move);
                if (!sword) throw new InvalidOperationException("缺少招式资产：" + SwordMoves.Label(move));
            }
            foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
            {
                var sword = Destination(move);
                if (preserve?.Invoke(sword) == true) continue;
                var settings = valid.Get(move);
                settings.DashRange = sword.Settings.DashRange; // Dash belongs to the library.
                if (sword.Settings.Equals(settings.Clamped())) continue;
                Undo.RecordObject(sword, "保存 " + SwordMoves.Label(move));
                sword.SetAuthoredSettings(settings);
                EditorUtility.SetDirty(sword);
                AssetDatabase.SaveAssetIfDirty(sword);
            }
            Undo.RecordObject(lib, "保存移动与枪械");
            lib.movement = valid.Motion;
            lib.dashRange = valid.DashRange;
            lib.pistol = valid.Pistol;
            lib.machineGun = valid.MachineGun;
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssetIfDirty(lib);
            if (presentation && output)
            {
                string assetName = output.name;
                Undo.RecordObject(output, "保存战斗表现");
                EditorUtility.CopySerializedIfDifferent(presentation, output);
                output.name = assetName;
                output.hideFlags = HideFlags.None;
                EditorUtility.SetDirty(output);
                AssetDatabase.SaveAssetIfDirty(output);
            }
            return JsonUtility.ToJson(lib.Read(Seed));
        }
    }
}
