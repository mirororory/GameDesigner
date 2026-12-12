using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed class WorkbenchAssetItem
    {
        internal string Id, Name, Path, Type, Category, Library;
        internal string[] Labels = Array.Empty<string>();
        internal Object Asset;
        internal bool Character, Effect;
        internal long Size, Modified;
        internal bool External => Library != null;
        internal string FilePath => External ? WorkbenchExternalAssets.Resolve(this) : Path;
    }

    internal sealed class WorkbenchAssetSearch
    {
        private static readonly Regex Tokens = new Regex(
            "(?:(name|path|label|tag|type|source|status):)?(?:\"([^\"]*)\"|(\\S+))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly (string field, string value)[] terms;

        internal WorkbenchAssetSearch(string query)
        {
            terms = Tokens.Matches(query ?? "").Cast<Match>().Select(match =>
                (match.Groups[1].Value.ToLowerInvariant(),
                    (match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value).Trim()))
                .Where(term => term.Item2.Length > 0).ToArray();
        }

        internal bool Matches(WorkbenchAssetItem item, string[] tags, string source = null, string status = null)
        {
            foreach (var term in terms)
            {
                if (!(term.field switch
                {
                    "name" => Contains(item.Name, term.value),
                    "path" => Contains(item.Path, term.value.Replace('\\', '/')),
                    "label" or "tag" => HasTag(item, tags, term.value),
                    "type" => Contains(item.Type, term.value),
                    "source" => Contains(source, term.value),
                    "status" => Contains(status, term.value),
                    _ => Contains(item.Name, term.value) || Contains(item.Path, term.value) || HasTag(item, tags, term.value)
                })) return false;
            }
            return true;
        }

        private static bool HasTag(WorkbenchAssetItem item, string[] tags, string value) =>
            Array.Exists(item.Labels, label => Contains(label, value)) || Array.Exists(tags, tag => Contains(tag, value));

        private static bool Contains(string value, string term) =>
            value != null && value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    [InitializeOnLoad]
    internal static class WorkbenchAssetCatalog
    {
        internal const string PreviewRoot = "Assets/Editor/BladeLabPreviewCache";
        internal const string TrashRoot = "Assets/Editor/BladeLabAssetTrash";
        private static readonly Dictionary<string, WorkbenchAssetItem[]> files = new Dictionary<string, WorkbenchAssetItem[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static WorkbenchAssetItem[] snapshot = Array.Empty<WorkbenchAssetItem>();
        private static int registryVersion = -1;
        private static bool pathsDirty = true;
        internal static int Version { get; private set; }
        internal static event Action Changed;
        internal static event Action ProjectChanged;

        static WorkbenchAssetCatalog()
        {
            EditorApplication.projectChanged += () => pathsDirty = true;
        }

        internal static string Id(Object asset) => GlobalObjectId.GetGlobalObjectIdSlow(asset).ToString();
        internal static Object Resolve(string id) => GlobalObjectId.TryParse(id, out var token)
            ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(token) : null;

        internal static bool InFolder(string path, string root) => path != null &&
            (path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase));

        internal static bool IsTransient(string path) => InFolder(path, PreviewRoot) || InFolder(path, TrashRoot);
        internal static bool IsUsable(Object asset) => asset && EditorUtility.IsPersistent(asset) && !IsTransient(AssetDatabase.GetAssetPath(asset));

        internal static string[] FindActive(string filter) => AssetDatabase.FindAssets(filter, new[] { "Assets" })
            .Where(guid => !IsTransient(AssetDatabase.GUIDToAssetPath(guid))).ToArray();

        internal static bool IsEffect(GameObject prefab) => prefab && (prefab.GetComponentInChildren<ParticleSystem>(true) ||
            Array.Exists(prefab.GetComponentsInChildren<MonoBehaviour>(true), item => item is IWorkbenchEffectSampler));

        internal static IReadOnlyList<WorkbenchAssetItem> ProjectItems
        {
            get { Refresh(); return snapshot; }
        }

        internal static void NotifyPaths(IEnumerable<string> paths)
        {
            bool any = false;
            foreach (string path in paths)
            {
                if (!InFolder(path, "Assets") || InFolder(path, PreviewRoot)) continue;
                changed.Add(path);
                any = true;
            }
            if (!any) return;
            pathsDirty = true;
            ProjectChanged?.Invoke();
            Changed?.Invoke();
        }

        private static void Refresh()
        {
            if (registryVersion != WorkbenchAssetRegistry.Version)
            {
                registryVersion = WorkbenchAssetRegistry.Version;
                pathsDirty = true;
                files.Clear();
            }
            if (!pathsDirty && changed.Count == 0) return;
            pathsDirty = false;
            var paths = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                !IsTransient(path) && CouldBeAsset(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string removed in files.Keys.Where(path => !paths.Contains(path)).ToArray()) files.Remove(removed);
            foreach (string path in paths)
                if (!files.ContainsKey(path) || changed.Contains(path)) files[path] = LoadFile(path);
            changed.Clear();
            snapshot = files.Values.SelectMany(items => items).OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
            Version++;
        }

        private static bool CouldBeAsset(string path)
        {
            Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && (typeof(ScriptableObject).IsAssignableFrom(type) || type == typeof(GameObject) ||
                type == typeof(AnimationClip) || type == typeof(AudioClip) || type == typeof(Material) || type == typeof(SceneAsset) ||
                typeof(Texture).IsAssignableFrom(type));
        }

        private static WorkbenchAssetItem[] LoadFile(string path)
        {
            Object main = AssetDatabase.LoadMainAssetAtPath(path);
            if (!main) return Array.Empty<WorkbenchAssetItem>();
            string[] labels = AssetDatabase.GetLabels(main);
            var result = new List<WorkbenchAssetItem>();
            // Scene contents belong to the scene, not to the imported file's sub-asset list.
            var assets = main is SceneAsset ? new[] { main } : AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (Object asset in assets)
            {
                if (!asset || asset.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
                var registration = WorkbenchAssetRegistry.Find(asset);
                bool isEffect = asset == main && asset is GameObject prefab && IsEffect(prefab);
                bool character = asset == main && asset is GameObject model && model.GetComponentInChildren<Animator>(true);
                string type = registration?.Label ?? (asset switch
                {
                    GameObject _ when asset != main => null,
                    GameObject _ when isEffect => "特效",
                    GameObject _ when character => "角色",
                    GameObject _ => "模型",
                    AnimationClip _ or SlashDefinition _ => "动作",
                    AudioClip _ => "声音",
                    Material _ => "材质",
                    Texture _ or Sprite _ => "贴图",
                    WeaponActionSet _ => "装备",
                    LevelLayout _ or LevelEncounterTemplate _ => "关卡",
                    SceneAsset _ => "场景",
                    EnemyArchetype _ => "敌人",
                    WorkbenchGraph _ => "状态图",
                    MagicAsset _ => "魔法",
                    SkillDefinition _ => "技能",
                    SkillStatusDefinition _ => "状态效果",
                    _ => null
                });
                if (type == null) continue;
                result.Add(new WorkbenchAssetItem { Id = Id(asset), Path = path, Name = asset.name, Asset = asset,
                    Labels = labels, Type = type, Category = registration?.Category, Effect = isEffect, Character = character });
            }
            return result.ToArray();
        }
    }

    internal sealed class WorkbenchAssetCatalogPostprocessor : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] from)
            => WorkbenchAssetCatalog.NotifyPaths(imported.Concat(deleted).Concat(moved).Concat(from));
    }

    internal sealed class WorkbenchAssetSaveProcessor : AssetModificationProcessor
    {
        private static string[] OnWillSaveAssets(string[] paths)
        {
            EditorApplication.delayCall += () => WorkbenchAssetCatalog.NotifyPaths(paths);
            WorkbenchAssetReferences.Invalidate();
            return paths;
        }
    }
}
