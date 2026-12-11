using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyTimelineKeyboard()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            void Draw() { w.PaintForCheck(); w.PaintForCheck(); }
            void Key(KeyCode code, bool shift = false)
            {
                w.SendEvent(new Event { type = EventType.KeyDown, keyCode = code, shift = shift });
                Draw();
            }
            void Focus(FloatTool tool)
            {
                w.OpenFloatingTool(tool);
                Draw();
                var panel = w.floatFrames.Find(frame => frame.Tool == tool);
                Check(panel.Tool == tool && panel.Rect.width > 0f, $"{tool} is shown");
                Vector2 grip = w.FloatTitleGrip(panel).center;
                Check(w.HitFloatingTool(grip) == tool, $"{tool} title can receive the focus click");
                w.VerifyFloatClick(grip);
                Check(w.floatFocus == tool, $"{tool} owns keyboard focus");
            }
            bool OnFrame(int frame) => Mathf.Abs(w.seconds - frame / 60f) < .0005f;

            try
            {
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.ShowUtility();
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.page = w.action = 0;
                w.sounds = false;
                w.recoveryChecked = true;
                w.recovery = null;
                w.floatLayout = new FloatLayout();
                w.EnsureDraft();
                w.Reload();
                w.baseline = w.jointInspection = w.loopSelection = false;
                w.hiddenRows.Clear();
                w.presentation.VisualActions.Clear();
                var score = w.EditableScore();
                score.Poses = new[] {
                    new ActionPoseKey { Id = "keyboard-pose-first", Time = 4f / 60f },
                    new ActionPoseKey { Id = "keyboard-pose-disabled", Time = 5f / 60f, Enabled = false },
                    new ActionPoseKey { Id = "keyboard-pose-next", Time = 6f / 60f }
                };
                score.GameplayEvents = new[] {
                    new ActionGameplayEvent { Id = "keyboard-event-first", EventId = "先发生", Time = 3f / 60f },
                    new ActionGameplayEvent { Id = "keyboard-event-other-track", EventId = "其它轨道", Time = 5.5f / 60f }
                };
                w.SetAssetPreviewVisible(false);
                Draw();

                foreach (var tool in new[] { FloatTool.Scene, FloatTool.Graph, FloatTool.Assets, FloatTool.Parameters })
                {
                    Focus(tool);
                    w.seconds = 8f / 60f;
                    Key(KeyCode.LeftArrow);
                    Key(KeyCode.RightArrow, shift: true);
                    Key(KeyCode.DownArrow);
                    Key(KeyCode.Space);
                    Check(OnFrame(8) && !w.playing, $"{tool} does not run timeline keyboard commands");
                }

                Focus(FloatTool.Timeline);
                w.seconds = 8.2f / 60f;
                Key(KeyCode.RightArrow);
                Check(OnFrame(9), "Right advances to one exact authored frame from a subframe playhead");
                Key(KeyCode.RightArrow, shift: true);
                Check(OnFrame(14), "Shift+Right advances five frames");
                Key(KeyCode.LeftArrow, shift: true);
                Check(OnFrame(9), "Shift+Left returns five frames");
                w.seconds = 2f / 60f;
                Key(KeyCode.LeftArrow, shift: true);
                Check(OnFrame(0), "Rewinding at the beginning clamps to frame zero");
                w.seconds = w.Duration() - 1f / 60f;
                Key(KeyCode.RightArrow, shift: true);
                Check(Mathf.Abs(w.seconds - w.Duration()) < .0005f, "Fast stepping clamps to the end of the action");

                w.seconds = 0f;
                w.hasSelected = false;
                w.selectedItems.Clear();
                w.gameplaySelection = w.selectedObjectId = null;
                w.hiddenRows.Add(1);
                Key(KeyCode.DownArrow);
                Check(OnFrame(3) && w.gameplaySelection == "keyboard-event-first", "Down finds the next visible event without a selection");
                w.hiddenRows.Remove(1);
                w.seconds = 0f;
                w.verticalScroll = Vector2.zero;
                Draw();
                var poseTrackName = new Vector2(w.timelineRect.x + 32f,
                    w.timelineRect.y + TimelineRulerHeight + TimelineRowHeight * 1.5f);
                w.VerifyFloatClick(poseTrackName / w.layoutScale);
                Check(w.targetedTimelineRow == 1 && !w.hasSelected, "Clicking a track name sets the navigation target without picking an event");
                Key(KeyCode.DownArrow);
                Check(OnFrame(4) && w.selectedMark.Id == "keyboard-pose-first",
                    $"Down prioritizes the clicked track (actual {w.selectedMark.Id}, {w.seconds * 60f:F2}f, focus {w.floatFocus}, " +
                    $"candidates {string.Join(", ", w.marks.FindAll(mark => mark.Row == 1).ConvertAll(mark => $"{mark.Id}:{mark.Time * 60f:F2}/{mark.Enabled}"))})");
                w.viewStart = .02f;
                w.viewLength = .06f;
                Key(KeyCode.DownArrow);
                Check(OnFrame(6) && w.selectedMark.Id == "keyboard-pose-next",
                    $"Down prefers the same track and skips disabled events (actual {w.selectedMark.Id}, {w.seconds * 60f:F2}f)");
                Check(w.seconds >= w.viewStart && w.seconds <= w.viewStart + w.viewLength, "Jumping reveals an event outside the previous time window");
                Key(KeyCode.UpArrow);
                Check(OnFrame(4) && w.selectedMark.Id == "keyboard-pose-first", "Up returns to the previous event on the same track");
                w.seconds = w.Duration();
                Key(KeyCode.DownArrow);
                Check(Mathf.Abs(w.seconds - w.Duration()) < .0005f, "Event navigation at the end does not wrap");

                w.seconds = 6f / 60f;
                Draw();
                w.VerifyFloatClick(w.timelineFrameControl / w.layoutScale);
                w.SendEvent(Event.KeyboardEvent("^a"));
                w.SendEvent(Event.KeyboardEvent("1"));
                w.SendEvent(Event.KeyboardEvent("2"));
                Key(KeyCode.LeftArrow);
                Key(KeyCode.RightArrow, shift: true);
                Check(OnFrame(6), "Arrow keys are routed to the active frame input before timeline shortcuts");
                w.SendEvent(Event.KeyboardEvent("return"));
                Draw();
                Check(OnFrame(12), "The edited frame field still commits by Enter");
                Key(KeyCode.Space);
                Check(w.playing, "Space starts playback from the focused timeline");
                Key(KeyCode.Space);
                Check(!w.playing, "Space pauses playback from the focused timeline");
                Debug.Log("WORKBENCH TIMELINE KEYBOARD VERIFIED · float focus, 1/5-frame steps, text priority, event tracks and bounds");
            }
            finally
            {
                w.recovery = new RecoveryData();
                if (w.draft && w.presentation) w.Reload();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
