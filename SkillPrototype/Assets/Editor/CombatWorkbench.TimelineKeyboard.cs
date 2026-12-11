using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const int TimelineFastStep = 5;

        private readonly struct TimelineEventTarget
        {
            public readonly float Time;
            public readonly string Label;
            public readonly Mark? Mark;
            public readonly ActionGameplayEvent Gameplay;
            public readonly VisualAttachment Attachment;

            public TimelineEventTarget(float time, string label, Mark? mark = null,
                ActionGameplayEvent gameplay = null, VisualAttachment attachment = null)
            {
                Time = time;
                Label = label;
                Mark = mark;
                Gameplay = gameplay;
                Attachment = attachment;
            }
        }

        private void JumpTimelineEvent(bool forward)
        {
            float position = ViewportSeconds;
            float duration = Duration();
            float direction = forward ? 1f : -1f;
            int activeRow = hasSelected ? selectedMark.Row : targetedTimelineRow ?? -1;
            bool gameplayTrack = activeRow < 0 && !string.IsNullOrEmpty(gameplaySelection);
            string activeAttachment = activeRow < 0 && !gameplayTrack ? selectedObjectId : null;
            var score = Sword ? Shown.Get((SwordMove)action).Score : null;
            float nearest = float.PositiveInfinity, nearestOnTrack = float.PositiveInfinity;
            TimelineEventTarget? next = null, nextOnTrack = null;

            void Consider(TimelineEventTarget target, bool sameTrack)
            {
                if (target.Time < 0f || target.Time > duration) return;
                float time = JointInspectionActive ? ActionVisuals.Frame(target.Time) / 60f : target.Time;
                float distance = (time - position) * direction;
                if (!(distance > .0001f)) return;
                if (distance < nearest)
                {
                    next = target;
                    nearest = distance;
                }
                if (sameTrack && distance < nearestOnTrack)
                {
                    nextOnTrack = target;
                    nearestOnTrack = distance;
                }
            }

            foreach (var mark in marks)
                if (mark.Enabled && !hiddenRows.Contains(mark.Row) && ActionScore.Enabled(score, mark.Row))
                    Consider(new TimelineEventTarget(mark.Time, mark.Label, mark: mark), mark.Row == activeRow);

            foreach (var item in GameplayItems)
                if (item != null && item.Enabled)
                    Consider(new TimelineEventTarget(MarkerStart(item), item.EventId, gameplay: item), gameplayTrack);

            if (Visuals != null)
                foreach (var layer in Visuals.Objects)
                {
                    if (layer == null || layer.Windows == null) continue;
                    bool selected = layer.Id == activeAttachment;
                    if (layer.Target == VisualTarget.Effect ? !layer.EffectEnabled : !selected) continue;
                    foreach (var window in layer.Windows)
                    {
                        if (window == null) continue;
                        Consider(new TimelineEventTarget(window.First / 60f, layer.Name + "开始", attachment: layer), selected);
                        Consider(new TimelineEventTarget(window.End / 60f, layer.Name + "结束", attachment: layer), selected);
                    }
                }

            var destination = nextOnTrack ?? next;
            if (!destination.HasValue) return;
            var selectedEvent = destination.Value;
            RecordNavigation();
            StopPlayback();
            seconds = TimelineSeek(selectedEvent.Time);
            RevealTimelineTime(seconds);
            selectedItems.Clear();
            rememberedTimelineMark = null;
            selectedObjectId = selectedEvent.Attachment?.Id;
            gameplaySelection = selectedEvent.Gameplay?.Id;
            hasSelected = selectedEvent.Mark.HasValue;
            if (selectedEvent.Mark.HasValue)
            {
                selectedMark = selectedEvent.Mark.Value;
                selectedItems.Add(selectedMark.Id);
                timelineRow = selectedMark.Row;
                RevealTimelineRow(timelineRow);
            }
            if (selectedEvent.Gameplay != null) gameplayFold = true;
            if (selectedEvent.Attachment?.Target == VisualTarget.Effect) timelineEffectFocus = selectedObjectId;
            status = $"{selectedEvent.Label} · {ActionVisuals.Frame(seconds)} 帧";
            Repaint();
        }

        private void RevealTimelineRow(int row)
        {
            int displayedRow = rowPositions[row];
            if (displayedRow < 0) return;
            float visible = Mathf.Max(TimelineRowHeight, timelineRect.height - TimelineRulerHeight - TimelineScrollHeight);
            float top = displayedRow * TimelineRowHeight;
            verticalScroll.y = Mathf.Clamp(verticalScroll.y, Mathf.Max(0f, top + TimelineRowHeight - visible), top);
        }
    }
}
