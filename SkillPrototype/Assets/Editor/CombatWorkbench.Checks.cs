using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private Rect sceneFrameForCheck;
        private Vector2 timelinePlayheadForCheck, timelineScrollForCheck;
        private Vector2 navigatorStartForCheck, navigatorEndForCheck;
        private Vector2 windupDragForCheck;
        private float timelinePixelsPerSecondForCheck;

        private void VerifySceneFrame(string context)
        {
            var actual = viewport.ViewForCheck;
            Check(Vector2.Distance(actual.min, sceneFrameForCheck.min) < 1.5f &&
                Vector2.Distance(actual.max, sceneFrameForCheck.max) < 1.5f,
                $"Rendered 3D view matches the on-screen frame {context}: preview={actual}, frame={sceneFrameForCheck}");
        }

        internal static void VerifyPreviewAfterPlay(bool afterStop)
        {
            var window = GetWindow<CombatWorkbench>("战斗工作台");
            window.position = new Rect(40, 40, 1180, 780);
            window.EnsureDraft();
            window.page = 0;
            window.action = 0;
            window.seconds = .12f;
            window.PaintForCheck();
            Check(window.viewport != null, "Open action window builds its viewport");
            window.viewport.VerifySceneAlive();
            if (afterStop)
            {
                window.seconds = .24f;
                window.PaintForCheck();
                window.viewport.VerifySceneAlive();
                Debug.Log("WORKBENCH POST-PLAY PREVIEW RESTORED AND SCRUBBED");
                window.Close();
            }
        }
        // Drives the actual window and verifies saving through disposable project assets.
        public static void VerifyEditor()
        {
            WorkbenchDraft.InstallAssets();
            var errors = new List<string>();
            void Listen(string message, string stack, LogType type)
            { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors.Add(message); }
            Application.logMessageReceived += Listen;
            var w = CreateInstance<CombatWorkbench>();
            try
            {
                w.position = new Rect(40, 40, 1180, 780);
                w.ShowUtility();
                w.position = new Rect(40, 40, 1180, 780);
                w.EnsureDraft();
                w.Reload();
                w.action = 0; w.page = 0;
                // This gesture uses unscaled coordinates over the complete action. Other checks can persist a zoomed timeline.
                w.autoUiScale = false; w.uiScale = 1f; w.floatLayout = new FloatLayout();
                w.selectedObjectId = null; w.seconds = 0f; w.verticalScroll = Vector2.zero;
                w.hiddenRows.Clear(); w.lockedRows.Clear(); w.FitTimeline();
                w.PaintForCheck(); w.PaintForCheck();
                float initial = w.draft.Data.Horizontal.Windup;
                Rect timeline = w.timelineRect;
                Check(timeline.width > 100f, "Timeline receives a usable rectangle");
                Vector2 at = w.windupDragForCheck;
                Vector2 early = at + Vector2.left * (w.timelinePixelsPerSecondForCheck * 2f / 60f);
                w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = at, button = 0 });
                w.SendEvent(new Event { type = EventType.MouseDrag, mousePosition = early, button = 0 });
                w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = early, button = 0 });
                Check(Mathf.Abs(w.draft.Data.Horizontal.Windup - Mathf.Round((initial - 2f / 60f) * 60f) / 60f) < .001f,
                    "Dragging windup by two frames changes the authored draft");
                Check(w.original.Horizontal.Windup == initial, "Project reference stays unchanged while dragging");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(w.draft.Data.Horizontal.Windup == initial, "A single Undo restores the full drag");
                w.VerifySequenceEditing();
                w.VerifySaveRoundtrip();
                for (int i = 0; i < Actions.Length; i++)
                {
                    w.action = i;
                    w.seconds = .12f; w.PaintForCheck();
                    Check(w.Duration() > 0f, Labels[i] + " has a preview duration");
                }
                w.position = new Rect(40, 40, 800, 600);
                w.page = 1;
                for (int i = 0; i < Configs.Length; i++)
                { w.config = i; w.PaintForCheck(); }
                w.page = 2; w.PaintForCheck();
                w.page = 0; w.action = 0; w.PaintForCheck(); w.VerifyInteractionRepairs();
                WorkbenchViewport.VerifyPoseInput();
                WorkbenchViewport.VerifyRestInput();
                Check(errors.Count == 0, string.Join("\n", errors));
                Debug.Log("BLADE LAB WORKBENCH EDITOR VERIFIED · drag, Undo, isolated asset roundtrip, 15 actions, 8 configuration pages, trial panel");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
                w.Close();
            }
        }

        private void PaintForCheck()
        {
            SendEvent(new Event { type = EventType.Layout });
            SendEvent(new Event { type = EventType.Repaint });
        }

        public static void VerifyWorkspaceLayout()
        {
            var w = CreateInstance<CombatWorkbench>();
            bool hadLayout = EditorPrefs.HasKey(w.FloatingLayoutKey);
            string storedLayout = EditorPrefs.GetString(w.FloatingLayoutKey);
            try
            {
                w.ShowUtility(); w.EnsureDraft(); w.Reload(); w.action = 0; w.page = 0;
                w.autoUiScale = false; w.uiScale = 1f; w.floatLayout = new FloatLayout();
                w.editControls = false; w.assetInventory = false;
                foreach (var size in new[] { new Vector2(1180, 780), new Vector2(800, 600), new Vector2(3840, 2160) })
                {
                    w.position = new Rect(40, 40, size.x, size.y);
                    w.PaintForCheck(); w.PaintForCheck();
                    Rect scene = w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect;
                    Check(scene.width >= 270f && scene.height > 125f && w.floatBounds.Contains(scene.center),
                        $"The scene is usable in its own frame at {size}: {scene}");
                    Check(scene.width <= 860f && scene.height <= 520f && scene.width < w.floatBounds.width && scene.height < w.floatBounds.height,
                        $"The default scene has room to move and resize at {size}: scene={scene}, workspace={w.floatBounds}");
                    w.VerifySceneFrame($"at {size}");
                    Rect timeline = w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect;
                    Check(timeline.width > 100f && w.floatBounds.Contains(timeline.center), $"Timeline is an accessible floating panel at {size}");
                    Check(scene.yMax < timeline.yMin, $"The default scene and timeline leave a gap at {size}");
                }

                w.position = new Rect(40, 40, 1180, 780);
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatFrames.Exists(frame => frame.Tool == FloatTool.Assets), "The main workbench includes the asset manager");
                Rect list = w.floatFrames.Find(frame => frame.Tool == FloatTool.Assets).Rect;
                Vector2 gutter = new Vector2(list.xMax + FloatMargin * .5f, list.center.y);
                Check(w.HitFloatingTool(gutter) == FloatTool.None,
                    "Uncovered workspace has no camera input");
                Rect originalScene = w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect;
                Vector2 sceneOffset = new Vector2(46f, 36f);
                w.VerifyFloatDrag(w.FloatTitleGrip(w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene)).center, sceneOffset);
                Rect movedScene = w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect;
                Check(Vector2.Distance(movedScene.position, originalScene.position + sceneOffset) < .01f,
                    "Dragging the scene title moves the camera frame and brings it forward");
                Vector2 sizeDelta = new Vector2(-48f, -43f);
                w.VerifyFloatDrag(FloatResizeRect(movedScene).center, sizeDelta);
                Rect resizedScene = w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect;
                Check(Vector2.Distance(resizedScene.size, movedScene.size + sizeDelta) < .01f, "The scene resize adjusts both dimensions");
                w.VerifySceneFrame("after resizing");
                w.VerifyFloatClick(HeaderButton(resizedScene, 2).center);
                Check(!w.ScenePanelVisible && w.floatFrames.Exists(frame => frame.Tool == FloatTool.Scene && frame.Collapsed),
                    "Collapsing the scene hides the camera and keeps its title");
                var collapsedFrame = w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene);
                var strip = new TabStrip(collapsedFrame);
                w.VerifyFloatClick(TabStrip.Close(strip.Cell(collapsedFrame.Group.Visible.IndexOf(FloatTool.Scene))).center);
                Check(!w.floatFrames.Exists(frame => frame.Tool == FloatTool.Scene), "Closing the scene removes the frame");
                w.OpenFloatingTool(FloatTool.Scene);
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect == resizedScene &&
                    w.HitFloatingTool(FloatBodyRect(resizedScene).center) == FloatTool.Scene,
                    "Reopening the scene restores its previous bounds and camera input");

                Rect before = w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect;
                w.VerifyFloatDrag(new Vector2(before.x + 84f, before.y + 10f), new Vector2(0f, -45f));
                Rect moved = w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect;
                Check(Mathf.Abs(moved.y - before.y + 45f) < .01f, "Dragging the title moves the timeline panel");
                w.VerifyFloatDrag(FloatResizeRect(moved).center, new Vector2(-52f, -36f));
                Rect resized = w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect;
                Check(Vector2.Distance(resized.size, moved.size - new Vector2(52f, 36f)) < .01f, "Dragging the corner resizes the timeline panel");
                Check(w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect == resizedScene,
                    "Moving or resizing the timeline leaves the positioned scene intact");
                Check(w.HitFloatingTool(resized.center) == FloatTool.Timeline, "The timeline receives input in front of the scene");

                w.position = new Rect(40, 40, 620, 450);
                w.PaintForCheck(); w.PaintForCheck();
                Rect compact = w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect;
                Check(w.floatBounds.Contains(FloatHeaderRect(compact).center), "A positioned panel remains reachable at smaller sizes");
                w.OpenFloatingTool(FloatTool.Assets);
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatFrames.Count > 0 && w.floatFrames[w.floatFrames.Count - 1].Tool == FloatTool.Assets,
                    "The asset manager can be brought in front on a narrow window");
                w.floatLayout = null;
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatOrder.Count > 0 && w.floatOrder[w.floatOrder.Count - 1] == FloatTool.Assets,
                    "Panel stacking order survives loading the workspace layout");
                w.position = new Rect(40, 40, 1180, 780);
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatFrames.Find(frame => frame.Tool == FloatTool.Timeline).Rect == resized,
                    "Returning to the larger window restores the user's panel placement");
                Check(w.floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect == resizedScene,
                    "Loading the layout and returning to the larger window restores the scene frame");
                w.page = 1;
                w.PaintForCheck(); w.PaintForCheck();
                Rect configPanel = w.floatFrames.Find(frame => frame.Tool == FloatTool.Parameters).Rect;
                Check(configPanel.width > 100f && configPanel.width < w.floatBounds.width * .8f,
                    "Configuration uses a compact panel and leaves room to inspect the scene");
                w.uiScale = 1.5f;
                w.PaintForCheck(); w.PaintForCheck();
                Check(Mathf.Approximately(w.layoutScale, 1.5f), "Manual scale applies to the scene");
                w.VerifySceneFrame("at 150% scale");
                Debug.Log("WORKBENCH FLOATING LAYOUT VERIFIED · scene frame and tool panels, drag and resize, collapse and reopen, input routing and layout restoration");
            }
            finally
            {
                w.Close();
                if (hadLayout) EditorPrefs.SetString(w.FloatingLayoutKey, storedLayout);
                else EditorPrefs.DeleteKey(w.FloatingLayoutKey);
            }
        }

        private void VerifyFloatDrag(Vector2 from, Vector2 offset, bool resetNativeCapture = false)
        {
            Vector2 start = from * layoutScale;
            Vector2 delta = offset * layoutScale;
            var target = HitFloatingTool(from);
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = start });
            bool began = target == FloatTool.Shell ? floatBarDragging : floatDragging;
            Check(began, $"Pressing the visible grip starts a drag at {from} ({target})");
            PaintForCheck();
            if (resetNativeCapture) GUIUtility.hotControl = 0;
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = start + delta * .5f, delta = delta * .5f });
            PaintForCheck();
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = start + delta, delta = delta * .5f });
            PaintForCheck();
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = start + delta });
            PaintForCheck(); PaintForCheck();
        }

        private void VerifyFloatClick(Vector2 point)
        {
            var pointer = point * layoutScale;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = pointer });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = pointer });
            PaintForCheck(); PaintForCheck();
        }

        public static void VerifyTopFloatingPlacement()
        {
            var window = CreateInstance<CombatWorkbench>();
            string key = window.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            FloatFrame Frame(FloatTool tool) => window.floatFrames.Find(frame => frame.Tool == tool);

            try
            {
                window.ShowUtility();
                window.position = new Rect(50f, 50f, 1620f, 860f);
                window.autoUiScale = false;
                window.uiScale = 1f;
                window.recoveryChecked = true;
                window.floatLayout = new FloatLayout();
                window.page = 0;
                window.OpenFloatingTool(FloatTool.Actions);
                window.PaintForCheck(); window.PaintForCheck();

                FloatFrame actions = Frame(FloatTool.Actions);
                var topLeft = window.floatWorkspaceBounds.min + new Vector2(5f, 0f);
                Check(actions.Rect.yMin >= window.floatBounds.yMin && topLeft.y < window.floatBounds.yMin,
                    "The default placement leaves the navigation strip clear");
                window.VerifyFloatDrag(window.FloatTitleGrip(actions).center, topLeft - actions.Rect.position);
                Rect placed = Frame(FloatTool.Actions).Rect;
                var leftGrip = new Vector2(placed.xMin + 17f, placed.yMin + 14f);
                Check(Vector2.Distance(placed.position, topLeft) < .1f && window.HitFloatingTool(leftGrip) == FloatTool.Actions,
                    "The top-left workspace accepts a real panel drag and the title stays interactive");
                Check(window.HitFloatingTool(window.floatShellRect.center) == FloatTool.Shell,
                    "The navigation strip retains its input priority");

                window.floatLayout = null;
                window.PaintForCheck(); window.PaintForCheck();
                Check(Frame(FloatTool.Actions).Rect == placed, "A panel saved in the top strip restores the same position");
                var navGrip = FloatingBarGrip(window.floatShellRect).center;
                window.VerifyFloatDrag(navGrip, new Vector2(placed.xMax - 52f - window.floatShellRect.xMin, 0f));
                var sharedPoint = new Vector2(placed.xMax - 12f, placed.yMin + 14f);
                Check(window.HitFloatingTool(sharedPoint) == FloatTool.Shell &&
                    window.HitFloatingTool(leftGrip) == FloatTool.Actions,
                    "An overlapping navigation strip keeps priority while the exposed title remains draggable");
                navGrip = FloatingBarGrip(window.floatShellRect).center;
                window.VerifyFloatDrag(navGrip, new Vector2(0f, 62f));
                Check(Frame(FloatTool.Actions).Rect == placed, "Moving the navigation strip leaves the panel at the top");

                window.position = new Rect(70f, 65f, 2310f, 1220f);
                window.uiScale = 1.5f;
                window.OpenFloatingTool(FloatTool.Objects);
                window.PaintForCheck(); window.PaintForCheck();
                FloatFrame objects = Frame(FloatTool.Objects);
                var topRight = new Vector2(window.floatWorkspaceBounds.xMax - objects.Rect.width - 5f, window.floatWorkspaceBounds.yMin + 28f);
                window.VerifyFloatDrag(window.FloatTitleGrip(objects).center, topRight - objects.Rect.position);
                Rect right = Frame(FloatTool.Objects).Rect;
                Check(Vector2.Distance(right.position, topRight) < .1f,
                    $"A panel can also move into the top-right workspace at 150% zoom {objects.Rect} to {topRight} got {right}, group {window.GroupOf(FloatTool.Objects).Anchor}");
                window.VerifyFloatDrag(new Vector2(right.center.x, right.yMin + 2f), new Vector2(0f, -38f));
                Rect resized = Frame(FloatTool.Objects).Rect;
                Check(Mathf.Abs(resized.yMin - window.floatWorkspaceBounds.yMin) < .1f &&
                    Mathf.Abs(resized.yMax - right.yMax) < .1f, "The top resize edge can use the same workspace boundary");
                Debug.Log("WORKBENCH TOP FLOATING PLACEMENT VERIFIED · left and right drag, restore, navigation hit priority, 150% resize");
            }
            finally
            {
                window.recovery = new RecoveryData();
                window.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }

        public static void VerifySceneGestures()
        {
            var window = CreateInstance<CombatWorkbench>();
            string key = window.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string stored = EditorPrefs.GetString(key);
            var exceptions = new List<string>();
            void CaptureException(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Exception) exceptions.Add(message);
            }
            try
            {
                Application.logMessageReceived += CaptureException;
                window.ShowUtility();
                window.position = new Rect(60, 55, 1180, 780);
                window.autoUiScale = false;
                window.uiScale = 1f;
                window.recoveryChecked = true;
                window.floatLayout = new FloatLayout();
                window.page = 0;
                window.PaintForCheck(); window.PaintForCheck();

                FloatFrame SceneFrame() => window.floatFrames.Find(frame => frame.Tool == FloatTool.Scene);
                var scene = SceneFrame();
                var scenePlacement = window.FloatState(FloatTool.Scene);
                scenePlacement.Positioned = true;
                scenePlacement.Offset = scene.Rect.position - window.floatBounds.position;
                scenePlacement.Size = scene.Rect.size;
                var overlap = window.FloatState(FloatTool.Parameters);
                overlap.Positioned = true;
                overlap.Offset = scene.Rect.position - window.floatBounds.position;
                overlap.Size = new Vector2(350f, 135f);
                window.BringForward(FloatTool.Parameters);
                window.PaintForCheck();
                var coveredTitle = window.FloatTitleGrip(scene).center;
                Check(window.HitFloatingTool(coveredTitle) == FloatTool.Parameters, "A floating inspector can obscure the scene title");
                window.VerifyFloatClick(new Vector2(scene.Rect.x + 60f, scene.Rect.yMax - 50f));
                Check(window.HitFloatingTool(coveredTitle) == FloatTool.Scene, "Clicking the exposed scene brings its title forward on the first click");
                var delta = new Vector2(31f, 26f);
                window.VerifyFloatDrag(coveredTitle, delta, resetNativeCapture: true);
                Check(Vector2.Distance(SceneFrame().Rect.position, scene.Rect.position + delta) < .01f,
                    "The first title drag survives repaint and native capture reset");

                scenePlacement.UsesWorkspaceBounds = true;
                scenePlacement.Right = scenePlacement.Bottom = false;
                scenePlacement.Offset = new Vector2(9f, 26f);
                scenePlacement.Size = window.floatWorkspaceBounds.size - new Vector2(18f, 62f);
                window.PaintForCheck();
                Rect customTall = SceneFrame().Rect;
                var tallOffset = new Vector2(3f, 17f);
                window.VerifyFloatDrag(FloatHeaderRect(customTall).center + Vector2.right * 140f, tallOffset);
                Check(SceneFrame().Rect.size == customTall.size &&
                    Vector2.Distance(SceneFrame().Rect.position, customTall.position + tallOffset) < .01f,
                    $"A custom scene with room to move keeps its size beside the top strip {customTall} -> {SceneFrame().Rect}, anchor {SceneFrame().Group.Anchor}");

                window.position = new Rect(125, 95, 1200, 860);
                window.uiScale = 1.5f;
                window.PaintForCheck(); window.PaintForCheck();
                var placed = window.FloatState(FloatTool.Scene);
                placed.Positioned = true;
                placed.UsesWorkspaceBounds = false;
                placed.Right = placed.Bottom = false;
                placed.Offset = Vector2.one * 9f;
                placed.Size = window.floatBounds.size - Vector2.one * 18f;
                window.PaintForCheck();
                Rect large = SceneFrame().Rect;
                window.VerifyFloatDrag(window.FloatTitleGrip(SceneFrame()).center, new Vector2(34f, 39f));
                Rect restored = SceneFrame().Rect;
                Check(restored.width < large.width - 40f && restored.height < large.height - 40f &&
                    Vector2.Distance(restored.position, large.position) > 20f,
                    "Dragging a saved nearly full-size scene restores and moves it at 150%");
                var edge = new Vector2(restored.xMax - 6f, restored.center.y);
                window.VerifyFloatDrag(edge, new Vector2(-35f, 0f));
                Rect resized = SceneFrame().Rect;
                Check(Mathf.Abs(resized.width - (restored.width - 35f)) < .01f && resized.height == restored.height &&
                    resized.position == restored.position, "The right resize edge works at 150% and preserves the opposing edge");
                window.VerifySceneFrame("after a scaled edge resize");

                window.focusWorkspace = true;
                window.PaintForCheck();
                Rect focused = SceneFrame().Rect;
                window.VerifyFloatClick(HeaderButton(focused, 1).center);
                Check(!window.focusWorkspace, "The scene title provides a direct exit from focus mode");
                Check(exceptions.Count == 0, string.Join("\n", exceptions));
                Debug.Log("WORKBENCH SCENE GESTURES VERIFIED · first click raise, frame-interleaved drag, capture recovery, legacy restore, scaled edge resize and exit focus");
            }
            finally
            {
                Application.logMessageReceived -= CaptureException;
                window.Close();
                if (hadLayout) EditorPrefs.SetString(key, stored);
                else EditorPrefs.DeleteKey(key);
            }
        }

        private void VerifyInteractionRepairs()
        {
            Check((draft.hideFlags & HideFlags.NotEditable) == 0 && (presentation.hideFlags & HideFlags.NotEditable) == 0,
                "Serialized draft and presentation controls must remain editable");
            baseline = false; FitTimeline(); seconds = Duration() * .35f; PaintForCheck();
            Vector2 from = timelinePlayheadForCheck, to = from + Vector2.right * 20;
            Check(HitFloatingTool(from / layoutScale) == FloatTool.Timeline,
                $"The rendered playhead body receives timeline input at {from}");
            float before = seconds;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = from });
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = to });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = to });
            Check(seconds > before, $"Dragging the playhead body scrubs forward ({before:F3} → {seconds:F3})");
            Rect scene = floatFrames.Find(frame => frame.Tool == FloatTool.Scene).Rect;
            Vector2 at = FloatBodyRect(scene).center;
            Check(HitFloatingTool(at) == FloatTool.Scene, "The camera receives input inside the scene frame");
            at *= layoutScale;
            Vector3 pan = viewport.CameraPanForCheck;
            SendEvent(new Event { type = EventType.MouseDown, button = 2, mousePosition = at });
            SendEvent(new Event { type = EventType.MouseDrag, button = 2, mousePosition = at + new Vector2(24, 16), delta = new Vector2(24, 16) });
            SendEvent(new Event { type = EventType.MouseUp, button = 2, mousePosition = at + new Vector2(24, 16) });
            Check(Vector3.Distance(pan, viewport.CameraPanForCheck) > .01f, "Middle mouse drag pans the preview camera");
            viewLength = Duration() * .5f; viewStart = 0; PaintForCheck();
            Vector2 scroll = timelineScrollForCheck;
            Check(HitFloatingTool(scroll / layoutScale) == FloatTool.Timeline,
                $"The rendered bottom scrollbar receives timeline input at {scroll}");
            float oldStart = viewStart;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = scroll });
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = scroll + Vector2.right * 30, delta = Vector2.right * 30 });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = scroll + Vector2.right * 30 });
            Check(viewStart > oldStart, "The time navigator pans the visible range");
            PaintForCheck();
            float right = viewStart + viewLength, previousLength = viewLength;
            DragHandle(navigatorStartForCheck, 12f);
            Check(viewLength < previousLength && Mathf.Abs(viewStart + viewLength - right) < .0001f,
                "Dragging the left zoom grip holds the right boundary in place");
            PaintForCheck();
            float left = viewStart;
            previousLength = viewLength;
            DragHandle(navigatorEndForCheck, -12f);
            Check(viewLength < previousLength && Mathf.Abs(viewStart - left) < .0001f,
                "Dragging the right zoom grip holds the left boundary in place");
            PaintForCheck();
            previousLength = viewLength;
            var grip = navigatorEndForCheck;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = grip });
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = grip + Vector2.right * 16f });
            Check(viewLength > previousLength, "Navigator resize is live before cancellation");
            SendEvent(Event.KeyboardEvent("escape"));
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = grip + Vector2.right * 16f });
            Check(Mathf.Abs(viewLength - previousLength) < .0001f && Mathf.Abs(viewStart - left) < .0001f,
                "Escape restores the visible range without changing authored timing");
            PaintForCheck();
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = navigatorEndForCheck, clickCount = 2 });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = navigatorEndForCheck });
            Check(Mathf.Approximately(viewStart, 0f) && Mathf.Approximately(viewLength, Duration()),
                "Double clicking the navigator fits the complete action");
            seconds = .1f; ChangePoseDraft(new RigAdjustment { RightLowerEuler = new Vector3(15, 0, 0) });
            seconds = .2f; PaintForCheck();
            Check(Mathf.Abs(seconds - .2f) < .0001f, "Pending pose does not lock the playhead");
            poseDirty = false;
            Debug.Log("WORKBENCH SKELETON INPUT REPAIRS VERIFIED");

            void DragHandle(Vector2 pointer, float distance)
            {
                var offset = Vector2.right * distance;
                SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = pointer });
                SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = pointer + offset, delta = offset });
                SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = pointer + offset });
            }
        }

        private void VerifySequenceEditing()
        {
            action = 0; page = 0; PaintForCheck();
            float duration = Duration(), beforeView = viewLength;
            string before = JsonUtility.ToJson(draft.Data);
            SendEvent(new Event { type = EventType.ScrollWheel, control = true, mousePosition = timelineRect.center, delta = new Vector2(0, -2) });
            Check(viewLength < beforeView && JsonUtility.ToJson(draft.Data) == before, $"Zoom changes the view while preserving action timing new={viewLength} old={beforeView} same={JsonUtility.ToJson(draft.Data) == before} hot={GUIUtility.hotControl} timeline={timelineRect} window={position}");
            FitTimeline();
            AddPose(.12f);
            var score = EditableScore();
            var pose = Array.Find(score.Poses, p => Mathf.Abs(p.Time - .12f) < .0001f);
            pose.Pose.RightHand = new Vector3(.09f, .07f, 0);
            int count = score.Poses.Length;
            selectedItems.Clear(); selectedItems.Add(pose.Id);
            CopySequence(); PasteSequence(.3f);
            Check(score.Poses.Length == count + 1 && score.Poses[count].Id != pose.Id && Mathf.Abs(score.Poses[count].Time - .3f) < .0001f,
                "Copied pose gets a stable distinct identity at its pasted time");
            lockedRows.Add(1); DeleteSelected();
            Check(score.Poses.Length == count + 1, "Locked pose track blocks deletion");
            lockedRows.Remove(1);
            selectedItems.Add(pose.Id); ToggleSelected();
            Check(!pose.Enabled, "Selected pose can be disabled");
            pose.Enabled = true;
            selectedItems.Clear(); selectedItems.Add(pose.Id); DeleteSelected();
            Check(!Array.Exists(score.Poses, p => p.Id == pose.Id), "Delete removes the selected authored key");
            AddSound(.1f); AddTrail(.1f); AddHit(.25f);
            string encoded = JsonUtility.ToJson(draft.Data);
            Check(PracticeSettingsData.TryRead(encoded, out var decoded) && decoded.Horizontal.Score.Sounds.Length > 0
                && decoded.Horizontal.Score.Hits.Length == 2, "New events and multi-hit windows roundtrip through runtime settings");
            draft.Data = JsonUtility.FromJson<PracticeSettingsData>(before);
            selectedItems.Clear(); hasSelected = false; FitTimeline();
            Debug.Log("WORKBENCH V2 SEQUENCE EDITING VERIFIED");
        }

        internal static void VerifySequenceRuntime(PracticeGame game)
        {
            string saved = game.ExportSettingsJson();
            try
            {
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Horizontal);
                var settings = game.Settings;
                settings.Score = ActionScore.FromLegacy(SwordMove.Horizontal, settings, game.Presentation);
                settings.Score.Hits = new[]
                {
                    new ActionHitWindow {Start=0,End=.04f,Group="one"},
                    new ActionHitWindow {Start=.07f,End=.10f,Group="two"}
                };
                settings.Score.CustomHits = true;
                settings.Score.Sounds = new[]
                {
                    new ActionSound {Cue=CombatCue.Horizontal,Time=-.05f},
                    new ActionSound {Cue=CombatCue.Horizontal,Time=.08f}
                };
                game.SetMoveSettings(SwordMove.Horizontal, settings);
                game.ResetTrial(); game.PositionDummy(1, 0);
                int sounds = game.Sound.Requests(CombatCue.Horizontal);
                game.CastForward(); game.Simulate(settings.Duration + .04f, Vector3.zero);
                Check(game.Health == 100 - settings.Damage * 2, "Two damage groups each hit the dummy once across many simulation slices");
                Check(game.Sound.Requests(CombatCue.Horizontal) == sounds + 2, "Each authored audio event fires once");
                settings.Score.Rows[2].Enabled = false; settings.Score.Rows[5].Enabled = false;
                game.SetMoveSettings(SwordMove.Horizontal, settings);
                game.ResetTrial(); game.PositionDummy(1, 0); sounds = game.Sound.Requests(CombatCue.Horizontal);
                game.CastForward(); game.Simulate(settings.Duration + .04f, Vector3.zero);
                Check(game.Health == 100 && game.Sound.Requests(CombatCue.Horizontal) == sounds, "Disabled tracks suppress actual damage and audio");
                Debug.Log("WORKBENCH V2 AUTHORED RUNTIME VERIFIED");
            }
            finally { game.ImportSettingsJson(saved); game.ResetTrial(); }
        }

        private void VerifySaveRoundtrip()
        {
            string folder = "Assets/WorkbenchCheck_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var candidate = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(original));
            try
            {
                var lib = Instantiate(WorkbenchDraft.Library);
                lib.swords = new SlashDefinition[WorkbenchDraft.Library.swords.Length];
                for (int i = 0; i < lib.swords.Length; i++)
                {
                    lib.swords[i] = Instantiate(WorkbenchDraft.Library.swords[i]);
                    AssetDatabase.CreateAsset(lib.swords[i], folder + "/" + i + ".asset");
                }
                AssetDatabase.CreateAsset(lib, folder + "/CombatLibrary.asset");
                var output = Instantiate(WorkbenchDraft.Presentation);
                AssetDatabase.CreateAsset(output, folder + "/Presentation.asset");
                candidate.Horizontal.Windup += .031f;
                candidate.Horizontal.ContactPose.TorsoYaw = 13f;
                candidate.Horizontal.AllowAttackChain = true;
                candidate.Horizontal.Score = ActionScore.FromLegacy(SwordMove.Horizontal, candidate.Horizontal, presentation);
                candidate.Horizontal.Score.Poses = new[] { new ActionPoseKey { Time = .1f, Pose = new RigAdjustment { RightHand = Vector3.up * .08f } } };
                candidate.Horizontal.ChainUntil = .08f;
                candidate.Motion.Roll.CustomRecovery = true;
                candidate.Motion.Roll.ChainAt = .31f;
                candidate.MachineGun.AimBurstStability = .89f;
                WorkbenchDraft.WriteAssets(candidate, presentation, lib, output);
                AssetDatabase.ImportAsset(folder + "/CombatLibrary.asset", ImportAssetOptions.ForceUpdate);
                var saved = AssetDatabase.LoadAssetAtPath<CombatLibrary>(folder + "/CombatLibrary.asset").Read(WorkbenchDraft.Seed);
                Check(saved.Horizontal.Windup == candidate.Horizontal.Windup && saved.Horizontal.ContactPose.TorsoYaw == 13f
                    && saved.Horizontal.CanChainAt(saved.Horizontal.Windup + .04f), "Authored timing, pose and chain survive reimport");
                Check(saved.Horizontal.Score != null && saved.Horizontal.Score.Poses.Length == 1 &&
                    saved.Horizontal.Score.Poses[0].Id == candidate.Horizontal.Score.Poses[0].Id,
                    "Managed action content and key identities survive Unity asset reimport");
                Check(saved.Vertical.Equals(original.Vertical) && saved.Motion.Roll.ChainTime == .31f
                    && saved.MachineGun.AimBurstStability == .89f, "Only the selected action, gun and roll change");
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        internal static void VerifyTerrainIntegration(PracticeGame game)
        {
            var root = new GameObject("Environment regression fixture");
            var originalPosition = game.WorkbenchPlayerPosition;
            var environment = root.AddComponent<PracticeEnvironment>();
            environment.GroundLayers = environment.ObstacleLayers = 1 << 30;
            GameObject Box(Vector3 at, Vector3 size)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.layer = 30; box.transform.SetParent(root.transform); box.transform.position = at; box.transform.localScale = size;
                return box;
            }
            try
            {
                game.SetMonstersEnabled(false); game.ResetTrial();
                Box(new Vector3(0, -.1f, 0), new Vector3(17, .2f, 15));
                var wall = Box(originalPosition + Vector3.right * 1.3f + Vector3.up, new Vector3(.2f, 2, 2));
                Physics.SyncTransforms();
                game.SetEnvironment(environment);
                game.Simulate(.6f, Vector3.right);
                Check(game.WorkbenchPlayerPosition.x < wall.transform.position.x - .3f, "Physical wall stops the terrain character");
                game.ResetTrial(); game.TryJump(Vector3.zero); game.Simulate(1.5f, Vector3.zero);
                Check(!game.IsAirborne && Mathf.Abs(game.WorkbenchPlayerPosition.y) < .03f, "Environment jump lands on the physical floor");
                var slope = Box(new Vector3(0, .7f, 4), new Vector3(2, .15f, 3));
                slope.transform.rotation = Quaternion.Euler(20, 0, 0); Physics.SyncTransforms();
                Check(environment.GroundAt(new Vector3(0, 1, 4), out var ground) && Vector3.Angle(ground.normal, Vector3.up) > 15,
                    "Environment reports slope height and normal");
                Debug.Log("WORKBENCH V2 TERRAIN INTEGRATION VERIFIED");
            }
            finally { game.SetEnvironment(null); UnityEngine.Object.DestroyImmediate(root); game.ResetTrial(); }
        }

        private static void Check(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException("工作台验证失败 " + detail);
        }

        internal static void VerifyCombatRules(PracticeGame game, Transform target, PracticeSettingsData defaults)
        {
            var data = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(defaults));
            var sword = data.Horizontal;
            sword.ActiveSeconds = .12f;
            sword.AllowAttackChain = true;
            sword.ChainFrom = .04f; sword.ChainUntil = .10f;
            sword.HasArmor = true; sword.ArmorFrom = .02f; sword.ArmorUntil = .12f;
            sword.HitYaw = 70f; sword.Angle = 40f;
            data.Set(SwordMove.Horizontal, sword);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetWorkbenchTake(data, Vector3.forward * 1.7f);
            game.TryCast(Vector3.forward);
            game.Simulate(.04f, Vector3.zero);
            game.Interrupt();
            Check(game.IsCasting && !game.IsStunned, "Configured armor resists interruption inside its window");
            game.Simulate(sword.Windup - .04f, Vector3.zero);
            Check(game.Health == 100 && !game.TryCast(Vector3.forward), "Rotated attack misses the forward target, and chaining is still closed");
            target.position = Quaternion.Euler(0, 70, 0) * (Vector3.forward * 1.7f);
            game.Simulate(.06f, Vector3.zero);
            Check(game.Health == 100 - sword.Damage, "Target entering the active interval receives damage once");
            game.Simulate(.01f, Vector3.zero);
            Check(game.Health == 100 - sword.Damage && game.TryCast(Vector3.forward), "The same hit cannot repeat; next action starts inside its own window");
            data.Motion.Roll.CustomRecovery = true; data.Motion.Roll.ChainAt = .22f; data.Motion.Roll.StandAt = .35f;
            game.ResetWorkbenchTake(data, Vector3.forward * 4);
            Check(game.TryRoll(Vector3.forward), "Roll starts");
            game.Simulate(.21f, Vector3.zero);
            Check(!game.TryCast(Vector3.forward), "Roll blocks attacks before the chain point");
            game.Simulate(.02f, Vector3.zero);
            Check(game.IsRolling && game.TryCast(Vector3.forward) && !game.IsRolling, "Sword can start before the visual stand point");
            game.ResetWorkbenchTake(defaults, Vector3.forward * 1.8f);
        }
    }
}
