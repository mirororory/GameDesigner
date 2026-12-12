using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyTimelineToolbar()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            var errors = new List<string>();
            void Log(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            }
            void Draw()
            {
                w.PaintForCheck();
                w.PaintForCheck();
                foreach (var point in new[] { w.timelinePreviousControl, w.timelineNextControl, w.timelineFrameControl,
                    w.timelineZoomInControl, w.timelineFitControl, w.timelineSnapControl, w.timelineOptionsControl })
                    Check(point == Vector2.zero || Mathf.Abs(point.y - w.timelinePlayControl.y) < .6f,
                        $"Timeline controls share the play button center line at {w.layoutScale:P0}");
            }
            void Click(Vector2 point)
            {
                Check(point != Vector2.zero && w.HitFloatingTool(point / w.layoutScale) == FloatTool.Timeline,
                    $"Timeline command receives input at {point} in {w.layoutScale:P0} layout");
                w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 });
                w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 });
                Draw();
            }
            void Press(string keyName) => w.SendEvent(Event.KeyboardEvent(keyName));

            Application.logMessageReceived += Log;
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
                w.OpenFloatingTool(FloatTool.Timeline);
                var timeline = w.FloatState(FloatTool.Timeline);
                timeline.Positioned = true;
                timeline.Size = new Vector2(830f, 300f);
                timeline.Offset = new Vector2(126f, 175f);
                w.seconds = 10f / 60f;
                Draw();

                Click(w.timelinePlayControl);
                Check(w.playing, "Clicking Play starts playback");
                Click(w.timelinePlayControl);
                Check(!w.playing, "Clicking Pause restores editing");
                float initial = w.seconds;
                Click(w.timelineNextControl);
                Check(Mathf.Abs(w.seconds - initial - 1f / 60f) < .0005f, "Next frame advances exactly one frame");
                Click(w.timelinePreviousControl);
                Check(Mathf.Abs(w.seconds - initial) < .0005f, "Previous frame returns to the original frame");

                w.viewStart = 0f;
                w.viewLength = .08f;
                Draw();
                Click(w.timelineFrameControl);
                Press("^a"); Press("1"); Press("2"); Press("return");
                Draw();
                Check(ActionVisuals.Frame(w.seconds) == 12, $"Committing the current-frame field jumps to the entered frame ({w.seconds * 60f:F2})");
                Check(w.viewStart <= w.seconds && w.seconds <= w.viewStart + w.viewLength && Mathf.Approximately(w.viewLength, .08f),
                    "Typing a frame outside the zoomed view reveals the destination without resetting zoom");

                w.FitTimeline();
                Draw();
                float length = w.viewLength;
                float cursorRatio = (w.seconds - w.viewStart) / length;
                Click(w.timelineZoomInControl);
                Check(w.viewLength < length && Mathf.Abs((w.seconds - w.viewStart) / w.viewLength - cursorRatio) < .001f,
                    "Zoom preserves the playhead's visual anchor");
                Click(w.timelineFitControl);
                Check(Mathf.Abs(w.viewLength - length) < .001f && Mathf.Abs(w.viewStart) < .001f, "Full range returns to the complete action");
                Check(w.TimelineDragSnaps(new Event()) && !w.TimelineDragSnaps(new Event { shift = true }), "Shift temporarily bypasses active snapping");
                Click(w.timelineSnapControl);
                Check(!w.TimelineDragSnaps(new Event()), "The visible snap toggle controls drag snapping");
                Click(w.timelineSnapControl);
                Check(w.TimelineDragSnaps(new Event()), "The snap toggle re-enables drag snapping");

                w.position = new Rect(40f, 40f, 520f, 500f);
                w.uiScale = 1.5f;
                Draw();
                Check(w.timelineSnapControl == Vector2.zero && w.timelineZoomInControl == Vector2.zero &&
                    w.timelineOptionsControl != Vector2.zero && w.HitFloatingTool(w.timelineOptionsControl / w.layoutScale) == FloatTool.Timeline &&
                    w.BuildTimelineToolbarMenu().GetItemCount() >= 15,
                    "A scaled narrow window keeps all commands available in the options menu");
                initial = w.seconds;
                Click(w.timelineNextControl);
                Check(Mathf.Abs(w.seconds - initial - 1f / 60f) < .0005f, "Single-frame mouse input works in the narrow 150% toolbar");

                w.uiScale = 2.5f;
                Draw();
                Check(w.timelinePreviousControl == Vector2.zero && w.timelineNextControl == Vector2.zero &&
                    w.timelineOptionsControl != Vector2.zero, "The narrowest layout retains playback, frame entry and the menu");
                initial = w.seconds;
                Press("left"); Draw();
                Check(Mathf.Abs(w.seconds - initial + 1f / 60f) < .0005f, "The frame-step shortcut remains available in the narrowest layout");
                Check(errors.Count == 0, string.Join("\n", errors));
                Debug.Log("WORKBENCH TIMELINE TOOLBAR VERIFIED · play and step, direct frame entry, zoom and snap, compact controls at 150% and 250%");
            }
            finally
            {
                Application.logMessageReceived -= Log;
                w.recovery = new RecoveryData();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
