using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int EquipmentAssetType = 8, LevelAssetType = 9, GraphAssetType = 10, SkillAssetType = 11;
        [SerializeField] private string registeredAssetCategory;
        private int libraryRegistryVersion = -1;
        private (string id, string label)[] registeredAssetCategories = Array.Empty<(string, string)>();

        private void RefreshAssetCategories()
        {
            if (libraryRegistryVersion == WorkbenchAssetRegistry.Version) return;
            libraryRegistryVersion = WorkbenchAssetRegistry.Version;
            registeredAssetCategories = WorkbenchAssetRegistry.Entries.GroupBy(entry => entry.Category)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => (group.Key, group.First().Label)).ToArray();
            if (!registeredAssetCategories.Any(category => category.id == registeredAssetCategory)) registeredAssetCategory = null;
            lastLibraryFilter = null;
        }

        private void SelectBuiltinAssetType(int type)
        {
            libraryType = type;
            registeredAssetCategory = null;
        }

        private void DrawAssetType()
        {
            RefreshAssetCategories();
            var choices = AssetTypes.Concat(registeredAssetCategories.Select(category => category.label)).ToArray();
            int custom = Array.FindIndex(registeredAssetCategories, category => category.id == registeredAssetCategory);
            int current = custom < 0 ? Mathf.Clamp(libraryType, 0, AssetTypes.Length - 1) : AssetTypes.Length + custom;
            int selected = WorkbenchChrome.Popup(current, choices);
            if (selected == current) return;
            registeredAssetCategory = selected < AssetTypes.Length ? null : registeredAssetCategories[selected - AssetTypes.Length].id;
            libraryType = selected < AssetTypes.Length ? selected : 0;
        }

        private WorkbenchAssetDrop AssetDrop(VisualSocket? socket, float time, bool timed, bool character, bool inView)
            => new WorkbenchAssetDrop(character ? WorkbenchAssetDestination.Character : inView ? WorkbenchAssetDestination.Viewport
                    : timed ? WorkbenchAssetDestination.Timeline : WorkbenchAssetDestination.Socket,
                socket ?? VisualSocket.Ground, time, timed, Id);

        private bool AllowsAssetDrop(Object asset, WorkbenchAssetDrop drop)
        {
            if (!WorkbenchAssetCatalog.IsUsable(asset)) return false;
            var entry = WorkbenchAssetRegistry.Find(asset);
            if (entry != null) return entry.Add != null && (entry.CanDrop == null || entry.CanDrop(asset, drop));
            if (drop.Destination == WorkbenchAssetDestination.Character)
            {
                var rig = (asset as GameObject)?.GetComponentInChildren<Animator>(true);
                return rig && rig.avatar && rig.avatar.isHuman && rig.avatar.isValid;
            }
            return asset switch
            {
                GameObject => true,
                AnimationClip clip => presentation.Character && clip.humanMotion && drop.Destination != WorkbenchAssetDestination.Socket,
                AudioClip => drop.Destination != WorkbenchAssetDestination.Socket,
                SlashDefinition or WeaponActionSet or LevelLayout => drop.Destination == WorkbenchAssetDestination.Action,
                _ => false
            };
        }

        private void AddRegisteredAsset(Object asset, WorkbenchAssetDrop drop)
        {
            var entry = WorkbenchAssetRegistry.Find(asset);
            try
            {
                if (entry == null)
                {
                    AddBuiltInAsset(asset, drop.Socket, drop.Time, drop.Timed);
                    return;
                }
                if (!AllowsAssetDrop(asset, drop))
                {
                    status = "此素材无法添加到当前区域";
                    return;
                }
                entry.Add(asset, new WorkbenchAssetAddContext(drop, (item, socket, time, timed) =>
                {
                    if (item is GameObject effect && IsEffectPrefab(effect))
                        AddEffectPrefab(effect, drop.Destination == WorkbenchAssetDestination.Timeline ? null : socket, time);
                    else AddBuiltInAsset(item, socket, time, timed);
                }));
            }
            catch (Exception error)
            {
                status = asset.name + " · " + error.Message;
                Debug.LogException(error);
            }
        }

        private void UseLibraryLevel(LevelLayout level)
        {
            WorkbenchTrials.SelectedLevel = level;
            status = "已选择试练关卡 · " + level.name;
            Repaint();
        }

        private bool DrawRegisteredAssetPreview(Object asset)
        {
            var extension = WorkbenchAssetRegistry.Find(asset);
            if (extension?.Preview != null)
            {
                Rect preview = GUILayoutUtility.GetRect(60, 96, GUILayout.ExpandWidth(true));
                extension.Preview(asset, preview);
                return true;
            }
            if (asset is LevelLayout layout)
            {
                int elements = layout.Data?.Elements?.Length ?? 0;
                EditorGUILayout.LabelField($"关卡元素 {elements}", EditorStyles.miniLabel);
                return true;
            }
            return false;
        }
    }
}
