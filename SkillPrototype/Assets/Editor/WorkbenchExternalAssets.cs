using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    [Serializable]
    internal sealed class WorkbenchExternalLibrary
    {
        public string id, name, root;
        public bool disconnected;
    }

    [Serializable]
    internal sealed class WorkbenchExternalImportLink
    {
        public string source, guid, hash;
        public long size, modified;
    }

    [InitializeOnLoad]
    internal static class WorkbenchExternalAssets
    {
        internal const string ImportRoot = "Assets/WorkbenchImports";
        internal const string ExternalDrag = "BladeLab.ExternalAsset";
        private const string LooseLibrary = "loose";
        private static readonly Dictionary<string, LibraryScan> scans = new Dictionary<string, LibraryScan>();
        private static readonly Dictionary<string, HashSet<string>> refreshed = new Dictionary<string, HashSet<string>>();
        private static readonly object refreshLock = new object();
        private static double nextPoll, nextConnectionCheck;
        private static bool active;
        private static Dictionary<string, WorkbenchExternalImportLink> activeLinks;
        internal static event Action Changed;
        internal static IReadOnlyList<WorkbenchExternalLibrary> Libraries => WorkbenchLocalAssetStore.instance.libraries;

        private sealed class LibraryScan : IDisposable
        {
            internal WorkbenchAssetItem[] Items = Array.Empty<WorkbenchAssetItem>();
            internal Task<ScanResult> Task;
            internal Task<bool> Probe;
            internal FileSystemWatcher Watcher;
            internal bool Online, Pending;
            internal string Error;
            public void Dispose() => Watcher?.Dispose();
        }

        private sealed class ScanResult
        {
            internal WorkbenchAssetItem[] Items;
            internal bool Online;
            internal string Error;
        }

        static WorkbenchExternalAssets()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            WorkbenchAssetCatalog.ProjectChanged += () => activeLinks = null;
            WorkbenchAssetOrganization.Changed += () => activeLinks = null;
        }

        internal static void Start()
        {
            if (active) return;
            active = true;
            EditorApplication.update += Update;
            foreach (var library in Libraries) if (!library.disconnected) Refresh(library.id);
        }

        internal static void Stop()
        {
            if (!active) return;
            active = false;
            EditorApplication.update -= Update;
            foreach (var scan in scans.Values) scan.Dispose();
            scans.Clear();
            lock (refreshLock) refreshed.Clear();
        }

        internal static IEnumerable<WorkbenchAssetItem> Items => scans.Values.SelectMany(scan => scan.Items);
        internal static string LibraryName(string id) => id == LooseLibrary ? "磁盘文件" : Libraries.FirstOrDefault(library => library.id == id)?.name;
        internal static string LibraryStatus(string id)
        {
            if (Libraries.Any(library => library.id == id && library.disconnected)) return "已断开";
            if (!scans.TryGetValue(id, out var scan)) return "待扫描";
            if (scan.Task != null) return "扫描中";
            if (!scan.Online) return "离线";
            return scan.Error;
        }

        internal static void AddLibrary(string path)
        {
            string root = Path.GetFullPath(path);
            string project = Path.GetFullPath(".");
            if (!Directory.Exists(root)) throw new IOException("外部目录无法访问。");
            if (Within(root, project) || Within(project, root) || IsReparsePoint(root))
                throw new IOException("请选择独立于 Unity 工程的普通目录。");
            var previous = Libraries.FirstOrDefault(item => item.root.TrimEnd('\\', '/').Equals(root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
            if (previous != null && previous.disconnected) { Connect(previous.id, true); return; }
            if (Libraries.Any(library => Within(root, library.root) || Within(library.root, root)))
                throw new IOException("该目录与已连接的外部库重叠。");
            var library = new WorkbenchExternalLibrary { id = Guid.NewGuid().ToString("N"), name = new DirectoryInfo(root).Name, root = root };
            WorkbenchLocalAssetStore.instance.libraries.Add(library);
            WorkbenchLocalAssetStore.instance.Persist();
            Refresh(library.id);
        }

        internal static void Connect(string id, bool connected)
        {
            var library = Libraries.FirstOrDefault(item => item.id == id);
            if (library == null) return;
            library.disconnected = !connected;
            if (!connected && scans.TryGetValue(id, out var scan)) { scan.Dispose(); scans.Remove(id); }
            WorkbenchLocalAssetStore.instance.Persist();
            if (connected) Refresh(id);
            Changed?.Invoke();
        }

        internal static void Refresh(string id)
            => Refresh(id, null);

        private static void Refresh(string id, IReadOnlyCollection<string> paths)
        {
            var library = Libraries.FirstOrDefault(item => item.id == id);
            if (library == null || library.disconnected) return;
            if (!scans.TryGetValue(id, out var scan)) scans.Add(id, scan = new LibraryScan());
            if (scan.Task != null) { scan.Pending = true; return; }
            string root = library.root;
            var previous = scan.Items;
            scan.Task = Task.Run(() =>
            {
                ScanResult result = paths != null && paths.Count <= 100 && previous.Length > 0
                    ? RefreshFiles(id, root, previous, paths) : ReadLibrary(id, root);
                if (result.Online) SaveSnapshot(id, result.Items);
                else if (previous.Length == 0) result.Items = ReadSnapshot(id);
                return result;
            });
            Changed?.Invoke();
        }

        internal static void Update()
        {
            foreach (var pair in scans.ToArray())
            {
                LibraryScan scan = pair.Value;
                if (scan.Probe != null && scan.Probe.IsCompleted)
                {
                    bool reachable = scan.Probe.GetAwaiter().GetResult();
                    scan.Probe = null;
                    if (reachable != scan.Online) Refresh(pair.Key);
                }
                if (scan.Task == null || !scan.Task.IsCompleted) continue;
                ScanResult result = scan.Task.GetAwaiter().GetResult();
                scan.Task = null;
                scan.Online = result.Online;
                scan.Error = result.Error;
                if (result.Online || scan.Items.Length == 0) scan.Items = result.Items ?? Array.Empty<WorkbenchAssetItem>();
                EnsureWatcher(pair.Key, scan);
                if (scan.Pending) { scan.Pending = false; Refresh(pair.Key); }
                Changed?.Invoke();
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < nextPoll) return;
            nextPoll = now + 1;
            KeyValuePair<string, HashSet<string>>[] updates;
            lock (refreshLock) { updates = refreshed.ToArray(); refreshed.Clear(); }
            foreach (var update in updates) Refresh(update.Key, update.Value);
            if (now < nextConnectionCheck) return;
            nextConnectionCheck = now + 5;
            foreach (var library in Libraries)
            {
                if (library.disconnected || updates.Any(update => update.Key == library.id) || !scans.TryGetValue(library.id, out var scan) || scan.Task != null) continue;
                if (scan.Online && scan.Watcher == null) Refresh(library.id);
                else if (scan.Probe == null)
                {
                    string root = library.root;
                    scan.Probe = Task.Run(() => Directory.Exists(root));
                }
            }
        }

        private static void EnsureWatcher(string id, LibraryScan scan)
        {
            if (!scan.Online) { scan.Watcher?.Dispose(); scan.Watcher = null; return; }
            if (scan.Watcher != null) return;
            var library = Libraries.FirstOrDefault(item => item.id == id);
            if (library == null) return;
            try
            {
                scan.Watcher = new FileSystemWatcher(library.root) { IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                void Queue(string path)
                {
                    lock (refreshLock)
                    {
                        if (path == null) { refreshed[id] = null; return; }
                        if (!refreshed.TryGetValue(id, out var changes)) refreshed[id] = changes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        changes?.Add(path);
                    }
                }
                scan.Watcher.Created += (_, changed) => Queue(changed.FullPath);
                scan.Watcher.Changed += (_, changed) => Queue(changed.FullPath);
                scan.Watcher.Deleted += (_, changed) => Queue(changed.FullPath);
                scan.Watcher.Renamed += (_, changed) => { Queue(changed.OldFullPath); Queue(changed.FullPath); };
                scan.Watcher.Error += (_, __) => Queue(null);
                scan.Watcher.EnableRaisingEvents = true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            { scan.Watcher?.Dispose(); scan.Watcher = null; scan.Error = "实时更新不可用，可手动刷新"; }
        }

        private static ScanResult ReadLibrary(string id, string root)
        {
            var result = new ScanResult { Items = Array.Empty<WorkbenchAssetItem>() };
            if (!Directory.Exists(root)) return result;
            var assets = new List<WorkbenchAssetItem>();
            var folders = new Stack<string>();
            folders.Push(root);
            while (folders.Count > 0)
            {
                string folder = folders.Pop();
                try
                {
                    if (IsReparsePoint(folder)) continue;
                    foreach (string child in Directory.EnumerateDirectories(folder))
                        if (!Path.GetFileName(child).StartsWith(".", StringComparison.Ordinal)) folders.Push(child);
                    foreach (string file in Directory.EnumerateFiles(folder))
                    {
                        var item = ReadFile(id, root, file);
                        if (item != null) assets.Add(item);
                    }
                    if (folder == root) result.Online = true;
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                { result.Error = "部分目录或文件无法读取"; }
            }
            result.Items = assets.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ToArray();
            return result;
        }

        private static ScanResult RefreshFiles(string id, string root, WorkbenchAssetItem[] previous, IEnumerable<string> paths)
        {
            if (!Directory.Exists(root)) return new ScanResult();
            var indexed = previous.ToDictionary(item => item.Id, StringComparer.Ordinal);
            try
            {
                foreach (string path in paths)
                {
                    if (!Within(path, root) || path == root) return ReadLibrary(id, root);
                    string relative = Relative(root, path);
                    if (Directory.Exists(path) || previous.Any(item => item.Path.StartsWith(relative + "/", StringComparison.OrdinalIgnoreCase)))
                        return ReadLibrary(id, root);
                    indexed.Remove(ExternalId(id, relative));
                    if (!File.Exists(path)) continue;
                    var item = ReadFile(id, root, path);
                    if (item != null) indexed.Add(item.Id, item);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return ReadLibrary(id, root); }
            return new ScanResult { Online = true, Items = indexed.Values.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ToArray() };
        }

        private static WorkbenchAssetItem ReadFile(string id, string root, string file)
        {
            string type = TypeFor(file);
            if (type == null || IsReparsePoint(file)) return null;
            string relative = Relative(root, file);
            if (relative.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal))) return null;
            for (string folder = Path.GetDirectoryName(file); Within(folder, root); folder = Path.GetDirectoryName(folder))
                if (IsReparsePoint(folder)) return null;
            var info = new FileInfo(file);
            return new WorkbenchAssetItem { Id = ExternalId(id, relative), Path = relative, Name = info.Name,
                Size = info.Length, Modified = info.LastWriteTimeUtc.Ticks, Type = type, Library = id };
        }

        private static string Relative(string root, string path) =>
            path.Substring(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length + 1).Replace('\\', '/');

        private static string SnapshotPath(string id) => Path.Combine("Library", "BladeLab", "AssetCatalog", id + ".bin");

        private static void SaveSnapshot(string id, WorkbenchAssetItem[] assets)
        {
            if (assets == null || !Guid.TryParseExact(id, "N", out _)) return;
            string path = SnapshotPath(id), staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var writer = new BinaryWriter(File.Create(staging)))
                {
                    writer.Write(1); writer.Write(assets.Length);
                    foreach (var item in assets) { writer.Write(item.Path); writer.Write(item.Size); writer.Write(item.Modified); }
                }
                if (File.Exists(path)) File.Replace(staging, path, null);
                else File.Move(staging, path);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            finally
            {
                try { if (File.Exists(staging)) File.Delete(staging); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            }
        }

        private static WorkbenchAssetItem[] ReadSnapshot(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _)) return Array.Empty<WorkbenchAssetItem>();
            try
            {
                using var reader = new BinaryReader(File.OpenRead(SnapshotPath(id)));
                if (reader.ReadInt32() != 1) return Array.Empty<WorkbenchAssetItem>();
                int count = reader.ReadInt32();
                if (count < 0 || count > 1000000) return Array.Empty<WorkbenchAssetItem>();
                var results = new WorkbenchAssetItem[count];
                for (int i = 0; i < count; i++)
                {
                    string path = reader.ReadString();
                    results[i] = new WorkbenchAssetItem { Id = ExternalId(id, path), Path = path, Name = Path.GetFileName(path),
                        Type = TypeFor(path), Size = reader.ReadInt64(), Modified = reader.ReadInt64(), Library = id };
                }
                return results.Where(item => item.Type != null).ToArray();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return Array.Empty<WorkbenchAssetItem>(); }
        }

        private static string ExternalId(string id, string relative) => "external:" + id + ":" + relative.ToUpperInvariant();
        internal static bool IsExternalId(string id) => id?.StartsWith("external:", StringComparison.Ordinal) == true;

        internal static WorkbenchAssetItem LooseFile(string path)
        {
            var info = new FileInfo(path);
            string type = TypeFor(path);
            if (!info.Exists || type == null || IsReparsePoint(info.FullName)) return null;
            return new WorkbenchAssetItem { Id = ExternalId(LooseLibrary, info.FullName), Path = info.FullName, Name = info.Name,
                Library = LooseLibrary, Type = type, Size = info.Length, Modified = info.LastWriteTimeUtc.Ticks };
        }

        internal static string Resolve(WorkbenchAssetItem asset)
        {
            if (asset.Library == LooseLibrary) return File.Exists(asset.Path) && !IsReparsePoint(asset.Path) ? asset.Path : null;
            var library = Libraries.FirstOrDefault(item => item.id == asset.Library);
            if (library == null || library.disconnected) return null;
            try
            {
                string path = Path.GetFullPath(Path.Combine(library.root, asset.Path));
                if (!Within(path, library.root) || !File.Exists(path) || IsReparsePoint(path)) return null;
                for (string folder = Path.GetDirectoryName(path); Within(folder, library.root); folder = Path.GetDirectoryName(folder))
                    if (IsReparsePoint(folder)) return null;
                return path;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            { return null; }
        }

        private static bool Within(string path, string root)
        {
            if (path == null) return false;
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsReparsePoint(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        internal static string TypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".fbx" or ".obj" or ".dae" => "模型",
            ".wav" or ".mp3" or ".ogg" or ".aif" or ".aiff" => "声音",
            ".png" or ".jpg" or ".jpeg" or ".tga" or ".psd" => "贴图",
            ".mtl" => "材质",
            _ => null
        };

        internal static string Fingerprint(string path)
        {
            using var stream = File.OpenRead(path);
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        internal static IReadOnlyList<WorkbenchExternalImportLink> Links => WorkbenchLocalAssetStore.instance.imports;
        internal static string ImportStatus(WorkbenchAssetItem item)
        {
            if (activeLinks == null)
            {
                activeLinks = new Dictionary<string, WorkbenchExternalImportLink>();
                foreach (var link in Links)
                    if (WorkbenchAssetOrganization.ActivePath(link.guid) != null) activeLinks[link.source] = link;
            }
            if (!activeLinks.TryGetValue(item.Id, out var match)) return "尚未入库";
            return match.size == item.Size && match.modified == item.Modified ? "已入库" : "源已变更";
        }

        internal static bool Relink(string previous, WorkbenchAssetItem replacement)
        {
            if (!IsExternalId(previous) || !replacement.External || replacement.Id == previous || Resolve(replacement) == null) return false;
            WorkbenchLocalAssetStore.instance.Relink(previous, replacement.Id);
            Changed?.Invoke();
            return true;
        }

        internal static string ProposedPath(WorkbenchAssetItem item, string folder)
        {
            string relative = item.Library == LooseLibrary ? item.Name : LibraryName(item.Library) + "-" + item.Library.Substring(0, 8) + "/" + item.Path;
            return folder.TrimEnd('/') + "/" + relative;
        }

        internal static Object Import(WorkbenchAssetItem item, string folder, bool forceCopy, out bool reused)
        {
            reused = false;
            string source = Resolve(item);
            if (source == null) throw new IOException("源文件已移走或外部库离线。");
            string proposed = ProposedPath(item, folder);
            WorkbenchAssetOrganization.ValidateImportPath(proposed);
            string hash = Fingerprint(source);
            string previous = forceCopy ? null : ExistingImport(item, source, proposed, hash);
            if (previous != null)
            {
                reused = true;
                return RecordImport(item, source, previous, hash);
            }

            WorkbenchAssetOrganization.EnsureFolder(Path.GetDirectoryName(proposed).Replace('\\', '/'));
            string target = AssetDatabase.GenerateUniqueAssetPath(proposed);
            bool copied = false;
            try
            {
                File.Copy(source, target);
                copied = true;
                if (Fingerprint(target) != hash) throw new IOException("复制期间源文件发生变化，请重试。");
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
                if (!AssetDatabase.LoadMainAssetAtPath(target)) throw new IOException("Unity 未能识别该素材。");
                return RecordImport(item, source, target, hash);
            }
            catch
            {
                if (copied && !AssetDatabase.DeleteAsset(target) && File.Exists(target)) File.Delete(target);
                throw;
            }
        }

        internal static string InspectImport(WorkbenchAssetItem item, string folder, bool forceCopy)
        {
            string source = Resolve(item);
            if (source == null) return "源文件无法访问";
            string proposed = ProposedPath(item, folder);
            WorkbenchAssetOrganization.ValidateImportPath(proposed);
            string duplicate = forceCopy ? null : ExistingImport(item, source, proposed, Fingerprint(source));
            if (duplicate != null) return "重复内容，将定位 " + duplicate;
            return File.Exists(proposed) ? "同名，将生成唯一名称" : "可入库";
        }

        private static string ExistingImport(WorkbenchAssetItem item, string source, string proposed, string hash)
        {
            string extension = Path.GetExtension(source);
            string legacy = ImportRoot + "/" + Hash128.Compute(source.ToUpperInvariant()) + "/" + item.Name;
            var paths = new[] { proposed, legacy }.Concat(Links.Where(link => link.hash == hash).Select(link => WorkbenchAssetOrganization.ActivePath(link.guid)));
            return paths.Distinct().FirstOrDefault(path => path != null && File.Exists(path) &&
                string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase) &&
                Fingerprint(path) == hash && AssetDatabase.LoadMainAssetAtPath(path));
        }

        private static Object RecordImport(WorkbenchAssetItem item, string source, string path, string hash)
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            var store = WorkbenchLocalAssetStore.instance;
            var info = new FileInfo(source);
            store.imports.RemoveAll(link => link.source == item.Id && link.guid == guid);
            store.imports.Add(new WorkbenchExternalImportLink { source = item.Id, guid = guid, hash = hash,
                size = info.Length, modified = info.LastWriteTimeUtc.Ticks });
            store.Persist();
            Changed?.Invoke();
            return AssetDatabase.LoadMainAssetAtPath(path);
        }
    }
}
