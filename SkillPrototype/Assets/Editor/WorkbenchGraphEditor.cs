using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Experimental.GraphView;
using UnityEngine.UIElements;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed class WorkbenchGraphEditor
    {
        private static readonly string[] KindLabels = { "技能流", "行为树", "逻辑状态机", "动画状态机" };
        private static readonly string[] Tasks = { "Idle", "Approach", "Attack", "Guard", "Patrol", "Retreat" };
        private static readonly string[] SlimeConditions =
            { "Detected", "NotDetected", "InAttackRange", "OutOfAttackRange", "IsHopper", "IsSpitter", "TooClose" };
        private static readonly string[] SlimeStates = { "Idle", "Approach", "Telegraph", "Lunge", "Recover", "Stagger", "Dead", "Guard", "Patrol", "Retreat" };
        private static readonly string[] AnimationSources = { "Locomotion", "CurrentAction", "ProjectAction", "AnimationClip" };
        private const float NodeWidth = 160f;
        private const float NodeHeight = 54f;
        private static readonly int CanvasControl = "BladeLabGraphCanvas".GetHashCode();

        internal WorkbenchGraph SourceAsset { get; private set; }
        internal WorkbenchGraph Asset { get; private set; }
        internal string SelectedNodeId { get; private set; }
        private WorkbenchGraphKind kind;
        private Vector2 pan, inspectorScroll, canvasSize;
        private float zoom = 1f;
        private bool panning, dragging, showInspector = true;
        internal Action<WorkbenchGraph, string> SelectionChanging;
        internal Action<string> LocateAction;
        private readonly HashSet<string> selection = new HashSet<string>();
        private bool boxSelecting, portDragging, pendingInput;
        private Vector2 boxStart, boxEnd;
        private string search = "", pinnedNode;
        private string invalidNode, activeTraceNode;
        private readonly HashSet<string> tracedNodes = new HashSet<string>();
        private readonly HashSet<(string From, string To)> tracedEdges = new HashSet<(string, string)>();
        private static readonly Color TraceColor = new Color(.77f, .58f, .27f);
        private static readonly Color ActiveTraceColor = new Color(.99f, .77f, .36f);
        private static WorkbenchGraphKind clipboardKind;
        private static WorkbenchGraphNode[] copiedNodes;
        private static WorkbenchGraphEdge[] copiedEdges;
        private static SkillDataLink[] copiedLinks;
        private static SkillDataProjection[] copiedProjections;
        private GraphCanvas retainedCanvas;
        private Vector2 guiScreenOrigin;
        private bool canvasPlaced;
        private int dragUndoGroup;
        private string pendingFrom;
        private WorkbenchGraphCondition pendingCondition;

        internal void Open(WorkbenchGraph graph)
        {
            if (SourceAsset == graph && Asset) return;
            SelectionChanging?.Invoke(SourceAsset, SelectedNodeId);
            if (retainedCanvas != null) retainedCanvas.Dirty = true;
            SourceAsset = WorkbenchDocumentStore.Source(graph);
            Asset = SourceAsset ? WorkbenchDocumentStore.Edit(SourceAsset) : null;
            if (graph) kind = graph.Kind;
            SelectedNodeId = null;
            selection.Clear();
            pinnedNode = null;
            search = "";
            pendingFrom = null;
            pan = new Vector2(24f, 30f);
            zoom = 1f;
            inspectorScroll = default;
        }

        internal void SelectNode(string id)
        {
            SetSelection(id == null ? Array.Empty<string>() : new[] { id }, id);
            var selected = Asset ? Asset.FindNode(SelectedNodeId) : null;
            if (selected == null) return;
            retainedCanvas?.Locate(selected.Id);
            showInspector = true;
            var bounds = Bounds(selected);
            if (canvasSize.x > 10f && canvasSize.y > 10f &&
                !new Rect(Vector2.zero, canvasSize).Overlaps(bounds))
                pan += canvasSize * .5f - bounds.center;
        }

        private void SetSelection(IEnumerable<string> ids, string primary)
        {
            if (Asset && Asset.FindNode(primary) == null) primary = null;
            if (SelectedNodeId != primary) SelectionChanging?.Invoke(SourceAsset, SelectedNodeId);
            selection.Clear();
            selection.UnionWith(ids);
            SelectedNodeId = primary;
        }

        internal void Draw() => Draw(GUILayoutUtility.GetRect(200f, 520f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)));

        internal void Draw(Rect area, EditorWindow retainedHost = null)
        {
            GUILayout.BeginArea(area);
            DrawToolbar(area.width);
            if (Asset)
            {
                if (Event.current.type == EventType.Repaint) ReadTrace();
                float availableHeight = Mathf.Max(100f, area.height - (area.width < 650f ? 62f : 41f));
                if (area.width >= 760f)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        DrawCanvas(GUILayoutUtility.GetRect(220f, availableHeight, GUILayout.ExpandWidth(true)), retainedHost);
                        DrawInspector(255f, availableHeight);
                    }
                }
                else
                {
                    float inspectorHeight = showInspector && (SelectedNodeId != null || pinnedNode != null)
                        ? Mathf.Clamp(availableHeight * .39f, 98f, 205f) : 0f;
                    DrawCanvas(GUILayoutUtility.GetRect(160f, Mathf.Max(75f, availableHeight - inspectorHeight), GUILayout.ExpandWidth(true)), retainedHost);
                    if (inspectorHeight > 0f) DrawInspector(area.width, inspectorHeight);
                }
            }
            else EditorGUILayout.HelpBox("选择项目中的图资产，或打开一个可以试招的示例。", MessageType.Info);
            GUILayout.EndArea();
        }

        private void ReadTrace()
        {
            tracedNodes.Clear();
            tracedEdges.Clear();
            activeTraceNode = null;
            foreach (string id in WorkbenchTrials.TracePath(SourceAsset) ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id)) continue;
                tracedNodes.Add(id);
                if (activeTraceNode != null) tracedEdges.Add((activeTraceNode, id));
                activeTraceNode = id;
            }
        }

        private void DrawToolbar(float width)
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                var chosen = (WorkbenchGraphKind)WorkbenchChrome.Popup((int)kind, KindLabels, GUILayout.Width(96f));
                if (chosen != kind)
                {
                    Open(null);
                    kind = chosen;
                }

                var source = (WorkbenchGraph)EditorGUILayout.ObjectField(SourceAsset, typeof(WorkbenchGraph), false);
                if (source != SourceAsset) Open(source);
                if (GUILayout.Button("示例", WorkbenchChrome.Compact, GUILayout.Width(40f))) Open(WorkbenchGraphExamples.Ensure(kind));
                if (GUILayout.Button("新建", WorkbenchChrome.Compact, GUILayout.Width(40f))) CreateAsset();
                if (width >= 650f) DrawEditingButtons();
            }
            if (width < 650f)
                using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar)) DrawEditingButtons();

            invalidNode = null;
            if (Asset && !Asset.Validate(out string error, out invalidNode))
            {
                string shortError = error.Length > 36 && width < 650f ? error.Substring(0, 36) + "…" : error;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(shortError, error), EditorStyles.miniLabel);
                    if (invalidNode != null && GUILayout.Button("定位", WorkbenchChrome.Small, GUILayout.Width(42f)))
                    {
                        pinnedNode = null;
                        SelectNode(invalidNode);
                    }
                }
            }
            else if (Asset) EditorGUILayout.LabelField("结构有效", EditorStyles.miniLabel);
        }

        private void DrawEditingButtons()
        {
            using (new EditorGUI.DisabledScope(!Asset))
            {
                if (GUILayout.Button("添加节点", WorkbenchChrome.Compact, GUILayout.Width(65f)))
                    AddNodeMenu(retainedCanvas != null && retainedCanvas.visible
                        ? retainedCanvas.CenterPosition() : (new Vector2(48f, 54f) - pan) / zoom).ShowAsContext();
                if (GUILayout.Button("适合窗口", WorkbenchChrome.Compact, GUILayout.Width(65f)))
                {
                    if (retainedCanvas != null && retainedCanvas.visible) retainedCanvas.FrameAll();
                    else FrameAll();
                }
                if (GUILayout.Button("参数", WorkbenchChrome.Compact, GUILayout.Width(38f))) showInspector = !showInspector;
                search = WorkbenchChrome.Search(search, "查找节点", "workbench-graph-search", GUILayout.MinWidth(45f), GUILayout.MaxWidth(105f));
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(search)))
                    if (GUILayout.Button("查找", WorkbenchChrome.Compact, GUILayout.Width(38f))) FindNext();
            }
        }

        private void CreateAsset()
        {
            string path = EditorUtility.SaveFilePanelInProject("新建图资产", KindLabels[(int)kind], "asset", "选择图资产路径。");
            if (string.IsNullOrEmpty(path)) return;
            var graph = WorkbenchGraphExamples.Create(kind);
            AssetDatabase.CreateAsset(graph, path);
            AssetDatabase.SaveAssets();
            Open(graph);
        }

        internal void BeginCanvasFrame()
        {
            canvasPlaced = false;
            guiScreenOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
        }

        internal void EndCanvasFrame()
        {
            if (!canvasPlaced && retainedCanvas != null) retainedCanvas.visible = false;
        }

        private void DrawCanvas(Rect canvas, EditorWindow retainedHost)
        {
            if (retainedHost)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    var min = GUIUtility.GUIToScreenPoint(canvas.min) - guiScreenOrigin;
                    var max = GUIUtility.GUIToScreenPoint(canvas.max) - guiScreenOrigin;
                    if (retainedCanvas == null)
                    {
                        retainedCanvas = new GraphCanvas(this, retainedHost);
                        var container = retainedHost.rootVisualElement;
                        container.schedule.Execute(() =>
                        {
                            if (retainedHost && retainedCanvas.parent == null) container.Add(retainedCanvas);
                        });
                    }
                    retainedCanvas.Place(new Rect(min, max - min), GUI.enabled);
                    canvasPlaced = true;
                }
                return;
            }
            int control = GUIUtility.GetControlID(CanvasControl, FocusType.Keyboard, canvas);
            Event evt = Event.current;
            if (evt.type == EventType.Repaint) canvasSize = canvas.size;
            Vector2 mouse = evt.mousePosition - canvas.position;
            GUI.BeginClip(canvas);
            if (evt.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(Vector2.zero, canvas.size), new Color(.12f, .13f, .15f));
                DrawGrid(canvas.size);
                Handles.BeginGUI();
                foreach (var edge in Asset.Edges)
                {
                    if (edge == null) continue;
                    var from = Asset.FindNode(edge.From);
                    var to = Asset.FindNode(edge.To);
                    if (from == null || to == null) continue;
                    DrawLine(OutputPoint(from, edge.Condition), InputPoint(to),
                        tracedEdges.Contains((edge.From, edge.To)) ? ActiveTraceColor :
                        edge.From == SelectedNodeId ? new Color(.46f, .77f, 1f) : new Color(.39f, .53f, .69f));
                }
                if (Asset.DataLinks != null)
                    foreach (var edge in Asset.DataLinks)
                    {
                        if (edge == null) continue;
                        var from = Asset.FindNode(edge.From);
                        var to = Asset.FindNode(edge.To);
                        if (from != null && to != null)
                            DrawLine(DataPort(from, true), DataPort(to, false), new Color(.49f, .78f, .53f));
                    }
                var pending = Asset.FindNode(pendingFrom);
                if (pending != null)
                    if (pendingInput) DrawLine(mouse, InputPoint(pending), new Color(.96f, .75f, .34f));
                    else DrawLine(OutputPoint(pending, pendingCondition), mouse, new Color(.96f, .75f, .34f));
                Handles.EndGUI();
                foreach (var node in Asset.Nodes)
                    if (node != null) DrawNode(node);
                if (boxSelecting) EditorGUI.DrawRect(SelectionBox(), new Color(.38f, .64f, .94f, .24f));
            }
            GUI.EndClip();
            if (GUI.enabled) HandleInput(canvas, mouse, control, evt);
            if (NeedsRepaint(evt, canvas)) EditorWindow.focusedWindow?.Repaint();
        }

        private bool NeedsRepaint(Event evt, Rect canvas) =>
            pendingFrom != null && evt.type == EventType.MouseMove && canvas.Contains(evt.mousePosition) ||
            evt.type == EventType.Used;

        private void DrawGrid(Vector2 size)
        {
            float step = 32f * zoom;
            Color line = new Color(.24f, .26f, .3f);
            for (float x = Mathf.Repeat(pan.x, step); x < size.x; x += step)
                EditorGUI.DrawRect(new Rect(x, 0f, 1f, size.y), line);
            for (float y = Mathf.Repeat(pan.y, step); y < size.y; y += step)
                EditorGUI.DrawRect(new Rect(0f, y, size.x, 1f), line);
        }

        private void DrawNode(WorkbenchGraphNode node)
        {
            Rect bounds = Bounds(node);
            bool selected = selection.Contains(node.Id);
            EditorGUI.DrawRect(bounds, node.Id == invalidNode ? new Color(.92f, .42f, .32f) :
                node.Id == activeTraceNode ? ActiveTraceColor : selected ? new Color(.31f, .59f, .86f) :
                tracedNodes.Contains(node.Id) ? TraceColor : new Color(.28f, .31f, .36f));
            EditorGUI.DrawRect(new Rect(bounds.x + 1f, bounds.y + 1f, bounds.width - 2f, bounds.height - 2f),
                new Color(.18f, .21f, .25f));
            if (zoom >= .57f)
            {
                GUI.Label(new Rect(bounds.x + 8f, bounds.y + 2f, bounds.width - 12f, 19f),
                    node.Id == Asset.EntryNode ? "▶ " + Label(node) : Label(node), EditorStyles.boldLabel);
                GUI.Label(new Rect(bounds.x + 8f, bounds.y + 20f, bounds.width - 24f, 18f),
                    string.IsNullOrEmpty(node.Key) ? NodeLabel(node.Kind) : node.Key, EditorStyles.miniLabel);
                if (node.Kind == WorkbenchGraphNodeKind.SkillCondition && zoom >= .8f)
                {
                    GUI.Label(new Rect(bounds.xMax - 24f, bounds.y + 4f * zoom, 23f, 16f), "是", EditorStyles.miniLabel);
                    GUI.Label(new Rect(bounds.xMax - 24f, bounds.y + 25f * zoom, 23f, 16f), "否", EditorStyles.miniLabel);
                }
            }

            if (node.Kind != WorkbenchGraphNodeKind.Entry) DrawPort(InputPoint(node), pendingInput && pendingFrom == node.Id);
            if (!Asset.AllowsOutput(node.Kind)) return;
            DrawPort(OutputPoint(node, DefaultOutput(node)), pendingFrom == node.Id && pendingCondition != WorkbenchGraphCondition.False);
            if (node.Kind == WorkbenchGraphNodeKind.SkillCondition)
                DrawPort(OutputPoint(node, WorkbenchGraphCondition.False), pendingFrom == node.Id && pendingCondition == WorkbenchGraphCondition.False);
        }

        private static void DrawPort(Vector2 point, bool active) => EditorGUI.DrawRect(
            new Rect(point.x - 4f, point.y - 4f, 8f, 8f), active ? new Color(.96f, .75f, .34f) : new Color(.61f, .76f, .9f));

        private static void DrawLine(Vector2 from, Vector2 to, Color tint)
        {
            float bend = Mathf.Max(35f, Mathf.Abs(to.x - from.x) * .42f);
            Handles.DrawBezier(from, to, from + Vector2.right * bend, to - Vector2.right * bend, tint, null, 2f);
        }

        private void HandleInput(Rect canvas, Vector2 mouse, int control, Event evt)
        {
            bool inside = canvas.Contains(evt.mousePosition);
            if (evt.type == EventType.ScrollWheel && inside)
            {
                Vector2 point = (mouse - pan) / zoom;
                zoom = Mathf.Clamp(zoom * Mathf.Pow(1.1f, -evt.delta.y), .38f, 2.35f);
                pan = mouse - point * zoom;
                evt.Use();
            }
            else if (evt.type == EventType.ContextClick && inside)
            {
                var hit = HitNode(mouse);
                if (hit == null) AddNodeMenu((mouse - pan) / zoom).ShowAsContext();
                else NodeMenu(hit).ShowAsContext();
                evt.Use();
            }
            else if (evt.type == EventType.MouseDown && inside && evt.button != 1)
            {
                GUIUtility.keyboardControl = control;
                GUIUtility.hotControl = control;
                var hit = HitNode(mouse);
                if (evt.button == 2 || evt.alt)
                    panning = true;
                else if (pendingFrom != null)
                {
                    FinishConnection(mouse, false);
                    pendingFrom = null;
                }
                else if (TryPort(mouse, out var output, out var condition))
                {
                    pendingFrom = output.Id;
                    pendingCondition = condition;
                    pendingInput = false;
                    SelectNode(output.Id);
                }
                else if (hit != null && hit.Kind != WorkbenchGraphNodeKind.Entry &&
                         (InputPoint(hit) - mouse).sqrMagnitude <= 100f)
                {
                    pendingFrom = hit.Id;
                    pendingInput = true;
                    SelectNode(hit.Id);
                }
                else if (hit == null)
                {
                    if (!(evt.control || evt.command) && !evt.shift) SetSelection(Array.Empty<string>(), null);
                    boxStart = boxEnd = mouse;
                    boxSelecting = true;
                }
                else
                {
                    if (evt.control || evt.command || evt.shift)
                    {
                        var ids = selection.ToList();
                        if (!ids.Remove(hit.Id)) ids.Add(hit.Id);
                        SetSelection(ids, ids.LastOrDefault());
                    }
                    else if (!selection.Contains(hit.Id)) SelectNode(hit.Id);
                    dragging = selection.Contains(hit.Id);
                    if (dragging)
                    {
                        Undo.IncrementCurrentGroup();
                        dragUndoGroup = Undo.GetCurrentGroup();
                        Undo.SetCurrentGroupName("移动图节点");
                    }
                }
                evt.Use();
            }
            else if (evt.type == EventType.MouseDrag && GUIUtility.hotControl == control)
            {
                if (panning) pan += evt.delta;
                else if (pendingFrom != null) portDragging = true;
                else if (boxSelecting) boxEnd = mouse;
                else if (dragging)
                {
                    Undo.RecordObject(Asset, "移动图节点");
                    foreach (var selected in Asset.Nodes)
                        if (selected != null && selection.Contains(selected.Id)) selected.Position += evt.delta / zoom;
                    EditorUtility.SetDirty(Asset);
                }
                evt.Use();
            }
            else if (evt.type == EventType.MouseUp && GUIUtility.hotControl == control)
            {
                if (portDragging)
                {
                    if (inside) FinishConnection(mouse, true);
                    pendingFrom = null;
                }
                if (boxSelecting)
                {
                    Rect box = SelectionBox();
                    var ids = selection.Concat(Asset.Nodes.Where(node => node != null && box.Overlaps(Bounds(node)))
                        .Select(node => node.Id)).Distinct().ToArray();
                    SetSelection(ids, ids.LastOrDefault());
                }
                if (dragging) Undo.CollapseUndoOperations(dragUndoGroup);
                if (dragging) WorkbenchDocumentStore.Notify();
                panning = dragging = boxSelecting = portDragging = false;
                GUIUtility.hotControl = 0;
                evt.Use();
            }
            else if (evt.type == EventType.KeyDown && GUIUtility.keyboardControl == control)
            {
                if (evt.keyCode == KeyCode.Escape) { pendingFrom = null; evt.Use(); }
                else if ((evt.keyCode == KeyCode.Delete || evt.keyCode == KeyCode.Backspace) && selection.Count > 0)
                {
                    Delete(selection.ToArray());
                    evt.Use();
                }
            }
            else if (evt.type is EventType.ValidateCommand or EventType.ExecuteCommand &&
                     GUIUtility.keyboardControl == control &&
                     (evt.commandName == "Copy" && selection.Count > 0 ||
                      evt.commandName == "Paste" && copiedNodes != null && clipboardKind == Asset.Kind))
            {
                if (evt.type == EventType.ExecuteCommand)
                {
                    if (evt.commandName == "Copy") CopySelection();
                    else PasteSelection();
                }
                evt.Use();
            }
        }

        private Rect SelectionBox() => Rect.MinMaxRect(Mathf.Min(boxStart.x, boxEnd.x), Mathf.Min(boxStart.y, boxEnd.y),
            Mathf.Max(boxStart.x, boxEnd.x), Mathf.Max(boxStart.y, boxEnd.y));

        private void FinishConnection(Vector2 mouse, bool createOnEmpty)
        {
            var origin = Asset.FindNode(pendingFrom);
            var hit = HitNode(mouse);
            if (origin == null) return;
            if (pendingInput && TryPort(mouse, out var source, out var condition))
                Change("连接图节点", () => Connect(source, origin, condition));
            else if (!pendingInput && hit != null && hit.Kind != WorkbenchGraphNodeKind.Entry)
                Change("连接图节点", () => Connect(origin, hit, pendingCondition));
            else if (createOnEmpty && hit == null)
            {
                var outputCondition = pendingCondition;
                bool input = pendingInput;
                AddNodeMenu((mouse - pan) / zoom, origin, input, outputCondition).ShowAsContext();
            }
        }

        private bool TryPort(Vector2 mouse, out WorkbenchGraphNode node, out WorkbenchGraphCondition condition)
        {
            foreach (var item in Asset.Nodes)
            {
                if (item == null || !Asset.AllowsOutput(item.Kind)) continue;
                condition = DefaultOutput(item);
                if ((OutputPoint(item, condition) - mouse).sqrMagnitude <= 100f) { node = item; return true; }
                condition = WorkbenchGraphCondition.False;
                if (item.Kind == WorkbenchGraphNodeKind.SkillCondition &&
                    (OutputPoint(item, condition) - mouse).sqrMagnitude <= 100f) { node = item; return true; }
            }
            node = null;
            condition = default;
            return false;
        }

        private void Connect(WorkbenchGraphNode source, WorkbenchGraphNode target, WorkbenchGraphCondition condition)
        {
            if (source.Id == target.Id && Asset.Kind != WorkbenchGraphKind.LogicStateMachine ||
                Asset.Edges.Any(edge => edge != null && edge.From == source.Id && edge.To == target.Id && edge.Condition == condition))
                return;
            if (Asset.Kind == WorkbenchGraphKind.SkillFlow)
                Asset.Edges.RemoveAll(edge => edge != null && edge.From == source.Id && edge.Condition == condition);
            else if (Asset.Kind == WorkbenchGraphKind.BehaviorTree)
                Asset.Edges.RemoveAll(edge => edge != null && edge.To == target.Id);
            int order = Asset.Outgoing(source.Id).Select(edge => edge.Priority).DefaultIfEmpty(-1).Max();
            Asset.Edges.Add(new WorkbenchGraphEdge { From = source.Id, To = target.Id,
                Condition = condition, Priority = order < int.MaxValue ? order + 1 : order,
                BlendSeconds = Asset.Kind == WorkbenchGraphKind.AnimationStateMachine ? .12f : 0f });
        }

        private WorkbenchGraphNode HitNode(Vector2 mouse) => Asset.Nodes.LastOrDefault(node => node != null &&
            (Bounds(node).Contains(mouse) || (InputPoint(node) - mouse).sqrMagnitude <= 100f));

        private Rect Bounds(WorkbenchGraphNode node) => new Rect(pan + node.Position * zoom, new Vector2(NodeWidth, NodeHeight) * zoom);
        private Vector2 InputPoint(WorkbenchGraphNode node) => pan + (node.Position + new Vector2(0f, 27f)) * zoom;
        private Vector2 DataPort(WorkbenchGraphNode node, bool output) =>
            pan + (node.Position + new Vector2(output ? NodeWidth : 0f, NodeHeight - 6f)) * zoom;
        private Vector2 OutputPoint(WorkbenchGraphNode node, WorkbenchGraphCondition condition) =>
            pan + (node.Position + new Vector2(NodeWidth, node.Kind != WorkbenchGraphNodeKind.SkillCondition ? 27f :
                condition == WorkbenchGraphCondition.True ? 14f : 38f)) * zoom;
        private static WorkbenchGraphCondition DefaultOutput(WorkbenchGraphNode node) => node.Kind == WorkbenchGraphNodeKind.SkillCondition
            ? WorkbenchGraphCondition.True : WorkbenchGraphCondition.Always;

        private void FrameAll()
        {
            var nodes = Asset.Nodes.Where(node => node != null).ToArray();
            if (nodes.Length == 0) return;
            Vector2 min = new Vector2(nodes.Min(node => node.Position.x), nodes.Min(node => node.Position.y));
            Vector2 max = new Vector2(nodes.Max(node => node.Position.x) + NodeWidth, nodes.Max(node => node.Position.y) + NodeHeight);
            Vector2 span = max - min;
            zoom = Mathf.Clamp(Mathf.Min((canvasSize.x - 36f) / span.x, (canvasSize.y - 36f) / span.y), .38f, 1.35f);
            pan = new Vector2(18f, 18f) - zoom * min;
        }

        private void DrawInspector(float width, float height)
        {
            using (new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel, GUILayout.Width(width), GUILayout.Height(height)))
            {
                inspectorScroll = EditorGUILayout.BeginScrollView(inspectorScroll, GUILayout.Height(Mathf.Max(65f, height - 7f)));
                var selected = Asset.FindNode(pinnedNode) ?? Asset.FindNode(SelectedNodeId);
                if (selected == null)
                    EditorGUILayout.HelpBox("选择节点查看参数。中键拖动平移，滚轮缩放，拖动空白框选，拖动端口建立连线。", MessageType.None);
                else
                {
                    bool pin = GUILayout.Toggle(pinnedNode == selected.Id, "固定参数", WorkbenchChrome.Small);
                    pinnedNode = pin ? selected.Id : null;
                    DrawNodeFields(selected);
                }
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawNodeFields(WorkbenchGraphNode node)
        {
            EditorGUI.BeginChangeCheck();
            string title = EditorGUILayout.TextField("标题", node.Title ?? "", WorkbenchChrome.Field);
            string key = node.Key ?? "";
            float value = node.Value;
            var action = node.Action;
            var clip = node.Clip;
            switch (node.Kind)
            {
                case WorkbenchGraphNodeKind.SkillAction:
                case WorkbenchGraphNodeKind.SkillCondition:
                    key = EditorGUILayout.TextField("技能规则 ID", key, WorkbenchChrome.Field);
                    if (node.Kind == WorkbenchGraphNodeKind.SkillAction && string.IsNullOrEmpty(key))
                        action = (SwordMove)WorkbenchChrome.EnumPopup("项目动作", action);
                    break;
                case WorkbenchGraphNodeKind.Wait:
                    key = EditorGUILayout.TextField("等待事件 ID", key, WorkbenchChrome.Field);
                    value = EditorGUILayout.FloatField(string.IsNullOrEmpty(key) ? "等待（秒）" : "超时（秒）", value, WorkbenchChrome.Number);
                    break;
                case WorkbenchGraphNodeKind.Task:
                    key = KeyPopup("任务", key, Tasks);
                    value = EditorGUILayout.FloatField("时长（0 用配置）", value, WorkbenchChrome.Number);
                    break;
                case WorkbenchGraphNodeKind.Condition:
                    key = KeyPopup("条件", key, SlimeConditions);
                    break;
                case WorkbenchGraphNodeKind.State:
                    key = KeyPopup("史莱姆状态", key, SlimeStates);
                    value = EditorGUILayout.FloatField("时长（0 用配置）", value, WorkbenchChrome.Number);
                    break;
                case WorkbenchGraphNodeKind.AnimationState:
                    key = KeyPopup("动作来源", key, AnimationSources);
                    if (key == "AnimationClip")
                        clip = (AnimationClip)EditorGUILayout.ObjectField("片段", clip, typeof(AnimationClip), false);
                    else clip = null;
                    if (key == "ProjectAction") action = (SwordMove)WorkbenchChrome.EnumPopup("项目动作", action);
                    value = EditorGUILayout.FloatField("速度（0 用 1×）", value, WorkbenchChrome.Number);
                    break;
            }
            if (EditorGUI.EndChangeCheck())
                Change("编辑图节点", () => { node.Title = title; node.Key = key; node.Value = Mathf.Max(0f, value); node.Action = action; node.Clip = clip; });

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(node.Id == Asset.EntryNode ||
                    Asset.Kind == WorkbenchGraphKind.SkillFlow && node.Kind != WorkbenchGraphNodeKind.Entry))
                    if (GUILayout.Button("设为入口", WorkbenchChrome.Standard)) Change("设置图入口", () => Asset.EntryNode = node.Id);
                if (GUILayout.Button("删除节点", WorkbenchChrome.Standard)) { Delete(node.Id); return; }
            }
            if ((node.Kind == WorkbenchGraphNodeKind.SkillAction && string.IsNullOrEmpty(node.Key) ||
                 node.Kind == WorkbenchGraphNodeKind.AnimationState && node.Key == "ProjectAction") &&
                LocateAction != null && GUILayout.Button("定位项目动作", WorkbenchChrome.Standard))
                LocateAction(node.Action.ToString());
            foreach (var edge in Asset.Outgoing(node.Id).ToArray()) DrawEdge(node, edge);
            if (Asset.Kind == WorkbenchGraphKind.SkillFlow) WorkbenchDataLinkGUI.Draw(Asset, node.Id);
        }

        private void DrawEdge(WorkbenchGraphNode node, WorkbenchGraphEdge edge)
        {
            using (new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var target = Asset.FindNode(edge.To);
                    if (GUILayout.Button("→ " + (target == null ? edge.To : Label(target)), WorkbenchChrome.Small))
                        SelectNode(edge.To);
                    if (GUILayout.Button("移除", WorkbenchChrome.Small, GUILayout.Width(44f)))
                    {
                        Change("删除图连线", () => Asset.Edges.Remove(edge));
                        return;
                    }
                }
                var conditions = ((WorkbenchGraphCondition[])Enum.GetValues(typeof(WorkbenchGraphCondition)))
                    .Where(condition => Asset.AllowsCondition(node.Kind, condition)).ToArray();
                if (conditions.Length == 0) return;
                int current = Mathf.Max(0, Array.IndexOf(conditions, edge.Condition));
                EditorGUI.BeginChangeCheck();
                int index = WorkbenchChrome.Popup("条件", current, conditions.Select(ConditionLabel).ToArray());
                int priority = EditorGUILayout.IntField("优先顺序", edge.Priority, WorkbenchChrome.Number);
                bool interrupt = edge.Interrupt;
                if (Asset.Kind is WorkbenchGraphKind.LogicStateMachine or WorkbenchGraphKind.AnimationStateMachine)
                    interrupt = EditorGUILayout.Toggle("中断", interrupt);
                float threshold = edge.Threshold;
                float blend = edge.BlendSeconds;
                if (conditions[index] is WorkbenchGraphCondition.Elapsed or WorkbenchGraphCondition.Moving or WorkbenchGraphCondition.Stationary)
                    threshold = EditorGUILayout.FloatField("阈值", threshold, WorkbenchChrome.Number);
                if (Asset.Kind == WorkbenchGraphKind.AnimationStateMachine)
                    blend = EditorGUILayout.FloatField("混合（秒）", blend, WorkbenchChrome.Number);
                if (EditorGUI.EndChangeCheck())
                    Change("编辑图连线", () =>
                    {
                        edge.Condition = conditions[index];
                        edge.Priority = priority;
                        edge.Interrupt = interrupt;
                        edge.Threshold = Mathf.Max(0f, threshold);
                        edge.BlendSeconds = Mathf.Max(0f, blend);
                    });
            }
        }

        private static string KeyPopup(string label, string value, string[] choices)
        {
            int current = Array.IndexOf(choices, value);
            int next = WorkbenchChrome.Popup(label, current, choices);
            return next >= 0 ? choices[next] : value;
        }

        private WorkbenchMenu AddNodeMenu(Vector2 position, WorkbenchGraphNode origin = null,
            bool input = false, WorkbenchGraphCondition condition = WorkbenchGraphCondition.Always)
        {
            var menu = new WorkbenchMenu();
            foreach (WorkbenchGraphNodeKind type in Enum.GetValues(typeof(WorkbenchGraphNodeKind)))
            {
                if (!Asset.AllowsNode(type) || type == WorkbenchGraphNodeKind.Entry && Asset.Nodes.Any(node => node != null && node.Kind == type)) continue;
                if (origin != null && (input ? !Asset.AllowsOutput(type) : type == WorkbenchGraphNodeKind.Entry)) continue;
                var graph = Asset;
                menu.AddItem(new GUIContent(NodeLabel(type)), false, () =>
                {
                    if (Asset == graph) AddNode(type, position, origin, input, condition);
                });
            }
            return menu;
        }

        private WorkbenchMenu NodeMenu(WorkbenchGraphNode node)
        {
            var menu = new WorkbenchMenu();
            menu.AddItem(new GUIContent("选择"), false, () => SelectNode(node.Id));
            if (Asset.Kind is WorkbenchGraphKind.BehaviorTree or WorkbenchGraphKind.LogicStateMachine)
            {
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(SourceAsset));
                void AddBreakpoint(string label, EnemyBreakpointTrigger trigger)
                {
                    bool enabled = WorkbenchTrials.HasEnemyBreakpoint(guid, node.Id, trigger);
                    menu.AddItem(new GUIContent("实例调试/" + label), enabled, () =>
                        WorkbenchTrials.SetEnemyBreakpoint(enabled ? null : guid, enabled ? null : node.Id, trigger));
                }
                AddBreakpoint("节点进入断点", EnemyBreakpointTrigger.NodeEntry);
                if (node.Kind == WorkbenchGraphNodeKind.Condition) AddBreakpoint("条件结果变化断点", EnemyBreakpointTrigger.ConditionChanged);
                if (node.Kind == WorkbenchGraphNodeKind.State) AddBreakpoint("状态过渡断点", EnemyBreakpointTrigger.StateTransition);
            }
            if (Asset.Kind != WorkbenchGraphKind.SkillFlow || node.Kind == WorkbenchGraphNodeKind.Entry)
                menu.AddItem(new GUIContent("设为入口"), node.Id == Asset.EntryNode, () =>
                    Change("设置图入口", () => Asset.EntryNode = node.Id));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("删除节点"), false, () => Delete(node.Id));
            return menu;
        }

        private void AddNode(WorkbenchGraphNodeKind type, Vector2 position, WorkbenchGraphNode origin,
            bool input, WorkbenchGraphCondition condition)
        {
            var node = new WorkbenchGraphNode { Id = Guid.NewGuid().ToString("N"), Title = NodeLabel(type), Kind = type, Position = position };
            node.Key = type switch
            {
                WorkbenchGraphNodeKind.Condition => SlimeConditions[0],
                WorkbenchGraphNodeKind.Task => Tasks[0],
                WorkbenchGraphNodeKind.State => SlimeStates[0],
                WorkbenchGraphNodeKind.AnimationState => AnimationSources[0],
                _ => ""
            };
            Change("新增图节点", () =>
            {
                Asset.Nodes.Add(node);
                if (origin != null)
                {
                    if (input) Connect(node, origin, DefaultOutput(node));
                    else Connect(origin, node, condition);
                }
                if (string.IsNullOrEmpty(Asset.EntryNode) || type == WorkbenchGraphNodeKind.Entry) Asset.EntryNode = node.Id;
            });
            SelectNode(node.Id);
        }

        private void FindNext()
        {
            string query = search.Trim();
            var matches = Asset.Nodes.Where(node => node != null &&
                (Label(node).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (node.Key ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 node.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            if (matches.Length == 0) return;
            int current = Array.FindIndex(matches, node => node.Id == SelectedNodeId);
            SelectNode(matches[(current + 1) % matches.Length].Id);
        }

        private void CopySelection()
        {
            copiedNodes = Asset.Nodes.Where(node => node != null && selection.Contains(node.Id) &&
                node.Kind != WorkbenchGraphNodeKind.Entry).Select(node => CloneNode(node, node.Id, node.Position)).ToArray();
            var ids = copiedNodes.Select(node => node.Id).ToHashSet();
            clipboardKind = Asset.Kind;
            copiedEdges = Asset.Edges.Where(edge => edge != null && ids.Contains(edge.From) && ids.Contains(edge.To))
                .Select(edge => CloneEdge(edge, edge.From, edge.To)).ToArray();
            copiedLinks = (Asset.DataLinks ?? Enumerable.Empty<SkillDataLink>())
                .Where(edge => edge != null && ids.Contains(edge.From) && ids.Contains(edge.To))
                .Select(edge => CloneDataLink(edge, edge.From, edge.To)).ToArray();
            copiedProjections = (Asset.Projections ?? Enumerable.Empty<SkillDataProjection>())
                .Where(item => item != null && ids.Contains(item.NodeId)).Select(item => CloneProjection(item, item.NodeId)).ToArray();
        }

        private void PasteSelection()
        {
            if (copiedNodes.Length == 0) return;
            var ids = copiedNodes.ToDictionary(node => node.Id, _ => Guid.NewGuid().ToString("N"));
            Vector2 center = retainedCanvas != null && retainedCanvas.visible
                ? retainedCanvas.CenterPosition() : (canvasSize * .5f - pan) / zoom;
            Vector2 offset = center - copiedNodes[0].Position;
            Change("粘贴图节点", () =>
            {
                Asset.Nodes.AddRange(copiedNodes.Select(node => CloneNode(node, ids[node.Id], node.Position + offset)));
                Asset.Edges.AddRange(copiedEdges.Select(edge => CloneEdge(edge, ids[edge.From], ids[edge.To])));
                Asset.DataLinks ??= new List<SkillDataLink>();
                Asset.DataLinks.AddRange(copiedLinks.Select(edge => CloneDataLink(edge, ids[edge.From], ids[edge.To])));
                Asset.Projections ??= new List<SkillDataProjection>();
                Asset.Projections.AddRange(copiedProjections.Select(item => CloneProjection(item, ids[item.NodeId])));
            });
            SetSelection(ids.Values, ids[copiedNodes[0].Id]);
        }

        private static WorkbenchGraphNode CloneNode(WorkbenchGraphNode node, string id, Vector2 position) =>
            new WorkbenchGraphNode { Id = id, Position = position, Kind = node.Kind, Title = node.Title,
                Key = node.Key, Value = node.Value, Action = node.Action, Clip = node.Clip };

        private static WorkbenchGraphEdge CloneEdge(WorkbenchGraphEdge edge, string from, string to) =>
            new WorkbenchGraphEdge { From = from, To = to, Condition = edge.Condition, Threshold = edge.Threshold,
                Priority = edge.Priority, BlendSeconds = edge.BlendSeconds, Interrupt = edge.Interrupt };

        private static SkillDataLink CloneDataLink(SkillDataLink edge, string from, string to) =>
            new SkillDataLink { From = from, To = to, Input = edge.Input, Output = edge.Output };

        private static SkillDataProjection CloneProjection(SkillDataProjection item, string id) =>
            new SkillDataProjection { NodeId = id, BuffKey = item.BuffKey, Number = item.Number, TargetRadius = item.TargetRadius };

        private void Delete(params string[] ids)
        {
            var deleted = new HashSet<string>(ids);
            if (deleted.Contains(SelectedNodeId))
            {
                var remaining = selection.Where(id => !deleted.Contains(id)).ToArray();
                SetSelection(remaining, remaining.LastOrDefault());
            }
            if (deleted.Contains(pinnedNode)) pinnedNode = null;
            Change("删除图节点", () =>
            {
                Asset.Nodes.RemoveAll(node => node != null && deleted.Contains(node.Id));
                Asset.Edges.RemoveAll(edge => edge != null && (deleted.Contains(edge.From) || deleted.Contains(edge.To)));
                Asset.DataLinks?.RemoveAll(edge => edge != null && (deleted.Contains(edge.From) || deleted.Contains(edge.To)));
                Asset.Projections?.RemoveAll(item => item != null && deleted.Contains(item.NodeId));
                if (deleted.Contains(Asset.EntryNode))
                    Asset.EntryNode = Asset.Kind == WorkbenchGraphKind.SkillFlow ? null : Asset.Nodes.FirstOrDefault()?.Id;
            });
        }

        private void Change(string description, Action mutation)
        {
            Undo.RecordObject(Asset, description);
            mutation();
            if (retainedCanvas != null) retainedCanvas.Dirty = true;
            EditorUtility.SetDirty(Asset);
            WorkbenchDocumentStore.Notify();
        }

        private static string Label(WorkbenchGraphNode node) => string.IsNullOrEmpty(node.Title) ? NodeLabel(node.Kind) : node.Title;
        private static string NodeLabel(WorkbenchGraphNodeKind kind) => kind switch
        {
            WorkbenchGraphNodeKind.Entry => "入口", WorkbenchGraphNodeKind.End => "结束", WorkbenchGraphNodeKind.SkillAction => "执行技能",
            WorkbenchGraphNodeKind.SkillCondition => "技能条件", WorkbenchGraphNodeKind.Wait => "等待", WorkbenchGraphNodeKind.Selector => "选择器",
            WorkbenchGraphNodeKind.Sequence => "序列", WorkbenchGraphNodeKind.Condition => "条件", WorkbenchGraphNodeKind.Task => "任务",
            WorkbenchGraphNodeKind.State => "逻辑状态", _ => "动画状态"
        };

        private static string ConditionLabel(WorkbenchGraphCondition value) => value switch
        {
            WorkbenchGraphCondition.Always => "无条件", WorkbenchGraphCondition.True => "是", WorkbenchGraphCondition.False => "否",
            WorkbenchGraphCondition.Elapsed => "经过秒数", WorkbenchGraphCondition.Detected => "发现玩家",
            WorkbenchGraphCondition.NotDetected => "未发现玩家", WorkbenchGraphCondition.InAttackRange => "进入攻击距离",
            WorkbenchGraphCondition.OutOfAttackRange => "离开攻击距离", WorkbenchGraphCondition.IsHopper => "跳跃史莱姆",
            WorkbenchGraphCondition.IsSpitter => "吐弹史莱姆", WorkbenchGraphCondition.Moving => "移动", WorkbenchGraphCondition.Stationary => "静止",
            WorkbenchGraphCondition.Attacking => "出招", WorkbenchGraphCondition.NotAttacking => "未出招", WorkbenchGraphCondition.Airborne => "空中",
            WorkbenchGraphCondition.Grounded => "地面", WorkbenchGraphCondition.Stunned => "受击",
            WorkbenchGraphCondition.BehaviorDecision => "行为树选择目标状态",
            WorkbenchGraphCondition.Defeated => "死亡", WorkbenchGraphCondition.TooClose => "过近", _ => "恢复"
        };

        private sealed class GraphCanvas : GraphView, IEdgeConnectorListener
        {
            private readonly WorkbenchGraphEditor owner;
            private readonly EditorWindow host;
            private readonly Dictionary<string, GraphCanvasNode> views = new Dictionary<string, GraphCanvasNode>();
            private WorkbenchGraph drawnAsset;
            private string drawnError;
            private bool synchronizing, refreshQueued;
            internal bool Dirty = true;

            internal GraphCanvas(WorkbenchGraphEditor owner, EditorWindow host)
            {
                this.owner = owner;
                this.host = host;
                style.position = Position.Absolute;
                style.overflow = Overflow.Hidden;
                var grid = new GridBackground();
                Insert(0, grid);
                grid.StretchToParentSize();
                SetupZoom(.38f, 2.35f);
                this.AddManipulator(new ContentDragger());
                this.AddManipulator(new SelectionDragger());
                this.AddManipulator(new RectangleSelector());
                graphViewChanged = ApplyEdits;
                nodeCreationRequest = context => owner.AddNodeMenu(contentViewContainer.WorldToLocal(
                    context.screenMousePosition - owner.guiScreenOrigin)).Show(host, new Rect(context.screenMousePosition - owner.guiScreenOrigin, Vector2.zero), host is CombatWorkbench workbench ? workbench.MenuScale : 1f);
                serializeGraphElements = _ =>
                {
                    ReadSelection();
                    owner.CopySelection();
                    return "BladeLab.WorkbenchGraph";
                };
                canPasteSerializedData = value => value == "BladeLab.WorkbenchGraph" && copiedNodes?.Length > 0 &&
                    owner.Asset && clipboardKind == owner.Asset.Kind;
                unserializeAndPaste = (_, data) =>
                {
                    if (canPasteSerializedData(data)) owner.PasteSelection();
                };
                RegisterCallback<MouseUpEvent>(_ => schedule.Execute(ReadSelection), TrickleDown.TrickleDown);
                RegisterCallback<KeyUpEvent>(_ => schedule.Execute(ReadSelection), TrickleDown.TrickleDown);
                RegisterCallback<AttachToPanelEvent>(_ => WorkbenchDocumentStore.Changed += RefreshLater);
                RegisterCallback<DetachFromPanelEvent>(_ => WorkbenchDocumentStore.Changed -= RefreshLater);
            }

            public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
            {
                if (!owner.Asset || !enabledInHierarchy) return;
                base.BuildContextualMenu(evt);
                var target = evt.target as VisualElement;
                var node = target as GraphCanvasNode ?? target?.GetFirstAncestorOfType<GraphCanvasNode>();
                var model = node != null ? owner.Asset.FindNode(node.Id) : null;
                var menu = model != null ? owner.NodeMenu(model) : new WorkbenchMenu();
                if (model == null)
                {
                    var add = owner.AddNodeMenu(contentViewContainer.WorldToLocal(evt.mousePosition));
                    if (add.GetItemCount() > 0) menu.Add("添加节点", false, null).Children.AddRange(add.Items);
                }
                // Preserve GraphView's built-in selection and clipboard actions.
                foreach (var action in evt.menu.MenuItems().OfType<DropdownMenuAction>())
                {
                    action.UpdateActionStatus(new DropdownMenuEventInfo(evt));
                    if ((action.status & DropdownMenuAction.Status.Hidden) != 0 || action.name == "Create Node") continue;
                    var title = action.name switch
                    {
                        "Cut" => "剪切", "Copy" => "复制", "Paste" => "粘贴", "Delete" => "删除选择",
                        "Duplicate" => "创建副本", "Select All" => "全选", _ => action.name
                    };
                    menu.Add(title, (action.status & DropdownMenuAction.Status.Checked) != 0,
                        (action.status & DropdownMenuAction.Status.Disabled) == 0 ? action.Execute : null);
                }
                evt.menu.MenuItems().Clear();
                evt.StopImmediatePropagation();
                menu.Show(host, new Rect(evt.mousePosition, Vector2.zero), host is CombatWorkbench workbench ? workbench.MenuScale : 1f);
            }

            private void RefreshLater()
            {
                Dirty = true;
                if (host) host.Repaint();
            }

            internal void Place(Rect area, bool enabled)
            {
                if (!visible) Dirty = true;
                visible = true;
                style.left = area.x;
                style.top = area.y;
                style.width = area.width;
                style.height = area.height;
                SetEnabled(enabled);
                ApplyTraceStyles();
                if (refreshQueued || !Dirty && drawnAsset == owner.Asset && drawnError == owner.invalidNode) return;
                refreshQueued = true;
                schedule.Execute(() =>
                {
                    refreshQueued = false;
                    if (!visible || !owner.Asset) return;
                    bool assetChanged = drawnAsset != owner.Asset;
                    Refresh();
                    ApplyTraceStyles();
                    if (assetChanged) schedule.Execute(() => FrameAll());
                });
            }

            private void ApplyTraceStyles()
            {
                foreach (var node in views.Values)
                    node.SetTrace(owner.tracedNodes.Contains(node.Id), node.Id == owner.activeTraceNode);
                foreach (var edge in edges.ToList())
                    if (edge.userData is WorkbenchGraphEdge route)
                        edge.style.opacity = owner.activeTraceNode != null && !owner.tracedEdges.Contains((route.From, route.To))
                            ? .48f : 1f;
            }

            internal Vector2 CenterPosition() => contentViewContainer.WorldToLocal(worldBound.center);

            internal void Locate(string id)
            {
                if (!visible || drawnAsset != owner.Asset) return;
                SynchronizeSelection();
                if (!views.TryGetValue(id, out var view)) return;
                if (!worldBound.Overlaps(view.worldBound)) FrameSelection();
            }

            private void ReadSelection()
            {
                if (synchronizing || !visible || drawnAsset != owner.Asset) return;
                var ids = selection.OfType<GraphCanvasNode>().Select(node => node.Id).ToArray();
                string primary = ids.LastOrDefault();
                if (ids.ToHashSet().SetEquals(owner.selection) && primary == owner.SelectedNodeId) return;
                owner.SetSelection(ids, primary);
                if (primary != null) owner.showInspector = true;
                host.Repaint();
            }

            private void SynchronizeSelection()
            {
                var expected = owner.selection.Where(views.ContainsKey).ToArray();
                if (selection.OfType<GraphCanvasNode>().Select(node => node.Id).ToHashSet().SetEquals(expected)) return;
                synchronizing = true;
                ClearSelection();
                foreach (string id in expected) AddToSelection(views[id]);
                synchronizing = false;
            }

            private void Refresh()
            {
                synchronizing = true;
                var elements = graphElements.ToList();
                ClearSelection();
                foreach (var edge in elements.OfType<Edge>())
                {
                    edge.input?.Disconnect(edge);
                    edge.output?.Disconnect(edge);
                    RemoveElement(edge);
                }
                foreach (var node in views.Values) RemoveElement(node);
                views.Clear();
                drawnAsset = owner.Asset;
                drawnError = owner.invalidNode;
                foreach (var node in drawnAsset.Nodes ?? Enumerable.Empty<WorkbenchGraphNode>())
                {
                    if (node == null || string.IsNullOrEmpty(node.Id) || views.ContainsKey(node.Id)) continue;
                    var view = new GraphCanvasNode(node, drawnAsset, drawnError == node.Id, this);
                    views.Add(node.Id, view);
                    AddElement(view);
                }

                foreach (var model in drawnAsset.Edges ?? Enumerable.Empty<WorkbenchGraphEdge>())
                    if (model != null && views.TryGetValue(model.From ?? "", out var from) &&
                        views.TryGetValue(model.To ?? "", out var to) && to.Input != null &&
                        from.Outputs.TryGetValue(model.Condition == WorkbenchGraphCondition.False
                            ? WorkbenchGraphCondition.False : DefaultOutput(drawnAsset.FindNode(model.From)), out var output))
                        AddConnection(output, to.Input, model);
                if (drawnAsset.DataLinks != null)
                    foreach (var model in drawnAsset.DataLinks)
                        if (model != null && views.TryGetValue(model.From ?? "", out var from) &&
                            views.TryGetValue(model.To ?? "", out var to) && from.DataOutput != null && to.DataInput != null)
                            AddConnection(from.DataOutput, to.DataInput, model);

                Dirty = false;
                synchronizing = false;
                SynchronizeSelection();
            }

            private void AddConnection(Port output, Port input, object model)
            {
                var edge = output.ConnectTo(input);
                edge.userData = model;
                AddElement(edge);
            }

            public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter) =>
                startPort.userData is WorkbenchGraphCondition || startPort.direction == Direction.Input && startPort.portType == typeof(bool)
                    ? ports.ToList().Where(port => port.portType == startPort.portType && port.direction != startPort.direction &&
                        (port.node != startPort.node || owner.Asset.Kind == WorkbenchGraphKind.LogicStateMachine)).ToList()
                    : new List<Port>();

            public void OnDrop(GraphView graphView, Edge edge)
            {
                var source = owner.Asset.FindNode((edge.output.node as GraphCanvasNode)?.Id);
                var target = owner.Asset.FindNode((edge.input.node as GraphCanvasNode)?.Id);
                if (source == null || target == null || !(edge.output.userData is WorkbenchGraphCondition condition)) return;
                owner.Change("连接图节点", () => owner.Connect(source, target, condition));
            }

            public void OnDropOutsidePort(Edge edge, Vector2 position)
            {
                Port port = edge.output ?? edge.input;
                if (port == null || port.portType != typeof(bool) || !worldBound.Contains(position)) return;
                var origin = owner.Asset.FindNode((port.node as GraphCanvasNode)?.Id);
                if (origin == null) return;
                owner.AddNodeMenu(contentViewContainer.WorldToLocal(position), origin, port.direction == Direction.Input,
                    port.userData is WorkbenchGraphCondition condition ? condition : WorkbenchGraphCondition.Always)
                    .Show(host, new Rect(position, Vector2.zero), host is CombatWorkbench workbench ? workbench.MenuScale : 1f);
            }

            private GraphViewChange ApplyEdits(GraphViewChange change)
            {
                if (synchronizing || !owner.Asset) return change;
                if (change.movedElements != null)
                {
                    var moved = change.movedElements.OfType<GraphCanvasNode>().ToArray();
                    if (moved.Length > 0)
                        owner.Change("移动图节点", () =>
                        {
                            foreach (var view in moved)
                            {
                                var node = owner.Asset.FindNode(view.Id);
                                if (node != null) node.Position = view.GetPosition().position;
                            }
                        });
                }

                if (change.elementsToRemove != null)
                {
                    var deleteNodes = change.elementsToRemove.OfType<GraphCanvasNode>().Select(node => node.Id).ToArray();
                    var deleteEdges = change.elementsToRemove.OfType<Edge>().Select(edge => edge.userData).ToArray();
                    if (deleteNodes.Length > 0) owner.Delete(deleteNodes);
                    if (deleteEdges.Length > 0)
                        owner.Change("删除图连线", () =>
                        {
                            foreach (object model in deleteEdges)
                                if (model is WorkbenchGraphEdge flow) owner.Asset.Edges.Remove(flow);
                                else if (model is SkillDataLink data) owner.Asset.DataLinks?.Remove(data);
                        });
                }
                return change;
            }
        }

        private sealed class GraphCanvasNode : Node
        {
            internal readonly string Id;
            internal readonly Port Input, DataInput, DataOutput;
            internal readonly Dictionary<WorkbenchGraphCondition, Port> Outputs = new Dictionary<WorkbenchGraphCondition, Port>();

            internal GraphCanvasNode(WorkbenchGraphNode model, WorkbenchGraph asset, bool invalid, IEdgeConnectorListener connector)
            {
                Id = model.Id;
                title = (invalid ? "⚠ " : model.Id == asset.EntryNode ? "▶ " : "") + Label(model);
                tooltip = model.Key;
                if (model.Kind != WorkbenchGraphNodeKind.Entry)
                {
                    Input = new CanvasPort(Direction.Input, connector) { portName = "输入" };
                    inputContainer.Add(Input);
                }
                if (asset.AllowsOutput(model.Kind))
                {
                    AddOutput(DefaultOutput(model), model.Kind == WorkbenchGraphNodeKind.SkillCondition ? "是" : "输出", connector);
                    if (model.Kind == WorkbenchGraphNodeKind.SkillCondition) AddOutput(WorkbenchGraphCondition.False, "否", connector);
                }
                if (asset.DataLinks?.Any(edge => edge != null && edge.To == Id) == true)
                {
                    DataInput = Port.Create<Edge>(Orientation.Horizontal, Direction.Input, Port.Capacity.Multi, typeof(float));
                    DataInput.portName = "数据";
                    DataInput.portColor = new Color(.49f, .78f, .53f);
                    inputContainer.Add(DataInput);
                }
                if (asset.DataLinks?.Any(edge => edge != null && edge.From == Id) == true)
                {
                    DataOutput = Port.Create<Edge>(Orientation.Horizontal, Direction.Output, Port.Capacity.Multi, typeof(float));
                    DataOutput.portName = "数据";
                    DataOutput.portColor = new Color(.49f, .78f, .53f);
                    outputContainer.Add(DataOutput);
                }
                RefreshExpandedState();
                RefreshPorts();
                SetPosition(new Rect(model.Position, new Vector2(NodeWidth, NodeHeight)));
            }

            internal void SetTrace(bool visited, bool active)
            {
                if (!visited) titleContainer.style.backgroundColor = StyleKeyword.Null;
                else titleContainer.style.backgroundColor = active
                    ? new Color(.50f, .32f, .12f) : new Color(.34f, .26f, .16f);
            }

            private void AddOutput(WorkbenchGraphCondition condition, string label, IEdgeConnectorListener connector)
            {
                var port = new CanvasPort(Direction.Output, connector) { portName = label, userData = condition };
                Outputs.Add(condition, port);
                outputContainer.Add(port);
            }
        }

        private sealed class CanvasPort : Port
        {
            internal CanvasPort(Direction direction, IEdgeConnectorListener listener)
                : base(Orientation.Horizontal, direction, Capacity.Multi, typeof(bool))
            {
                m_EdgeConnector = new EdgeConnector<Edge>(listener);
                this.AddManipulator(m_EdgeConnector);
            }
        }

        [OnOpenAsset]
        private static bool OpenAsset(int instanceId, int line)
        {
            if (EditorUtility.InstanceIDToObject(instanceId) is not WorkbenchGraph graph) return false;
            CombatWorkbench.OpenStateGraph(graph);
            return true;
        }
    }
}
