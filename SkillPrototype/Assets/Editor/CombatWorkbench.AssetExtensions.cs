using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int EquipmentAssetType = 8, LevelAssetType = 9, GraphAssetType = 10, SkillAssetType = 11;
        private static readonly Regex AssetTerms = new Regex(
            "(?:(name|path|label|tag):)?(?:\"([^\"]*)\"|(\\S+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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
            libraryPaths = null;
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
            int selected = EditorGUILayout.Popup(current, choices);
            if (selected == current) return;
            registeredAssetCategory = selected < AssetTypes.Length ? null : registeredAssetCategories[selected - AssetTypes.Length].id;
            libraryType = selected < AssetTypes.Length ? selected : 0;
        }

        private sealed class AssetSearch
        {
            private readonly (string field, string value)[] terms;

            internal AssetSearch(string query)
            {
                terms = AssetTerms.Matches(query ?? "").Cast<Match>().Select(match =>
                    (match.Groups[1].Value.ToLowerInvariant(),
                        (match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value).Trim()))
                    .Where(term => term.Item2.Length > 0).ToArray();
            }

            internal bool Matches(string name, string path, string[] labels)
            {
                foreach (var term in terms)
                {
                    bool byName = Contains(name, term.value);
                    bool byPath = Contains(path, term.value.Replace('\\', '/'));
                    bool byLabel = labels != null && labels.Any(label => Contains(label, term.value));
                    if (!(term.field switch
                    {
                        "name" => byName, "path" => byPath, "label" or "tag" => byLabel, _ => byName || byPath || byLabel
                    })) return false;
                }
                return true;
            }

            private static bool Contains(string value, string term)
                => value != null && value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private WorkbenchAssetDrop AssetDrop(VisualSocket? socket, float time, bool timed, bool character, bool inView)
            => new WorkbenchAssetDrop(character ? WorkbenchAssetDestination.Character : inView ? WorkbenchAssetDestination.Viewport
                    : timed ? WorkbenchAssetDestination.Timeline : WorkbenchAssetDestination.Socket,
                socket ?? VisualSocket.Ground, time, timed, Id);

        private bool AllowsAssetDrop(Object asset, WorkbenchAssetDrop drop)
        {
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
