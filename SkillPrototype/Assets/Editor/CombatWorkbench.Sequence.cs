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
        private int timelineRow = 1;
        private Vector2 verticalScroll;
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
            targetedTimelineRow = null;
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
            RevealTimelineTime(seconds);
        }

        private void FitTimeline()
        {
            viewStart = 0;
            viewLength = Mathf.Max(.1f, Duration());
        }

        private void DrawTimeline()
        {
            int control = GUIUtility.GetControlID(0xC5847, FocusType.Passive);
            BuildMarks();
            RestoreTimelineMark();
            if (viewLength <= 0f) FitTimeline();
            DrawTimelineToolbar();
            float length = Mathf.Max(.04f, viewLength);
            float left = Mathf.Clamp(ActionColumnWidth * .36f, 112f, 128f);
            const float rowHeight = TimelineRowHeight, ruler = TimelineRulerHeight;
            if (JointInspectionActive) DrawJointInspectionTracks(length, left);
            DrawGameplayLane(length, left);
            DrawHurtboxLane(length, left);
            float extras = (Sword && !baseline ? 22f : 0f) + (JointInspectionActive ? 43f : 0f);
            if (Sword && !drawingGraphTimeline && (CurrentHurtboxWindows.Length > 0 || collisionExpanded && PlayerCollisionPreview.Enabled))
                extras += 22f;
            float room = floatingBodySize.y - TimelineToolbarHeight - extras - 31f;
            float canvasHeight = floatingBodySize.y > 0f ? Mathf.Max(92f, room) : drawingGraphTimeline ? GraphTimelineHeight : timelineHeight;
            Rect area = GUILayoutUtility.GetRect(100, canvasHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) timelineRect = new Rect(GUIUtility.GUIToScreenPoint(area.position) - guiOrigin, area.size);
            Rect content = new Rect(area.x + left, area.y, Mathf.Max(1f, area.width - left - 8f), area.height - TimelineScrollHeight);
            HandleDrop(content, VisualSocket.Body, Mathf.Max(0, viewStart + (Event.current.mousePosition.x - content.x) / content.width * length), true);
            if (SelectedObject is VisualAttachment selectedAttachment && selectedAttachment.Target != VisualTarget.Effect)
            {
                WorkbenchChrome.Paint(new Rect(area.x, area.y, area.width, 19f), WorkbenchChrome.Surface);
                GUI.Label(new Rect(area.x + 10f, area.y, left - 15f, 19f), "对象可见性", WorkbenchChrome.Hint);
                DrawObjectTrack(selectedAttachment, new Rect(content.x, area.y, content.width, 19f), length);
                area.yMin += 19f;
                content.yMin += 19f;
            }
            Rect scrollbar = new Rect(content.x, area.yMax - 14f, content.width, 14f);
            float X(float t) => content.x + (t - viewStart) / length * content.width;
            float Time(float x) => viewStart + (x - content.x) / content.width * length;
            var settings = Sword ? Shown.Get((SwordMove)action) : default;
            if (Event.current.type == EventType.Repaint)
            {
                rulerProbe = GUIUtility.GUIToScreenPoint(new Vector2(content.x + content.width * .4f, content.y + 8f)) - guiOrigin;
                timelineCanvasOriginForCheck = GUIUtility.GUIToScreenPoint(content.position) - guiOrigin;
                float playheadY = content.y + ruler + Mathf.Min(12f, (content.height - ruler) * .5f);
                timelinePlayheadForCheck = GUIUtility.GUIToScreenPoint(new Vector2(X(ViewportSeconds), playheadY)) - guiOrigin;
                timelineScrollForCheck = GUIUtility.GUIToScreenPoint(new Vector2(scrollbar.x + scrollbar.width * .18f, scrollbar.center.y)) - guiOrigin;
                if (Sword) windupDragForCheck = GUIUtility.GUIToScreenPoint(
                    new Vector2(X(settings.Windup), area.y + ruler + rowHeight * .5f - verticalScroll.y)) - guiOrigin;
                timelinePixelsPerSecondForCheck = content.width / length * layoutScale;
            }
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
            Event e = Event.current;
            WorkbenchChrome.Paint(area, WorkbenchChrome.Recess);
            DrawTimelineTrackNames(area, content, ruler, rowHeight, settings.Score);
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                if (e.control || e.command)
                {
                    float anchor = Time(Mathf.Clamp(e.mousePosition.x, content.xMin, content.xMax));
                    float ratio = (anchor - viewStart) / length;
                    viewLength = Mathf.Clamp(length * Mathf.Pow(1.15f, e.delta.y), .04f, 120f);
                    viewStart = Mathf.Max(-.1f, anchor - ratio * viewLength);
                }
                else if (e.shift || Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y))
                {
                    float wheel = Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y) ? e.delta.x : e.delta.y;
                    viewStart = Mathf.Clamp(viewStart + wheel * length * .06f, -.1f, Mathf.Max(0f, Duration() - length * .1f));
                }
                else verticalScroll.y = Mathf.Clamp(verticalScroll.y + e.delta.y * 13, 0, Mathf.Max(0, totalRows * rowHeight + ruler - content.height));
                e.Use(); Repaint();
            }
            float playX = X(ViewportSeconds) - content.x;
            TimelineHit hit;
            GUI.BeginClip(content);
            try
            {
                DrawTimelineRuler(content, ruler, length, playX);
                DrawTimelinePhases(content, ruler, rowHeight, length, settings);
                hit = DrawTimelineEvents(content, ruler, rowHeight, length, settings.Score);
            }
            finally { GUI.EndClip(); }
            DrawTimelineEffectLanes(effectLayers, area, content, rowCount, ruler, rowHeight, length);
            DrawTimelinePlayhead(content, ruler, playX);
            if (timelineGesture == TimelineGesture.Marquee && timelineGestureMoved && e.type == EventType.Repaint)
                GUI.Box(selectionBox, GUIContent.none, "SelectionRect");
            HandleTimelinePointer(control, content, ruler, rowHeight, length, hit);
            DrawTimeNavigator(scrollbar, length);
            DrawSequenceCommands();
            SequenceKeys();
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
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                if (GUILayout.Button(new GUIContent("添加", "右键添加 · 中键平移 · Ctrl 滚轮缩放"), WorkbenchChrome.Secondary,
                    GUILayout.Width(42))) ShowSequenceMenu(seconds);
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
                if (timelineGesture == TimelineGesture.Edit && timelineUndoOpen)
                {
                    int frame = ActionVisuals.Frame(timelinePressedHit.Mark.Time + timelineAppliedDelta);
                    int change = frame - ActionVisuals.Frame(timelinePressedHit.Mark.Time);
                    GUILayout.Label($"{timelinePressedHit.Mark.Label}   {frame} 帧（{change:+0;-0;0}）", EditorStyles.miniBoldLabel);
                }
                else if (hasSelected)
                    GUILayout.Label(new GUIContent(selectedMark.Label, selectedMark.Label), WorkbenchChrome.Hint, GUILayout.MinWidth(0f));
                else if (ActionColumnWidth > 430f)
                    GUILayout.Label("拖标尺定位 · 拖空白框选 · 拖片段边缘修剪", WorkbenchChrome.Hint);
                GUILayout.FlexibleSpace();
                if (hasSelected && selectedMark.Sound.HasValue && GUILayout.Button("单听", WorkbenchChrome.Button, GUILayout.Width(42)))
                { StopPlayback(); WorkbenchPresentation.Audition(ShownPresentation, selectedMark.Sound.Value); }
            }
            if (Sword && selectedItems.Count == 1 && !floatFrames.Exists(frame => frame.Tool == FloatTool.Parameters && !frame.Collapsed))
                DrawSelectedItem(selectedItems.First());
        }

        private void ShowSequenceMenu(float time)
        {
            var menu = new GenericMenu();
            if (Sword && action < 4 && !baseline)
            {
                menu.AddItem(new GUIContent("添加/姿势关键帧"), false, () => AddPose(time));
                if (action < 3) menu.AddItem(new GUIContent("添加/挥刀声音"), false, () => AddSound(time));
                if (action < 3) menu.AddItem(new GUIContent("添加/攻击区间"), false, () => AddHit(time));
                menu.AddItem(new GUIContent("添加/刀光区间"), false, () => AddTrail(time));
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
            int row = timelineRow;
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
            if (baseline || selectedItems.Count == 0) return;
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
            if (!Sword || baseline || selectedItems.Count == 0) return;
            Undo.RecordObject(draft, "启停选择"); var score = EditableScore();
            var ids = ResolveTimelineScoreSelection(score);
            foreach (var p in score.Poses) if (ids.Contains(p.Id) && !lockedRows.Contains(1)) p.Enabled = !p.Enabled;
            foreach (var s in score.Sounds) if (ids.Contains(s.Id) && !lockedRows.Contains(5)) s.Enabled = !s.Enabled;
            foreach (var t in score.Trails) if ((ids.Contains(t.Id + ".start") || ids.Contains(t.Id + ".end")) && !lockedRows.Contains(6)) t.Enabled = !t.Enabled;
            if (score.Hits != null) foreach (var h in score.Hits) if ((ids.Contains(h.Id + ".start") || ids.Contains(h.Id + ".end")) && !lockedRows.Contains(2)) h.Enabled = !h.Enabled;
            selectedItems.UnionWith(ids);
            BuildMarks();
            selectedItems.RemoveWhere(id => !marks.Any(mark => mark.Id == id));
            RefreshTimelineSelection();
        }
        private void CopySequence()
        {
            if (!Sword) return;
            var settings = Shown.Get((SwordMove)action);
            var score = settings.Score ?? ActionScore.FromLegacy((SwordMove)action, settings, ShownPresentation);
            var ids = ResolveTimelineScoreSelection(score);
            clipboard = JsonUtility.ToJson(new ActionScore
            {
                Poses = score.Poses.Where(p => ids.Contains(p.Id)).ToArray(),
                Sounds = score.Sounds.Where(p => ids.Contains(p.Id)).ToArray(),
                Trails = score.Trails.Where(p => ids.Contains(p.Id + ".start") || ids.Contains(p.Id + ".end")).ToArray(),
                Hits = score.Hits?.Where(p => ids.Contains(p.Id + ".start") || ids.Contains(p.Id + ".end")).ToArray()
            });
        }

        private HashSet<string> ResolveTimelineScoreSelection(ActionScore score)
        {
            var ids = new HashSet<string>(selectedItems);
            foreach (var mark in marks)
            {
                if (!selectedItems.Contains(mark.Id)) continue;
                if (mark.Edit == MarkEdit.BladeSound && mark.Sound.HasValue)
                    foreach (var sound in score.Sounds)
                        if (sound.Cue == mark.Sound.Value) ids.Add(sound.Id);
                if (mark.Edit == MarkEdit.TrailOn || mark.Edit == MarkEdit.TrailOff)
                    foreach (var trail in score.Trails)
                        ids.Add(trail.Id + (mark.Edit == MarkEdit.TrailOn ? ".start" : ".end"));
            }
            return ids;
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
            if (floatFocus != FloatTool.Timeline || e.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return;
            if (e.keyCode == KeyCode.Escape && CancelTimelineGesture())
            {
                e.Use();
                Repaint();
                return;
            }
            if (GUIUtility.hotControl != 0) return;

            bool command = e.control || e.command;
            bool plainKey = !command && !e.alt;
            if (plainKey && e.keyCode == KeyCode.Space) TogglePlayback();
            else if (plainKey && (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow))
            {
                int frames = e.shift ? TimelineFastStep : 1;
                StepTimelineFrame(e.keyCode == KeyCode.LeftArrow ? -frames : frames);
            }
            else if (plainKey && (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow))
                JumpTimelineEvent(e.keyCode == KeyCode.DownArrow);
            else if (plainKey && e.keyCode == KeyCode.F)
            {
                var selected = marks.Where(m => selectedItems.Contains(m.Id)).Select(m => m.Time).ToArray();
                if (selected.Length == 0) FitTimeline();
                else { float lo = selected.Min(), hi = selected.Max(); viewLength = Mathf.Max(.12f, hi - lo + .12f); viewStart = Mathf.Max(-.1f, lo - .06f); }
            }
            else if (plainKey && e.keyCode == KeyCode.Home) { StopPlayback(); seconds = 0; viewStart = 0; }
            else if (viewport?.TransformDragging == true && (e.keyCode == KeyCode.W || e.keyCode == KeyCode.E || e.keyCode == KeyCode.R)) return;
            else if (plainKey && (editControls || ViewportObject != null) && e.keyCode == KeyCode.W) SetSceneTransform(SceneTool.Move);
            else if (plainKey && (editControls || ViewportObject != null) && e.keyCode == KeyCode.E) SetSceneTransform(SceneTool.Rotate);
            else if (plainKey && ViewportObject != null && e.keyCode == KeyCode.R) SetSceneTransform(SceneTool.Scale);
            else if (plainKey && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)) DeleteSelected();
            else if (command && e.keyCode == KeyCode.C) CopySequence();
            else if (command && e.keyCode == KeyCode.V) PasteSequence(seconds);
            else if (command && e.keyCode == KeyCode.D) { CopySequence(); PasteSequence(seconds + 1f / 60); }
            else return;
            e.Use();
            Repaint();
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
