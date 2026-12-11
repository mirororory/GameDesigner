using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float TimelineRowHeight = 26f, TimelineRulerHeight = 24f, TimelineScrollHeight = 15f;
        private readonly Dictionary<string, TimelineHit> timelineRangeEdges = new Dictionary<string, TimelineHit>();
        private GUIStyle timelinePlayheadLabel, timelineTrackLabel;
        private int? targetedTimelineRow;
        private static GUIStyle timelineRangeLabel;

        private void DrawTimelineTrackNames(Rect area, Rect content, float ruler, float rowHeight, ActionScore score)
        {
            float labelWidth = content.xMin - area.xMin;
            var heading = new Rect(area.xMin, area.yMin, labelWidth, ruler);
            WorkbenchChrome.Paint(heading, WorkbenchChrome.BarColor);
            GUI.Label(new Rect(heading.x + 10f, heading.y, heading.width - 14f, heading.height), "轨道", EditorStyles.miniBoldLabel);
            WorkbenchChrome.Paint(new Rect(content.xMin - 1f, area.yMin, 1f, area.height - TimelineScrollHeight), WorkbenchChrome.Divider);
            WorkbenchChrome.Paint(new Rect(area.x, area.yMin + ruler - 1f, labelWidth, 1f), WorkbenchChrome.Divider);
            var rows = Rect.MinMaxRect(area.xMin, area.yMin + ruler, area.xMax, content.yMax);
            var label = timelineTrackLabel ??= new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, fontSize = 11 };
            bool compact = labelWidth < 116f;
            label.fontSize = compact ? 10 : 11;
            for (int i = 0; i < Rows.Length; i++)
            {
                int index = rowPositions[i];
                if (index < 0) continue;
                float y = rows.y + index * rowHeight - verticalScroll.y;
                if (y < rows.y - .01f || y + rowHeight > rows.yMax + .01f) continue;
                var tint = TrackColors[i];
                bool active = i == timelineRow;
                float stripes = index % 2 == 0 ? .64f : .46f;
                Color rowColor = Color.Lerp(WorkbenchChrome.Recess, WorkbenchChrome.Surface, stripes);
                Color labelColor = active ? Color.Lerp(WorkbenchChrome.Surface, tint, .14f) : WorkbenchChrome.Surface;
                WorkbenchChrome.Paint(new Rect(content.xMin, y, content.width, rowHeight - 1f),
                    active ? Color.Lerp(rowColor, tint, .07f) : rowColor);
                WorkbenchChrome.Paint(new Rect(rows.x, y, labelWidth - 1f, rowHeight - 1f), labelColor);
                if (active) WorkbenchChrome.Paint(new Rect(rows.x, y + 3f, 2f, rowHeight - 6f), tint);
                bool enabled = !Sword || ActionScore.Enabled(score, i);
                bool editable = Sword && action < 4 && i > 0;
                bool locked = lockedRows.Contains(i);
                PaintTimelineShape(new Rect(rows.x + 7f, y + 10f, 6f, 6f),
                    enabled ? tint : Color.Lerp(tint, WorkbenchChrome.Divider, .75f), 2f);
                float controlWidth = compact ? 16f : 20f;
                var lockField = new Rect(content.xMin - controlWidth - 5f, y + 4f, controlWidth, 18f);
                var power = new Rect(lockField.x - controlWidth - 4f, y + 4f, controlWidth, 18f);
                float nameStart = rows.x + (compact ? 16f : 19f);
                var name = Rect.MinMaxRect(nameStart, y, (editable ? power.xMin : lockField.xMin) - 3f, y + rowHeight);
                using (new EditorGUI.DisabledScope(!enabled))
                {
                    if (GUI.Button(name, new GUIContent(Rows[i], "选定此轨道，↑／↓ 跳转轨道事件"), label))
                    {
                        targetedTimelineRow = timelineRow = i;
                        selectedItems.Clear();
                        hasSelected = false;
                        rememberedTimelineMark = gameplaySelection = selectedObjectId = null;
                        Repaint();
                    }
                }
                if (editable)
                {
                    using var disabled = new EditorGUI.DisabledScope(baseline);
                    if (DrawTimelineEyeButton(power, enabled, enabled ? "停用轨道" : "启用轨道"))
                    {
                        Undo.RecordObject(draft, "启停轨道");
                        EditableScore().Rows[i].Enabled = !enabled;
                    }
                }
                if (DrawTimelineLockButton(lockField, locked, locked ? "解除轨道锁定" : "锁定轨道"))
                {
                    if (locked) lockedRows.Remove(i);
                    else lockedRows.Add(i);
                }
            }
        }

        private static int TimelineTickInterval(float seconds, float width)
        {
            float requested = Mathf.Max(1f, seconds * 60f * 55f / Mathf.Max(1f, width));
            int magnitude = Mathf.Max(1, Mathf.RoundToInt(Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(requested)))));
            float units = requested / magnitude;
            return magnitude * (units <= 1f ? 1 : units <= 2f ? 2 : units <= 5f ? 5 : 10);
        }

        private void DrawTimelineRuler(Rect canvas, float ruler, float length, float playX)
        {
            if (Event.current.type != EventType.Repaint) return;
            WorkbenchChrome.Paint(new Rect(0f, 0f, canvas.width, ruler), WorkbenchChrome.BarColor);
            WorkbenchChrome.Paint(new Rect(0f, ruler - 1f, canvas.width, 1f), WorkbenchChrome.Divider);
            if (loopUntil > loopFrom && (loopSelection || timelineGesture == TimelineGesture.LoopRange))
            {
                float from = Mathf.Clamp((loopFrom - viewStart) / length * canvas.width, 0f, canvas.width);
                float to = Mathf.Clamp((loopUntil - viewStart) / length * canvas.width, 0f, canvas.width);
                WorkbenchChrome.Paint(new Rect(from, 0f, to - from, ruler - 1f),
                    Color.Lerp(WorkbenchChrome.BarColor, WorkbenchChrome.Accent, .22f));
            }
            int major = TimelineTickInterval(length, canvas.width);
            int minor = major % 5 == 0 ? major / 5 : major % 2 == 0 ? major / 2 : major;
            float startFrame = viewStart * 60f;
            int first = Mathf.CeilToInt(startFrame / minor) * minor;
            int last = Mathf.FloorToInt((viewStart + length) * 60f);
            for (int tick = first; tick <= last; tick += minor)
            {
                float x = (tick - startFrame) * canvas.width / (length * 60f);
                bool majorTick = tick % major == 0;
                float depth = majorTick ? 7f : 3f;
                Color ink = tick == 0 ? WorkbenchChrome.Accent : WorkbenchChrome.Divider;
                WorkbenchChrome.Paint(new Rect(x, ruler - depth - 1f, 1f, depth), ink);
                if (!majorTick) continue;
                Color grid = Color.Lerp(WorkbenchChrome.Recess, ink, tick == 0 ? .62f : .47f);
                WorkbenchChrome.Paint(new Rect(x, ruler, 1f, canvas.height - ruler), grid);
                var text = new Rect(x + 4f, 0f, Mathf.Min(51f, canvas.width - x - 4f), ruler - 5f);
                bool underCursorBadge = playX >= 0f && playX <= canvas.width && Mathf.Abs(x - playX) < 30f;
                if (text.width >= 20f && !underCursorBadge) GUI.Label(text, $"{tick}f", WorkbenchChrome.Hint);
            }
        }

        private void DrawTimelinePlayhead(Rect content, float ruler, float x)
        {
            if (Event.current.type != EventType.Repaint || x < 0f || x > content.width) return;
            GUI.BeginClip(content);
            try
            {
                Color accent = WorkbenchChrome.Accent;
                WorkbenchChrome.Paint(new Rect(x - 1f, ruler - 4f, 2f, content.height - ruler + 4f), accent);
                string frame = $"{ActionVisuals.Frame(ViewportSeconds)}f";
                var badgeStyle = timelinePlayheadLabel ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
                badgeStyle.normal.textColor = EditorGUIUtility.isProSkin ? WorkbenchChrome.Recess : Color.white;
                float width = Mathf.Min(content.width, Mathf.Max(26f, badgeStyle.CalcSize(new GUIContent(frame)).x + 12f));
                var badge = new Rect(Mathf.Clamp(x - width * .5f, 0f, content.width - width), 2f, width, 16f);
                PaintTimelineShape(badge, accent, 3f);
                GUI.Label(badge, frame, badgeStyle);
            }
            finally { GUI.EndClip(); }
        }

        private void DrawTimelinePhases(Rect canvas, float ruler, float rowHeight, float length, SlashSettings settings)
        {
            if (!Sword || rowPositions[0] < 0 || Event.current.type != EventType.Repaint) return;
            float y = ruler + rowPositions[0] * rowHeight - verticalScroll.y + 5f;
            if (y < ruler || y + 16f > canvas.height) return;
            float duration = BaseDuration();
            bool spin = action == (int)SwordMove.Spin;
            float windup = Mathf.Clamp(spin ? settings.ChargeSeconds : settings.Windup, 0f, duration);
            float recovery = spin ? settings.ChargeSeconds + PracticeGame.SpinRotationSeconds(settings) : settings.HitEnd;
            recovery = Mathf.Clamp(recovery, windup, duration);
            void Draw(float start, float end, Color tint, string name)
            {
                if (end <= start) return;
                float x = (start - viewStart) / length * canvas.width, right = (end - viewStart) / length * canvas.width;
                var bar = Rect.MinMaxRect(Mathf.Max(0f, x), y, Mathf.Min(canvas.width, right) - 1f, y + 16f);
                if (bar.width < 2f) return;
                DrawTimelineRange(bar, tint, true, false, name,
                    $"{name} · {ActionVisuals.Frame(start)}f–{ActionVisuals.Frame(end)}f", false, false);
            }
            Draw(0f, windup, TrackColors[0], spin ? "蓄力" : "起手");
            Draw(windup, recovery, TrackColors[2], spin ? "旋转" : "出招");
            Draw(recovery, duration, TrackColors[1], "收招");
        }

        private static MarkEdit TimelineLegacyRangeEnd(Mark mark) => mark.Edit switch
        {
            MarkEdit.Windup when mark.Row == 2 => MarkEdit.HitEnd,
            MarkEdit.MoveFrom => MarkEdit.MoveUntil,
            MarkEdit.ChainFrom => MarkEdit.ChainUntil,
            MarkEdit.SafeFrom => MarkEdit.SafeUntil,
            MarkEdit.ArmorFrom => MarkEdit.ArmorUntil,
            MarkEdit.TrailOn => MarkEdit.TrailOff,
            _ => MarkEdit.None
        };

        private TimelineHit DrawTimelineEvents(Rect canvas, float ruler, float rowHeight, float length, ActionScore score)
        {
            float X(float time) => (time - viewStart) / length * canvas.width;
            float Y(int row) => ruler + rowPositions[row] * rowHeight - verticalScroll.y + 5f;
            var pointer = Event.current.mousePosition;
            timelineRangeEdges.Clear();
            timelineHitRegions.Clear();
            foreach (var start in marks)
            {
                if (rowPositions[start.Row] < 0) continue;
                bool editableRange = start.Id.EndsWith(".start", StringComparison.Ordinal);
                var legacy = TimelineLegacyRangeEnd(start);
                if (!editableRange && legacy == MarkEdit.None) continue;
                string endId = editableRange ? start.Id.Substring(0, start.Id.Length - 6) + ".end" : null;
                int endIndex = editableRange
                    ? marks.FindIndex(mark => mark.Id == endId)
                    : marks.FindIndex(mark => mark.Row == start.Row && mark.Edit == legacy);
                if (endIndex < 0) continue;
                var end = marks[endIndex];
                if (end.Time < start.Time) continue;
                timelineRangeEdges[start.Id] = new TimelineHit(start, end, TimelinePart.LeadingEdge);
                timelineRangeEdges[end.Id] = new TimelineHit(end, start, TimelinePart.TrailingEdge);
                float y = Y(start.Row);
                if (y < ruler || y + 16f > canvas.height) continue;
                float x = X(start.Time), right = Mathf.Max(x + 2f, X(end.Time));
                var range = Rect.MinMaxRect(Mathf.Max(x, 0f), y, Mathf.Min(right, canvas.width), y + 16f);
                if (range.width <= 0f) continue;
                string rangeName = start.Label.EndsWith("开始", StringComparison.Ordinal) ? start.Label.Substring(0, start.Label.Length - 2) : start.Label;
                if (start.Edit == MarkEdit.Windup) rangeName = "命中窗口";
                bool active = start.Enabled && ActionScore.Enabled(score, start.Row);
                bool selected = selectedItems.Contains(start.Id) && selectedItems.Contains(end.Id);
                var target = new TimelineHit(start, end, TimelinePart.RangeBody);
                string gesture = CanDragTimelineHit(target) ? " · 拖整段移动，拖两端裁剪" : "";
                DrawTimelineRange(range, TrackColors[start.Row], active, selected, rangeName,
                    $"{rangeName} · {ActionVisuals.Frame(start.Time)}f–{ActionVisuals.Frame(end.Time)}f{gesture}", x >= 0f, right <= canvas.width);
                timelineHitRegions.Add(new TimelineHitRegion(range, target));
            }
            foreach (var mark in marks)
            {
                if (rowPositions[mark.Row] < 0) continue;
                float y = Y(mark.Row), x = X(mark.Time);
                if (y < ruler || y + 16f > canvas.height || x < 0f || x > canvas.width) continue;
                bool boundary = timelineRangeEdges.TryGetValue(mark.Id, out var target);
                if (!boundary) target = new TimelineHit(mark, default, TimelinePart.Point);
                var hitArea = new Rect(x - 6f, y, 12f, 16f);
                bool active = mark.Enabled && ActionScore.Enabled(score, mark.Row);
                bool selected = selectedItems.Contains(mark.Id);
                string gesture = CanDragTimelineHit(target) ? boundary ? " · 拖动裁剪" : " · 拖动移动" : "";
                string tooltip = $"{mark.Label} · {ActionVisuals.Frame(mark.Time)}f（{mark.Time:0.000} s）{gesture}";
                if (!boundary)
                    DrawTimelinePoint(hitArea, TrackColors[mark.Row], active, selected, tooltip, mark.Row == 1);
                else
                {
                    GUI.Label(hitArea, new GUIContent("", tooltip));
                    if (selected) PaintTimelineShape(new Rect(x - 2f, y + 1f, 4f, 14f), WorkbenchChrome.Accent, 1f);
                }
                if (!boundary && mark.Row != 0)
                {
                    Rect label = DrawTimelineMarkLabel(mark, new Vector2(x, y), canvas.width, length, selected || hitArea.Contains(pointer));
                    if (label.width > 0f) timelineHitRegions.Add(new TimelineHitRegion(label, target, true));
                }
                timelineHitRegions.Add(new TimelineHitRegion(hitArea, target));
            }
            var picked = PickTimelineHit(pointer);
            if (picked.Hit.Exists && CanDragTimelineHit(picked.Hit))
                EditorGUIUtility.AddCursorRect(picked.Rect, picked.Hit.IsEdge ? MouseCursor.ResizeHorizontal : MouseCursor.MoveArrow);
            return picked.Hit;
        }

        private Rect DrawTimelineMarkLabel(Mark mark, Vector2 position, float canvasWidth, float length, bool emphasized)
        {
            float textEnd = canvasWidth - 3f;
            foreach (var next in marks)
            {
                if (next.Row != mark.Row || next.Id == mark.Id) continue;
                float delta = next.Time - mark.Time;
                if (Mathf.Abs(delta) < .0001f && !emphasized) return Rect.zero;
                if (delta > 0f) textEnd = Mathf.Min(textEnd, position.x + delta * canvasWidth / length - 8f);
            }
            float left = position.x + 10f;
            float width = textEnd - left;
            if (width < 40f) return Rect.zero;
            var style = emphasized ? EditorStyles.miniBoldLabel : WorkbenchChrome.Hint;
            var label = new GUIContent(mark.Label);
            if (style.CalcSize(label).x > width)
            {
                if (mark.Label == "近战命中检测") label.text = "命中检测";
                for (int characters = label.text.Length - 1; style.CalcSize(label).x > width && characters > 0; characters--)
                    label.text = label.text.Substring(0, characters) + "…";
            }
            var rect = new Rect(left, position.y, Mathf.Min(width, Mathf.Ceil(style.CalcSize(label).x)), 16f);
            if (Event.current.type != EventType.Repaint) return rect;
            GUI.BeginClip(rect);
            try { GUI.Label(new Rect(Vector2.zero, rect.size), label, style); }
            finally { GUI.EndClip(); }
            return rect;
        }

        private static bool DrawTimelineEyeButton(Rect rect, bool visible, string tooltip)
        {
            bool pressed = GUI.Button(rect, new GUIContent("", tooltip), WorkbenchChrome.Button);
            if (Event.current.type != EventType.Repaint) return pressed;
            Vector2 c = rect.center;
            Color ink = TimelineIconColor(visible, rect);
            Handles.BeginGUI();
            try
            {
                using var drawing = new Handles.DrawingScope(ink);
                Handles.DrawAAPolyLine(1.25f, c + new Vector2(-5f, 0f), c + new Vector2(-2.5f, -2.65f),
                    c + new Vector2(2.5f, -2.65f), c + new Vector2(5f, 0f), c + new Vector2(2.5f, 2.65f),
                    c + new Vector2(-2.5f, 2.65f), c + new Vector2(-5f, 0f));
                if (!visible)
                    Handles.DrawAAPolyLine(1.4f, c + new Vector2(-4.5f, 4f), c + new Vector2(4.5f, -4f));
            }
            finally { Handles.EndGUI(); }
            if (visible) PaintTimelineShape(new Rect(c.x - 1.3f, c.y - 1.3f, 2.6f, 2.6f), ink, 1.3f);
            return pressed;
        }

        private static bool DrawTimelineLockButton(Rect rect, bool locked, string tooltip)
        {
            bool pressed = GUI.Button(rect, new GUIContent("", tooltip), WorkbenchChrome.Button);
            if (Event.current.type != EventType.Repaint) return pressed;
            Vector2 c = rect.center;
            Color ink = TimelineIconColor(locked, rect);
            PaintTimelineShape(new Rect(c.x - 4.3f, c.y - .6f, 8.6f, 5.8f), ink, 1.5f);
            PaintTimelineShape(new Rect(c.x - .6f, c.y + .9f, 1.2f, 2.5f), WorkbenchChrome.BarColor, .6f);
            Handles.BeginGUI();
            try
            {
                using var drawing = new Handles.DrawingScope(ink);
                Handles.DrawAAPolyLine(1.35f, c + new Vector2(-2.5f, -.6f), c + new Vector2(-2.5f, -3.65f),
                    c + new Vector2(-1.25f, -5.1f), c + new Vector2(1.25f, -5.1f), c + new Vector2(2.5f, -3.65f),
                    c + new Vector2(2.5f, locked ? -.6f : -2.6f));
            }
            finally { Handles.EndGUI(); }
            return pressed;
        }

        private static Color TimelineIconColor(bool active, Rect rect)
        {
            Color ink = active ? WorkbenchChrome.Accent : WorkbenchChrome.Hint.normal.textColor;
            if (!GUI.enabled) return Color.Lerp(ink, WorkbenchChrome.Surface, .55f);
            return rect.Contains(Event.current.mousePosition) ? Color.Lerp(ink, WorkbenchChrome.Accent, .45f) : ink;
        }

        private static void DrawTimelineRange(Rect rect, Color accent, bool enabled, bool selected, string label, string tooltip,
            bool leftHandle = true, bool rightHandle = true)
        {
            Color edge = enabled ? accent : Color.Lerp(accent, WorkbenchChrome.Divider, .78f);
            Color fill = Color.Lerp(WorkbenchChrome.Surface, edge, selected ? .46f : enabled ? .32f : .13f);
            PaintTimelineShape(rect, selected ? WorkbenchChrome.Accent : Color.Lerp(fill, edge, .55f), 3f);
            PaintTimelineShape(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), fill, 2f);
            if (rect.width >= 8f)
            {
                if (leftHandle) PaintTimelineShape(new Rect(rect.x + 1f, rect.y + 3f, 2f, rect.height - 6f), edge, 1f);
                if (rightHandle) PaintTimelineShape(new Rect(rect.xMax - 3f, rect.y + 3f, 2f, rect.height - 6f), edge, 1f);
            }
            GUI.Label(rect, new GUIContent("", tooltip));
            if (!string.IsNullOrEmpty(label) && rect.width >= 34f && Event.current.type == EventType.Repaint)
            {
                var text = new Rect(rect.x + 7f, rect.y, rect.width - 14f, rect.height);
                timelineRangeLabel ??= new GUIStyle(EditorStyles.miniLabel)
                    { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
                timelineRangeLabel.Draw(text, new GUIContent(label), false, false, false, false);
            }
        }

        private static void DrawTimelinePoint(Rect hitArea, Color accent, bool enabled, bool selected, string tooltip, bool diamond = true)
        {
            GUI.Label(hitArea, new GUIContent("", tooltip));
            if (Event.current.type != EventType.Repaint) return;
            var center = hitArea.center;
            var color = enabled ? accent : Color.Lerp(accent, WorkbenchChrome.Divider, .72f);
            float room = selected ? 5f : 4f;
            var point = new Rect(center.x - room, center.y - room, 2f * room, 2f * room);
            if (!diamond)
            {
                if (selected) PaintTimelineShape(new Rect(point.x - 1f, point.y - 1f, point.width + 2f, point.height + 2f),
                    WorkbenchChrome.Accent, point.width * .5f + 1f);
                PaintTimelineShape(point, color, room);
                return;
            }
            var matrix = GUI.matrix;
            try
            {
                GUIUtility.RotateAroundPivot(45f, center);
                PaintTimelineShape(point, selected ? WorkbenchChrome.Accent : color, 1f);
                if (selected) PaintTimelineShape(new Rect(point.x + 1f, point.y + 1f, point.width - 2f, point.height - 2f), color, 1f);
            }
            finally { GUI.matrix = matrix; }
        }

        private static void PaintTimelineShape(Rect rect, Color color, float radius)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f) return;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
        }
    }
}
