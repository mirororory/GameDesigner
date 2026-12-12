using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssetManagerWindow
    {
        private WorkbenchAssetItem[] staged;
        private string importFolder = WorkbenchExternalAssets.ImportRoot;
        private bool copyDuplicates;
        private Vector2 operationScroll;
        private string[] operationResults = Array.Empty<string>();
        private Dictionary<string, string> importReview;

        private void AddLibrary() => Run(() =>
        {
            string path = EditorUtility.OpenFolderPanel("连接只读外部素材库", "", "");
            if (!string.IsNullOrEmpty(path)) WorkbenchExternalAssets.AddLibrary(path);
        });

        private void LibraryMenu(WorkbenchExternalLibrary library)
        {
            var menu = new WorkbenchMenu();
            if (!library.disconnected) menu.AddItem(new GUIContent("刷新目录"), false, () => WorkbenchExternalAssets.Refresh(library.id));
            menu.AddItem(new GUIContent("在文件管理器定位"), false, () => EditorUtility.RevealInFinder(library.root));
            menu.AddItem(new GUIContent(library.disconnected ? "重新连接" : "断开连接"), false, () =>
                WorkbenchExternalAssets.Connect(library.id, library.disconnected));
            menu.ShowAsContext();
        }

        private string[] FilterDirectories()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in available.Values)
            {
                if (scope == Project && item.External || scope != All && scope != Project && !Sections.Contains(scope) && item.Library != scope) continue;
                string path = item.Path;
                for (int last = path.LastIndexOf('/'); last > 0; last = path.LastIndexOf('/'))
                {
                    path = path.Substring(0, last);
                    paths.Add(path);
                }
            }
            return paths.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private void CreateCollection(bool smart)
        {
            var members = Selected();
            string savedSource = scope == Project || WorkbenchExternalAssets.Libraries.Any(library => library.id == scope) ? scope : null;
            string savedQuery = query, savedType = type, savedDirectory = directory, savedState = state == 0 ? null : States[state];
            WorkbenchAssetTextWindow.Open(smart ? "保存智能集合" : "新建集合", "集合名称", "", (name, shared) =>
            {
                var collection = new WorkbenchAssetCollection { id = Guid.NewGuid().ToString("N"), name = name,
                    shared = shared, smart = smart, members = smart ? new List<string>() : members.Select(item => item.Id).ToList() };
                if (smart)
                {
                    collection.query = savedQuery; collection.type = savedType; collection.source = shared ? Project : savedSource;
                    collection.state = savedState; collection.directory = savedDirectory;
                }
                WorkbenchAssetOrganization.CollectionStore(shared).Add(collection);
                WorkbenchAssetOrganization.SaveCollection(shared);
                Navigate(All, collection.id);
                query = ""; type = ""; state = 0;
            }, !members.Any(item => item.External) && (savedSource == null || savedSource == Project));
        }

        private void CollectionMenu(WorkbenchAssetCollection collection)
        {
            var menu = new WorkbenchMenu();
            menu.AddItem(new GUIContent("重命名集合…"), false, () => WorkbenchAssetTextWindow.Open("重命名集合", "集合名称", collection.name, (value, _) =>
            { collection.name = value; WorkbenchAssetOrganization.SaveCollection(collection.shared); }));
            if (collection.smart) menu.AddItem(new GUIContent("以当前筛选更新集合"), false, () =>
            {
                collection.query = query; collection.type = type; collection.state = state == 0 ? null : States[state];
                collection.directory = directory;
                WorkbenchAssetOrganization.SaveCollection(collection.shared);
            });
            menu.AddItem(new GUIContent("移除集合"), false, () =>
            {
                WorkbenchAssetOrganization.CollectionStore(collection.shared).Remove(collection);
                WorkbenchAssetOrganization.SaveCollection(collection.shared);
                if (collectionId == collection.id) Navigate(All);
            });
            menu.ShowAsContext();
        }

        private void ShowOrganize()
        {
            var menu = new WorkbenchMenu();
            var selected = Selected();
            var project = selected.Where(item => !item.External).ToArray();
            var external = selected.Where(item => item.External).ToArray();
            if (selected.Length == 1)
            {
                menu.Add("资产预览", AssetPreviewVisible, TogglePreview, "空格");
                var asset = selected[0].Asset;
                if (asset)
                {
                    menu.Add("在项目中定位", false, () => EditorGUIUtility.PingObject(asset));
                    if (host) menu.Add("查看使用此资产的位置", false, () => host.FindUsage(asset));
                }
                menu.AddSeparator("");
            }
            menu.AddItem(new GUIContent("新建集合/手动集合…"), false, () => CreateCollection(false));
            menu.AddItem(new GUIContent("新建集合/当前筛选另存为智能集合…"), false, () => CreateCollection(true));
            if (selected.Length > 0)
            {
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("新增标签…"), false, () => EditTags(selected, true));
                menu.AddItem(new GUIContent("移除标签…"), false, () => EditTags(selected, false));
                menu.AddItem(new GUIContent("切换收藏"), false, () => Favorite(selected));
                foreach (var collection in WorkbenchAssetOrganization.Collections.Where(item => !item.smart && (!item.shared || external.Length == 0)))
                    menu.AddItem(new GUIContent("加入集合/" + collection.name.Replace('/', '／')), false, () =>
                    {
                        foreach (var item in selected) if (!collection.members.Contains(item.Id)) collection.members.Add(item.Id);
                        WorkbenchAssetOrganization.SaveCollection(collection.shared);
                    });
                var current = WorkbenchAssetOrganization.Collections.FirstOrDefault(collection => collection.id == collectionId && !collection.smart);
                if (current != null) menu.AddItem(new GUIContent("从当前集合移除"), false, () =>
                {
                    current.members.RemoveAll(id => selected.Any(item => item.Id == id));
                    WorkbenchAssetOrganization.SaveCollection(current.shared);
                });
            }
            if (external.Length > 0)
            {
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("手动入库…"), false, () => Stage(external));
                bool hide = scope != Hidden;
                menu.AddItem(new GUIContent(hide ? "在库目录中隐藏" : "取消隐藏"), false, () =>
                    WorkbenchAssetOrganization.EditNotes(external, note => note.hidden = hide));
                if (external.Length == 1) menu.AddItem(new GUIContent("重新关联缺失的外部来源…"), false, () => RelinkMenu(external[0]));
            }
            if (project.Length > 0 && external.Length == 0)
            {
                bool archive = scope != Archive;
                menu.AddItem(new GUIContent(archive ? "归档" : "取消归档"), false, () =>
                    WorkbenchAssetOrganization.EditNotes(project, note => note.archived = archive));
                menu.AddItem(new GUIContent("移动到目录…"), false, () => ChooseMove(project));
                menu.AddItem(new GUIContent("批量改名…"), false, () => Rename(project));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("检查影响并回收…"), false, () => ReviewMoves(project, WorkbenchAssetOrganization.RecycleTarget, true));
            }
            if (WorkbenchLocalAssetStore.instance.lastMoves.Any(item => AssetDatabase.GUIDToAssetPath(item.guid) == item.target))
                menu.AddItem(new GUIContent("回退上次移动或改名…"), false, UndoMoves);
            menu.ShowAsContext();
        }

        private void EditTags(WorkbenchAssetItem[] items, bool add)
        {
            string title = add ? "新增标签" : "移除标签";
            WorkbenchAssetTextWindow.Open(title, "用逗号分隔多个标签", "", (value, _) =>
            {
                string[] tags = value.Split(',', '，').Select(text => text.Trim()).Where(text => text.Length > 0).ToArray();
                WorkbenchAssetOrganization.EditNotes(items, note => note.tags = (add
                    ? note.tags.Concat(tags).Distinct(StringComparer.OrdinalIgnoreCase)
                    : note.tags.Except(tags, StringComparer.OrdinalIgnoreCase)).OrderBy(text => text, StringComparer.OrdinalIgnoreCase).ToArray());
            });
        }

        private void Favorite(WorkbenchAssetItem[] items)
        {
            var local = WorkbenchLocalAssetStore.instance;
            var project = CombatWorkbench.AssetList("favorites").ToHashSet();
            bool add = items.Any(item => !(item.External ? local.favorites.Contains(item.Id) : project.Contains(item.Id)));
            foreach (var item in items)
            {
                if (!item.External) { CombatWorkbench.UpdateAssetHistory("favorites", item.Asset, add); continue; }
                local.favorites.Remove(item.Id);
                if (add) local.favorites.Add(item.Id);
            }
            if (items.Any(item => item.External)) local.Persist();
            Invalidate();
        }

        private void RelinkMenu(WorkbenchAssetItem item)
        {
            var local = WorkbenchLocalAssetStore.instance;
            var ids = local.notes.Select(note => note.id).Concat(local.imports.Select(link => link.source))
                .Concat(local.collections.SelectMany(collection => collection.members))
                .Where(id => WorkbenchExternalAssets.IsExternalId(id) && !available.ContainsKey(id)).Distinct().ToArray();
            var menu = new WorkbenchMenu();
            if (ids.Length == 0) menu.AddDisabledItem(new GUIContent("没有缺失的外部来源"));
            foreach (string id in ids)
                menu.AddItem(new GUIContent(id.Replace('/', '／')), false, () =>
                {
                    if (EditorUtility.DisplayDialog("确认重新关联", id + "\n→ " + item.Path, "重新关联", "取消"))
                        Run(() => { if (!WorkbenchExternalAssets.Relink(id, item)) throw new IOException("新来源无法访问。"); });
                });
            menu.ShowAsContext();
        }

        private static string ChooseFolder(string title)
        {
            string selected = EditorUtility.OpenFolderPanel(title, Path.GetFullPath("Assets"), "");
            if (string.IsNullOrEmpty(selected)) return null;
            string folder = FileUtil.GetProjectRelativePath(selected).Replace('\\', '/');
            if (!WorkbenchAssetCatalog.InFolder(folder, "Assets")) throw new IOException("请选择项目 Assets 中的目录。");
            return folder;
        }

        private void ChooseMove(WorkbenchAssetItem[] items) => Run(() =>
        {
            string folder = ChooseFolder("选择移动目标目录");
            if (folder != null) ReviewMoves(items, old => folder + "/" + Path.GetFileName(old), false);
        });

        private void Rename(WorkbenchAssetItem[] items)
        {
            bool multiple = items.Select(item => item.Path).Distinct().Count() > 1;
            WorkbenchAssetTextWindow.Open("改名", multiple ? "请输入要添加到文件名的前缀" : "新名称（保留扩展名）",
                multiple ? "" : Path.GetFileNameWithoutExtension(items[0].Path), (value, _) =>
            {
                if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { status = "文件名包含非法字符。"; Repaint(); return; }
                ReviewMoves(items, old => Path.GetDirectoryName(old).Replace('\\', '/') + "/" +
                    (multiple ? value + Path.GetFileNameWithoutExtension(old) : value) + Path.GetExtension(old), false);
            });
        }

        private void ReviewMoves(WorkbenchAssetItem[] items, Func<string, string> destination, bool recycle)
        {
            if (recycle) WorkbenchAssetReferences.Request();
            var valid = new List<WorkbenchAssetMove>();
            var blocked = new List<string>();
            foreach (string path in items.Select(item => item.Path).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { valid.Add(WorkbenchAssetOrganization.PlanMove(path, destination(path), recycle)); }
                catch (IOException error) { blocked.Add(Path.GetFileName(path) + " · " + error.Message); }
            }
            string title = recycle ? "检查影响并回收" : "确认整理项目文件";
            var lines = valid.Select(item => item.original + " → " + (recycle ? "回收站" : item.target)).Concat(blocked).ToArray();
            string summary = string.Join("\n", lines.Take(16)) + (lines.Length > 16 ? $"\n共 {lines.Length} 项" : "");
            if (valid.Count == 0) { EditorUtility.DisplayDialog(title, summary, "关闭"); return; }
            if (!EditorUtility.DisplayDialog(title, summary, recycle ? "回收可处理项" : "执行", "取消")) return;
            Report(title, WorkbenchAssetOrganization.Execute(valid, recycle).Concat(blocked));
            Invalidate();
        }

        private void UndoMoves()
        {
            if (!EditorUtility.DisplayDialog("回退上次整理", "将本次已移动或改名的资产恢复到原路径。遇到冲突会保留当前文件。", "回退", "取消")) return;
            var outcomes = new List<string>();
            foreach (var item in WorkbenchLocalAssetStore.instance.lastMoves.AsEnumerable().Reverse().ToArray())
            {
                try { WorkbenchAssetOrganization.Restore(item, item.original, false); outcomes.Add(item.name + " · 已恢复"); }
                catch (IOException error) { outcomes.Add(item.name + " · " + error.Message); }
            }
            Report("整理回退", outcomes);
            Invalidate();
        }

        private void DrawTrash(Rect area)
        {
            GUILayout.BeginArea(area);
            using (var scroll = new EditorGUILayout.ScrollViewScope(browseScroll))
            {
                browseScroll = scroll.scrollPosition;
                var items = WorkbenchAssetOrganization.Trash.ToArray();
                if (items.Length == 0) GUILayout.Label("回收站为空。", EditorStyles.wordWrappedMiniLabel);
                foreach (var item in items)
                {
                    using (new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel))
                    {
                        GUILayout.Label(item.name, EditorStyles.boldLabel);
                        GUILayout.Label(item.original, EditorStyles.wordWrappedMiniLabel);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button("恢复", WorkbenchChrome.Secondary)) RestoreTrash(item, false);
                            if (GUILayout.Button("恢复到…", WorkbenchChrome.Button)) RestoreTrash(item, true);
                        }
                    }
                }
            }
            GUILayout.EndArea();
        }

        private void RestoreTrash(WorkbenchAssetMove item, bool choose) => Run(() =>
        {
            string target = item.original;
            if (choose)
            {
                string folder = ChooseFolder("选择恢复目录");
                if (folder == null) return;
                target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + item.name);
            }
            WorkbenchAssetOrganization.Restore(item, target, true);
            status = "已恢复 " + target;
        });

        private void HandleFileDrop(Rect region)
        {
            var input = Event.current;
            if ((input.type != EventType.DragUpdated && input.type != EventType.DragPerform) || !region.Contains(input.mousePosition) ||
                DragAndDrop.GetGenericData(WorkbenchExternalAssets.ExternalDrag) is string || !IsExternalDrop()) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (input.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag(); StageFiles(DragAndDrop.paths);
            }
            input.Use();
        }

        private void StageFiles(IEnumerable<string> paths) => Run(() =>
        {
            var assets = new List<WorkbenchAssetItem>();
            foreach (string path in paths)
            {
                string relative = FileUtil.GetProjectRelativePath(path)?.Replace('\\', '/');
                if (WorkbenchAssetCatalog.InFolder(relative, "Assets"))
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(relative);
                    if (WorkbenchAssetCatalog.IsUsable(asset)) EditorGUIUtility.PingObject(asset);
                    continue;
                }
                var loose = WorkbenchExternalAssets.LooseFile(path);
                if (loose != null) assets.Add(loose);
            }
            if (assets.Count == 0) { status = "选择可入库的外部素材，项目内文件可在 Unity 项目中定位。"; return; }
            Stage(assets);
        });

        private void Stage(IEnumerable<WorkbenchAssetItem> items)
        {
            staged = items.Where(item => item.External).GroupBy(item => item.Id).Select(group => group.First()).ToArray();
            operationResults = Array.Empty<string>();
            operationScroll = Vector2.zero;
            importReview = null;
            ReleasePreview();
            Repaint();
        }

        private void DrawImportReview()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                if (GUILayout.Button("返回资产管理器", WorkbenchChrome.Compact)) { staged = null; return; }
                GUILayout.FlexibleSpace();
                GUILayout.Label("手动入库", EditorStyles.boldLabel);
            }
            using (new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel))
            {
                EditorGUI.BeginChangeCheck();
                importFolder = EditorGUILayout.TextField("目标目录", importFolder, WorkbenchChrome.Field);
                copyDuplicates = EditorGUILayout.ToggleLeft("将重复内容也另存为副本", copyDuplicates);
                if (EditorGUI.EndChangeCheck()) importReview = null;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("选择项目目标目录…", WorkbenchChrome.Button)) Run(() =>
                    { importFolder = ChooseFolder("选择项目目标目录") ?? importFolder; importReview = null; });
                    if (staged.Length > 0 && GUILayout.Button("检查重名与重复内容", WorkbenchChrome.Secondary)) CheckImport();
                }
            }
            if (staged.Any(item => item.Type == "模型")) EditorGUILayout.HelpBox("外部贴图和 OBJ 的 MTL 文件可从同一素材目录选中后一起入库。导入保留库内相对目录。", MessageType.Info);
            using (var scroll = new EditorGUILayout.ScrollViewScope(operationScroll))
            {
                operationScroll = scroll.scrollPosition;
                foreach (var item in staged)
                {
                    string target = WorkbenchExternalAssets.ProposedPath(item, importFolder);
                    string review = importReview != null && importReview.TryGetValue(item.Id, out var result) ? " · " + result : "";
                    GUILayout.Label(item.Path + " → " + target + review, EditorStyles.wordWrappedMiniLabel);
                }
                foreach (string result in operationResults) GUILayout.Label(result, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                GUILayout.Label($"待入库 · {staged.Length} 项", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(staged.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button(staged.Length > 0 && operationResults.Length > 0 ? "重试入库失败项" : "确认入库", WorkbenchChrome.Primary)) ImportStaged();
            }
        }

        private void CheckImport()
        {
            importReview = new Dictionary<string, string>();
            foreach (var item in staged)
            {
                try { importReview[item.Id] = WorkbenchExternalAssets.InspectImport(item, importFolder, copyDuplicates); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
                { importReview[item.Id] = error.Message; }
            }
        }

        private void ImportStaged()
        {
            var failed = new List<WorkbenchAssetItem>();
            var outcomes = new List<string>();
            UnityEngine.Object newest = null;
            foreach (var item in staged.OrderBy(item => item.Type == "模型" ? 1 : 0))
            {
                try
                {
                    var imported = WorkbenchExternalAssets.Import(item, importFolder, copyDuplicates, out bool reused);
                    var source = WorkbenchAssetOrganization.Note(item.Id);
                    if (imported && source != null && !reused)
                        WorkbenchAssetOrganization.EditNotes(new[] { new WorkbenchAssetItem { Id = WorkbenchAssetCatalog.Id(imported) } }, note =>
                        { note.source = IsLocalSource(source.source) ? null : source.source;
                            note.license = source.license; note.approval = source.approval; note.tags = source.tags.ToArray(); });
                    if (imported) newest = imported;
                    outcomes.Add(item.Name + (reused ? " · 已定位已有副本" : " · 已入库"));
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException)
                { failed.Add(item); outcomes.Add(item.Name + " · " + error.Message); }
            }
            if (newest) { Selection.activeObject = newest; EditorGUIUtility.PingObject(newest); }
            staged = failed.ToArray();
            operationResults = outcomes.ToArray();
            Invalidate();
        }

        private void Report(string title, IEnumerable<string> lines)
        {
            string[] results = lines.ToArray();
            EditorUtility.DisplayDialog(title, string.Join("\n", results.Take(18)) + (results.Length > 18 ? $"\n共 {results.Length} 项，完整结果见 Console。" : ""), "关闭");
            if (results.Length > 18) Debug.Log(title + "\n" + string.Join("\n", results));
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException)
            { status = error.Message; Repaint(); }
        }
    }

    internal sealed class WorkbenchAssetTextWindow : EditorWindow
    {
        private string label, value;
        private bool allowShared, shared;
        private Action<string, bool> apply;

        internal static void Open(string title, string label, string initial, Action<string, bool> apply, bool allowShared = false)
        {
            var window = CreateInstance<WorkbenchAssetTextWindow>();
            window.titleContent = new GUIContent(title);
            window.label = label; window.value = initial; window.apply = apply; window.allowShared = allowShared;
            window.minSize = new Vector2(320, allowShared ? 107 : 80);
            window.maxSize = new Vector2(580, allowShared ? 115 : 90);
            window.ShowUtility();
        }

        private void OnGUI()
        {
            using var fields = WorkbenchChrome.PaintEditorFields();
            WorkbenchChrome.Paint(new Rect(0, 0, position.width, position.height), WorkbenchChrome.Surface);
            using var panel = new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel, GUILayout.ExpandHeight(true));
            GUILayout.Label(label, EditorStyles.wordWrappedLabel);
            value = EditorGUILayout.TextField(value, WorkbenchChrome.Field);
            if (allowShared) shared = EditorGUILayout.ToggleLeft("随项目共享（仅项目资产）", shared);
            GUILayout.FlexibleSpace();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("取消", WorkbenchChrome.Button)) { Close(); return; }
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(value)))
                    if (GUILayout.Button("确定", WorkbenchChrome.Primary)) { apply?.Invoke(value.Trim(), shared); Close(); }
            }
        }
    }
}
