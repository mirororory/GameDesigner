using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum NavigatorDrag { Pan, Start, End }
        private NavigatorDrag navigatorDrag;
        private float navigatorPointer, navigatorStart, navigatorEnd, navigatorLimit;
        private float navigatorOriginalStart;
        [SerializeField] private bool followTimelinePlayback = true;

        private void RevealTimelineTime(float time)
        {
            if (viewLength <= 0f || time >= viewStart && time <= viewStart + viewLength) return;
            viewStart = Mathf.Clamp(time - viewLength * .15f, -.1f, Mathf.Max(0f, Mathf.Max(time, Duration()) - viewLength));
        }

        private void DrawTimeNavigator(Rect bounds, float length)
        {
            const float first = -.1f, minSpan = .04f;
            var e = Event.current;
            int control = GUIUtility.GetControlID(FocusType.Passive, bounds);
            bool dragging = GUIUtility.hotControl == control;
            // Keep this scale fixed from press to release, including when trimming the right edge.
            float duration = Duration();
            foreach (var entry in timelineEntries) duration = Mathf.Max(duration, entry.End);
            float last = dragging ? navigatorLimit : Mathf.Max(duration + Mathf.Clamp(duration * .12f, .08f, .5f), viewStart + length);
            float scale = bounds.width / (last - first);
            if (scale <= 0f) return;
            float left = bounds.x + (viewStart - first) * scale;
            float right = bounds.x + (viewStart + length - first) * scale;
            float minimumWidth = Mathf.Min(24f, bounds.width);
            if (right - left < minimumWidth)
            {
                left = Mathf.Clamp((left + right - minimumWidth) * .5f, bounds.x, bounds.xMax - minimumWidth);
                right = left + minimumWidth;
            }
            var thumb = Rect.MinMaxRect(left, bounds.y + 2f, right, bounds.yMax - 2f);
            WorkbenchChrome.Paint(bounds, WorkbenchChrome.Recess);
            WorkbenchChrome.Paint(thumb, Color.Lerp(WorkbenchChrome.Recess, WorkbenchChrome.Accent, .16f));
            if (e.type == EventType.Repaint)
            {
                // Use the full sequence, including folded groups, as the navigator's fixed reference.
                foreach (var entry in timelineEntries)
                {
                    int track = entry.Track;
                    int band = track < 0 ? 0 : TrackGroup(track) + 1;
                    float x = Mathf.Clamp(bounds.x + (entry.Start - first) * scale, bounds.x, bounds.xMax - 2);
                    float width = Mathf.Min(bounds.xMax - x, Mathf.Max(2f, (entry.End - entry.Start) * scale));
                    Color color = TrackColors[track < 0 ? 0 : track < Rows.Length ? track : 6];
                    if (track != activeTrack) color = Color.Lerp(WorkbenchChrome.Surface, color, .64f);
                    if (entryIndex >= 0 && trackEntries[entryIndex].Order == entry.Order) color = WorkbenchChrome.Text;
                    WorkbenchChrome.Paint(new Rect(x, bounds.y + 4 + band * 3, width, 2.5f), color);
                }
                WorkbenchChrome.Paint(new Rect(thumb.x, thumb.y, thumb.width, 1), WorkbenchChrome.Accent);
                WorkbenchChrome.Paint(new Rect(thumb.x, thumb.yMax - 1, thumb.width, 1), WorkbenchChrome.Accent);
            }
            float playhead = bounds.x + (ViewportSeconds - first) * scale;
            if (playhead >= bounds.x && playhead < bounds.xMax)
                WorkbenchChrome.Paint(new Rect(playhead, bounds.y + 1f, 2f, bounds.height - 2f), WorkbenchChrome.Accent);
            float handle = Mathf.Min(6f, thumb.width * .3f);
            var start = new Rect(left, bounds.y, handle, bounds.height);
            var end = new Rect(right - handle, bounds.y, handle, bounds.height);
            if (e.type == EventType.Repaint)
            {
                navigatorStartForCheck = GUIUtility.GUIToScreenPoint(start.center) - guiOrigin;
                navigatorEndForCheck = GUIUtility.GUIToScreenPoint(end.center) - guiOrigin;
            }
            WorkbenchChrome.Paint(new Rect(left, thumb.y, 2, thumb.height), WorkbenchChrome.Accent);
            WorkbenchChrome.Paint(new Rect(right - 2, thumb.y, 2, thumb.height), WorkbenchChrome.Accent);
            EditorGUIUtility.AddCursorRect(new Rect(start.xMax, bounds.y, Mathf.Max(0f, end.x - start.xMax), bounds.height), MouseCursor.Pan);
            EditorGUIUtility.AddCursorRect(start, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(end, MouseCursor.ResizeHorizontal);
            GUI.Label(bounds, new GUIContent("", "拖动中间平移，拖动两端缩放；双击显示完整动作，Esc 取消拖动"));

            var pos = e.mousePosition;
            if (e.type == EventType.MouseDown && e.button == 0 && bounds.Contains(pos))
            {
                if (e.clickCount == 2)
                {
                    FitTimeline();
                    e.Use();
                    Repaint();
                    return;
                }
                navigatorOriginalStart = viewStart;
                navigatorDrag = start.Contains(pos) ? NavigatorDrag.Start : end.Contains(pos) ? NavigatorDrag.End : NavigatorDrag.Pan;
                if (pos.x < left || pos.x > right)
                    viewStart = Mathf.Clamp(first + (pos.x - bounds.x) / scale - length * .5f, first, last - length);
                navigatorPointer = pos.x;
                navigatorStart = viewStart;
                navigatorEnd = viewStart + length;
                navigatorLimit = last;
                GUIUtility.hotControl = control;
                e.Use();
                Repaint();
            }
            else if (dragging && e.type == EventType.MouseDrag)
            {
                float delta = (pos.x - navigatorPointer) / scale;
                if (navigatorDrag == NavigatorDrag.Start)
                {
                    viewStart = Mathf.Clamp(navigatorStart + delta, first, navigatorEnd - minSpan);
                    viewLength = navigatorEnd - viewStart;
                }
                else if (navigatorDrag == NavigatorDrag.End)
                    viewLength = Mathf.Clamp(navigatorEnd + delta, navigatorStart + minSpan, last) - navigatorStart;
                else viewStart = Mathf.Clamp(navigatorStart + delta, first, last - length);
                e.Use();
                Repaint();
            }
            else if (dragging && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                viewStart = navigatorOriginalStart;
                viewLength = navigatorEnd - navigatorStart;
                GUIUtility.hotControl = 0;
                e.Use();
                Repaint();
            }
            else if (dragging && (e.type == EventType.MouseUp || e.type == EventType.Ignore && !floatInputSuppressed))
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }
    }
}
