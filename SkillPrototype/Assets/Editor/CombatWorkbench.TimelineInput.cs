using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum TimelineGesture { None, Edit, Pan, Scrub, Marquee, LoopRange }
        private enum TimelinePart { None, Point, LeadingEdge, TrailingEdge, RangeBody }
        private enum TimelineSelectionMode { Replace, Add, Toggle }
        private const float TimelineDragThreshold = 3f;

        private readonly struct TimelineHit
        {
            public readonly Mark Mark, OtherEnd;
            public readonly TimelinePart Part;
            public bool Exists => Part != TimelinePart.None;
            public bool IsEdge => Part == TimelinePart.LeadingEdge || Part == TimelinePart.TrailingEdge;

            public TimelineHit(Mark mark, Mark otherEnd, TimelinePart part)
            {
                Mark = mark;
                OtherEnd = otherEnd;
                Part = part;
            }
        }

        private readonly struct TimelineHitRegion
        {
            public readonly Rect Rect;
            public readonly TimelineHit Hit;
            public readonly bool IsLabel;

            public TimelineHitRegion(Rect rect, TimelineHit hit, bool isLabel = false)
            {
                Rect = rect;
                Hit = hit;
                IsLabel = isLabel;
            }
        }

        private readonly List<TimelineHitRegion> timelineHitRegions = new List<TimelineHitRegion>();
        private readonly List<Mark> timelineDragItems = new List<Mark>();
        private readonly HashSet<string> timelineSelectionBeforeDrag = new HashSet<string>();
        private readonly HashSet<string> timelineSelectionCandidates = new HashSet<string>();
        private TimelineGesture timelineGesture;
        private TimelineHit timelinePressedHit;
        private TimelineSelectionMode timelineSelectionMode;
        private bool timelineGestureMoved, timelineUndoOpen, timelineCollapseOnClick;
        private int timelineMouseControl, sequenceUndo;
        private float timelineBeforeTime, timelineAppliedDelta, timelineTimePerPoint;
        private Vector2 pointerStart, loopBeforeDrag;
        private Rect selectionBox;

        private TimelineHitRegion PickTimelineHit(Vector2 pointer)
        {
            TimelineHitRegion best = default;
            int priority = int.MaxValue;
            float nearest = float.PositiveInfinity;
            foreach (var region in timelineHitRegions)
            {
                if (!region.Rect.Contains(pointer)) continue;
                int candidatePriority = region.IsLabel ? 1 : region.Hit.Part == TimelinePart.RangeBody ? 2 : 0;
                float distance = Mathf.Abs(pointer.x - region.Rect.center.x);
                if (candidatePriority > priority || candidatePriority == priority && distance > nearest) continue;
                best = region;
                priority = candidatePriority;
                nearest = distance;
            }
            return best;
        }

        private bool CanDragTimelineHit(TimelineHit hit) => hit.Exists && CanDragTimelineMark(hit.Mark) &&
            (hit.Part != TimelinePart.RangeBody || hit.Mark.Edit != MarkEdit.Windup && CanDragTimelineMark(hit.OtherEnd));

        private bool CanDragTimelineMark(Mark mark)
        {
            if (string.IsNullOrEmpty(mark.Id) || baseline || lockedRows.Contains(mark.Row)) return false;
            if (mark.Edit != MarkEdit.None) return true;
            var visuals = Visuals;
            if (visuals != null && (visuals.Clips.Any(clip => clip.Id == mark.Id) ||
                visuals.Pose.Poses.Any(pose => pose.Id == mark.Id))) return true;
            var score = Sword ? Shown.Get((SwordMove)action).Score : null;
            if (score == null) return false;
            return mark.Row switch
            {
                1 => score.Poses.Any(pose => pose.Id == mark.Id),
                2 => score.Hits != null && score.Hits.Any(hit => TimelineEndpointOf(mark.Id, hit.Id)),
                5 => score.Sounds.Any(sound => sound.Id == mark.Id),
                6 => score.Trails.Any(trail => TimelineEndpointOf(mark.Id, trail.Id)),
                _ => false
            };
        }

        private static bool TimelineEndpointOf(string marker, string range) =>
            marker == range + ".start" || marker == range + ".end";

        private static TimelineSelectionMode TimelineModifiers(Event input) => input.control || input.command
            ? TimelineSelectionMode.Toggle : input.shift ? TimelineSelectionMode.Add : TimelineSelectionMode.Replace;

        private void AddTimelineHitSelection(TimelineHit hit, HashSet<string> items)
        {
            items.Add(hit.Mark.Id);
            if (hit.Part == TimelinePart.RangeBody) items.Add(hit.OtherEnd.Id);
            if (Visuals == null) return;
            foreach (var group in Visuals.Groups)
                if (group.Members.Contains(hit.Mark.Id)) items.UnionWith(group.Members);
        }

        private void RefreshTimelineSelection(Mark preferred = default)
        {
            hasSelected = selectedItems.Count > 0;
            selectedMark = preferred.Id != null && selectedItems.Contains(preferred.Id)
                ? preferred : marks.Find(mark => selectedItems.Contains(mark.Id));
            hasSelected = selectedMark.Id != null;
        }

        private void SelectTimelineHit(TimelineHit hit, TimelineSelectionMode mode, bool preserveDragSelection = false)
        {
            timelineSelectionCandidates.Clear();
            AddTimelineHitSelection(hit, timelineSelectionCandidates);
            bool alreadySelected = timelineSelectionCandidates.IsSubsetOf(selectedItems);
            if (mode == TimelineSelectionMode.Replace && (!alreadySelected || !preserveDragSelection)) selectedItems.Clear();
            if (mode == TimelineSelectionMode.Toggle && alreadySelected) selectedItems.ExceptWith(timelineSelectionCandidates);
            else selectedItems.UnionWith(timelineSelectionCandidates);
            RefreshTimelineSelection(hit.Mark);
        }

        private void HandleTimelinePointer(int control, Rect canvas, float ruler, float rowHeight, float length, TimelineHit hit)
        {
            var input = Event.current;
            Vector2 cursor = input.mousePosition;
            float Time(float x) => viewStart + (x - canvas.x) / canvas.width * length;
            if (input.type == EventType.MouseDown && canvas.Contains(cursor))
            {
                StopPlayback();
                targetedTimelineRow = null;
                bool onRuler = cursor.y < canvas.y + ruler;
                int row = Mathf.FloorToInt((cursor.y - canvas.y - ruler + verticalScroll.y) / rowHeight);
                int logical = row >= 0 ? Array.IndexOf(rowPositions, row) : -1;
                if (!onRuler && logical >= 0) timelineRow = logical;
                if (logical >= 0 && !onRuler && input.button == 0)
                {
                    hurtLaneFocused = false;
                    gameplaySelection = null;
                }
                if (input.button == 1)
                {
                    if (hit.Exists && !selectedItems.Contains(hit.Mark.Id))
                    {
                        RecordNavigation();
                        SelectTimelineHit(hit, TimelineSelectionMode.Replace);
                    }
                    ShowSequenceMenu(Mathf.Max(0f, Time(cursor.x)));
                    input.Use();
                    return;
                }
                if (input.button != 0 && input.button != 2) return;
                if (input.button == 0 && !onRuler && !hit.Exists && input.clickCount == 2 &&
                    TimelineModifiers(input) == TimelineSelectionMode.Replace && TryAddTimelineItem(logical, Time(cursor.x)))
                {
                    input.Use();
                    GUIUtility.ExitGUI();
                }

                timelineBeforeTime = seconds;
                timelineTimePerPoint = length / canvas.width;
                loopBeforeDrag = new Vector2(loopFrom, loopUntil);
                pointerStart = cursor;
                timelineGestureMoved = timelineUndoOpen = timelineCollapseOnClick = false;
                timelineAppliedDelta = 0f;
                timelinePressedHit = hit;
                timelineSelectionMode = TimelineModifiers(input);
                timelineSelectionBeforeDrag.Clear();
                timelineSelectionBeforeDrag.UnionWith(selectedItems);
                bool onPlayhead = Mathf.Abs(Time(cursor.x) - ViewportSeconds) <= length * 6f / canvas.width;
                if (input.button == 2)
                {
                    timelineGesture = TimelineGesture.Pan;
                    dragScale = viewStart;
                }
                else if (onRuler)
                {
                    timelineGesture = input.shift && !drawingGraphTimeline ? TimelineGesture.LoopRange : TimelineGesture.Scrub;
                    if (timelineGesture == TimelineGesture.Scrub) seconds = TimelineSeek(Time(cursor.x));
                }
                else if (hit.Exists)
                {
                    RecordNavigation();
                    timelineGesture = TimelineGesture.Edit;
                    timelineCollapseOnClick = timelineSelectionMode == TimelineSelectionMode.Replace;
                    selectedObjectId = null;
                    gameplaySelection = null;
                    SelectTimelineHit(hit, timelineSelectionMode, preserveDragSelection: true);
                    if (hit.Mark.Row == 2 && MeleeShapeAction && Shown.Get((SwordMove)action).Score?.UseAttackShapes == true)
                    {
                        collisionExpanded = true;
                        collisionAttack = true;
                    }
                    if (hasSelected && selectedItems.Contains(hit.Mark.Id)) seconds = TimelineSeek(hit.Mark.Time);
                    if (input.clickCount == 2)
                    {
                        timelineGesture = TimelineGesture.None;
                        OpenTimelineSelection();
                        input.Use();
                        GUIUtility.ExitGUI();
                    }
                    PrepareTimelineDrag(hit);
                }
                else if (onPlayhead && timelineSelectionMode == TimelineSelectionMode.Replace)
                {
                    timelineGesture = TimelineGesture.Scrub;
                }
                else
                {
                    timelineGesture = TimelineGesture.Marquee;
                    selectionBox = new Rect(cursor, Vector2.zero);
                }
                GUIUtility.hotControl = timelineMouseControl = control;
                input.Use();
                Repaint();
                return;
            }

            if (timelineGesture == TimelineGesture.None) return;
            bool ownsMouse = GUIUtility.hotControl == 0 || GUIUtility.hotControl == timelineMouseControl || GUIUtility.hotControl == control;
            if (ownsMouse && input.type == EventType.MouseDrag)
            {
                GUIUtility.hotControl = timelineMouseControl = control;
                Vector2 movement = cursor - pointerStart;
                switch (timelineGesture)
                {
                    case TimelineGesture.Pan:
                        viewStart = Mathf.Max(-.1f, dragScale - movement.x * timelineTimePerPoint);
                        break;
                    case TimelineGesture.Scrub:
                        seconds = TimelineSeek(Time(cursor.x));
                        break;
                    case TimelineGesture.LoopRange:
                        if (Mathf.Abs(movement.x) >= TimelineDragThreshold) timelineGestureMoved = true;
                        if (timelineGestureMoved) SelectInspectionRange(Time(pointerStart.x), Time(cursor.x));
                        break;
                    case TimelineGesture.Marquee:
                        if (movement.sqrMagnitude >= TimelineDragThreshold * TimelineDragThreshold) timelineGestureMoved = true;
                        if (timelineGestureMoved) UpdateTimelineMarquee(canvas, ruler, cursor);
                        break;
                    case TimelineGesture.Edit:
                        if (Mathf.Abs(movement.x) >= TimelineDragThreshold) timelineGestureMoved = true;
                        if (timelineGestureMoved) ApplyTimelineDrag(movement.x * timelineTimePerPoint, timelineTimePerPoint, input);
                        break;
                }
                input.Use();
                Repaint();
            }
            else if (input.type == EventType.MouseUp && input.button == (timelineGesture == TimelineGesture.Pan ? 2 : 0) ||
                     input.type == EventType.Ignore && !floatInputSuppressed)
            {
                if (input.type == EventType.MouseUp && timelineGesture == TimelineGesture.LoopRange && timelineGestureMoved)
                    loopSelection = true;
                if (input.type == EventType.MouseUp && !timelineGestureMoved)
                {
                    if (timelineGesture == TimelineGesture.Edit && timelineCollapseOnClick)
                        SelectTimelineHit(timelinePressedHit, TimelineSelectionMode.Replace);
                    if (timelineGesture == TimelineGesture.Marquee && timelineSelectionMode == TimelineSelectionMode.Replace)
                    {
                        selectedItems.Clear();
                        RefreshTimelineSelection();
                        seconds = TimelineSeek(Time(cursor.x));
                    }
                }
                if (timelineUndoOpen) Undo.CollapseUndoOperations(sequenceUndo);
                EndTimelinePointer();
                if (input.type == EventType.MouseUp) input.Use();
                Repaint();
            }
        }

        private bool TryAddTimelineItem(int row, float time)
        {
            if (!Sword || action >= 4 || baseline || row < 0 || lockedRows.Contains(row)) return false;
            time = Mathf.Max(0f, time);
            switch (row)
            {
                case 1: AddPose(time); return true;
                case 2 when action < 3: AddHit(time); return true;
                case 5 when action < 3: AddSound(time); return true;
                case 6: AddTrail(time); return true;
                default: return false;
            }
        }

        private void PrepareTimelineDrag(TimelineHit hit)
        {
            timelineDragItems.Clear();
            if (!CanDragTimelineHit(hit) || !selectedItems.Contains(hit.Mark.Id)) return;
            if (hit.IsEdge) timelineDragItems.Add(hit.Mark);
            else
                foreach (var mark in marks)
                    if (selectedItems.Contains(mark.Id) && CanDragTimelineMark(mark)) timelineDragItems.Add(mark);
        }

        private void ApplyTimelineDrag(float delta, float secondsPerPoint, Event input)
        {
            if (timelineDragItems.Count == 0) return;
            float anchor = timelinePressedHit.Mark.Time;
            (float minDelta, float maxDelta) = TimelineDragLimits();
            if (TimelineDragSnaps(input))
                delta = SnapTimelineDrag(delta, secondsPerPoint * 4f, minDelta, maxDelta);
            delta = Mathf.Clamp(delta, minDelta, maxDelta);
            if (Mathf.Abs(delta - timelineAppliedDelta) < .00001f) return;
            if (!timelineUndoOpen)
            {
                Undo.IncrementCurrentGroup();
                sequenceUndo = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(timelinePressedHit.IsEdge ? "裁剪时间轴区间" : "移动时间轴内容");
                timelineUndoOpen = true;
            }
            bool movingEarlier = delta < timelineAppliedDelta;
            foreach (var mark in timelineDragItems.OrderBy(mark => movingEarlier ? mark.Time : -mark.Time))
                MoveItem(mark, mark.Time + delta);
            timelineAppliedDelta = delta;
            seconds = TimelineSeek(anchor + delta);
        }

        private float SnapTimelineDrag(float delta, float tolerance, float minDelta, float maxDelta)
        {
            float result = Mathf.Round(delta * 60f) / 60f, closest = tolerance;
            string snapped = null;
            void Consider(Mark target, float anchor)
            {
                float candidate = target.Time - anchor;
                float distance = Mathf.Abs(candidate - delta);
                if (distance >= closest || candidate < minDelta || candidate > maxDelta) return;
                closest = distance;
                snapped = target.Label;
                result = candidate;
            }

            foreach (var region in timelineHitRegions)
            {
                if (region.IsLabel || region.Hit.Part == TimelinePart.RangeBody) continue;
                var target = region.Hit.Mark;
                if (timelineDragItems.Any(mark => mark.Id == target.Id) ||
                    timelinePressedHit.IsEdge && target.Id == timelinePressedHit.OtherEnd.Id) continue;
                Consider(target, timelinePressedHit.Mark.Time);
                if (timelinePressedHit.Part == TimelinePart.RangeBody) Consider(target, timelinePressedHit.OtherEnd.Time);
            }
            if (snapped != null) status = "吸附到 " + snapped;
            return result;
        }

        private (float Min, float Max) TimelineDragLimits()
        {
            float min = -Mathf.Max(0f, timelineDragItems.Min(mark => mark.Time));
            float max = float.PositiveInfinity;
            if (timelinePressedHit.IsEdge)
            {
                float other = timelinePressedHit.OtherEnd.Time, start = timelinePressedHit.Mark.Time;
                float minimumDuration = Mathf.Min(1f / 60f, Mathf.Abs(other - start));
                if (timelinePressedHit.Part == TimelinePart.LeadingEdge) max = other - start - minimumDuration;
                else min = Mathf.Max(min, other - start + minimumDuration);
            }
            if (timelinePressedHit.Part == TimelinePart.RangeBody && timelinePressedHit.Mark.Edit != MarkEdit.None)
            {
                var mark = timelinePressedHit.Mark;
                if (Sword && (mark.Edit == MarkEdit.MoveFrom || mark.Edit == MarkEdit.ChainFrom || mark.Edit == MarkEdit.ArmorFrom))
                {
                    var settings = Shown.Get((SwordMove)action);
                    if (mark.Edit != MarkEdit.ArmorFrom) min = Mathf.Max(min, settings.Windup - mark.Time);
                    max = Mathf.Min(max, settings.Duration - timelinePressedHit.OtherEnd.Time);
                }
                else if (Id == "Roll" && mark.Edit == MarkEdit.SafeFrom)
                    max = Mathf.Min(max, Duration() - timelinePressedHit.OtherEnd.Time);
            }
            return (Mathf.Min(0f, min), Mathf.Max(0f, max));
        }

        private void UpdateTimelineMarquee(Rect canvas, float ruler, Vector2 cursor)
        {
            float x = Mathf.Clamp(cursor.x, canvas.xMin, canvas.xMax);
            float y = Mathf.Clamp(cursor.y, canvas.yMin + ruler, canvas.yMax);
            selectionBox = Rect.MinMaxRect(Mathf.Min(pointerStart.x, x), Mathf.Min(pointerStart.y, y),
                Mathf.Max(pointerStart.x, x), Mathf.Max(pointerStart.y, y));
            var localBox = new Rect(selectionBox.position - canvas.position, selectionBox.size);
            timelineSelectionCandidates.Clear();
            foreach (var region in timelineHitRegions)
                if (!region.IsLabel && region.Rect.Overlaps(localBox)) AddTimelineHitSelection(region.Hit, timelineSelectionCandidates);
            selectedItems.Clear();
            if (timelineSelectionMode != TimelineSelectionMode.Replace) selectedItems.UnionWith(timelineSelectionBeforeDrag);
            if (timelineSelectionMode == TimelineSelectionMode.Toggle) selectedItems.SymmetricExceptWith(timelineSelectionCandidates);
            else selectedItems.UnionWith(timelineSelectionCandidates);
            selectedObjectId = null;
            gameplaySelection = null;
            RefreshTimelineSelection();
        }

        private bool CancelTimelineGesture()
        {
            if (timelineGesture == TimelineGesture.None) return false;
            if (timelineUndoOpen) Undo.RevertAllDownToGroup(sequenceUndo);
            if (timelineGesture == TimelineGesture.Pan) viewStart = dragScale;
            if (timelineGesture == TimelineGesture.LoopRange) { loopFrom = loopBeforeDrag.x; loopUntil = loopBeforeDrag.y; }
            selectedItems.Clear();
            selectedItems.UnionWith(timelineSelectionBeforeDrag);
            BuildMarks();
            RefreshTimelineSelection();
            seconds = timelineBeforeTime;
            EndTimelinePointer();
            return true;
        }

        private void EndTimelinePointer()
        {
            if (GUIUtility.hotControl == timelineMouseControl) GUIUtility.hotControl = 0;
            timelineMouseControl = 0;
            timelineGesture = TimelineGesture.None;
            timelineGestureMoved = timelineUndoOpen = false;
        }
    }
}
