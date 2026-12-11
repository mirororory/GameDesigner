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
        private CombatWorkbench host;
        private bool standaloneVerification, standalonePreview, redirectScheduled, narrowNavigation;
        private float panelWidth;
        private Rect verificationBrowser;

        [MenuItem("Blade Lab/资产管理器", false, 2)]
        internal static void Open() => CombatWorkbench.OpenAssetManagerPanel();

        internal void Attach(CombatWorkbench owner) { host = owner; }
        private new void Repaint() { if (host) host.Repaint(); else base.Repaint(); }
        internal bool AssetPreviewEnabled => host ? host.AssetPreviewEnabled : showPreview;
        private bool AssetPreviewVisible => host ? host.AssetPreviewVisible : showPreview;
        internal void SuspendPreview() => ReleasePreview();

        internal static void BrowseImport()
        {
            string file = EditorUtility.OpenFilePanelWithFilters("选择要手动入库的素材", "", new[] {
                "模型、贴图、声音", "fbx,obj,dae,png,jpg,jpeg,tga,psd,mtl,wav,mp3,ogg,aif,aiff" });
            if (string.IsNullOrEmpty(file)) return;
            CombatWorkbench.OpenAssetManagerPanel().StageFiles(new[] { file });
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
            if (standaloneVerification)
            {
                WorkbenchChrome.Paint(new Rect(Vector2.zero, position.size), WorkbenchChrome.Surface);
                if (standalonePreview) DrawAssetPreviewPanel(position.size);
                else DrawPanel(position.size);
                return;
            }
            // Older editor layouts may still restore a standalone asset tab.
            if (host || redirectScheduled) return;
            redirectScheduled = true;
            EditorApplication.delayCall += () => { if (this) { Open(); Close(); } };
        }

        internal void DrawPanel(Vector2 size)
        {
            panelWidth = size.x;
            if (staged != null) { DrawImportReview(); return; }
            Rebuild();
            bool wide = size.x >= 785f;
            bool compact = size.x < 460f;
            DrawSearch(wide, compact);
            var body = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Layout) body = new Rect(0f, 0f, size.x, Mathf.Max(1f, size.y - 72f));
            HandleKeyboard();
            if (!wide && narrowNavigation) DrawNavigation(body);
            else
            {
                GetBrowserRegions(body, wide, out var navigation, out var browser);
                if (standaloneVerification && Event.current.type == EventType.Repaint) verificationBrowser = browser;
                if (navigation.width > 0f) DrawNavigation(navigation);
                WorkbenchChrome.Paint(browser, WorkbenchChrome.Recess);
                if (scope == Recycle) DrawTrash(browser);
                else DrawResults(browser, grid && !compact);
                HandleFileDrop(browser);
            }
            DrawFooter();
        }

        private static void GetBrowserRegions(Rect body, bool wide, out Rect navigation, out Rect browser)
        {
            float left = wide ? Mathf.Clamp(body.width * .22f, 160f, 206f) : 0f;
            navigation = new Rect(body.x, body.y, left, body.height);
            browser = Rect.MinMaxRect(navigation.xMax, body.y, body.xMax, body.yMax);
        }

        private void DrawSearch(bool wide, bool compact)
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                EditorGUI.BeginChangeCheck();
                query = WorkbenchChrome.Search(query, "搜索名称、目录或标签", "asset-search", GUILayout.MinWidth(80), GUILayout.ExpandWidth(true));
                if (EditorGUI.EndChangeCheck()) { dirty = true; browseScroll = Vector2.zero; }
                bool previewVisible = AssetPreviewVisible;
                if (wide)
                {
                    if (GUILayout.Button("入库…", WorkbenchChrome.Primary)) BrowseImport();
                    if (GUILayout.Button("连接外部库…", WorkbenchChrome.Secondary)) AddLibrary();
                }
                else
                {
                    if (GUILayout.Button(narrowNavigation ? "返回" : "目录", WorkbenchChrome.Button))
                        narrowNavigation = !narrowNavigation;
                }
                if (GUILayout.Toggle(previewVisible, "预览", WorkbenchChrome.Toggle) != previewVisible) TogglePreview();
            }
            if (!wide)
            {
                using var tools = new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar);
                if (GUILayout.Button("入库…", WorkbenchChrome.Primary)) BrowseImport();
                if (GUILayout.Button("筛选", WorkbenchChrome.Button)) ShowCompactFilters();
                if (!compact) DrawResultView();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("更多", WorkbenchChrome.Button)) ShowBrowserCommands();
                return;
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
                DrawResultView();
                var organize = new GUIContent("整理", "收藏、归档、移动及回收站操作");
                if (WorkbenchChrome.DropDown(WorkbenchChrome.DropDownRect(organize), organize)) ShowOrganize();
            }
        }

        private void DrawResultView()
        {
            bool next = WorkbenchChrome.Segments(grid ? 0 : 1, ResultViews, WorkbenchChrome.Toggle) == 0;
            if (grid == next) return;
            grid = next;
            browseScroll = Vector2.zero;
        }

        private void ShowBrowserCommands()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("连接外部库…"), false, AddLibrary);
            menu.AddItem(new GUIContent("整理资产…"), false, ShowOrganize);
            menu.ShowAsContext();
        }

        private void ShowCompactFilters()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("目录…"), false, ShowDirectories);
            foreach (var item in new[] { "" }.Concat(types))
                menu.AddItem(new GUIContent("类型/" + (item.Length == 0 ? "全部类型" : item)), item == type,
                    () => { type = item; ApplyFilters(); });
            for (int index = 0; index < States.Length; index++)
            {
                int option = index;
                menu.AddItem(new GUIContent("状态/" + States[index]), index == state, () => { state = option; ApplyFilters(); });
            }
            for (int index = 0; index < Sorts.Length; index++)
            {
                int option = index;
                menu.AddItem(new GUIContent("排序/" + Sorts[index]), index == sort, () => { sort = option; ApplyFilters(); });
            }
            menu.ShowAsContext();
        }

        private void ApplyFilters() { browseScroll = Vector2.zero; Invalidate(); }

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
            narrowNavigation = false;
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

        private void DrawResults(Rect area, bool drawGrid)
        {
            float pitch = drawGrid ? CardHeight : ListHeight;
            int columns = drawGrid ? Mathf.Max(1, (int)(area.width - 17) / 114) : 1;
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
                DrawItem(rect, results[i], drawGrid);
            }
            GUI.EndScrollView();
        }

        private void DrawItem(Rect rect, WorkbenchAssetItem item, bool drawGrid)
        {
            var input = Event.current;
            bool selected = selection.Contains(item.Id);
            if (input.type == EventType.Repaint)
            {
                (drawGrid ? WorkbenchChrome.Card : WorkbenchChrome.Row).Draw(rect, GUIContent.none, rect.Contains(input.mousePosition), false, selected, false);
                if (selected) EditorGUI.DrawRect(new Rect(rect.x + 1, rect.y + 5, 2, rect.height - 10), WorkbenchChrome.Accent);
                Texture icon = Thumbnail(item, drawGrid);
                var image = drawGrid ? new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 36) : new Rect(rect.x + 4, rect.y + 2, 18, 18);
                if (drawGrid) WorkbenchChrome.Paint(image, WorkbenchChrome.Recess);
                if (icon) GUI.DrawTexture(image, icon, ScaleMode.ScaleToFit);
                var name = drawGrid ? new Rect(rect.x + 5, image.yMax + 1, rect.width - 10, 16) : new Rect(rect.x + 26, rect.y + 2, rect.width - 30, 18);
                GUI.Label(name, new GUIContent(item.Name, item.Path), EditorStyles.miniLabel);
                if (drawGrid) GUI.Label(new Rect(name.x, name.yMax - 1, name.width, 15), item.Type + " · " + Source(item), WorkbenchChrome.Hint);
            }
            if (!rect.Contains(input.mousePosition)) return;
            if (input.type == EventType.MouseDown && input.button == 0)
            {
                Pick(item, input.control || input.command, input.shift);
                GUI.FocusControl(null);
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
            bool changed = next != primary;
            if (changed)
            {
                ReleasePreview();
                detailScroll = Vector2.zero;
                detailMetadata = false;
                referenceItem = null;
            }
            primary = next;
            if (changed && primary != null && host && AssetPreviewEnabled) host.ShowAssetPreview();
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
            if (input.keyCode == KeyCode.Escape && panelWidth < 785f && narrowNavigation)
            {
                narrowNavigation = false;
                input.Use();
                return;
            }
            if (primary == null || results.Length == 0) return;
            if (input.keyCode == KeyCode.Space)
            {
                TogglePreview();
                input.Use();
                return;
            }
            int direction = input.keyCode == KeyCode.DownArrow || input.keyCode == KeyCode.RightArrow ? 1 :
                input.keyCode == KeyCode.UpArrow || input.keyCode == KeyCode.LeftArrow ? -1 : 0;
            if (direction == 0) return;
            int index = Array.FindIndex(results, item => item.Id == primary);
            int next = Mathf.Clamp(index + direction, 0, results.Length - 1);
            Pick(results[next], false, input.shift);
            input.Use();
        }

        private void TogglePreview()
        {
            if (host)
            {
                host.SetAssetPreviewVisible(!AssetPreviewVisible);
                return;
            }
            showPreview = !showPreview;
            if (!showPreview) SuspendPreview();
        }
        private WorkbenchAssetItem[] Selected() => results.Where(item => selection.Contains(item.Id)).ToArray();

        private void DrawFooter()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                GUILayout.Label(scope == Recycle ? "回收站" : $"{results.Length} 项 · 已选 {selection.Count} 项", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(status))
                    GUILayout.Label(new GUIContent(status, status), WorkbenchChrome.Hint, GUILayout.MaxWidth(panelWidth * .54f));
            }
        }

        internal static void VerifySurface()
        {
            var window = CreateInstance<WorkbenchAssetManagerWindow>();
            bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            try
            {
                window.standaloneVerification = true;
                window.position = new Rect(30, 30, 346, 430);
                if (graphics) window.ShowUtility();
                window.Navigate(Project);
                window.grid = false;
                window.query = "name:BehaviorTree";
                window.Rebuild();
                var item = window.results.FirstOrDefault();
                if (!(item?.Asset is WorkbenchGraph graph) || graph.Kind != WorkbenchGraphKind.BehaviorTree)
                    throw new InvalidOperationException("BehaviorTree fixture was not found in the browser.");
                ClickFirstRow();
                Rect browserBeforePreview = window.verificationBrowser;
                if (window.primary != item.Id || window.previewAsset)
                    throw new InvalidOperationException("Selecting a browser row must not render a preview inside the browser.");
                RenderPreview();
                if (window.primary != item.Id || window.previewAsset != graph || window.detailMetadata)
                    throw new InvalidOperationException("The separate preview must load the selected graph without opening its metadata.");
                RenderBrowser();
                if (window.verificationBrowser != browserBeforePreview || window.results.FirstOrDefault()?.Id != item.Id)
                    throw new InvalidOperationException("Opening the separate preview must preserve the browser geometry and result.");
                ClickFirstRow(2);
                foreach (float width in new[] { 346f, 480f, 630f, 1050f })
                {
                    window.position = new Rect(30, 30, width, 480);
                    RenderBrowser();
                    var body = new Rect(0f, 0f, width, 380f);
                    GetBrowserRegions(body, width >= 785f, out var navigation, out var browser);
                    if (browser.width + navigation.width != body.width || browser.height != body.height ||
                        graphics && (window.verificationBrowser.width <= 0f || window.verificationBrowser.height <= 0f) ||
                        window.primary != item.Id || window.previewAsset != graph)
                        throw new InvalidOperationException($"Opening the preview must not consume any browser area at width {width}.");
                    window.position = new Rect(30, 30, Mathf.Max(235f, width * .64f), 300f);
                    RenderPreview();
                    var plot = new Rect(0f, 0f, window.position.width - 18f, 241f);
                    var nodes = GraphPreviewNodes(graph, plot);
                    if (nodes.Count != graph.Nodes.Count ||
                        nodes.Values.Any(bounds => !plot.Contains(bounds.center)) ||
                        graph.Edges.Count(edge => nodes.ContainsKey(edge.From) && nodes.ContainsKey(edge.To)) != graph.Edges.Count)
                        throw new InvalidOperationException($"Graph preview loses authored nodes or edges at width {width}.");
                }
                window.query = "type:声音";
                window.ApplyFilters();
                window.Rebuild();
                var audio = window.results.FirstOrDefault(candidate => candidate.Asset is AudioClip);
                if (audio == null) throw new InvalidOperationException("Asset manager did not find a Unity AudioClip.");
                window.Pick(audio, false, false);
                RenderPreview();
                if (window.previewAsset != audio.Asset || window.primary != audio.Id)
                    throw new InvalidOperationException("Selecting a different asset type did not refresh the preview.");
                window.TogglePreview();
                if (window.previewAsset || window.primary != audio.Id)
                    throw new InvalidOperationException("Closing the preview must preserve selection.");
                window.TogglePreview();
                RenderPreview();
                if (window.previewAsset != audio.Asset)
                    throw new InvalidOperationException("Reopening the preview must restore the selection.");
                Debug.Log("WORKBENCH ASSET MANAGER WINDOW VERIFIED | independent graph and audio preview, four widths" +
                    (graphics ? ", mouse input" : ", headless layout"));
            }
            finally
            {
                if (graphics) window.Close();
                else DestroyImmediate(window);
            }

            void RenderBrowser()
            {
                if (!graphics) return;
                window.standalonePreview = false;
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
            }

            void RenderPreview()
            {
                if (!graphics)
                {
                    if (window.showPreview && window.primary != null && window.available.TryGetValue(window.primary, out var selected))
                        window.EnsurePreview(selected);
                    return;
                }
                window.standalonePreview = true;
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
            }

            void ClickFirstRow(int count = 1)
            {
                if (!graphics)
                {
                    window.Pick(window.results[0], false, false);
                    return;
                }
                RenderBrowser();
                var pointer = window.verificationBrowser.position + new Vector2(23f, 12f);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = count, mousePosition = pointer });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = count, mousePosition = pointer });
            }
        }
    }
}
