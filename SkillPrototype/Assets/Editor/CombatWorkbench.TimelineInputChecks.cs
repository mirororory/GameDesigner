using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private Vector2 timelineCanvasOriginForCheck;

        public static void VerifyTimelinePointerInteractions()
        {
            var w = CreateInstance<CombatWorkbench>();
            string layoutKey = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(layoutKey);
            string savedLayout = EditorPrefs.GetString(layoutKey);
            try
            {
                w.ShowUtility();
                w.position = new Rect(40f, 40f, 1180f, 820f);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.floatLayout = new FloatLayout();
                w.recoveryChecked = true;
                w.page = w.action = 0;
                w.EnsureDraft();
                w.baseline = w.jointInspection = w.loopSelection = false;
                w.timelineSnap = false;
                w.PaintForCheck();
                var pane = w.FloatState(FloatTool.Timeline);
                pane.Positioned = pane.UsesWorkspaceBounds = true;
                pane.Bottom = true;
                pane.Offset = Vector2.zero;
                pane.Size = new Vector2(w.floatWorkspaceBounds.width - 15f, 445f);

                var first = new ActionPoseKey { Time = .09f };
                var second = new ActionPoseKey { Time = .15f };
                var snapTarget = new ActionPoseKey { Time = .425f };
                var trail = new ActionEffectWindow { Start = .17f, End = .30f };
                w.EditableScore().Poses = new[] { first, second, snapTarget };
                w.EditableScore().Trails = new[] { trail };
                string leading = trail.Id + ".start", trailing = trail.Id + ".end";
                w.FitTimeline();
                w.seconds = first.Time;
                w.PaintForCheck(); w.PaintForCheck();

                Vector2 Point(string id, TimelinePart part, bool label = false)
                {
                    var region = w.timelineHitRegions.Find(region =>
                        region.Hit.Mark.Id == id && region.Hit.Part == part && region.IsLabel == label);
                    Check(region.Hit.Exists, $"Visible timeline item {id} / {part} has a hit area");
                    return w.timelineCanvasOriginForCheck + region.Rect.center;
                }
                void Mouse(EventType type, Vector2 point, bool shift = false, bool control = false, bool command = false)
                {
                    w.SendEvent(new Event { type = type, button = 0, mousePosition = point, shift = shift, control = control, command = command });
                    w.PaintForCheck();
                }
                void Click(Vector2 at, bool shift = false, bool control = false, bool command = false)
                {
                    Mouse(EventType.MouseDown, at, shift, control, command);
                    Mouse(EventType.MouseUp, at, shift, control, command);
                }
                ActionEffectWindow CurrentTrail() => w.Shown.Horizontal.Score.Trails.Single(value => value.Id == trail.Id);
                bool Near(float a, float b) => Mathf.Abs(a - b) < .0001f;

                Undo.IncrementCurrentGroup();
                Undo.RecordObject(w.draft, "时间轴验证基准");
                var settings = w.draft.Data.Horizontal;
                int previousDamage = settings.Damage;
                settings.Damage = previousDamage + 1;
                w.draft.Data.Set(SwordMove.Horizontal, settings);
                Undo.FlushUndoRecordObjects();
                var point = Point(first.Id, TimelinePart.Point);
                Mouse(EventType.MouseDown, point);
                Mouse(EventType.MouseDrag, point + Vector2.right);
                Check(!w.timelineUndoOpen && w.selectedItems.SetEquals(new[] { first.Id }),
                    "An exact playhead overlap selects the keyframe and a sub-threshold movement stays read-only");
                Mouse(EventType.MouseUp, point + Vector2.right);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(w.draft.Data.Horizontal.Damage == previousDamage,
                    "One Undo returns to the preceding edit because the keyframe click created no change");

                Click(Point(second.Id, TimelinePart.Point), shift: true);
                Check(w.selectedItems.SetEquals(new[] { first.Id, second.Id }), "Shift adds a point to the current selection");
                Click(Point(first.Id, TimelinePart.Point), command: true);
                Check(w.selectedItems.SetEquals(new[] { second.Id }), "Cmd toggles a selected point");
                Click(Point(first.Id, TimelinePart.Point, label: true));
                Check(w.selectedItems.SetEquals(new[] { first.Id }), "Clicking rendered label text selects its point");

                Vector2 body = Point(leading, TimelinePart.RangeBody);
                Click(body);
                Check(w.selectedItems.SetEquals(new[] { leading, trailing }), "The clip body selects both endpoints");
                float oldStart = CurrentTrail().Start, oldEnd = CurrentTrail().End;
                Vector2 lead = Point(leading, TimelinePart.LeadingEdge);
                Vector2 trim = lead + Vector2.right * (w.timelinePixelsPerSecondForCheck * .04f);
                Mouse(EventType.MouseDown, lead);
                Mouse(EventType.MouseDrag, trim);
                Mouse(EventType.MouseUp, trim);
                Check(Near(CurrentTrail().Start, oldStart + .04f) && Near(CurrentTrail().End, oldEnd),
                    "The leading edge trims only that edge, even with both endpoints selected");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                w.PaintForCheck();
                Check(Near(CurrentTrail().Start, oldStart) && Near(CurrentTrail().End, oldEnd), "One Undo restores an edge edit");

                body = Point(leading, TimelinePart.RangeBody);
                float pixels = w.timelinePixelsPerSecondForCheck;
                Mouse(EventType.MouseDown, body);
                Mouse(EventType.MouseDrag, body + Vector2.right * (pixels * .14f));
                var outside = new Vector2(body.x + pixels * .06f, w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect.yMin - 12f);
                Check(w.HitFloatingTool(outside) != FloatTool.Timeline, "The release point is outside the floating timeline");
                Mouse(EventType.MouseDrag, outside);
                Mouse(EventType.MouseUp, outside);
                Check(w.timelineGesture == TimelineGesture.None && GUIUtility.hotControl == 0 &&
                    Near(CurrentTrail().Start, oldStart + .06f) && Near(CurrentTrail().End, oldEnd + .06f),
                    "A clip keeps its duration when reversing direction and releases correctly outside the panel");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                w.PaintForCheck();
                Check(Near(CurrentTrail().Start, oldStart) && Near(CurrentTrail().End, oldEnd),
                    "The full clip drag, including reversed movement and outside release, is a single Undo");

                w.timelineSnap = true;
                w.PaintForCheck();
                body = Point(leading, TimelinePart.RangeBody);
                float toTarget = snapTarget.Time - oldEnd;
                var snap = body + Vector2.right * (w.timelinePixelsPerSecondForCheck * toTarget + 2f);
                Mouse(EventType.MouseDown, body);
                Mouse(EventType.MouseDrag, snap);
                Mouse(EventType.MouseUp, snap);
                Check(Near(CurrentTrail().End, snapTarget.Time) && Near(CurrentTrail().Start, oldStart + toTarget),
                    "The translated clip uses its trailing edge to snap to a visible keyframe before the frame grid");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                w.PaintForCheck();

                w.hiddenRows.Add(1);
                w.PaintForCheck();
                body = Point(leading, TimelinePart.RangeBody);
                float rawDelta = toTarget + 2f / w.timelinePixelsPerSecondForCheck;
                snap = body + Vector2.right * (w.timelinePixelsPerSecondForCheck * rawDelta);
                Mouse(EventType.MouseDown, body);
                Mouse(EventType.MouseDrag, snap);
                Mouse(EventType.MouseUp, snap);
                Check(Near(CurrentTrail().End, oldEnd + Mathf.Round(rawDelta * 60f) / 60f) && !Near(CurrentTrail().End, snapTarget.Time),
                    "A hidden pose track cannot attract a clip edge");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                w.hiddenRows.Remove(1);
                w.PaintForCheck();

                point = Point(first.Id, TimelinePart.Point);
                var secondPoint = Point(second.Id, TimelinePart.Point);
                w.seconds = .33f;
                w.loopFrom = .08f;
                w.loopUntil = .22f;
                var marqueeStart = point - new Vector2(13f, 10f);
                var marqueeWide = secondPoint + new Vector2(9f, 12f);
                var marqueeNarrow = point + new Vector2(9f, 12f);
                Mouse(EventType.MouseDown, marqueeStart);
                Mouse(EventType.MouseDrag, marqueeWide);
                Check(w.selectedItems.SetEquals(new[] { first.Id, second.Id }), "A plain drag on empty space marquee-selects points");
                Mouse(EventType.MouseDrag, marqueeNarrow);
                Mouse(EventType.MouseUp, marqueeNarrow);
                Check(w.selectedItems.SetEquals(new[] { first.Id }) && Near(w.seconds, .33f) &&
                    Near(w.loopFrom, .08f) && Near(w.loopUntil, .22f), "A shrinking marquee removes outside items without seeking or changing the loop");
                Mouse(EventType.MouseDown, marqueeStart, control: true);
                Mouse(EventType.MouseDrag, marqueeWide, control: true);
                Check(w.selectedItems.SetEquals(new[] { second.Id }), "Ctrl marquee toggles against the selection at the start of the drag");
                Mouse(EventType.MouseDrag, marqueeNarrow, control: true);
                Mouse(EventType.MouseUp, marqueeNarrow, control: true);
                Check(w.selectedItems.Count == 0, "Reversing a Ctrl marquee does not repeatedly toggle items at every drag event");
                var ruler = w.rulerProbe;
                Mouse(EventType.MouseDown, ruler, shift: true);
                Mouse(EventType.MouseDrag, ruler + Vector2.right * 65f, shift: true);
                Mouse(EventType.MouseUp, ruler + Vector2.right * 65f, shift: true);
                Check(w.loopSelection && w.loopUntil > w.loopFrom && w.selectedItems.Count == 0,
                    "Shift-drag on the ruler activates the loop without selecting timeline items");
                Debug.Log("WORKBENCH TIMELINE POINTER VERIFIED · hit priority, text hit, modifiers, click without Undo, edge trim, reversible move, outside release, trailing snap and marquee");
            }
            finally
            {
                w.recovery = new RecoveryData();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(layoutKey, savedLayout);
                else EditorPrefs.DeleteKey(layoutKey);
            }
        }
    }
}
