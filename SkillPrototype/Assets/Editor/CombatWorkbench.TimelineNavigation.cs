using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int GameplayLane = -1, HurtLane = -2, ObjectLane = -3;
        private readonly List<VisualAttachment> effectTracks = new();
        private readonly List<int> trackOrder = new();
        private readonly List<TimelineEntry> timelineEntries = new();
        private readonly List<TimelineEntry> trackEntries = new();
        private readonly List<Mark> orderedMarks = new();
        private readonly Dictionary<string, (float next, int count, bool first)> markSpacing = new();
        private readonly Dictionary<string, Mark> rangeEnds = new();
        private int activeTrack, entryIndex;
        private FrameSpan selectedSpan;
        private bool hurtLaneFocused;
        private SlashDefinition[] timelineVariants;

        // A range has two editable handles, but only one position in the event list.
        private readonly struct TimelineEntry
        {
            internal readonly int Track, Order;
            internal readonly float Start, End;
            internal readonly string Title, Id, EndId;
            internal readonly FrameSpan Span;
            internal TimelineEntry(int track, int order, float start, float end, string title, string id,
                string endId = null, FrameSpan span = null)
            {
                Track = track;
                Order = order;
                Start = start;
                End = end;
                Title = title;
                Id = id;
                EndId = endId;
                Span = span;
            }
        }

        private string TrackName(int track) => track switch
        {
            GameplayLane => "玩法事件",
            HurtLane => "免受击窗口",
            ObjectLane => "对象可见性",
            _ => track < Rows.Length ? Rows[track] : effectTracks[track - Rows.Length].Name ?? "未命名特效"
        };

        private string TrackNumber(int track) => (trackOrder.IndexOf(track) + 1).ToString("00");

        private string EntryDescription(bool compact = false)
        {
            if (entryIndex < 0) return "选择轨道内容";
            var entry = trackEntries[entryIndex];
            int first = ActionVisuals.Frame(entry.Start);
            int last = ActionVisuals.Frame(entry.End);
            string text = last > first ? $"{entry.Title}   {first}–{last}f" : $"{entry.Title}   {first}f";
            int begin = entryIndex, end = entryIndex;
            while (begin > 0 && ActionVisuals.Frame(trackEntries[begin - 1].Start) == first) begin--;
            while (end + 1 < trackEntries.Count && ActionVisuals.Frame(trackEntries[end + 1].Start) == first) end++;
            if (begin == end) return compact ? $"{first}f" : text;
            string overlap = $"同帧 {entryIndex - begin + 1}/{end - begin + 1}";
            return compact ? overlap : $"{text}   ·   {overlap}";
        }

        private void BuildTimelineIndex()
        {
            trackOrder.Clear();
            timelineEntries.Clear();
            effectTracks.Clear();
            if (Visuals != null)
                foreach (var layer in Visuals.Objects)
                    if (layer.Target == VisualTarget.Effect) effectTracks.Add(layer);
            if (Sword && !baseline)
            {
                trackOrder.Add(GameplayLane);
                foreach (var item in GameplayItems)
                {
                    if (item == null) continue;
                    float start = MarkerStart(item);
                    timelineEntries.Add(new TimelineEntry(GameplayLane, timelineEntries.Count, start, start + item.Duration,
                        item.EventId, item.Id));
                }
            }
            if (Sword && !drawingGraphTimeline && (CurrentHurtboxWindows.Length > 0 || collisionExpanded && PlayerCollisionPreview.Enabled))
            {
                trackOrder.Add(HurtLane);
                foreach (var window in CurrentHurtboxWindows)
                    timelineEntries.Add(new TimelineEntry(HurtLane, timelineEntries.Count, window.Start, window.End, "免受击窗口", window.Id));
            }
            if (SelectedObject is VisualAttachment attachment && attachment.Target != VisualTarget.Effect)
            {
                trackOrder.Add(ObjectLane);
                AddWindows(attachment, ObjectLane);
            }
            foreach (int track in CoreTrackOrder) trackOrder.Add(track);
            for (int i = 0; i < effectTracks.Count; i++)
            {
                int track = Rows.Length + i;
                trackOrder.Add(track);
                AddWindows(effectTracks[i], track);
            }

            IndexTimelineRanges();
            foreach (var mark in marks)
            {
                timelineRangeEdges.TryGetValue(mark.Id, out var edge);
                if (edge.Part == TimelinePart.TrailingEdge) continue;
                timelineEntries.Add(new TimelineEntry(mark.Row, timelineEntries.Count, mark.Time,
                    edge.Exists ? edge.OtherEnd.Time : mark.Time, mark.Label, mark.Id, edge.OtherEnd.Id));
            }
            void AddWindows(VisualAttachment layer, int track)
            {
                foreach (var span in layer.Windows)
                    if (span.End > span.First)
                        timelineEntries.Add(new TimelineEntry(track, timelineEntries.Count, span.First / 60f, span.End / 60f,
                            layer.Name, layer.Id, span: span));
            }
        }

        private void IndexTimelineRanges()
        {
            timelineRangeEdges.Clear();
            rangeEnds.Clear();
            orderedMarks.Clear();
            orderedMarks.AddRange(marks);
            orderedMarks.Sort((a, b) => a.Row == b.Row ? a.Time.CompareTo(b.Time) : a.Row.CompareTo(b.Row));
            markSpacing.Clear();
            // Resolve overlaps and the next free label boundary once, not by scanning the entire
            // action for every visible key. Keep the original list order for selection and editing.
            for (int i = 0; i < orderedMarks.Count;)
            {
                var mark = orderedMarks[i];
                int end = i + 1;
                while (end < orderedMarks.Count && orderedMarks[end].Row == mark.Row &&
                       orderedMarks[end].Time - mark.Time < .0001f) end++;
                float next = end < orderedMarks.Count && orderedMarks[end].Row == mark.Row
                    ? orderedMarks[end].Time : float.PositiveInfinity;
                for (int j = i; j < end; j++)
                {
                    var current = orderedMarks[j];
                    markSpacing[current.Id] = (next, end - i, j == i);
                    if (current.Id.EndsWith(".end", StringComparison.Ordinal)) rangeEnds[current.Id] = current;
                }
                i = end;
            }
            foreach (var start in marks)
            {
                bool authored = start.Id.EndsWith(".start", StringComparison.Ordinal);
                var legacy = TimelineLegacyRangeEnd(start);
                if (!authored && legacy == MarkEdit.None) continue;
                string endId = authored ? start.Id.Substring(0, start.Id.Length - 6) + ".end" : null;
                Mark end;
                if (authored) rangeEnds.TryGetValue(endId, out end);
                else end = marks.Find(mark => mark.Row == start.Row && mark.Edit == legacy);
                if (end.Id == null || end.Time < start.Time) continue;
                timelineRangeEdges[start.Id] = new TimelineHit(start, end, TimelinePart.LeadingEdge);
                timelineRangeEdges[end.Id] = new TimelineHit(end, start, TimelinePart.TrailingEdge);
            }
        }

        private void UpdateEntryCursor()
        {
            activeTrack = hasSelected ? selectedMark.Row : timelineRow;
            if (!hasSelected)
            {
                if (hurtLaneFocused && trackOrder.Contains(HurtLane)) activeTrack = HurtLane;
                else if ((gameplaySelection != null || targetedTimelineRow == GameplayLane) && trackOrder.Contains(GameplayLane)) activeTrack = GameplayLane;
                else if (SelectedObject != null)
                {
                    int index = effectTracks.IndexOf(SelectedObject);
                    if (index >= 0) activeTrack = Rows.Length + index;
                    else if (trackOrder.Contains(ObjectLane)) activeTrack = ObjectLane;
                }
            }
            trackEntries.Clear();
            foreach (var entry in timelineEntries)
                if (entry.Track == activeTrack) trackEntries.Add(entry);
            trackEntries.Sort((a, b) => a.Start == b.Start ? a.Order.CompareTo(b.Order) : a.Start.CompareTo(b.Start));
            entryIndex = trackEntries.FindIndex(entry => activeTrack switch
            {
                GameplayLane => gameplaySelection == entry.Id,
                HurtLane => selectedHurtWindow == entry.Id,
                _ when entry.Span != null => selectedSpan == entry.Span,
                _ => hasSelected && (entry.Id == selectedMark.Id || entry.EndId == selectedMark.Id)
            });
        }

        private void FocusTrack(int track)
        {
            selectedItems.Clear();
            hasSelected = false;
            rememberedTimelineMark = gameplaySelection = null;
            selectedSpan = null;
            hurtLaneFocused = track == HurtLane;
            targetedTimelineRow = track == GameplayLane ? GameplayLane : (int?)null;
            if (track != ObjectLane) selectedObjectId = null;
            if (track >= 0)
            {
                ExpandTrack(track);
                if (track < Rows.Length) targetedTimelineRow = timelineRow = track;
                else selectedObjectId = effectTracks[track - Rows.Length].Id;
                pendingTrackReveal = track;
            }
            Repaint();
        }

        private void LocateEntry(TimelineEntry entry)
        {
            RecordNavigation();
            StopPlayback();
            FocusTrack(entry.Track);
            if (entry.Track == GameplayLane)
            {
                gameplaySelection = entry.Id;
                gameplayFold = true;
            }
            else if (entry.Track == HurtLane) selectedHurtWindow = entry.Id;
            else if (entry.Span != null) selectedSpan = entry.Span;
            else
            {
                selectedItems.Add(entry.Id);
                if (entry.EndId != null) selectedItems.Add(entry.EndId);
                RefreshTimelineSelection(marks.Find(m => m.Id == entry.Id));
            }
            seconds = TimelineSeek(entry.Start);
            RevealTimelineTime(entry.Start);
            status = $"{entry.Title} · {ActionVisuals.Frame(entry.Start)} 帧";
        }

        private void StepEntry(int direction)
        {
            int next = entryIndex >= 0 ? entryIndex + direction : direction > 0 ? 0 : trackEntries.Count - 1;
            if (next >= 0 && next < trackEntries.Count) LocateEntry(trackEntries[next]);
        }

        private void ShowEntryList()
        {
            var menu = new WorkbenchMenu();
            for (int i = 0; i < trackEntries.Count; i++)
            {
                var entry = trackEntries[i];
                string frames = entry.End > entry.Start ? $"{ActionVisuals.Frame(entry.Start)}–{ActionVisuals.Frame(entry.End)}" : $"{ActionVisuals.Frame(entry.Start)}";
                string name = (entry.Title ?? "").Replace('/', '／');
                menu.Add($"{i + 1:00}   {name}", i == entryIndex, () => LocateEntry(entry), frames + "f", literal: true);
            }
            menu.ShowAsContext();
        }

        private void EnsureTimelineActions()
        {
            if (timelineVariants != null) return;
            var library = WorkbenchDraft.Library;
            timelineVariants = AssetDatabase.FindAssets("t:SlashDefinition", new[] { "Assets" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<SlashDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(asset => asset && (!library || Array.IndexOf(library.swords, asset) < 0))
                .OrderBy(asset => AssetDatabase.GetAssetPath(asset), StringComparer.Ordinal).ToArray();
        }

        private void GoToTimelineAction(int index)
        {
            if (index < 0 || index >= Actions.Length + timelineVariants.Length) return;
            if (index < Actions.Length) FocusAction(Actions[index], 0);
            else
            {
                var variant = timelineVariants[index - Actions.Length];
                if (variant && ResolvePoseDraft()) SelectResourceAction(variant);
            }
        }

        private void ShowTimelineActions()
        {
            var menu = new WorkbenchMenu();
            for (int i = 0; i < Actions.Length; i++)
            {
                int index = i;
                menu.AddItem(new GUIContent($"{i + 1:00}   {Labels[i]}"), !resourceAction && action == i, () => GoToTimelineAction(index));
            }
            if (timelineVariants.Length > 0) menu.AddSeparator("");
            for (int i = 0; i < timelineVariants.Length; i++)
            {
                var asset = timelineVariants[i];
                if (!asset) continue;
                menu.AddItem(new GUIContent($"动作资产/{Actions.Length + i + 1:00}   {asset.name}"), asset == resourceAction,
                    () => { if (asset && ResolvePoseDraft()) SelectResourceAction(asset); });
            }
            menu.ShowAsContext();
        }
    }
}
