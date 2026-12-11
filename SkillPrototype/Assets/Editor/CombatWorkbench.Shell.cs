using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int GraphPage = 3, LevelPage = 4, AssistantPage = 5, PetriPage = 6;
        private const float MinimumSplitWidth = 1080f;
        private static readonly string[] ShellPages = { "动作", "配置", "试验场", "节点图", "关卡", "AI 助手", "培养皿" };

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
        private Rect graphInputClip;
        private bool graphHasKeyboard;
        private float graphPaneWidth, graphPaneWidthHint;
        [SerializeField] private List<NavigationPoint> back = new List<NavigationPoint>();
        [SerializeField] private List<NavigationPoint> forward = new List<NavigationPoint>();
        private bool navigating;

        [Serializable] private struct NavigationPoint
        {
            public int Page, Action, Config, CompactPage, LibraryTab;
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

        private bool ShowGraphBesideAction => graphBesideAction && WorkspaceWidth >= MinimumSplitWidth;
        private bool ShowActionSidebars => !focusWorkspace && WorkspaceWidth >= (ShowGraphBesideAction ? 1520f : 720f);
        private bool CompactShell => WorkspaceWidth < 660f;
        private bool NarrowShell => WorkspaceWidth < 440f;
        private const float ShellExtraToolbarHeight = 0f;
        internal bool IsLevelPanelVisible => page == LevelPage;
        internal WorkbenchGraph ActiveGraph => GraphEditor.Asset;
        private bool GraphOwnsShortcuts => (page == GraphPage || ShowGraphBesideAction) && graphHasKeyboard;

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
            SwitchPage(GraphPage, remember: false);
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
            window.SwitchPage(LevelPage);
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

        internal void ShowAssistantPanel() => SwitchPage(AssistantPage);

        private void DisposeHostedPanels()
        {
            if (levelPanel) DestroyImmediate(levelPanel);
            if (assistantPanel) DestroyImmediate(assistantPanel);
            levelPanel = null;
            assistantPanel = null;
        }

        private void SwitchPage(int next, bool remember = true)
        {
            if (next == page) return;
            if (remember && !EditorApplication.isPlayingOrWillChangePlaymode) RecordNavigation();
            if (page == LevelPage && levelPanel) levelPanel.Deactivate();
            StopPlayback();
            page = next;
            shortWindowScroll = Vector2.zero;
            if (page == LevelPage) SceneView.RepaintAll();
            graphHasKeyboard = false;
            if (Event.current != null) GUI.FocusControl(null);
            Repaint();
        }

        private NavigationPoint CurrentNavigation() => new NavigationPoint
        {
            Page = page, Config = config, Action = action, Seconds = seconds, Object = selectedObjectId,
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
                if (last.Page == entry.Page && last.Action == entry.Action && last.Config == entry.Config &&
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
            DrawPoseInspector(pinHere ? pinnedJoint : -1);
            DrawGameplayTrackEditor();
            if (advanced) DrawAdvancedActionInspector();
            else DrawActionInspector();
        }

        private void SelectActionObject(string id)
        {
            pendingViewportObject = null;
            if (selectedObjectId == id) return;
            RecordNavigation();
            selectedObjectId = id;
            collisionExpanded = false;
            selectedItems.Clear();
            hasSelected = false;
            gameplaySelection = null;
        }

        private void SelectActionJoint(int joint)
        {
            if (editControl != joint || selectedObjectId != null || selectedItems.Count > 0) RecordNavigation();
            pendingViewportObject = null;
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
            compactPage = 4;
            focusWorkspace = false;
            SwitchPage(0);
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

        private void DrawShellToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || back.Count == 0))
                    if (GUILayout.Button(new GUIContent("‹", "返回上个编辑位置"), WorkbenchChrome.Button, GUILayout.Width(19f)))
                        Navigate(back, forward);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || forward.Count == 0))
                    if (GUILayout.Button(new GUIContent("›", "前往下个编辑位置"), WorkbenchChrome.Button, GUILayout.Width(19f)))
                        Navigate(forward, back);
                if (CompactShell)
                {
                    int next = WorkbenchChrome.Popup(page, ShellPages, GUILayout.MinWidth(70));
                    if (next != page) SwitchPage(next);
                    HandleShellDrop(GUILayoutUtility.GetLastRect(), page);
                }
                else
                    for (int i = 0; i < ShellPages.Length; i++)
                    {
                        Rect tab = GUILayoutUtility.GetRect(new GUIContent(ShellPages[i]), WorkbenchChrome.Tab);
                        if (GUI.Toggle(tab, page == i, ShellPages[i], WorkbenchChrome.Tab) && page != i)
                            SwitchPage(i);
                        HandleShellDrop(tab, i);
                    }
                GUILayout.FlexibleSpace();
                if (WorkspaceWidth >= 1260f && (page == LevelPage || page == GraphPage))
                    DrawLevelContext();
                if (WorkspaceWidth >= 410f && GUILayout.Button("资产管理", WorkbenchChrome.Secondary))
                    WorkbenchAssetManagerWindow.Open();
                DrawShellCommands();
            }
        }

        private void DrawLevelContext()
        {
            if (!levelPanel || !WorkbenchTrials.SelectedLevel) return;
            var element = levelPanel.CurrentElementLabel;
            var enemy = levelPanel.SelectedIssueEnemy;
            if (page == GraphPage && (!enemy || !graphSource ||
                (WorkbenchDocumentStore.Edit(enemy).Behavior != graphSource && WorkbenchDocumentStore.Edit(enemy).Logic != graphSource))) return;
            var title = WorkbenchTrials.SelectedLevel.name + (string.IsNullOrEmpty(element) ? "" : " › "+element);
            if (GUILayout.Button(new GUIContent(title,"返回此关卡与出生点"), WorkbenchChrome.Button,GUILayout.MaxWidth(200)))
                SwitchPage(LevelPage);
        }

        private void DrawShellCommands()
        {
            if ((page == 0 || page == GraphPage) && WorkspaceWidth >= MinimumSplitWidth &&
                GUILayout.Toggle(ShowGraphBesideAction && page == 0, "动作与图并排", WorkbenchChrome.Button) != (ShowGraphBesideAction && page == 0))
            {
                graphBesideAction = page == GraphPage || !graphBesideAction;
                compactPage = 0;
                SwitchPage(0);
                graphHasKeyboard = graphBesideAction;
            }
            if (WorkspaceWidth >= 360f) DrawUiScale();
            if (GUILayout.Button("更多", WorkbenchChrome.Button)) DrawShellMenu();
            bool compactSave = WorkspaceWidth < 320f;
            if (page == PetriPage)
            {
                using (new EditorGUI.DisabledScope(!petriLayout || EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button(new GUIContent(compactSave ? "保存" : "保存培养皿", "保存培养皿"), WorkbenchChrome.Primary))
                        AssetDatabase.SaveAssetIfDirty(petriLayout);
                return;
            }
            bool dirty = HasWorkspaceDraft;
            string saveLabel = compactSave ? "保存" : "保存到项目";
            if (dirty && WorkspaceWidth < 780f) saveLabel += " *";
            if (dirty && WorkspaceWidth >= 780f)
                GUILayout.Label("未保存", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button(new GUIContent(saveLabel, dirty ? "审核未保存的草稿并保存到项目" : "保存到项目"), WorkbenchChrome.Primary))
                    ReviewSave();
        }

        private void DrawShellMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("资产管理"), false, WorkbenchAssetManagerWindow.Open);
            menu.AddItem(new GUIContent("示例/三敌训练室 · 编辑远程哨兵"), false, OpenSentryExample);
            var baseline = new GUIContent("示例/三敌训练室 · 录制哨兵 5.5 米基准");
            if (EditorApplication.isPlayingOrWillChangePlaymode) menu.AddDisabledItem(baseline);
            else menu.AddItem(baseline, false, StartSentryBaseline);
            var collisionBaseline = new GUIContent("示例/三敌训练室 · 录制哨兵碰撞基准");
            if (EditorApplication.isPlayingOrWillChangePlaymode) menu.AddDisabledItem(collisionBaseline);
            else menu.AddItem(collisionBaseline, false, StartSentryCollisionTake);
            menu.AddItem(new GUIContent("关卡与环境"), false, () => SwitchPage(LevelPage));
            menu.AddItem(new GUIContent("试验场"), false, () => SwitchPage(2));
            if (WorkbenchTrials.SelectedLevel && !EditorApplication.isPlayingOrWillChangePlaymode)
                menu.AddItem(new GUIContent("使用草稿试玩已选关卡"), false, StartLevelTrial);
            menu.AddItem(new GUIContent("导入本机手感"), false, ImportLocal);
            menu.AddItem(new GUIContent("重读动作与表现"), false, Reload);
            AddDraftCommands(menu);
            menu.AddItem(new GUIContent("角色与挂点"), false, () => { compactPage = 3; libraryTab = 2; SwitchPage(0); });
            menu.AddItem(new GUIContent("装备与动作集"), false, () => { config = 7; SwitchPage(1); });
            menu.AddItem(new GUIContent("界面缩放/一键推荐"), false, () => SetUiScale(RecommendedScale()));
            menu.AddItem(new GUIContent("界面缩放/70%"), Mathf.Approximately(uiScale, .7f), () => SetUiScale(.7f));
            for (float amount = .75f; amount <= 2.5f; amount += .25f)
            {
                float scale = amount;
                menu.AddItem(new GUIContent($"界面缩放/{scale:P0}"), Mathf.Approximately(uiScale, scale), () => SetUiScale(scale));
            }
            menu.AddItem(new GUIContent("恢复布局"), false, () =>
            {
                focusWorkspace = false;
                graphBesideAction = false;
                leftWidth = 188f;
                rightWidth = 250f;
                timelineHeight = 240f;
            });
            menu.AddItem(new GUIContent("专注模式"), focusWorkspace, () => focusWorkspace = !focusWorkspace);
            menu.ShowAsContext();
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

        private void AddDraftCommands(GenericMenu menu)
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
                if (dirty) menu.AddItem(new GUIContent("重新打开草稿/" + AssetDatabase.GetAssetPath(dirty)), false, () => OpenReference(dirty));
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
                if (graphSource && !NarrowShell && GUILayout.Button("查看引用", WorkbenchChrome.Button)) FindUsage(graphSource);
                if (!NarrowShell && FindGraphWindow(graph) is ActionGameplayEvent window &&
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
                    float scrollHeight = Mathf.Min(250f, WorkspaceHeight * .38f);
                    setupHeight += scrollHeight;
                    using var scroll = new EditorGUILayout.ScrollViewScope(skillSetupScroll, GUILayout.Height(scrollHeight));
                    skillSetupScroll = scroll.scrollPosition;
                    DrawSkillSetup();
                }
            }
            float timelineReserve = ShowGraphTimeline ? GraphTimelineHeight + 88f + ExtraTimelineToolbarHeight(WorkspaceWidth) : 0f;
            DrawGraphPanel(setupHeight + timelineReserve);
            if (ShowGraphTimeline)
            {
                drawingGraphTimeline = true;
                try { DrawTimeline(); }
                finally { drawingGraphTimeline = false; }
            }
        }

        private float GraphTimelineHeight => Mathf.Clamp(WorkspaceHeight * .23f, 110f, timelineHeight);

        private void DrawGraphPanel(float reservedHeight = 0f, float paneWidth = 0f)
        {
            float height = Mathf.Max(240f, WorkspaceHeight - 55f - ShellExtraToolbarHeight - reservedHeight);
            float width = paneWidth > 0f ? paneWidth : WorkspaceWidth - (WorkspaceHeight < 440f ? 16f : 0f);
            Rect area = GUILayoutUtility.GetRect(100f, height, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Layout)
                area = new Rect(0f, 0f, Mathf.Approximately(width, graphPaneWidthHint) ? graphPaneWidth : width, height);
            if (Event.current.type == EventType.Repaint)
            {
                var min = GUIUtility.GUIToScreenPoint(area.min);
                graphInputClip = new Rect(min, GUIUtility.GUIToScreenPoint(area.max) - min);
                graphPaneWidth = area.width;
                graphPaneWidthHint = width;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                GraphEditor.Draw(area, page == GraphPage && WorkspaceHeight >= 585f && !showSkillSetup ? this : null);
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

        private void HandleShellDrop(Rect tab, int destination)
        {
            var e = Event.current;
            if (destination != GraphPage && destination != LevelPage && destination != 0 && destination != 1) return;
            if ((e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !tab.Contains(e.mousePosition)) return;
            var assets = DragAndDrop.objectReferences;
            var asset = assets.Length == 1 && WorkbenchAssetCatalog.IsUsable(assets[0]) ? assets[0] : null;
            bool accepted = destination == GraphPage && (asset is WorkbenchGraph || asset is SkillDefinition) ||
                destination == LevelPage && (asset is LevelLayout || asset is EnemyArchetype) ||
                destination == 0 && (asset is SlashDefinition || asset is WeaponActionSet) || destination == 1 && asset is WeaponActionSet;
            if (!accepted)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                status = WorkbenchAssetManagerWindow.IsExternalDrop() ? "请先在资产管理器中手动入库。" :
                    destination == GraphPage ? "状态图标签接受图或技能。" :
                    destination == LevelPage ? "关卡标签接受关卡布局或敌人原型。" :
                    destination == 1 ? "配置标签接受武器动作集。" : "动作标签接受动作定义或武器动作集。";
                e.Use();
                Repaint();
                return;
            }
            DragAndDrop.visualMode = DragAndDropVisualMode.Link;
            status = "放置以打开或应用 " + asset.name;
            Repaint();
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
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
            e.Use();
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
