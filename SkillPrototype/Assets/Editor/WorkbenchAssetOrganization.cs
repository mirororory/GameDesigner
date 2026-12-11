using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    [Serializable]
    internal sealed class WorkbenchAssetNote
    {
        public string id, source, license, approval;
        public string[] tags = Array.Empty<string>();
        public bool archived, hidden;
    }

    [Serializable]
    internal sealed class WorkbenchAssetCollection
    {
        public string id, name, query, type, source, state, directory;
        public bool smart, shared;
        public List<string> members = new List<string>();
    }

    [Serializable]
    internal sealed class WorkbenchAssetMove
    {
        public string guid, original, target, name;
    }

    [FilePath("ProjectSettings/BladeLabAssetManager.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class WorkbenchProjectAssetStore : ScriptableSingleton<WorkbenchProjectAssetStore>
    {
        public List<WorkbenchAssetNote> notes = new List<WorkbenchAssetNote>();
        public List<WorkbenchAssetCollection> collections = new List<WorkbenchAssetCollection>();
        public List<WorkbenchAssetMove> trash = new List<WorkbenchAssetMove>();
        internal void Persist()
        {
            notes.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            Save(true);
            WorkbenchAssetOrganization.Notify();
        }
    }

    [FilePath("UserSettings/BladeLabAssetManager.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class WorkbenchLocalAssetStore : ScriptableSingleton<WorkbenchLocalAssetStore>
    {
        public List<WorkbenchAssetNote> notes = new List<WorkbenchAssetNote>();
        public List<WorkbenchAssetCollection> collections = new List<WorkbenchAssetCollection>();
        public List<WorkbenchExternalLibrary> libraries = new List<WorkbenchExternalLibrary>();
        public List<WorkbenchExternalImportLink> imports = new List<WorkbenchExternalImportLink>();
        public List<WorkbenchAssetMove> lastMoves = new List<WorkbenchAssetMove>();
        public List<string> recent = new List<string>(), favorites = new List<string>();

        internal void Persist() { Save(true); WorkbenchAssetOrganization.Notify(); }

        internal void Remember(string id)
        {
            if (recent.Count > 0 && recent[0] == id) return;
            recent.Remove(id);
            recent.Insert(0, id);
            if (recent.Count > 32) recent.RemoveRange(32, recent.Count - 32);
            Persist();
        }

        internal void Relink(string previous, string replacement)
        {
            var old = notes.FirstOrDefault(note => note.id == previous);
            var current = notes.FirstOrDefault(note => note.id == replacement);
            if (old != null && current == null) old.id = replacement;
            else if (old != null)
            {
                current.tags = current.tags.Concat(old.tags).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (string.IsNullOrEmpty(current.source)) current.source = old.source;
                if (string.IsNullOrEmpty(current.license)) current.license = old.license;
                if (string.IsNullOrEmpty(current.approval)) current.approval = old.approval;
                current.hidden |= old.hidden;
                notes.Remove(old);
            }
            foreach (var collection in collections)
                if (collection.members.Remove(previous) && !collection.members.Contains(replacement)) collection.members.Add(replacement);
            if (recent.Remove(previous) && !recent.Contains(replacement)) recent.Add(replacement);
            if (favorites.Remove(previous) && !favorites.Contains(replacement)) favorites.Add(replacement);
            foreach (var link in imports.Where(item => item.source == previous)) link.source = replacement;
            Persist();
        }
    }

    internal static class WorkbenchAssetOrganization
    {
        private static Dictionary<string, WorkbenchAssetNote> notes;
        private static readonly string[] runtimeFolders = { "Resources", "StreamingAssets", "Editor", "Editor Default Resources" };
        private static readonly string[] fixedPaths =
        {
            "Assets/Settings/Slash.asset", "Assets/Settings/PracticeFloor.mat", "Assets/Settings/PetriDish.asset",
            "Assets/Settings/CombatActions", "Assets/Settings/WorkbenchArmory", "Assets/Settings/WorkbenchGraphs",
            "Assets/Settings/WorkbenchEffects/青蓝迸光.prefab"
        };
        internal static int Version { get; private set; }
        internal static event Action Changed;
        internal static IEnumerable<WorkbenchAssetCollection> Collections => WorkbenchProjectAssetStore.instance.collections
            .Concat(WorkbenchLocalAssetStore.instance.collections);
        internal static IEnumerable<WorkbenchAssetMove> Trash => WorkbenchProjectAssetStore.instance.trash
            .Where(move => WorkbenchAssetCatalog.InFolder(AssetDatabase.GUIDToAssetPath(move.guid), WorkbenchAssetCatalog.TrashRoot));

        internal static void Notify() { notes = null; Version++; Changed?.Invoke(); }

        internal static WorkbenchAssetNote Note(string id)
        {
            notes ??= WorkbenchProjectAssetStore.instance.notes.Concat(WorkbenchLocalAssetStore.instance.notes)
                .ToDictionary(note => note.id, StringComparer.Ordinal);
            return notes.TryGetValue(id, out var note) ? note : null;
        }

        internal static string[] Tags(string id) => Note(id)?.tags ?? Array.Empty<string>();

        internal static void EditNotes(IEnumerable<WorkbenchAssetItem> items, Action<WorkbenchAssetNote> edit)
        {
            bool project = false, local = false;
            foreach (var item in items)
            {
                var list = item.External ? WorkbenchLocalAssetStore.instance.notes : WorkbenchProjectAssetStore.instance.notes;
                var note = Note(item.Id);
                if (note == null) list.Add(note = new WorkbenchAssetNote { id = item.Id });
                edit(note);
                project |= !item.External;
                local |= item.External;
            }
            if (local) WorkbenchLocalAssetStore.instance.Persist();
            if (project) WorkbenchProjectAssetStore.instance.Persist();
        }

        internal static List<WorkbenchAssetCollection> CollectionStore(bool shared) => shared
            ? WorkbenchProjectAssetStore.instance.collections : WorkbenchLocalAssetStore.instance.collections;

        internal static void SaveCollection(bool shared)
        {
            if (shared) WorkbenchProjectAssetStore.instance.Persist();
            else WorkbenchLocalAssetStore.instance.Persist();
        }

        internal static string ActivePath(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) || WorkbenchAssetCatalog.IsTransient(path) ? null : path;
        }

        internal static void ValidateImportPath(string path)
        {
            string[] parts = path.Split('/');
            if (parts.Length < 2 || parts[0] != "Assets" || path.Contains('\\') || parts.Any(part =>
                string.IsNullOrWhiteSpace(part) || part[0] == '.' || part.EndsWith(" ", StringComparison.Ordinal) ||
                part.EndsWith(".", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
                ProtectedPlace(path)) throw new IOException("请选择 Assets 中可写的普通目标目录。");
            string directory = Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(directory))
            {
                if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("目标目录包含链接或挂载点。");
                directory = Path.GetDirectoryName(directory);
            }
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int separator = path.LastIndexOf('/');
            if (separator <= 0) throw new IOException("找不到项目根目录。");
            string parent = path.Substring(0, separator);
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path.Substring(separator + 1))) || !AssetDatabase.IsValidFolder(path))
                throw new IOException("无法创建目录：" + path);
        }

        private static bool ProtectedPlace(string path) => runtimeFolders.Any(folder => path.Split('/').Contains(folder, StringComparer.OrdinalIgnoreCase)) ||
            fixedPaths.Any(root => WorkbenchAssetCatalog.InFolder(path, root));

        private static string Protection(string path)
        {
            if (ProtectedPlace(path) || EditorBuildSettings.scenes.Any(scene => scene.path == path)) return "固定加载或构建路径";
            if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(LevelLayout) || path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                return "关卡布局及配套场景";
            return null;
        }

        internal static bool DirtyScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) return true;
            return PrefabStageUtility.GetCurrentPrefabStage()?.scene.isDirty == true;
        }

        internal static string RecycleBlock(string path)
        {
            if (DirtyScene()) return "请先保存已修改的场景或 Prefab。";
            if (!WorkbenchAssetReferences.Ready) return "正在扫描引用，请等待扫描结束。";
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            var references = WorkbenchAssetReferences.Incoming(path, asset, true);
            return references.Count == 0 ? null : "仍被使用：" + string.Join("、", references.Select(reference => reference.Label).Take(5));
        }

        internal static WorkbenchAssetMove PlanMove(string path, string target, bool recycle = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new IOException("请退出 Play Mode 后整理项目文件。");
            if (!WorkbenchAssetCatalog.InFolder(path, "Assets") || WorkbenchAssetCatalog.IsTransient(path) ||
                AssetDatabase.IsValidFolder(path) || !File.Exists(path)) throw new IOException("只能整理现存的 Unity 主文件。");
            string protection = Protection(path);
            if (protection != null) throw new IOException(protection + "，可用标签、集合或归档整理。");
            if (!recycle) ValidateImportPath(target);
            if (recycle)
            {
                string blocked = RecycleBlock(path);
                if (blocked != null) throw new IOException(blocked);
            }
            return new WorkbenchAssetMove { name = Path.GetFileName(path), guid = AssetDatabase.AssetPathToGUID(path), original = path, target = target };
        }

        internal static string RecycleTarget(string path) => WorkbenchAssetCatalog.TrashRoot + "/" + AssetDatabase.AssetPathToGUID(path) + "/" + Path.GetFileName(path);

        internal static string[] Execute(IEnumerable<WorkbenchAssetMove> moves, bool recycle)
        {
            var local = WorkbenchLocalAssetStore.instance;
            var project = WorkbenchProjectAssetStore.instance;
            var outcome = new List<string>();
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool localBatch = false;
            foreach (var item in moves)
            {
                try
                {
                    if (!targets.Add(item.target)) throw new IOException("批量目标重名。");
                    if (AssetDatabase.GUIDToAssetPath(item.guid) != item.original) throw new IOException("源文件已变动，请刷新。 ");
                    EnsureFolder(Path.GetDirectoryName(item.target).Replace('\\', '/'));
                    ValidateMove(item.original, item.target);
                    if (recycle)
                    {
                        project.trash.RemoveAll(move => move.guid == item.guid);
                        project.trash.Add(item);
                        project.Persist();
                    }
                    else
                    {
                        if (!localBatch) { local.lastMoves.Clear(); localBatch = true; }
                        local.lastMoves.Add(item);
                        local.Persist();
                    }
                    Move(item.original, item.target);
                    outcome.Add(item.name + " · 完成");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
                { outcome.Add(item.name + " · " + error.Message); }
            }
            return outcome.ToArray();
        }

        internal static void Restore(WorkbenchAssetMove item, string target, bool recycle)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new IOException("请退出 Play Mode 后恢复项目文件。");
            ValidateImportPath(target);
            string current = AssetDatabase.GUIDToAssetPath(item.guid);
            if (current != item.target) throw new IOException("资产已移动，原回收记录无法用于恢复。");
            EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
            ValidateMove(current, target);
            Move(current, target);
            if (recycle)
            {
                WorkbenchProjectAssetStore.instance.trash.Remove(item);
                WorkbenchProjectAssetStore.instance.Persist();
                string parent = Path.GetDirectoryName(current).Replace('\\', '/');
                if (AssetDatabase.IsValidFolder(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) AssetDatabase.DeleteAsset(parent);
            }
            else
            {
                WorkbenchLocalAssetStore.instance.lastMoves.Remove(item);
                WorkbenchLocalAssetStore.instance.Persist();
            }
        }

        private static void ValidateMove(string from, string to)
        {
            if (from.Equals(to, StringComparison.OrdinalIgnoreCase)) throw new IOException("源路径与目标路径相同。");
            if (File.Exists(to) || Directory.Exists(to) || File.Exists(to + ".meta")) throw new IOException("目标已被占用。 ");
            string error = AssetDatabase.ValidateMoveAsset(from, to);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        }

        private static void Move(string from, string to)
        {
            string error = AssetDatabase.MoveAsset(from, to);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
            WorkbenchAssetCatalog.NotifyPaths(new[] { from, to });
        }
    }
}
