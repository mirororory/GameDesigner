using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private float viewStart, viewLength, timelineHeight = 240f;
        private readonly HashSet<string> selectedItems = new HashSet<string>();
        private readonly HashSet<int> hiddenRows = new HashSet<int>(), lockedRows = new HashSet<int>(), mutedRows = new HashSet<int>();
        private readonly Dictionary<string, float> grabTimes = new Dictionary<string, float>();
        private int timelineRow = 1, sequenceUndo, pointerMode;
        private Vector2 pointerStart, verticalScroll;
        private Vector2 loopBeforeDrag;
        private Rect selectionBox;
        private string clipboard;
        [SerializeField] private float loopFrom, loopUntil;
        private Vector2 rulerProbe;
        [SerializeField] private bool loopSelection;
        [Serializable]
        private sealed class SequenceWorkspace
        {
            public int[] Hidden, Locked, Muted;
            public float Start, Length, Height, Time, LoopFrom, LoopUntil;
            public bool Loop, JointInspection;
            public string Object, Mark;
            public string[] Selection;
        }
        private string SequenceWorkspaceKey => StateKey + ".timeline." + (resourceAction
            ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(resourceAction)) : Id);
        private void SaveSequenceWorkspace()
        {
            SessionState.SetString(SequenceWorkspaceKey, JsonUtility.ToJson(new SequenceWorkspace
            {
                Hidden = hiddenRows.ToArray(), Locked = lockedRows.ToArray(), Muted = mutedRows.ToArray(),
                Start = viewStart, Length = viewLength, Height = timelineHeight, Time = seconds,
                LoopFrom = loopFrom, LoopUntil = loopUntil, Loop = loopSelection, JointInspection = jointInspection,
                Object = selectedObjectId, Mark = hasSelected ? selectedMark.Id : rememberedTimelineMark, Selection = selectedItems.ToArray()
            }));
        }
        private void LoadSequenceWorkspace(bool restoreCursor = false)
        {
            string json = SessionState.GetString(SequenceWorkspaceKey, "");
            hiddenRows.Clear(); lockedRows.Clear(); mutedRows.Clear();
            loopFrom = loopUntil = 0f;
            loopSelection = jointInspection = false;
            inspectionCast = inspectionReceipt = -1;
            inspectionHits = Array.Empty<WorkbenchTrialRecord>();
            if (json.Length == 0) { viewStart = 0; viewLength = 0; return; }
            var state = JsonUtility.FromJson<SequenceWorkspace>(json);
            hiddenRows.UnionWith(state.Hidden ?? Array.Empty<int>());
            lockedRows.UnionWith(state.Locked ?? Array.Empty<int>());
            mutedRows.UnionWith(state.Muted ?? Array.Empty<int>());
            viewStart = state.Start; viewLength = state.Length; timelineHeight = Mathf.Max(140, state.Height);
            loopFrom = state.LoopFrom; loopUntil = state.LoopUntil; loopSelection = state.Loop; jointInspection = state.JointInspection;
            if (restoreCursor)
            {
                seconds = Mathf.Max(0f, state.Time);
                selectedObjectId = state.Object;
                rememberedTimelineMark = state.Mark;
                selectedItems.UnionWith(state.Selection ?? Array.Empty<string>());
            }
        }
        private ActionScore EditableScore()
        {
            var settings = draft.Data.Get((SwordMove)action);
            if (settings.Score == null)
            {
                settings.Score = ActionScore.FromLegacy((SwordMove)action, settings, presentation);
                draft.Data.Set((SwordMove)action, settings);
            }
            return settings.Score;
        }

        private void JumpPose(bool forward)
        {
            var score = Sword && action < 4 ? Shown.Get((SwordMove)action).Score : Visuals?.Pose;
            var times = (score?.Poses ?? Array.Empty<ActionPoseKey>()).Select(k => k.Time);
            if (SelectedObject != null) times = SelectedObject.Windows.SelectMany(w => new[] { w.First/60f, w.End/60f });
            StopPlayback();
            seconds = forward ? times.Where(t => t > seconds + .0001f).DefaultIfEmpty(Duration()).Min() : times.Where(t => t < seconds - .0001f).DefaultIfEmpty(0f).Max();
        }

        private void FitTimeline()
        {
            viewStart = 0;
            viewLength = Mathf.Max(.1f, Duration());
        }

        private void DrawTimeline()
        {
            BuildMarks();
            RestoreTimelineMark();
            if (viewLength <= 0f) FitTimeline();
            float length = Mathf.Max(.1f, viewLength);
            float columnWidth = drawingGraphTimeline ? WorkspaceWidth : ActionColumnWidth;
            bool twoRows = columnWidth < TimelineSingleRowWidth;
            bool separateFrameControls = columnWidth < TimelineTwoRowWidth;
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                if (GUILayout.Button(new GUIContent(playing ? "Ⅱ" : "▶", playing ? "暂停（空格）" : "播放（空格）"),
                    WorkbenchChrome.Secondary, GUILayout.Width(27))) TogglePlayback();
                if (GUILayout.Button(new GUIContent("‹", "上一帧"), WorkbenchChrome.Button, GUILayout.Width(22))) StepTimelineFrame(-1);
                if (GUILayout.Button(new GUIContent("›", "下一帧"), WorkbenchChrome.Button, GUILayout.Width(22))) StepTimelineFrame(1);
                if (!separateFrameControls) WorkbenchChrome.Separate();
                if (GUILayout.Button(new GUIContent("完整", "缩放至完整动作"), WorkbenchChrome.Button)) FitTimeline();
                if (GUILayout.Button(new GUIContent("−", "缩小时间轴"), WorkbenchChrome.Button, GUILayout.Width(22))) viewLength *= 1.25f;
                if (GUILayout.Button(new GUIContent("+", "放大时间轴"), WorkbenchChrome.Button, GUILayout.Width(22))) viewLength = Mathf.Max(.04f, viewLength / 1.25f);
                EditorGUI.BeginChangeCheck();
                speed = WorkbenchChrome.Popup(speed == 1 ? 2 : speed == .5f ? 1 : 0, new[] { "¼×", "½×", "1×" }, GUILayout.Width(47))
                    switch
                { 0 => .25f, 1 => .5f, _ => 1f };
                if (EditorGUI.EndChangeCheck()) RestartTimelineAudio();
                if (!twoRows)
                {
                    WorkbenchChrome.Separate();
                    DrawTimelineOptions();
                    DrawTimelineFrameControls();
                }
            }
            if (twoRows)
            {
                using var row = new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar);
                DrawTimelineOptions();
                if (!separateFrameControls) DrawTimelineFrameControls();
            }
            if (separateFrameControls)
            {
                using var row = new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar);
                DrawTimelineFrameControls();
            }
            if (JointInspectionActive)
                DrawJointInspectionRange();
            else if (loopSelection)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    loopFrom = Mathf.Clamp(EditorGUILayout.FloatField("循环开始 (s)", loopFrom, WorkbenchChrome.Number), 0, Duration());
                    loopUntil = Mathf.Clamp(EditorGUILayout.FloatField("结束 (s)", loopUntil > loopFrom ? loopUntil : Duration(), WorkbenchChrome.Number), loopFrom, Duration());
                    if (EditorGUI.EndChangeCheck()) RestartTimelineAudio();
                }
            }
            const float left = 128f, rowHeight = 26f, ruler = 22f;
            if (JointInspectionActive) DrawJointInspectionTracks(length, left);
            DrawGameplayLane(length, left);
            DrawHurtboxLane(length, left);
            Rect area = GUILayoutUtility.GetRect(100, drawingGraphTimeline ? GraphTimelineHeight : Mathf.Clamp(timelineHeight, 140, MaximumTimelineHeight), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) timelineRect = new Rect(GUIUtility.GUIToScreenPoint(area.position) - guiOrigin, area.size);
            Rect content = new Rect(area.x + left, area.y, Mathf.Max(1, area.width - left - 8), area.height - 15);
            HandleDrop(content, VisualSocket.Body, Mathf.Max(0f, viewStart + (Event.current.mousePosition.x - content.x) / content.width * length), true);
            if (SelectedObject is VisualAttachment selectedAttachment && selectedAttachment.Target != VisualTarget.Effect)
            {
                DrawObjectTrack(selectedAttachment, new Rect(content.x, area.y, content.width, 19), length);
                area.yMin += 19; content.yMin += 19;
            }
            Rect scrollbar = new Rect(content.x, area.yMax - 14, content.width, 14);
            float X(float t) => content.x + (t - viewStart) / length * content.width;
            float Time(float x) => viewStart + (x - content.x) / content.width * length;
            if (Event.current.type == EventType.Repaint) rulerProbe = GUIUtility.GUIToScreenPoint(new Vector2(content.x + content.width * .4f, content.y + 8)) - guiOrigin;
            int rowCount = 0;
            for (int i = 0; i < Rows.Length; i++)
                rowPositions[i] = hiddenRows.Contains(i) ? -1 : rowCount++;
            if (rowPositions[2] >= 0 && !drawingGraphTimeline)
            {
                float y = area.y + ruler + rowPositions[2] * rowHeight - verticalScroll.y;
                var track = Rect.MinMaxRect(content.xMin, Mathf.Max(content.yMin + ruler, y),
                    content.xMax, Mathf.Min(content.yMax, y + rowHeight));
                if (track.height > 0f) DropAttackShape(track, length);
            }
            var effectLayers = Visuals?.Objects.FindAll(o => o.Target == VisualTarget.Effect);
            int totalRows = rowCount + (effectLayers?.Count ?? 0);
            FocusTimelineEffect(effectLayers, rowCount, content.height, ruler, rowHeight);
            int control = GUIUtility.GetControlID(FocusType.Passive, area);
            Event e = Event.current;
            var settings = Sword ? Shown.Get((SwordMove)action) : default;
            for (int i = 0; i < Rows.Length; i++)
            {
                if (rowPositions[i] < 0) continue;
                float y = area.y + ruler + rowPositions[i] * rowHeight - verticalScroll.y;
                if (y < area.y + ruler || y + rowHeight > area.yMax - 15) continue;
                var line = new Rect(area.x, y, area.width, rowHeight - 1);
                WorkbenchChrome.Paint(line, WorkbenchChrome.Surface);
                bool enabled = !Sword || ActionScore.Enabled(settings.Score, i);
                GUI.Label(new Rect(area.x + 3, y + 3, 53, 20), Rows[i], EditorStyles.miniLabel);
                if (Sword && action < 4 && i > 0)
                {
                    using (new EditorGUI.DisabledScope(baseline))
                        if (GUI.Toggle(new Rect(area.x + 56, y + 3, 20, 20), enabled, new GUIContent("", "启用这条轨道"), WorkbenchChrome.Standard) != enabled)
                        { Undo.RecordObject(draft, "启停轨道"); EditableScore().Rows[i].Enabled = !enabled; }
                }
                bool locked = lockedRows.Contains(i);
                if (GUI.Toggle(new Rect(area.x + 77, y + 3, 45, 20), locked, "锁", WorkbenchChrome.Toggle) != locked)
                { if (locked) lockedRows.Remove(i); else lockedRows.Add(i); }
                if (i == timelineRow) EditorGUI.DrawRect(new Rect(area.x, y, 2, rowHeight), TrackColors[i]);
            }
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                if (e.control || e.command)
                {
                    float anchor = Time(e.mousePosition.x);
                    float ratio = (anchor - viewStart) / length;
                    viewLength = Mathf.Clamp(length * Mathf.Pow(1.15f, e.delta.y), .04f, 120f);
                    viewStart = Mathf.Max(-.1f, anchor - ratio * viewLength);
                }
                else if (e.shift) viewStart = Mathf.Max(-.1f, viewStart + e.delta.y * length * .06f);
                else verticalScroll.y = Mathf.Clamp(verticalScroll.y + e.delta.y * 13, 0, Mathf.Max(0, totalRows * rowHeight + ruler - content.height));
                e.Use(); Repaint();
            }
            GUI.BeginClip(content);
            WorkbenchChrome.Paint(new Rect(0, 0, content.width, ruler), WorkbenchChrome.BarColor);
            if (loopUntil > loopFrom && (loopSelection || pointerMode == 4 || pointerMode == 6))
            {
                float x = X(loopFrom) - content.x;
                EditorGUI.DrawRect(new Rect(x, 0f, X(loopUntil) - X(loopFrom), ruler), new Color(.25f, .62f, .61f, .35f));
            }
            for (int tick = 0; tick <= 10; tick++)
            {
                float t = viewStart + length * tick / 10, x = content.width * tick / 10;
                WorkbenchChrome.Paint(new Rect(x, ruler, 1, content.height - ruler), WorkbenchChrome.Divider);
                GUI.Label(new Rect(x, 0, 55, ruler), $"{t * 60:0}f", EditorStyles.miniLabel);
            }
            Mark? hit = null;
            string rangeEnd = null;
            foreach (var startMark in marks)
            {
                if (!startMark.Id.EndsWith(".start", StringComparison.Ordinal) || rowPositions[startMark.Row] < 0) continue;
                string endId = startMark.Id.Substring(0, startMark.Id.Length - 6) + ".end";
                int endIndex = marks.FindIndex(m => m.Id == endId);
                if (endIndex < 0) continue;
                float y = ruler + rowPositions[startMark.Row] * rowHeight - verticalScroll.y + 5;
                if (y < ruler || y + 16 > content.height) continue;
                var bar = new Rect(X(startMark.Time) - content.x, y, Mathf.Max(2, X(marks[endIndex].Time) - X(startMark.Time)), 16);
                bool active = startMark.Enabled && ActionScore.Enabled(settings.Score, startMark.Row);
                EditorGUI.DrawRect(bar, active ? TrackColors[startMark.Row] * .6f : Color.gray * .6f);
                if (!active && e.type == EventType.Repaint)
                {
                    Handles.BeginGUI(); Handles.color = new Color(1f,1f,1f,.35f);
                    for (float stripe = Mathf.Max(0, bar.xMin); stripe < Mathf.Min(content.width, bar.xMax - 7); stripe += 9)
                        Handles.DrawLine(new Vector3(stripe, bar.yMax), new Vector3(stripe+7,bar.yMin));
                    Handles.EndGUI();
                }
                if (bar.Contains(e.mousePosition)) { hit = startMark; rangeEnd = endId; }
            }
            foreach (var mark in marks)
            {
                if (rowPositions[mark.Row] < 0) continue;
                float y = ruler + rowPositions[mark.Row] * rowHeight - verticalScroll.y + 5;
                if (y < ruler || y + 16 > content.height) continue;
                float x = X(mark.Time) - content.x;
                if (x < 0 || x > content.width) continue;
                var rect = new Rect(x - 5, y, 10, 16);
                Color color = mark.Enabled && ActionScore.Enabled(settings.Score, mark.Row) ? TrackColors[mark.Row] : Color.gray;
                if (selectedItems.Contains(mark.Id)) color = Color.white;
                if (mark.Row == 1 && mark.Edit == MarkEdit.None)
                {
                    var matrix = GUI.matrix;
                    GUIUtility.RotateAroundPivot(45, rect.center); EditorGUI.DrawRect(new Rect(rect.center.x - 4, rect.center.y - 4, 8,8), color); GUI.matrix = matrix;
                }
                else EditorGUI.DrawRect(new Rect(rect.center.x - 1.5f, rect.y, 3, rect.height), color);
                if (!mark.Enabled) GUI.Label(rect, "/", EditorStyles.whiteMiniLabel);
                GUI.Label(rect, new GUIContent("", mark.Label + " · " + mark.Time.ToString("0.000") + " s"));
                if (selectedItems.Contains(mark.Id))
                    GUI.Label(new Rect(x + 7, y - 2, 100, 20), mark.Label, EditorStyles.whiteMiniLabel);
                if (rect.Contains(e.mousePosition)) { hit = mark; rangeEnd = null; }
            }
            // Clip state converts event mouse coordinates, while input processing below uses window coordinates.
            float playX = X(ViewportSeconds) - content.x;
            WorkbenchChrome.Paint(new Rect(playX, ruler, 1, content.height - ruler), WorkbenchChrome.Accent);
            GUI.EndClip();
            DrawTimelineEffectLanes(effectLayers, area, content, rowCount, ruler, rowHeight, length);
            if (pointerMode == 4 && e.type == EventType.Repaint) GUI.Box(selectionBox, GUIContent.none, "SelectionRect");
            bool playheadHit = content.Contains(e.mousePosition) && Mathf.Abs(e.mousePosition.x - X(ViewportSeconds)) <= 6f;
            if (e.type == EventType.MouseDown && content.Contains(e.mousePosition))
            {
                StopPlayback();
                int visualRow = Mathf.FloorToInt((e.mousePosition.y - area.y - ruler + verticalScroll.y) / rowHeight);
                int logical = Array.IndexOf(rowPositions, visualRow);
                if (logical >= 0) timelineRow = logical;
                if (e.button == 1)
                { ShowSequenceMenu(Mathf.Max(0, Time(e.mousePosition.x)), hit); e.Use(); }
                else if (e.button == 2)
                { pointerMode = 2; pointerStart = e.mousePosition; dragScale = viewStart; GUIUtility.hotControl = control; e.Use(); }
                else if (e.button == 0 && e.mousePosition.x >= content.x)
                {
                    if (e.clickCount == 2 && !hit.HasValue && Sword && action < 4 && !baseline)
                    {
                        float time = Mathf.Max(0, Time(e.mousePosition.x));
                        if (timelineRow == 1) AddPose(time);
                        if (timelineRow == 2 && action < 3) AddHit(time);
                        if (timelineRow == 5 && action < 3) AddSound(time);
                        if (timelineRow == 6) AddTrail(time);
                        e.Use(); GUIUtility.ExitGUI();
                    }
                    pointerStart = e.mousePosition;
                    if (e.shift && e.mousePosition.y < area.y + ruler && !drawingGraphTimeline)
                    {
                        pointerMode = 6;
                        loopBeforeDrag = new Vector2(loopFrom, loopUntil);
                    }
                    else if (playheadHit || e.mousePosition.y < area.y + ruler)
                    {
                        pointerMode = 3;
                        seconds = TimelineSeek(Time(e.mousePosition.x));
                    }
                    else if (hit.HasValue)
                    {
                        RecordNavigation();
                        var m = PromoteEditableMark(hit.Value);
                        selectedObjectId = null;
                        gameplaySelection = null;
                        hasSelected = true; selectedMark = m;
                        if (m.Row == 2 && MeleeShapeAction && Shown.Get((SwordMove)action).Score?.UseAttackShapes == true)
                        {
                            collisionExpanded = true;
                            collisionAttack = true;
                        }
                        if (!e.control && !e.command && !selectedItems.Contains(m.Id)) selectedItems.Clear();
                        if (e.control && selectedItems.Contains(m.Id)) selectedItems.Remove(m.Id); else selectedItems.Add(m.Id);
                        if (rangeEnd != null) selectedItems.Add(rangeEnd);
                        if (Visuals != null) foreach (var group in Visuals.Groups) if (group.Members.Contains(m.Id)) selectedItems.UnionWith(group.Members);
                        seconds = JointInspectionActive ? ActionVisuals.Frame(m.Time) / 60f : TimelineSeek(m.Time);
                        pointerMode = lockedRows.Contains(m.Row) || baseline ? 0 : 1;
                        if (e.clickCount == 2)
                        {
                            OpenTimelineSelection();
                            e.Use();
                            GUIUtility.ExitGUI();
                        }
                        grabTimes.Clear();
                        foreach (var item in marks) if (selectedItems.Contains(item.Id)) grabTimes[item.Id] = item.Time;
                        Undo.IncrementCurrentGroup(); sequenceUndo = Undo.GetCurrentGroup();
                    }
                    else
                    {
                        if (e.shift)
                        {
                            pointerMode = 4;
                            loopBeforeDrag = new Vector2(loopFrom, loopUntil);
                            if (!e.control) selectedItems.Clear();
                            selectionBox = new Rect(e.mousePosition, Vector2.zero);
                        }
                        else { pointerMode = 3; seconds = TimelineSeek(Time(e.mousePosition.x)); }
                    }
                    GUIUtility.hotControl = control; e.Use();
                }
            }
            if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag)
            {
                if (pointerMode == 2) viewStart = Mathf.Max(-.1f, dragScale - (e.mousePosition.x - pointerStart.x) / content.width * length);
                if (pointerMode == 3) seconds = TimelineSeek(Time(e.mousePosition.x));
                if (pointerMode == 6 || pointerMode == 4 && !drawingGraphTimeline)
                    SelectInspectionRange(Time(pointerStart.x), Time(e.mousePosition.x));
                if (pointerMode == 1)
                {
                    float delta = (e.mousePosition.x - pointerStart.x) / content.width * length;
                    if (!e.shift)
                    {
                        delta = Mathf.Round(delta * 60) / 60;
                        float origin = grabTimes.TryGetValue(selectedMark.Id, out var anchor) ? anchor : selectedMark.Time;
                        var snap = marks.Where(m => !selectedItems.Contains(m.Id) && Mathf.Abs(m.Time - origin - delta) < length * 4 / content.width).OrderBy(m => Mathf.Abs(m.Time - origin - delta)).ToArray();
                        if (snap.Length > 0) { delta = snap[0].Time - origin; status = "吸附到 " + snap[0].Label; }
                    }
                    if (grabTimes.Count > 0) delta = Mathf.Max(delta, -grabTimes.Values.Min());
                    var toMove = marks.OrderBy(m => delta < 0 ? m.Time : -m.Time).ToArray();
                    foreach (var item in toMove)
                        if (grabTimes.TryGetValue(item.Id, out float old) && !lockedRows.Contains(item.Row)) MoveItem(item, old + delta);
                    seconds = TimelineSeek(selectedMark.Time + delta);
                }
                if (pointerMode == 4)
                {
                    selectionBox = Rect.MinMaxRect(Mathf.Min(pointerStart.x, e.mousePosition.x), Mathf.Min(pointerStart.y, e.mousePosition.y),
                        Mathf.Max(pointerStart.x, e.mousePosition.x), Mathf.Max(pointerStart.y, e.mousePosition.y));
                    foreach (var m in marks)
                        if (rowPositions[m.Row] >= 0 && selectionBox.Contains(new Vector2(X(m.Time), area.y + ruler + rowPositions[m.Row] * rowHeight - verticalScroll.y + 12)))
                            selectedItems.Add(m.Id);
                }
                if (pointerMode == 5) timelineHeight = Mathf.Clamp(dragScale + e.mousePosition.y - pointerStart.y, 140, MaximumTimelineHeight);
                e.Use(); Repaint();
            }
            if (GUIUtility.hotControl == control && (e.type == EventType.MouseUp || e.type == EventType.Ignore))
            {
                if (pointerMode == 1) Undo.CollapseUndoOperations(sequenceUndo);
                GUIUtility.hotControl = 0; pointerMode = 0; e.Use();
            }
            float maxTime = Mathf.Max(Duration() + .5f, viewStart + length);
            viewStart = GUI.HorizontalScrollbar(scrollbar, viewStart, length, -.1f, maxTime);
            DrawSequenceCommands();
            Rect resize = GUILayoutUtility.GetRect(10, 5, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(resize, new Color(.3f, .34f, .35f));
            EditorGUIUtility.AddCursorRect(resize, MouseCursor.ResizeVertical);
            if (e.type == EventType.MouseDown && resize.Contains(e.mousePosition))
            { pointerMode = 5; pointerStart = e.mousePosition; dragScale = timelineHeight; GUIUtility.hotControl = control; e.Use(); }
            if (pointerMode == 5 && e.type == EventType.MouseDrag)
            { timelineHeight = Mathf.Clamp(dragScale + e.mousePosition.y - pointerStart.y, 140, MaximumTimelineHeight); e.Use(); Repaint(); }
            if (e.type == EventType.Repaint) timelineFooterHeight = Mathf.Max(55, resize.yMax - area.yMax + 24);
            SequenceKeys();
        }

        private void DrawTimelineOptions()
        {
            EditorGUI.BeginChangeCheck();
            sounds = GUILayout.Toggle(sounds, "声音", WorkbenchChrome.Button);
            loopSelection = GUILayout.Toggle(loopSelection, "局部循环", WorkbenchChrome.Button);
            if (!drawingGraphTimeline && GUILayout.Toggle(jointInspection,
                new GUIContent("联合检查", "按住 Shift 拖动时间标尺框选区间"), WorkbenchChrome.Button) != jointInspection)
            {
                jointInspection = !jointInspection;
                if (jointInspection)
                {
                    if (loopUntil <= loopFrom) SetInspectionRange(0, LastTimelineFrame);
                    loopSelection = true;
                    seconds = TimelineSeek(seconds);
                }
            }
            if (EditorGUI.EndChangeCheck()) RestartTimelineAudio();
        }

        private void DrawTimelineFrameControls()
        {
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent("‹◆", "上一个姿势关键帧"), WorkbenchChrome.Button)) JumpPose(false);
            int frame = EditorGUILayout.DelayedIntField(ActionVisuals.Frame(seconds), WorkbenchChrome.Field, GUILayout.Width(38));
            if (frame != ActionVisuals.Frame(seconds)) { StopPlayback(); seconds = TimelineSeek(frame / 60f); }
            GUILayout.Label($"f · {seconds:F2}s", EditorStyles.miniLabel);
            if (GUILayout.Button(new GUIContent("◆›", "下一个姿势关键帧"), WorkbenchChrome.Button)) JumpPose(true);
        }

        private const float TimelineSingleRowWidth = 540f;
        private const float TimelineTwoRowWidth = 320f;
        private static float ExtraTimelineToolbarHeight(float width) => width >= TimelineSingleRowWidth ? 0f
            : WorkbenchChrome.BarHeight * (width >= TimelineTwoRowWidth ? 1f : 2f);
        private float timelineFooterHeight = 55;
        private float PreviewPaneHeight => Mathf.Max(125, WorkspaceHeight - 48 - ShellExtraToolbarHeight
            - Mathf.Clamp(timelineHeight, 140, MaximumTimelineHeight) - timelineFooterHeight
            - ExtraTimelineToolbarHeight(ActionColumnWidth) - (JointInspectionActive ? 64 : 0) - 10);
        private Rect previewSplitterRect;
        private float splitStartY, splitStartHeight;
        private float MaximumTimelineHeight => Mathf.Max(100, WorkspaceHeight - 270 - ShellExtraToolbarHeight);

        private void DrawPreviewSplitter()
        {
            Rect bar = GUILayoutUtility.GetRect(10, 10, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                previewSplitterRect = new Rect(GUIUtility.GUIToScreenPoint(bar.position) - guiOrigin, bar.size);
            int id = GUIUtility.GetControlID("WorkbenchPreviewSplit".GetHashCode(), FocusType.Passive, bar);
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeVertical);
            EditorGUI.DrawRect(bar, new Color(.22f, .26f, .28f));
            EditorGUI.DrawRect(new Rect(bar.center.x - 22, bar.center.y - 1, 44, 2), new Color(.6f, .69f, .72f));
            GUI.Label(bar, new GUIContent("", "上下拖动：调整三维预览与时间轴大小；双击恢复默认布局"));
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && bar.Contains(e.mousePosition))
            {
                if (e.clickCount == 2) { timelineHeight = 240; actionScroll = Vector2.zero; }
                else { GUIUtility.hotControl = id; splitStartY = e.mousePosition.y; splitStartHeight = Mathf.Clamp(timelineHeight, 140, MaximumTimelineHeight); }
                e.Use(); Repaint();
            }
            if (GUIUtility.hotControl != id) return;
            if (e.type == EventType.MouseDrag)
            {
                timelineHeight = Mathf.Clamp(splitStartHeight - (e.mousePosition.y - splitStartY), 140, MaximumTimelineHeight);
                e.Use(); Repaint();
            }
            if (e.type == EventType.MouseUp || e.type == EventType.Ignore)
            { GUIUtility.hotControl = 0; e.Use(); SaveSequenceWorkspace(); }
        }

        private void MoveItem(Mark mark, float time)
        {
            var clip = Visuals?.Clips.Find(c => c.Id == mark.Id);
            if (clip != null) { Undo.RecordObject(presentation, "移动素材片段"); clip.First = ActionVisuals.Frame(time); return; }
            var pose = Visuals?.Pose.Poses.FirstOrDefault(p => p.Id == mark.Id);
            if (pose != null) { Undo.RecordObject(presentation, "移动姿势"); pose.Time = time; return; }
            if (mark.Edit == MarkEdit.None && (!Sword || Shown.Get((SwordMove)action).Score == null)) return;
            if (!Sword || Shown.Get((SwordMove)action).Score == null || mark.Edit != MarkEdit.None) { EditMark(mark.Edit, time); return; }
            Undo.RecordObject(draft, "移动关键帧或事件");
            var s = draft.Data.Get((SwordMove)action); var score = s.Score;
            foreach (var p in score.Poses) if (p.Id == mark.Id) p.Time = time;
            foreach (var sound in score.Sounds) if (sound.Id == mark.Id) sound.Time = time - (sound.FollowContact ? s.VisualContact : 0);
            foreach (var trail in score.Trails)
            {
                if (mark.Id == trail.Id + ".start") trail.Start = Mathf.Min(time, trail.End);
                if (mark.Id == trail.Id + ".end") trail.End = Mathf.Max(time, trail.Start + 1f / 60);
            }
            if (score.Hits != null) foreach (var hit in score.Hits)
            {
                float offset = hit.FollowContact ? s.Windup : 0;
                float frame = score.UseAttackShapes ? 1f / 60f : 0f;
                float desired = score.UseAttackShapes ? Mathf.Round(time * 60f) / 60f : time;
                if (mark.Id == hit.Id + ".start") hit.Start = Mathf.Min(desired - offset, hit.End - frame);
                if (mark.Id == hit.Id + ".end") hit.End = Mathf.Max(desired - offset, hit.Start + frame);
            }
        }

        private void DrawSequenceCommands()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("添加", WorkbenchChrome.Secondary, GUILayout.Width(42))) ShowSequenceMenu(seconds, null);
                if (GUILayout.Button("轨道显示", WorkbenchChrome.Button, GUILayout.Width(65)))
                {
                    var menu = new GenericMenu();
                    for (int i = 0; i < Rows.Length; i++)
                    {
                        int row = i; menu.AddItem(new GUIContent(Rows[i]), !hiddenRows.Contains(row), () =>
                        { if (!hiddenRows.Remove(row)) hiddenRows.Add(row); Repaint(); });
                    }
                    menu.ShowAsContext();
                }
                GUILayout.Label(hasSelected ? selectedMark.Label : "右键添加 · 中键平移 · Ctrl 滚轮缩放", EditorStyles.miniLabel);
                if (hasSelected && selectedMark.Sound.HasValue && GUILayout.Button("单听", WorkbenchChrome.Button, GUILayout.Width(42)))
                { StopPlayback(); WorkbenchPresentation.Audition(ShownPresentation, selectedMark.Sound.Value); }
            }
            if (!ShowActionSidebars && Sword && selectedItems.Count == 1) DrawSelectedItem(selectedItems.First());
        }

        private void ShowSequenceMenu(float time, Mark? mark)
        {
            var menu = new GenericMenu();
            if (Sword && action < 4 && !baseline)
            {
                menu.AddItem(new GUIContent("添加/姿势关键帧"), false, () => AddPose(time));
                if (action < 3) menu.AddItem(new GUIContent("添加/挥刀声音"), false, () => AddSound(time));
                if (action < 3) menu.AddItem(new GUIContent("添加/攻击区间"), false, () => AddHit(time));
                menu.AddItem(new GUIContent("添加/刀光区间"), false, () => AddTrail(time));
                if (mark.HasValue)
                {
                    var editable = PromoteEditableMark(mark.Value);
                    selectedItems.Clear(); selectedItems.Add(editable.Id); selectedMark = editable; hasSelected = true;
                }
                if (selectedItems.Count > 0)
                {
                    menu.AddItem(new GUIContent("复制"), false, CopySequence);
                    menu.AddItem(new GUIContent("复制到下一帧"), false, () => { CopySequence(); PasteSequence(time + 1f / 60); });
                    menu.AddItem(new GUIContent("启用或停用选择"), false, ToggleSelected);
                    menu.AddItem(new GUIContent("删除选择"), false, DeleteSelected);
                    if (selectedItems.Count > 1)
                    {
                        menu.AddItem(new GUIContent("拉伸选择/半长"), false, () => StretchSelected(.5f));
                        menu.AddItem(new GUIContent("拉伸选择/双长"), false, () => StretchSelected(2f));
                    }
                }
                if (!string.IsNullOrEmpty(clipboard)) menu.AddItem(new GUIContent("粘贴"), false, () => PasteSequence(time));
            }
            if (!baseline && selectedItems.Count > 1)
                menu.AddItem(new GUIContent("将选择编为一组"), false, () =>
                {
                    EditVisuals("编组"); var seq = EnsureVisuals();
                    seq.Groups.RemoveAll(g => g.Members.Any(selectedItems.Contains));
                    seq.Groups.Add(new VisualGroup { Members = selectedItems.ToList() });
                });
            if (!baseline && Visuals != null && Visuals.Groups.Any(g => g.Members.Any(selectedItems.Contains)))
                menu.AddItem(new GUIContent("解除编组"), false, () => { EditVisuals("解除编组"); Visuals.Groups.RemoveAll(g => g.Members.Any(selectedItems.Contains)); });
            int row = mark?.Row ?? timelineRow;
            if (row == 5) menu.AddItem(new GUIContent("试听静音此轨"), mutedRows.Contains(row), () => { if (!mutedRows.Remove(row)) mutedRows.Add(row); RestartTimelineAudio(); });
            menu.AddItem(new GUIContent("聚焦全部"), false, FitTimeline);
            menu.ShowAsContext();
        }
        private void StretchSelected(float scale)
        {
            var items = marks.Where(m => selectedItems.Contains(m.Id) && !lockedRows.Contains(m.Row)).ToArray();
            if (items.Length < 2) return;
            float first = items.Min(m => m.Time);
            Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
            foreach (var m in items.OrderBy(m => scale > 1 ? -m.Time : m.Time)) MoveItem(m, first + (m.Time - first) * scale);
            Undo.CollapseUndoOperations(group);
        }

        private Mark PromoteEditableMark(Mark mark)
        {
            if (!Sword || baseline || action >= 4 || draft.Data.Get((SwordMove)action).Score != null ||
                !(mark.Row == 6 || mark.Row == 5 && action < 3)) return mark;
            Undo.RecordObject(draft, "创建可编辑动作轨道");
            EditableScore(); BuildMarks();
            return marks.Where(m => m.Row == mark.Row).OrderBy(m => Mathf.Abs(m.Time - mark.Time)).FirstOrDefault();
        }

        private void AddPose(float time)
        {
            Undo.RecordObject(draft, "记录姿势");
            var score = EditableScore();
            SeedPoseEndpoints(score);
            var key = score.Poses.FirstOrDefault(p => Mathf.Abs(p.Time - time) < .00001f);
            if (key == null)
            {
                key = new ActionPoseKey { Time = time, Pose = score.SamplePose(time) };
                score.Poses = score.Poses.Append(key).ToArray();
            }
            selectedItems.Clear(); selectedItems.Add(key.Id);
        }
        private void SeedPoseEndpoints(ActionScore score)
        {
            if (score.Poses.Length == 0) score.Poses = new[] { new ActionPoseKey { Time = 0 }, new ActionPoseKey { Time = Duration() } };
        }
        private void AddSound(float time)
        {
            Undo.RecordObject(draft, "添加音效事件"); var s = draft.Data.Get((SwordMove)action); var score = EditableScore();
            score.Sounds = score.Sounds.Append(new ActionSound { Cue = CombatAudioTimeline.BladeCue((SwordMove)action), Time = time - s.VisualContact }).ToArray();
        }
        private void AddTrail(float time)
        {
            Undo.RecordObject(draft, "添加刀光区间"); var score = EditableScore();
            score.Trails = score.Trails.Append(new ActionEffectWindow { Start = time, End = time + .1f }).ToArray();
        }
        private void AddHit(float time)
        {
            Undo.RecordObject(draft, "添加攻击区间"); var s = draft.Data.Get((SwordMove)action); var score = EditableScore();
            if (!score.CustomHits && !score.UseAttackShapes) { score.Hits = new[] { new ActionHitWindow { Start = 0, End = s.ActiveSeconds } }; score.CustomHits = true; }
            var hits = score.Hits ?? Array.Empty<ActionHitWindow>();
            var added = new ActionHitWindow { Start = time - s.Windup, End = time - s.Windup + .1f, Group = "第" + (hits.Length + 1) + "刀" };
            if (score.UseAttackShapes)
            {
                added.AttackShapes = new[] { NewMeleeShape() };
                collisionExpanded = true;
                collisionWindow = added.Id;
                collisionShape = added.AttackShapes[0].Id;
            }
            score.Hits = hits.Append(added).ToArray();
        }
        private void DeleteSelected()
        {
            if (baseline) return;
            if (Visuals != null)
            {
                Undo.RecordObject(presentation, "删除选择");
                Visuals.Clips.RemoveAll(c => selectedItems.Contains(c.Id) && !lockedRows.Contains(c.Sound ? 5 : 1));
                if (!lockedRows.Contains(1)) Visuals.Pose.Poses = Visuals.Pose.Poses.Where(k => !selectedItems.Contains(k.Id)).ToArray();
            }
            if (!Sword) { selectedItems.Clear(); hasSelected = false; return; }
            Undo.RecordObject(draft, "删除选择"); var score = EditableScore();
            score.Poses = score.Poses.Where(x => !selectedItems.Contains(x.Id) || lockedRows.Contains(1)).ToArray();
            score.Sounds = score.Sounds.Where(x => !selectedItems.Contains(x.Id) || lockedRows.Contains(5)).ToArray();
            score.Trails = score.Trails.Where(x => !(selectedItems.Contains(x.Id + ".start") || selectedItems.Contains(x.Id + ".end")) || lockedRows.Contains(6)).ToArray();
            if (score.Hits != null) score.Hits = score.Hits.Where(x => !(selectedItems.Contains(x.Id + ".start") || selectedItems.Contains(x.Id + ".end")) || lockedRows.Contains(2)).ToArray();
            var settings = draft.Data.Get((SwordMove)action);
            foreach (var mark in marks.Where(m => selectedItems.Contains(m.Id) && !lockedRows.Contains(m.Row)))
            {
                if (mark.Row == 3) settings.AllowMoveCancel = false;
                if (mark.Row == 4) settings.AllowAttackChain = false;
                if (mark.Row == 7) settings.HasArmor = false;
                if (mark.Edit == MarkEdit.BladeSound) score.Sounds = Array.Empty<ActionSound>();
                if (mark.Edit == MarkEdit.TrailOn || mark.Edit == MarkEdit.TrailOff) score.Trails = Array.Empty<ActionEffectWindow>();
                if (mark.Row == 0 || mark.Edit == MarkEdit.Contact) status = "阶段边界保留，可拖动修改；内容和可选窗口支持删除";
            }
            draft.Data.Set((SwordMove)action, settings);
            selectedItems.Clear(); hasSelected = false;
        }
        private void ToggleSelected()
        {
            if (!Sword || baseline) return;
            Undo.RecordObject(draft, "启停选择"); var score = EditableScore();
            foreach (var p in score.Poses) if (selectedItems.Contains(p.Id) && !lockedRows.Contains(1)) p.Enabled = !p.Enabled;
            foreach (var s in score.Sounds) if (selectedItems.Contains(s.Id) && !lockedRows.Contains(5)) s.Enabled = !s.Enabled;
            foreach (var t in score.Trails) if ((selectedItems.Contains(t.Id + ".start") || selectedItems.Contains(t.Id + ".end")) && !lockedRows.Contains(6)) t.Enabled = !t.Enabled;
            if (score.Hits != null) foreach (var h in score.Hits) if ((selectedItems.Contains(h.Id + ".start") || selectedItems.Contains(h.Id + ".end")) && !lockedRows.Contains(2)) h.Enabled = !h.Enabled;
        }
        private void CopySequence()
        {
            if (!Sword) return;
            var score = EditableScore();
            clipboard = JsonUtility.ToJson(new ActionScore
            {
                Poses = score.Poses.Where(p => selectedItems.Contains(p.Id)).ToArray(),
                Sounds = score.Sounds.Where(p => selectedItems.Contains(p.Id)).ToArray(),
                Trails = score.Trails.Where(p => selectedItems.Contains(p.Id + ".start") || selectedItems.Contains(p.Id + ".end")).ToArray(),
                Hits = score.Hits?.Where(p => selectedItems.Contains(p.Id + ".start") || selectedItems.Contains(p.Id + ".end")).ToArray()
            });
        }
        private void PasteSequence(float time)
        {
            if (!Sword || baseline || string.IsNullOrEmpty(clipboard)) return;
            var copy = JsonUtility.FromJson<ActionScore>(clipboard);
            var settings = draft.Data.Get((SwordMove)action);
            float first = float.PositiveInfinity;
            foreach (var p in copy.Poses) first = Mathf.Min(first, p.Time);
            foreach (var p in copy.Sounds) first = Mathf.Min(first, p.At(settings));
            foreach (var p in copy.Trails) first = Mathf.Min(first, p.Start);
            if (copy.Hits != null) foreach (var p in copy.Hits) first = Mathf.Min(first, p.From(settings));
            if (float.IsPositiveInfinity(first)) return;
            Undo.RecordObject(draft, "粘贴动作内容"); var score = EditableScore(); float shift = time - first;
            foreach (var p in copy.Poses) { p.Id = Guid.NewGuid().ToString("N"); p.Time += shift; }
            foreach (var p in copy.Sounds) { p.Id = Guid.NewGuid().ToString("N"); p.Time += shift; }
            foreach (var p in copy.Trails) { p.Id = Guid.NewGuid().ToString("N"); p.Start += shift; p.End += shift; }
            var groups = new Dictionary<string, string>();
            if (copy.Hits != null) foreach (var p in copy.Hits)
            {
                p.Id = Guid.NewGuid().ToString("N"); p.Start += shift; p.End += shift;
                if (!groups.TryGetValue(p.Group, out string group)) groups[p.Group] = group = p.Group + "-副本" + Guid.NewGuid().ToString("N").Substring(0, 4);
                p.Group = group;
                if (p.AttackShapes == null) continue;
                for (int i = 0; i < p.AttackShapes.Length; i++)
                    p.AttackShapes[i] = CombatShapeAuthoring.Duplicate(p.AttackShapes[i]);
            }
            score.Poses = score.Poses.Concat(copy.Poses).ToArray();
            score.Sounds = score.Sounds.Concat(copy.Sounds).ToArray();
            score.Trails = score.Trails.Concat(copy.Trails).ToArray();
            if (copy.Hits != null && copy.Hits.Length > 0)
            {
                if (!score.CustomHits && !score.UseAttackShapes)
                {
                    score.Hits = new[] { new ActionHitWindow { Start = 0, End = settings.ActiveSeconds } };
                    score.CustomHits = true;
                }
                score.Hits = (score.Hits ?? Array.Empty<ActionHitWindow>()).Concat(copy.Hits).ToArray();
            }
        }
        private void SequenceKeys()
        {
            var e = Event.current;
            if (GraphOwnsShortcuts || e.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return;
            if (e.keyCode == KeyCode.Escape && pointerMode != 0)
            {
                if (pointerMode == 1) Undo.RevertAllDownToGroup(sequenceUndo);
                if (pointerMode == 2) viewStart = dragScale;
                if (pointerMode == 4 || pointerMode == 6) { loopFrom = loopBeforeDrag.x; loopUntil = loopBeforeDrag.y; }
                GUIUtility.hotControl = 0; pointerMode = 0;
            }
            else if (e.keyCode == KeyCode.F)
            {
                var selected = marks.Where(m => selectedItems.Contains(m.Id)).Select(m => m.Time).ToArray();
                if (selected.Length == 0) FitTimeline();
                else { float lo = selected.Min(), hi = selected.Max(); viewLength = Mathf.Max(.12f, hi - lo + .12f); viewStart = Mathf.Max(-.1f, lo - .06f); }
            }
            else if (e.keyCode == KeyCode.Home) { StopPlayback(); seconds = 0; viewStart = 0; }
            else if (viewport?.TransformDragging == true && (e.keyCode == KeyCode.W || e.keyCode == KeyCode.E || e.keyCode == KeyCode.R)) return;
            else if ((editControls || ViewportObject != null) && e.keyCode == KeyCode.W) { rotateControl = false; scaleObject = false; }
            else if ((editControls || ViewportObject != null) && e.keyCode == KeyCode.E) { rotateControl = true; scaleObject = false; }
            else if (ViewportObject != null && e.keyCode == KeyCode.R) scaleObject = true;
            else if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) DeleteSelected();
            else if ((e.control || e.command) && e.keyCode == KeyCode.C) CopySequence();
            else if ((e.control || e.command) && e.keyCode == KeyCode.V) PasteSequence(seconds);
            else if ((e.control || e.command) && e.keyCode == KeyCode.D) { CopySequence(); PasteSequence(seconds + 1f / 60); }
            else return;
            e.Use();
        }
        private void DrawSelectedItem(string id)
        {
            var score = Shown.Get((SwordMove)action).Score;
            if (score == null) return;
            var so = new SerializedObject(baseline ? referenceView : draft);
            string prefix = "Data." + Id + ".Score.";
            string list = score.Poses.Any(p => p.Id == id) ? "Poses" : score.Sounds.Any(s => s.Id == id) ? "Sounds" :
                score.Hits != null && score.Hits.Any(h => id.StartsWith(h.Id, StringComparison.Ordinal)) ? "Hits" : "Trails";
            var array = so.FindProperty(prefix + list);
            if (array == null) return;
            for (int i = 0; i < array.arraySize; i++)
            {
                var item = array.GetArrayElementAtIndex(i);
                string itemId = item.FindPropertyRelative("Id").stringValue;
                if (id != itemId && id != itemId + ".start" && id != itemId + ".end") continue;
                using (new EditorGUI.DisabledScope(baseline || lockedRows.Contains(list == "Poses" ? 1 : list == "Sounds" ? 5 : list == "Hits" ? 2 : 6)))
                {
                    var enabled = item.FindPropertyRelative("Enabled");
                    EditorGUILayout.PropertyField(enabled, new GUIContent("当前内容启用"));
                    if (list == "Sounds")
                    {
                        var cue = item.FindPropertyRelative("Cue");
                        var labels = ((CombatCue[])Enum.GetValues(typeof(CombatCue))).Select(WorkbenchPresentation.CueLabel).ToArray();
                        cue.enumValueIndex = WorkbenchChrome.Popup("声音", cue.enumValueIndex, labels);
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("FollowContact"), new GUIContent("跟随命中时刻"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Time"), new GUIContent("时间 / 偏移 (s)"));
                    }
                    if (list == "Poses") EditorGUILayout.PropertyField(item.FindPropertyRelative("Interpolation"), new GUIContent("过渡"));
                    if (list == "Poses")
                    {
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Time"), new GUIContent("时刻 (s)"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("HandInTangent"), new GUIContent("右手入切线 (m)"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("HandOutTangent"), new GUIContent("右手出切线 (m)"));
                        EditorGUILayout.LabelField("将过渡设为 Bezier，切线控制右手到下一姿势的弧线；刀锋轨迹可在视图中查看。", EditorStyles.wordWrappedMiniLabel);
                    }
                    if (list == "Trails")
                    {
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Start"), new GUIContent("开始 (s)"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("End"), new GUIContent("结束 (s)"));
                    }
                    if (list == "Hits")
                    {
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Group"), new GUIContent("伤害组"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Start"), new GUIContent("开始偏移 (s)"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("End"), new GUIContent("结束偏移 (s)"));
                    }
                }
                so.ApplyModifiedProperties(); break;
            }
        }
    }
}
