using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int GraphPage = 3, LevelPage = 4, AssistantPage = 5, PetriPage = 6, SandboxPage = 7;
        private const float MinimumSplitWidth = 1080f;
        private static readonly string[] ShellPages = { "动作", "配置", "试验场", "节点图", "关卡", "AI 助手", "培养皿", "测试区" };
        private enum SceneTab { Current, Dish, Sandbox }
        [SerializeField] private SceneTab sceneTab;
        private int ShellPage => sceneTab switch { SceneTab.Dish => PetriPage, SceneTab.Sandbox => SandboxPage, _ => page };

        [SerializeField] private bool graphBesideAction, showSkillSetup;
        [SerializeField] private WorkbenchGraph graphSource;
        [SerializeField] private string graphNode;
        [SerializeField] private string[] rememberedTimelineItems;
        [SerializeField] private string rememberedTimelineMark;
        [SerializeField] private string pinnedSequence, pinnedObject, pinnedMark;
        [SerializeField] private int pinnedJoint = -1;
        [SerializeField] private bool graphTimeline = true;
        [SerializeField] private bool decisionTimeline;
        private bool IsDecisionGraph => ActiveGraph && (ActiveGraph.Kind == WorkbenchGraphKind.BehaviorTree ||
            ActiveGraph.Kind == WorkbenchGraphKind.LogicStateMachine);
        private bool ShowGraphTimeline => IsDecisionGraph ? decisionTimeline : graphTimeline;
        private bool drawingGraphTimeline;
        private WorkbenchGraphEditor graphEditor;
        private LevelEditorWindow levelPanel;
        private WorkbenchAssistantWindow assistantPanel;
        private Vector2 skillSetupScroll;
        private float graphPaneWidth, graphPaneWidthHint;
        [SerializeField] private List<NavigationPoint> back = new List<NavigationPoint>();
        [SerializeField] private List<NavigationPoint> forward = new List<NavigationPoint>();
        private bool navigating;

        [Serializable] private struct NavigationPoint
        {
            public int Page, Action, Config, CompactPage, LibraryTab;
            public SceneTab Tab;
            public SlashDefinition Definition;
            public WorkbenchGraph Graph;
            public LevelLayout Level;
            public SkillDefinition Skill;
            public UnityEngine.Object Asset;
            public string Node, Object, Mark, Gameplay, LevelElementId;
            public string[] Selection;
            public int Joint;
            public float Seconds;
        }

        private bool ShowGraphBesideAction
        {
            get
            {
                var placement = FloatState(FloatTool.Graph);
                return !placement.Closed && (graphBesideAction || placement.OpenAcrossModes);
            }
        }
        internal bool IsLevelPanelVisible => page == LevelPage;
        internal WorkbenchGraph ActiveGraph => GraphEditor.Asset;

        private void RememberTimelineSelection()
        {
            rememberedTimelineItems = new string[selectedItems.Count];
            selectedItems.CopyTo(rememberedTimelineItems);
            if (hasSelected) rememberedTimelineMark = selectedMark.Id;
        }

        private void RestoreTimelineSelection()
        {
            if (rememberedTimelineItems != null)
                selectedItems.UnionWith(rememberedTimelineItems);
        }

        private void RestoreTimelineMark()
        {
            if (string.IsNullOrEmpty(rememberedTimelineMark)) return;
            int index = marks.FindIndex(mark => mark.Id == rememberedTimelineMark);
            if (index >= 0)
            {
                selectedMark = marks[index];
                hasSelected = true;
                timelineRow = selectedMark.Row;
                RevealTimelineRow(timelineRow);
                RevealTimelineTime(selectedMark.Time);
            }
            rememberedTimelineMark = null;
        }

        private WorkbenchGraphEditor GraphEditor
        {
            get
            {
                if (graphEditor != null) return graphEditor;
                graphEditor = new WorkbenchGraphEditor();
                if (graphSource) graphEditor.Open(graphSource);
                if (!string.IsNullOrEmpty(graphNode)) graphEditor.SelectNode(graphNode);
                graphEditor.SelectionChanging = (source, node) => RecordNavigation();
                graphEditor.LocateAction = id => LocateGraphAction(id);
                return graphEditor;
            }
        }

        internal static void OpenStateGraph(WorkbenchGraph asset = null)
        {
            var window = GetWorkbench();
            window.ShowGraph(asset);
            window.Focus();
        }

        private void ShowGraph(WorkbenchGraph asset)
        {
            if (page != GraphPage) RecordNavigation();
            if (asset && GraphEditor.SourceAsset != asset)
            {
                GraphEditor.Open(asset);
                graphSource = GraphEditor.SourceAsset;
                graphNode = null;
            }
            OpenFloatingPage(GraphPage, remember: false);
        }

        internal void FocusGraphNode(WorkbenchGraph graph, string nodeId)
        {
            if (!graph) return;
            var source = AssetDatabase.Contains(graph) ? graph : WorkbenchDocumentStore.Source(graph);
            if (!source) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.SetString(StateKey + ".graphRecord", AssetDatabase.GetAssetPath(source));
                SessionState.SetString(StateKey + ".graphRecordNode", nodeId ?? "");
                return;
            }
            ShowGraph(source);
            GraphEditor.SelectNode(nodeId);
            graphNode = nodeId;
        }

        private void RestoreGraphFocus()
        {
            string path = SessionState.GetString(StateKey + ".graphRecord", "");
            if (string.IsNullOrEmpty(path)) return;
            string node = SessionState.GetString(StateKey + ".graphRecordNode", "");
            SessionState.EraseString(StateKey + ".graphRecord");
            SessionState.EraseString(StateKey + ".graphRecordNode");
            var graph = AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(path);
            if (!graph) return;
            ShowGraph(graph);
            GraphEditor.SelectNode(node);
            graphNode = node;
            Focus();
        }

        internal static LevelEditorWindow OpenLevel(LevelLayout layout = null)
        {
            var window = GetWorkbench();
            var panel = window.GetLevelPanel();
            window.OpenFloatingPage(LevelPage);
            panel.OpenLayout(layout);
            window.Focus();
            return panel;
        }

        private LevelEditorWindow GetLevelPanel()
        {
            if (levelPanel) return levelPanel;
            levelPanel = CreateInstance<LevelEditorWindow>();
            levelPanel.hideFlags = HideFlags.HideAndDontSave;
            levelPanel.Attach(this);
            return levelPanel;
        }

        private WorkbenchAssistantWindow GetAssistantPanel()
        {
            if (assistantPanel) return assistantPanel;
            assistantPanel = CreateInstance<WorkbenchAssistantWindow>();
            assistantPanel.hideFlags = HideFlags.HideAndDontSave;
            assistantPanel.Attach(this);
            return assistantPanel;
        }

        internal void ShowAssistantPanel() => OpenFloatingPage(AssistantPage);

        private void DisposeHostedPanels()
        {
            if (levelPanel) DestroyImmediate(levelPanel);
            if (assistantPanel) DestroyImmediate(assistantPanel);
            levelPanel = null;
            assistantPanel = null;
        }

        private void OpenFloatingPage(int next, bool remember = true)
        {
            if (next == ShellPage && sceneTab == SceneTab.Current) OpenFloatingTool(PrimaryFloatingTool(next), keepOpen: false);
            else SwitchPage(next, remember);
        }

        private void SelectSceneTab(SceneTab tab)
        {
            var tool = ViewForTab(tab);
            var group = GroupOf(tool);
            FloatState(tool).Closed = FloatState(group.Anchor).Collapsed = false;
            ActivatePanel(group, tool);
            BringForward(tool);
            SaveFloatLayout();
            Repaint();
        }

        private void SwitchPage(int next, bool remember = true)
        {
            if (next == page && sceneTab == SceneTab.Current) return;
            if (remember && next != ShellPage) RecordNavigation();
            if (next == PetriPage || next == SandboxPage || next == page)
            {
                SelectSceneTab(next switch { PetriPage => SceneTab.Dish, SandboxPage => SceneTab.Sandbox, _ => SceneTab.Current });
                return;
            }
            if (sceneTab != SceneTab.Current) SelectSceneTab(SceneTab.Current);
            if (page == LevelPage && levelPanel) levelPanel.Deactivate();
            StopPlayback();
            page = next;
            OpenFloatingTool(PrimaryFloatingTool(next), keepOpen: false);
            floatOpenOnCompact = false;
            if (page == LevelPage) SceneView.RepaintAll();
            if (Event.current != null) GUI.FocusControl(null);
            Repaint();
        }

        private NavigationPoint CurrentNavigation() => new NavigationPoint
        {
            Page = page, Tab = sceneTab, Config = config, Action = action, Seconds = seconds, Object = selectedObjectId,
            Definition = resourceAction, Graph = graphEditor != null ? graphEditor.SourceAsset : graphSource,
            Node = graphEditor != null ? graphEditor.SelectedNodeId : graphNode,
            CompactPage = compactPage, LibraryTab = libraryTab, Asset = librarySelection,
            Skill = WorkbenchTrials.Selected<SkillDefinition>("Skill"),
            Mark = hasSelected ? selectedMark.Id : rememberedTimelineMark, Gameplay = gameplaySelection, Joint = editControl,
            Selection = selectedItems.OrderBy(id => id).ToArray(),
            Level = page == LevelPage ? WorkbenchTrials.SelectedLevel : null,
            LevelElementId = page == LevelPage && levelPanel ? levelPanel.CurrentElementId : null
        };

        private void RecordNavigation()
        {
            if (navigating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var entry = CurrentNavigation();
            if (back.Count > 0)
            {
                var last = back[back.Count - 1];
                if (last.Page == entry.Page && last.Tab == entry.Tab && last.Action == entry.Action && last.Config == entry.Config &&
                    last.Seconds == entry.Seconds && last.Object == entry.Object && last.Definition == entry.Definition &&
                    last.Graph == entry.Graph && last.Node == entry.Node && last.Level == entry.Level && last.LevelElementId == entry.LevelElementId &&
                    last.Asset == entry.Asset && last.CompactPage == entry.CompactPage && last.LibraryTab == entry.LibraryTab &&
                    last.Skill == entry.Skill &&
                    last.Mark == entry.Mark && last.Gameplay == entry.Gameplay && last.Joint == entry.Joint &&
                    (last.Selection ?? Array.Empty<string>()).SequenceEqual(entry.Selection)) return;
            }
            if (back.Count == 40) back.RemoveAt(0);
            back.Add(entry);
            forward.Clear();
        }

        private void Navigate(List<NavigationPoint> source, List<NavigationPoint> destination)
        {
            if (source.Count == 0 || !ResolvePoseDraft()) return;
            var entry = source[source.Count - 1];
            source.RemoveAt(source.Count - 1);
            destination.Add(CurrentNavigation());
            navigating = true;
            try
            {
                if (entry.Definition != resourceAction || entry.Action != action)
                {
                    if (entry.Definition) SelectResourceAction(entry.Definition);
                    else FocusAction(Actions[Mathf.Clamp(entry.Action, 0, Actions.Length - 1)], entry.Seconds);
                }
                seconds = entry.Seconds;
                selectedObjectId = entry.Object;
                editControl = Mathf.Clamp(entry.Joint, 0, ControlNames.Length - 1);
                gameplaySelection = entry.Gameplay;
                selectedItems.Clear();
                selectedItems.UnionWith(entry.Selection ?? Array.Empty<string>());
                hasSelected = false;
                rememberedTimelineMark = entry.Mark;
                config = entry.Config;
                compactPage = entry.CompactPage;
                libraryTab = entry.LibraryTab;
                SelectAsset(entry.Asset);
                WorkbenchTrials.SelectDocument("Skill", entry.Skill);
                if (entry.Page == GraphPage || entry.Page == 0 && ShowGraphBesideAction)
                {
                    GraphEditor.Open(entry.Graph);
                    graphSource = entry.Graph;
                    GraphEditor.SelectNode(entry.Node);
                    graphNode = GraphEditor.SelectedNodeId;
                }
                SwitchPage(entry.Page, remember: false);
                if (entry.Tab != SceneTab.Current) SelectSceneTab(entry.Tab);
                if (entry.Level)
                {
                    var panel = GetLevelPanel();
                    panel.OpenLayout(entry.Level);
                    panel.FocusIssue(entry.LevelElementId);
                }
                StopPlayback();
                Repaint();
            }
            finally { navigating = false; }
        }

        private void DrawCurrentActionInspector(bool advanced)
        {
            bool pinHere = pinnedSequence == SequenceWorkspaceKey;
            var obj = pinHere && pinnedObject != null ? Visuals?.Objects.Find(item => item.Id == pinnedObject) : SelectedObject;
            bool hasPin = pinnedSequence != null;
            if (GUILayout.Toggle(hasPin, "固定检查器", WorkbenchChrome.Toggle) != hasPin)
            {
                pinnedSequence = hasPin ? null : SequenceWorkspaceKey;
                pinnedObject = hasPin ? null : SelectedObject?.Id;
                pinnedMark = hasPin || pinnedObject != null || selectedItems.Count != 1 ? null : selectedItems.First();
                pinnedJoint = hasPin ? -1 : editControl;
            }
            if (hasPin && !pinHere)
            {
                EditorGUILayout.HelpBox("属性已固定在另一动作。取消固定可查看当前动作。", MessageType.Info);
                return;
            }
            if (!pinHere && DrawCollisionInspector()) return;
            if (obj != null && (!pinHere || pinnedObject != null))
            {
                if (obj != SelectedObject && GUILayout.Button("定位固定对象", WorkbenchChrome.Small)) SelectActionObject(obj.Id);
                DrawAttachmentInspector(obj);
                return;
            }
            if ((!pinHere && selectedItems.Count == 1 || pinHere && pinnedMark != null) && Sword)
            {
                DrawSelectedItem(pinHere ? pinnedMark : selectedItems.First());
                if (gameplaySelection != null) DrawGameplayTrackEditor();
                return;
            }
            if (!pinHere && gameplaySelection != null)
            {
                DrawGameplayTrackEditor();
                return;
            }
            if (lifeAction)
            {
                DrawLifeInspector();
                DrawContactInspector();
                return;
            }
            DrawContactInspector();
            DrawPoseInspector(pinHere ? pinnedJoint : -1);
            DrawGameplayTrackEditor();
            if (advanced) DrawAdvancedActionInspector();
            else DrawActionInspector();
        }

        private void SelectActionObject(string id)
        {
            pendingViewportObject = null;
            if (selectedObjectId == id) return;
            hurtLaneFocused = false;
            targetedTimelineRow = null;
            selectedSpan = null;
            RecordNavigation();
            selectedObjectId = id;
            if (SelectedObject?.Target == VisualTarget.Effect) timelineEffectFocus = id;
            collisionExpanded = false;
            selectedItems.Clear();
            hasSelected = false;
            gameplaySelection = null;
        }

        private void SelectActionJoint(int joint)
        {
            if (editControl != joint || selectedObjectId != null || selectedItems.Count > 0) RecordNavigation();
            pendingViewportObject = null;
            sceneSelectionOnly = false;
            scaleObject = false;
            editControls = true;
            pickAttachmentPivot = false;
            editControl = joint;
            collisionExpanded = false;
            selectedObjectId = null;
            selectedItems.Clear();
            hasSelected = false;
            gameplaySelection = null;
        }

        private void OpenTimelineSelection()
        {
            SwitchPage(0);
            OpenFloatingTool(FloatTool.Parameters, keepOpen: false);
            StopPlayback();
        }

        private void DrawAdvancedActionInspector()
        {
            advancedInspector = EditorGUILayout.Foldout(advancedInspector, "动作参数与内置特效", true, WorkbenchChrome.Foldout);
            if (!advancedInspector) return;
            if (Sword && action < 4) DrawActionAssets();
            bool comparingProject = baseline;
            baseline = false;
            EditorGUI.BeginChangeCheck();
            DrawActionInspector();
            bool inspectorChanged = EditorGUI.EndChangeCheck();
            baseline = inspectorChanged ? false : comparingProject;
            if (inspectorChanged && playing) StopPlayback();
        }

        private static readonly string[] MenuTitles = { "项目", "创作", "试验", "工具", "视图" };
        private string SaveTitle => sceneTab == SceneTab.Sandbox ? "保存测试区" :
            sceneTab == SceneTab.Dish ? "保存培养皿" : "保存到项目";
        private bool CanSavePage => sceneTab == SceneTab.Sandbox ||
            !EditorApplication.isPlayingOrWillChangePlaymode && (sceneTab != SceneTab.Dish || petriLayout);

        private void SavePage()
        {
            if (!CanSavePage) return;
            if (sceneTab == SceneTab.Sandbox) SaveSandbox();
            else if (sceneTab == SceneTab.Dish) AssetDatabase.SaveAssetIfDirty(petriLayout);
            else ReviewSave();
        }

        private void DrawShellToolbar()
        {
            float width = FloatShellContentWidth;
            bool compact = width < 328f;
            bool history = width >= 368f || compact && width >= 211f;
            bool save = width >= 155f;
            int count = compact ? 1 : MenuTitles.Length;
            var tabs = new Rect[count];
            float x = 0;
            Rect Next(float w)
            {
                var rect = new Rect(x, 0, w, WorkbenchChrome.ControlHeight);
                x += w;
                return rect;
            }
            void Divider()
            {
                WorkbenchChrome.Paint(new Rect(x + 5, 4, 1, 14), WorkbenchChrome.Divider);
                x += 11;
            }
            if (history)
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || back.Count == 0))
                    if (GUI.Button(Next(21), new GUIContent("‹", "返回上个编辑位置"), WorkbenchChrome.Button)) Navigate(back, forward);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || forward.Count == 0))
                    if (GUI.Button(Next(21), new GUIContent("›", "前往下个编辑位置"), WorkbenchChrome.Button)) Navigate(forward, back);
                Divider();
            }
            float saveWidth = save ? 65 : 0;
            float cell = (width - x - saveWidth - (save ? 11 : 0)) / count;
            int open = -1;
            bool drag = false;
            for (int i = 0; i < count; i++)
            {
                var rect = Next(cell);
                tabs[i] = WorkbenchMenu.Anchor(rect);
                var label = compact ? "菜单" : MenuTitles[i];
                if (GUI.Button(rect, new GUIContent(label, "当前页面 · " + ShellPages[ShellPage]),
                    WorkbenchMenu.Selected(this, i) ? WorkbenchChrome.Secondary : WorkbenchChrome.Button)) open = i;
                if ((compact || i == 1) && Event.current.type == EventType.DragUpdated && rect.Contains(Event.current.mousePosition))
                {
                    open = i;
                    drag = true;
                    DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                    Event.current.Use();
                }
            }
            if (save)
            {
                Divider();
                bool dirty = sceneTab == SceneTab.Current && HasWorkspaceDraft;
                using var disabled = new EditorGUI.DisabledScope(!CanSavePage);
                if (GUI.Button(Next(saveWidth), new GUIContent(dirty ? "保存 *" : "保存", SaveTitle + (dirty ? " · 未保存" : "")),
                    WorkbenchChrome.Primary)) SavePage();
            }
            if (open < 0) return;
            WorkbenchMenu Build(int index) => BuildShellMenu(drag ? 1 : compact ? -1 : index, !history, drag);
            Build(open).Show(this, tabs[open], layoutScale, tabs, open, Build, drag);
        }

        private void ToggleWorkbenchMaximized() => maximized = !maximized;

        private string LevelContextTitle()
        {
            if (!levelPanel || !WorkbenchTrials.SelectedLevel) return null;
            var element = levelPanel.CurrentElementLabel;
            var enemy = levelPanel.SelectedIssueEnemy;
            if (page == GraphPage && (!enemy || !graphSource ||
                (WorkbenchDocumentStore.Edit(enemy).Behavior != graphSource && WorkbenchDocumentStore.Edit(enemy).Logic != graphSource))) return null;
            return WorkbenchTrials.SelectedLevel.name + (string.IsNullOrEmpty(element) ? "" : " › " + element);
        }

        private WorkbenchMenu BuildShellMenu(int index, bool includeHistory, bool dragging = false)
        {
            var menu = new WorkbenchMenu();
            void Page(int destination)
            {
                var entry = menu.Add(ShellPages[destination], ShellPage == destination, () => OpenFloatingPage(destination));
                if (!dragging) return;
                var assets = DragAndDrop.objectReferences;
                var asset = assets.Length == 1 && WorkbenchAssetCatalog.IsUsable(assets[0]) ? assets[0] : null;
                if (AcceptShellDrop(asset, destination)) entry.Drop = () => ApplyShellDrop(asset, destination);
            }
            switch (index)
            {
                case -1:
                    for (int i = 0; i < MenuTitles.Length; i++)
                    {
                        var branch = menu.Add(MenuTitles[i], false, null);
                        branch.Children.AddRange(BuildShellMenu(i, includeHistory).Items);
                    }
                    break;
                case 0:
                    menu.Add(SaveTitle, false, CanSavePage ? SavePage : null);
                    if (includeHistory)
                    {
                        AddHistoryCommand(menu, "返回上个编辑位置", back, forward);
                        AddHistoryCommand(menu, "前往下个编辑位置", forward, back);
                    }
                    menu.AddSeparator("");
                    AddDraftCommands(menu);
                    break;
                case 1:
                    Page(0);
                    Page(1);
                    Page(GraphPage);
                    Page(LevelPage);
                    if (dragging) break;
                    menu.AddSeparator("");
                    menu.Add("魔法阵与法术", false, () => OpenMagic());
                    menu.Add("选择动作", false, () => { SwitchPage(0); OpenFloatingTool(FloatTool.Actions); }, Labels[action]);
                    menu.Add("角色与挂点", false, () => { SwitchPage(0); OpenFloatingTool(FloatTool.Objects); });
                    menu.Add("装备与动作集", false, OpenEquipmentSettings);
                    string title = LevelContextTitle();
                    if ((page == LevelPage || page == GraphPage) && !string.IsNullOrEmpty(title))
                        menu.Add("返回此关卡与出生点", false, () => OpenFloatingPage(LevelPage), tooltip: title);
                    break;
                case 2:
                    Page(2);
                    Page(SandboxPage);
                    Page(PetriPage);
                    menu.AddSeparator("");
                    bool edit = !EditorApplication.isPlayingOrWillChangePlaymode;
                    menu.Add("使用草稿试玩已选关卡", false, WorkbenchTrials.SelectedLevel && edit ? StartLevelTrial : null);
                    menu.Add("示例/三敌训练室 · 编辑远程哨兵", false, OpenSentryExample);
                    menu.Add("示例/三敌训练室 · 录制哨兵 5.5 米基准", false, edit ? StartSentryBaseline : null);
                    menu.Add("示例/三敌训练室 · 录制哨兵碰撞基准", false, edit ? StartSentryCollisionTake : null);
                    break;
                case 3:
                    menu.Add("资产管理", false, WorkbenchAssetManagerWindow.Open);
                    menu.Add("资产预览", AssetPreviewVisible, () => SetAssetPreviewVisible(!AssetPreviewVisible));
                    Page(AssistantPage);
                    menu.AddSeparator("");
                    menu.Add("导入本机手感", false, ImportLocal);
                    menu.Add("重读动作与表现", false, Reload);
                    break;
                case 4:
                    AddFloatingToolsMenu(menu, "浮动面板/");
                    AddUiScaleMenu(menu);
                    menu.AddSeparator("");
                    menu.Add("专注模式", focusWorkspace, () => { focusWorkspace = !focusWorkspace; Repaint(); });
                    menu.Add(maximized ? "还原工作台窗口" : "全屏工作台窗口", false, ToggleWorkbenchMaximized);
                    menu.AddSeparator("");
                    menu.Add("恢复默认布局", false, RestoreFloatLayout);
                    break;
            }
            return menu;
        }

        private void AddHistoryCommand(WorkbenchMenu menu, string name, List<NavigationPoint> source, List<NavigationPoint> destination)
        {
            var label = new GUIContent(name);
            if (EditorApplication.isPlayingOrWillChangePlaymode || source.Count == 0) menu.AddDisabledItem(label);
            else menu.AddItem(label, false, () => Navigate(source, destination));
        }

        private void OpenSentryExample()
        {
            var room = AssetDatabase.LoadAssetAtPath<LevelLayout>(WorkbenchTrials.SentryRoomPath);
            if (!room) { status = "项目中未找到三敌训练室。"; return; }
            var elements = WorkbenchDocumentStore.Edit(room).Data?.Elements;
            var sentry = elements?.FirstOrDefault(e => e.Kind == LevelElementKind.EnemySpawn && e.Id == WorkbenchTrials.SentrySpawnId);
            var panel = OpenLevel(room);
            if (sentry.HasValue && !string.IsNullOrEmpty(sentry.Value.Id)) panel.FocusIssue(sentry.Value.Id);
        }

        private void StartSentryBaseline()
        {
            if (!ResolvePoseDraft()) return;
            if (!WorkbenchTrials.StartSentryBaseline(JsonUtility.ToJson(draft.Data), presentation, BeginLevelTrial))
                SwitchPage(2);
        }

        private void StartSentryCollisionTake()
        {
            if (!ResolvePoseDraft()) return;
            var move = Enum.TryParse(Id, out SwordMove selected) && selected is SwordMove.Horizontal or SwordMove.Thrust
                ? selected : SwordMove.Horizontal;
            if (!WorkbenchTrials.StartSentryBaseline(JsonUtility.ToJson(draft.Data), presentation, BeginLevelTrial, move))
                SwitchPage(2);
        }

        private void AddDraftCommands(WorkbenchMenu menu)
        {
            ScriptableObject source = page == GraphPage ? (ScriptableObject)graphSource :
                page == LevelPage ? WorkbenchTrials.SelectedLevel : page == 0 ? (ScriptableObject)resourceAction :
                page == 1 && config == 7 ? presentation.SwordEquipment : null;
            if (source)
            {
                menu.AddItem(new GUIContent("当前文档/关闭并保留草稿"), false, () => CloseDocument(source, false));
                menu.AddItem(new GUIContent("当前文档/关闭并丢弃草稿…"), false, () => CloseDocument(source, true));
            }
            var skill = page == GraphPage ? WorkbenchTrials.Selected<SkillDefinition>("Skill") : null;
            if (skill)
            {
                menu.AddItem(new GUIContent("当前技能/关闭并保留草稿"), false, () => CloseDocument(skill, false));
                menu.AddItem(new GUIContent("当前技能/关闭并丢弃草稿…"), false, () => CloseDocument(skill, true));
            }
            var sources = WorkbenchDocumentStore.DirtySources();
            if (sources.Length == 0) menu.AddDisabledItem(new GUIContent("重新打开草稿"));
            foreach (var dirty in sources)
                if (dirty) menu.Add("重新打开草稿/" + dirty.name.Replace('/', '／'), false, () => OpenReference(dirty), tooltip: AssetDatabase.GetAssetPath(dirty));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("关闭工作台并保留草稿"), false, Close);
        }

        private void CloseDocument(ScriptableObject source, bool discard)
        {
            if (discard && !EditorUtility.DisplayDialog("丢弃文档草稿", "将恢复「" + source.name + "」的项目版本。", "丢弃", "取消")) return;
            if (!ResolvePoseDraft()) return;
            RecordNavigation();
            if (source == resourceAction)
            {
                LeaveResourceAction();
                if (discard && actionDrafts.TryGetValue((SlashDefinition)source, out var instance))
                {
                    actionDrafts.Remove((SlashDefinition)source);
                    if (instance) DestroyImmediate(instance);
                }
            }
            else if (source == graphSource)
            {
                GraphEditor.Open(null);
                graphSource = null;
                graphNode = null;
            }
            else if (source is LevelLayout)
                GetLevelPanel().ClearLayout();
            else if (source is SkillDefinition)
            {
                WorkbenchTrials.SelectDocument("Skill", null);
                showSkillSetup = false;
            }
            else if (source is WeaponActionSet)
                EquipWeaponSet(null);
            if (discard) WorkbenchDocumentStore.Discard(source);
            else WorkbenchDocumentStore.Persist();
            status = discard ? "已丢弃文档草稿。" : "已保留文档草稿。";
            Repaint();
        }

        private void DrawGraphPage()
        {
            var graph = ActiveGraph;
            bool showSetupControl = !graph || graph.Kind == WorkbenchGraphKind.SkillFlow;
            float setupHeight = EditorGUIUtility.singleLineHeight + 5f;
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                bool decision = IsDecisionGraph;
                if (!decision || ShowGraphTimeline)
                {
                    GUILayout.Label(resourceAction ? resourceAction.name : Labels[action], EditorStyles.miniBoldLabel);
                    if (GUILayout.Button("打开动作", WorkbenchChrome.Button)) SwitchPage(0);
                }
                bool timeline = GUILayout.Toggle(ShowGraphTimeline, "动作时间轴", WorkbenchChrome.Button);
                if (decision) decisionTimeline = timeline;
                else graphTimeline = timeline;
                if (graphSource && floatingBodySize.x >= 390f && GUILayout.Button("查看引用", WorkbenchChrome.Button)) FindUsage(graphSource);
                if (floatingBodySize.x >= 480f && FindGraphWindow(graph) is ActionGameplayEvent window &&
                    GUILayout.Button("定位引用窗口", WorkbenchChrome.Button))
                {
                    RecordNavigation();
                    SelectGameplayWindow(window);
                    OpenTimelineSelection();
                }
                GUILayout.FlexibleSpace();
            }
            if (showSetupControl)
            {
                showSkillSetup = EditorGUILayout.Foldout(showSkillSetup, "技能规则与试玩", true, WorkbenchChrome.Foldout);
                setupHeight += EditorGUIUtility.singleLineHeight + 5f;
                if (showSkillSetup)
                {
                    float scrollHeight = Mathf.Min(220f, floatingBodySize.y * .38f);
                    setupHeight += scrollHeight;
                    using var scroll = new EditorGUILayout.ScrollViewScope(skillSetupScroll, GUILayout.Height(scrollHeight));
                    skillSetupScroll = scroll.scrollPosition;
                    DrawSkillSetup();
                }
            }
            DrawGraphPanel(setupHeight);
        }

        private float GraphTimelineHeight => Mathf.Max(95f, floatingBodySize.y - 75f);

        private void DrawGraphPanel(float reservedHeight)
        {
            float height = Mathf.Max(80f, floatingBodySize.y - reservedHeight);
            float width = floatingBodySize.x;
            Rect area = GUILayoutUtility.GetRect(100f, height, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Layout)
                area = new Rect(0f, 0f, Mathf.Approximately(width, graphPaneWidthHint) ? graphPaneWidth : width, height);
            if (Event.current.type == EventType.Repaint)
            {
                graphPaneWidth = area.width;
                graphPaneWidthHint = width;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                GraphEditor.Draw(area, this);
            graphSource = GraphEditor.SourceAsset;
            graphNode = GraphEditor.SelectedNodeId;
        }

        private void LocateGraphAction(string id)
        {
            EditorApplication.delayCall += () =>
            {
                if (!this) return;
                var skill = WorkbenchTrials.Selected<SkillDefinition>("Skill");
                var working = skill ? WorkbenchDocumentStore.Edit(skill) : null;
                if (working && working.Flow == GraphEditor.SourceAsset && working.EntryAction &&
                    (string.IsNullOrEmpty(id) || id == Actions[(int)working.EntryMove]))
                {
                    if (ResolvePoseDraft()) SelectResourceAction(working.EntryAction);
                }
                else if (!string.IsNullOrEmpty(id)) FocusAction(id, 0f);
                else if (working && working.Flow == GraphEditor.SourceAsset) FocusAction(Actions[(int)working.EntryMove], 0f);
                else SwitchPage(0);
                compactPage = 0;
                Repaint();
            };
        }

        private static bool AcceptShellDrop(UnityEngine.Object asset, int destination) =>
            destination == GraphPage && (asset is WorkbenchGraph || asset is SkillDefinition) ||
            destination == LevelPage && (asset is LevelLayout || asset is EnemyArchetype) ||
            destination == 0 && (asset is SlashDefinition || asset is WeaponActionSet) || destination == 1 && asset is WeaponActionSet;

        private void ApplyShellDrop(UnityEngine.Object asset, int destination)
        {
            if (asset is WorkbenchGraph graph) ShowGraph(graph);
            else if (asset is SkillDefinition skill) ShowSkill(skill);
            else if (asset is LevelLayout layout)
            {
                SwitchPage(LevelPage);
                GetLevelPanel().OpenLayout(layout);
            }
            else if (asset is EnemyArchetype enemy) OpenEnemyPalette(enemy);
            else if (asset is WeaponActionSet equipment)
            {
                AddBuiltInAsset(equipment, VisualSocket.RightHand, seconds, false);
                if (presentation.SwordEquipment == equipment)
                {
                    if (destination == 1) config = 7;
                    else compactPage = 0;
                    SwitchPage(destination);
                }
            }
            else if (asset is SlashDefinition definition && ResolvePoseDraft())
            {
                SelectResourceAction(definition);
                compactPage = 0;
                Repaint();
            }
        }

        private void ShowSkill(SkillDefinition skill)
        {
            EnsureDraft();
            var definition = skill ? WorkbenchDocumentStore.Edit(skill) : null;
            bool switchAction = definition && (resourceAction != definition.EntryAction || action != (int)definition.EntryMove);
            if (switchAction && !ResolvePoseDraft()) return;
            if (skill != WorkbenchTrials.Selected<SkillDefinition>("Skill")) RecordNavigation();
            WorkbenchTrials.SelectDocument("Skill", skill);
            var flow = definition ? definition.Flow : null;
            if (switchAction)
            {
                if (definition.EntryAction) SelectResourceAction(definition.EntryAction);
                else FocusAction(Actions[(int)definition.EntryMove], 0f);
            }
            if (!flow) { GraphEditor.Open(null); graphSource = null; graphNode = null; }
            ShowGraph(flow);
            showSkillSetup = true;
        }
    }
}
