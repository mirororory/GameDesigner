using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssetManagerWindow : EditorWindow
    {
        private const string All = "全部资产", Project = "Unity 项目", Favorites = "收藏", Recent = "最近", Archive = "归档",
            Hidden = "隐藏的外部素材", Recycle = "回收站";
        private const float ListHeight = 26f, CardHeight = 116f;
        private static readonly string[] Sections = { All, Project, Favorites, Recent, Archive, Hidden, Recycle };
        private static readonly string[] States = { "全部状态", "已入库", "尚未入库", "源已变更" };
        private static readonly string[] Sorts = { "按名称", "按目录", "按类型" };
        private static readonly string[] ResultViews = { "网格", "列表" };

        [SerializeField] private string scope = All, query = "", type = "", directory = "", collectionId, primary;
        [SerializeField] private int state, sort;
        [SerializeField] private bool grid = true, showPreview = true;
        private readonly HashSet<string> selection = new HashSet<string>();
        private readonly Dictionary<string, WorkbenchAssetItem> available = new Dictionary<string, WorkbenchAssetItem>();
        private WorkbenchAssetItem[] results = Array.Empty<WorkbenchAssetItem>();
        private string[] types = Array.Empty<string>();
        private Vector2 browseScroll, navScroll, detailScroll;
        private int catalogVersion = -1;
        private bool dirty = true;
        private string anchor, status;

        [MenuItem("Blade Lab/资产管理器", false, 2)]
        internal static void Open()
        {
            var window = GetWindow<WorkbenchAssetManagerWindow>("资产管理器");
            window.minSize = new Vector2(620, 420);
            window.Show();
        }

        internal static void BrowseImport()
        {
            string file = EditorUtility.OpenFilePanelWithFilters("选择要手动入库的素材", "", new[] {
                "模型、贴图、声音", "fbx,obj,dae,png,jpg,jpeg,tga,psd,mtl,wav,mp3,ogg,aif,aiff" });
            if (string.IsNullOrEmpty(file)) return;
            Open();
            GetWindow<WorkbenchAssetManagerWindow>().StageFiles(new[] { file });
        }

        internal static bool IsExternalDrop()
        {
            if (DragAndDrop.GetGenericData(WorkbenchExternalAssets.ExternalDrag) is string) return true;
            if (DragAndDrop.objectReferences.Any(asset => asset && EditorUtility.IsPersistent(asset))) return false;
            return DragAndDrop.paths.Any(path => !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase));
        }

        internal static void RejectExternalDrop(Rect area, Action message)
        {
            var input = Event.current;
            if ((input.type != EventType.DragUpdated && input.type != EventType.DragPerform) ||
                !area.Contains(input.mousePosition) || !IsExternalDrop()) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
            if (input.type == EventType.DragPerform) message();
            input.Use();
        }

        private void OnEnable()
        {
            WorkbenchExternalAssets.Changed += Invalidate;
            WorkbenchAssetCatalog.Changed += Invalidate;
            WorkbenchAssetOrganization.Changed += Invalidate;
            WorkbenchAssetReferences.Changed += RefreshReferenceDetails;
            WorkbenchDocumentStore.Changed += RefreshReferenceDetails;
            AssemblyReloadEvents.beforeAssemblyReload += ReleasePreviewOnClose;
            EditorApplication.quitting += ReleasePreviewOnClose;
            WorkbenchExternalAssets.Start();
            WorkbenchAssetReferences.Request();
            if (!string.IsNullOrEmpty(primary)) selection.Add(primary);
        }

        private void OnDisable()
        {
            WorkbenchExternalAssets.Changed -= Invalidate;
            WorkbenchAssetCatalog.Changed -= Invalidate;
            WorkbenchAssetOrganization.Changed -= Invalidate;
            WorkbenchAssetReferences.Changed -= RefreshReferenceDetails;
            WorkbenchDocumentStore.Changed -= RefreshReferenceDetails;
            AssemblyReloadEvents.beforeAssemblyReload -= ReleasePreviewOnClose;
            EditorApplication.quitting -= ReleasePreviewOnClose;
            ReleasePreviewOnClose();
            ReleaseThumbnails();
            WorkbenchExternalAssets.Stop();
        }

        private void OnFocus() { dirty = true; }
        private void Invalidate() { dirty = true; referenceItem = null; Repaint(); }
        private void RefreshReferenceDetails() { referenceItem = null; Repaint(); }

        private void OnGUI()
        {
            WorkbenchChrome.Paint(new Rect(0, 0, position.width, position.height), WorkbenchChrome.Surface);
            if (staged != null) { DrawImportReview(); return; }
            Rebuild();
            DrawSearch();
            var body = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            HandleKeyboard();
            float left = position.width >= 920 ? 198 : 146;
            float right = showPreview ? Mathf.Clamp(position.width * .33f, 206, 400) : 0;
            DrawNavigation(new Rect(body.x, body.y, left, body.height));
            var browser = new Rect(body.x + left + 1, body.y, body.width - left - right - 2, body.height);
            WorkbenchChrome.Paint(browser, WorkbenchChrome.Recess);
            if (scope == Recycle) DrawTrash(browser);
            else DrawResults(browser);
            if (right > 0) DrawDetails(new Rect(body.xMax - right, body.y, right, body.height));
            HandleFileDrop(browser);
            DrawFooter();
        }

        private void DrawSearch()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                if (GUILayout.Button("选择入库文件…", WorkbenchChrome.Primary)) BrowseImport();
                if (GUILayout.Button("连接外部库…", WorkbenchChrome.Secondary)) AddLibrary();
                EditorGUI.BeginChangeCheck();
                query = WorkbenchChrome.Search(query, "搜索名称、目录或标签", "asset-search", GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
                if (EditorGUI.EndChangeCheck()) { dirty = true; browseScroll = Vector2.zero; }
                bool nextGrid = WorkbenchChrome.Segments(grid ? 0 : 1, ResultViews, WorkbenchChrome.Toggle) == 0;
                if (nextGrid != grid) { grid = nextGrid; browseScroll = Vector2.zero; }
                if (GUILayout.Toggle(showPreview, "详情", WorkbenchChrome.Toggle) != showPreview) TogglePreview();
            }
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                var options = new[] { "全部类型" }.Concat(types).ToArray();
                int previous = Array.IndexOf(types, type) + 1;
                EditorGUI.BeginChangeCheck();
                int picked = WorkbenchChrome.Popup(previous, options, GUILayout.MinWidth(85), GUILayout.MaxWidth(138));
                state = WorkbenchChrome.Popup(state, States, GUILayout.MinWidth(95));
                sort = WorkbenchChrome.Popup(sort, Sorts, GUILayout.MinWidth(80));
                if (EditorGUI.EndChangeCheck()) { type = picked <= 0 ? "" : types[picked - 1]; dirty = true; browseScroll = Vector2.zero; }
                string label = string.IsNullOrEmpty(directory) ? "全部目录" : directory;
                var folder = new GUIContent(label, "选择目录，包含子目录");
                if (WorkbenchChrome.DropDown(WorkbenchChrome.DropDownRect(folder, GUILayout.MaxWidth(195)), folder)) ShowDirectories();
                GUILayout.FlexibleSpace();
                var organize = new GUIContent("整理", "收藏、归档、移动及回收站操作");
                if (WorkbenchChrome.DropDown(WorkbenchChrome.DropDownRect(organize), organize)) ShowOrganize();
            }
        }

        private void DrawNavigation(Rect area)
        {
            GUILayout.BeginArea(area, WorkbenchChrome.Panel);
            using (var scroll = new EditorGUILayout.ScrollViewScope(navScroll))
            {
                navScroll = scroll.scrollPosition;
                foreach (string section in Sections) DrawNavEntry(section, scope == section && collectionId == null, () => Navigate(section));
                EditorGUILayout.Space(8);
                GUILayout.Label("外部素材库", EditorStyles.boldLabel);
                foreach (var library in WorkbenchExternalAssets.Libraries)
                {
                    string health = WorkbenchExternalAssets.LibraryStatus(library.id);
                    string title = library.name + (string.IsNullOrEmpty(health) ? "" : " · " + health);
                    DrawNavEntry(title, scope == library.id && collectionId == null, () => Navigate(library.id), () => LibraryMenu(library));
                }
                EditorGUILayout.Space(8);
                GUILayout.Label("集合", EditorStyles.boldLabel);
                foreach (var collection in WorkbenchAssetOrganization.Collections.ToArray())
                {
                    string title = collection.name + (collection.smart ? " · 智能" : "");
                    DrawNavEntry(title, collectionId == collection.id, () => Navigate(All, collection.id), () => CollectionMenu(collection));
                }
                if (GUILayout.Button("新建集合…", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true))) CreateCollection(false);
            }
            GUILayout.EndArea();
        }

        private static void DrawNavEntry(string title, bool selected, Action open, Action menu = null)
        {
            Rect row = EditorGUILayout.GetControlRect(false, WorkbenchChrome.ControlHeight);
            if (GUI.Toggle(row, selected, new GUIContent(title, title), WorkbenchChrome.Row) && !selected) open();
            if (menu != null && Event.current.type == EventType.ContextClick && row.Contains(Event.current.mousePosition))
            { Event.current.Use(); menu(); }
        }

        private void Navigate(string next, string collection = null)
        {
            scope = next;
            collectionId = collection;
            directory = "";
            browseScroll = Vector2.zero;
            selection.Clear();
            primary = null;
            ReleasePreview();
            dirty = true;
        }

        private void Rebuild()
        {
            var project = WorkbenchAssetCatalog.ProjectItems;
            if (!dirty && catalogVersion == WorkbenchAssetCatalog.Version) return;
            dirty = false;
            catalogVersion = WorkbenchAssetCatalog.Version;
            available.Clear();
            foreach (var item in project.Concat(WorkbenchExternalAssets.Items)) available[item.Id] = item;
            types = available.Values.Select(item => item.Type).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();
            var filter = new WorkbenchAssetSearch(query);
            var collection = WorkbenchAssetOrganization.Collections.FirstOrDefault(item => item.id == collectionId);
            var smart = new WorkbenchAssetSearch(collection?.query);
            var members = collection?.members.ToHashSet(StringComparer.Ordinal);
            var recent = CombatWorkbench.AssetList("recent").Concat(WorkbenchLocalAssetStore.instance.recent).ToArray();
            var favorites = CombatWorkbench.AssetList("favorites").Concat(WorkbenchLocalAssetStore.instance.favorites).ToHashSet();
            bool needsStatus = state != 0 || query.IndexOf("status:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                collection?.smart == true && (!string.IsNullOrEmpty(collection.state) ||
                (collection.query?.IndexOf("status:", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0);
            var items = available.Values.Where(item =>
            {
                var note = WorkbenchAssetOrganization.Note(item.Id);
                string source = Source(item);
                string itemState = needsStatus ? State(item) : null;
                if (!MatchesScope(item, note, favorites, recent) || !MatchesDirectory(item, directory) ||
                    (type.Length > 0 && type != item.Type) || (state > 0 && itemState != States[state])) return false;
                if (collection != null && (collection.smart
                    ? (!string.IsNullOrEmpty(collection.type) && collection.type != item.Type ||
                       !string.IsNullOrEmpty(collection.source) && collection.source != (item.Library ?? Project) ||
                       !string.IsNullOrEmpty(collection.state) && collection.state != itemState || !MatchesDirectory(item, collection.directory) ||
                       !smart.Matches(item, note?.tags ?? Array.Empty<string>(), source, itemState))
                    : !members.Contains(item.Id))) return false;
                return filter.Matches(item, note?.tags ?? Array.Empty<string>(), source, itemState);
            });
            if (scope == Recent) results = items.OrderBy(item => Array.IndexOf(recent, item.Id)).ToArray();
            else results = items.OrderBy(item => sort == 1 ? item.Path : sort == 2 ? item.Type : item.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
            if (primary != null && !available.ContainsKey(primary)) { primary = null; ReleasePreview(); }
        }

        private static bool MatchesDirectory(WorkbenchAssetItem item, string folder) => string.IsNullOrEmpty(folder) || WorkbenchAssetCatalog.InFolder(item.Path, folder);
        private static string Source(WorkbenchAssetItem item) => item.External ? WorkbenchExternalAssets.LibraryName(item.Library) : Project;
        private static string State(WorkbenchAssetItem item) => item.External ? WorkbenchExternalAssets.ImportStatus(item) : "已入库";

        private bool MatchesScope(WorkbenchAssetItem item, WorkbenchAssetNote note, HashSet<string> favorites, string[] recent)
        {
            if (scope == Recycle) return false;
            if (scope == Archive) return note?.archived == true;
            if (scope == Hidden) return note?.hidden == true;
            if (scope == Favorites) return favorites.Contains(item.Id);
            if (scope == Recent) return Array.IndexOf(recent, item.Id) >= 0;
            if (note?.archived == true || note?.hidden == true && collectionId == null && string.IsNullOrWhiteSpace(query)) return false;
            return scope == All || (scope == Project ? !item.External : item.Library == scope);
        }

        private void DrawResults(Rect area)
        {
            float pitch = grid ? CardHeight : ListHeight;
            int columns = grid ? Mathf.Max(1, (int)(area.width - 17) / 114) : 1;
            float width = Mathf.Max(56, (area.width - 17) / columns);
            int rows = (results.Length + columns - 1) / columns;
            if (results.Length == 0) GUI.Label(new Rect(area.x + 8, area.y + 10, area.width - 16, 38), "没有匹配的资产。可更改筛选或连接外部库。", EditorStyles.wordWrappedMiniLabel);
            if (results.Length == 0) return;
            browseScroll = GUI.BeginScrollView(area, browseScroll, new Rect(0, 0, width * columns, rows * pitch));
            int first = Mathf.Max(0, (int)(browseScroll.y / pitch) * columns);
            int end = Mathf.Min(results.Length, (Mathf.CeilToInt((browseScroll.y + area.height) / pitch) + 1) * columns);
            for (int i = first; i < end; i++)
            {
                var rect = new Rect(i % columns * width + 2, i / columns * pitch + 2, width - 4, pitch - 4);
                DrawItem(rect, results[i]);
            }
            GUI.EndScrollView();
        }

        private void DrawItem(Rect rect, WorkbenchAssetItem item)
        {
            var input = Event.current;
            bool selected = selection.Contains(item.Id);
            if (input.type == EventType.Repaint)
            {
                (grid ? WorkbenchChrome.Card : WorkbenchChrome.Row).Draw(rect, GUIContent.none, rect.Contains(input.mousePosition), false, selected, false);
                if (selected) EditorGUI.DrawRect(new Rect(rect.x + 1, rect.y + 5, 2, rect.height - 10), WorkbenchChrome.Accent);
                Texture icon = Thumbnail(item);
                var image = grid ? new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 36) : new Rect(rect.x + 4, rect.y + 2, 18, 18);
                if (grid) WorkbenchChrome.Paint(image, WorkbenchChrome.Recess);
                if (icon) GUI.DrawTexture(image, icon, ScaleMode.ScaleToFit);
                var name = grid ? new Rect(rect.x + 5, image.yMax + 1, rect.width - 10, 16) : new Rect(rect.x + 26, rect.y + 2, rect.width - 30, 18);
                GUI.Label(name, new GUIContent(item.Name, item.Path), EditorStyles.miniLabel);
                if (grid) GUI.Label(new Rect(name.x, name.yMax - 1, name.width, 15), item.Type + " · " + Source(item), WorkbenchChrome.Hint);
            }
            if (!rect.Contains(input.mousePosition)) return;
            if (input.type == EventType.MouseDown && input.button == 0)
            {
                Pick(item, input.control || input.command, input.shift);
                GUI.FocusControl(null);
                if (input.clickCount == 2) OpenItem(item);
                input.Use();
            }
            if (input.type == EventType.ContextClick)
            {
                if (!selected) Pick(item, false, false);
                ShowOrganize(); input.Use();
            }
            if (input.type != EventType.MouseDrag || input.button != 0 || !selected) return;
            DragAndDrop.PrepareStartDrag();
            if (item.External)
            {
                DragAndDrop.objectReferences = Array.Empty<Object>();
                DragAndDrop.SetGenericData(WorkbenchExternalAssets.ExternalDrag, item.Id);
            }
            else DragAndDrop.objectReferences = Selected().Where(other => !other.External && WorkbenchAssetCatalog.IsUsable(other.Asset))
                .Select(other => other.Asset).ToArray();
            DragAndDrop.StartDrag(item.Name);
            input.Use();
        }

        private void Pick(WorkbenchAssetItem item, bool toggle, bool range)
        {
            if (!toggle) selection.Clear();
            int first = range ? Array.FindIndex(results, candidate => candidate.Id == anchor) : -1;
            if (first >= 0)
            {
                int last = Array.IndexOf(results, item);
                for (int i = Mathf.Min(first, last); i <= Mathf.Max(first, last); i++) selection.Add(results[i].Id);
            }
            else { if (!toggle || !selection.Remove(item.Id)) selection.Add(item.Id); anchor = item.Id; }
            string next = selection.Contains(item.Id) ? item.Id : selection.FirstOrDefault();
            if (next != primary) { ReleasePreview(); detailScroll = Vector2.zero; referenceItem = null; }
            primary = next;
            if (primary == item.Id && !range)
            {
                if (item.External) WorkbenchLocalAssetStore.instance.Remember(item.Id);
                else if (item.Asset) CombatWorkbench.UpdateAssetHistory("recent", item.Asset, true);
            }
            Repaint();
        }

        private void HandleKeyboard()
        {
            var input = Event.current;
            if (input.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return;
            if (input.keyCode == KeyCode.Escape && showPreview) { TogglePreview(); input.Use(); return; }
            if (primary == null || results.Length == 0) return;
            if (input.keyCode == KeyCode.Space) { TogglePreview(); input.Use(); return; }
            int direction = input.keyCode == KeyCode.DownArrow || input.keyCode == KeyCode.RightArrow ? 1 :
                input.keyCode == KeyCode.UpArrow || input.keyCode == KeyCode.LeftArrow ? -1 : 0;
            if (direction == 0) return;
            int index = Array.FindIndex(results, item => item.Id == primary);
            int next = Mathf.Clamp(index + direction, 0, results.Length - 1);
            Pick(results[next], false, input.shift);
            input.Use();
        }

        private void TogglePreview() { showPreview = !showPreview; if (!showPreview) ReleasePreview(); }
        private WorkbenchAssetItem[] Selected() => results.Where(item => selection.Contains(item.Id)).ToArray();

        private void OpenItem(WorkbenchAssetItem item)
        {
            if (item.External) { showPreview = true; detailScroll = Vector2.zero; }
            else CombatWorkbench.OpenAssetFromManager(item.Asset);
        }

        private void DrawFooter()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                GUILayout.Label(scope == Recycle ? "回收站" : $"{results.Length} 项 · 已选 {selection.Count} 项", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(status))
                    GUILayout.Label(new GUIContent(status, status), WorkbenchChrome.Hint, GUILayout.MaxWidth(position.width * .69f));
            }
        }

        internal static void VerifySurface()
        {
            var window = CreateInstance<WorkbenchAssetManagerWindow>();
            try
            {
                window.position = new Rect(30, 30, 1050, 700);
                window.ShowUtility();
                window.Navigate(Project);
                window.Rebuild();
                var item = window.results.FirstOrDefault(candidate => candidate.Asset is AudioClip);
                if (item == null) throw new InvalidOperationException("Asset manager did not find a Unity AudioClip.");
                window.Pick(item, false, false);
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
                window.grid = false;
                window.position = new Rect(30, 30, 630, 480);
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
                if (window.previewAsset != item.Asset) throw new InvalidOperationException("Selected asset was not handed to the detail preview.");
                window.TogglePreview();
                if (window.previewAsset) throw new InvalidOperationException("Closing detail left a preview object behind.");
                Debug.Log("WORKBENCH ASSET MANAGER WINDOW VERIFIED");
            }
            finally { if (window) window.Close(); }
        }
    }
}
