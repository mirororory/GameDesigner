using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float TimelineInlineControlsWidth = 526f;
        private const float TimelineFullLabelsWidth = 752f;
        private static readonly string[] TimelineSpeedLabels = { "0.25×", "0.5×", "1×" };
        private static readonly float[] TimelineSpeeds = { .25f, .5f, 1f };
        [SerializeField] private bool timelineSnap = true;
        private Vector2 timelinePlayControl, timelinePreviousControl, timelineNextControl, timelineFrameControl;
        private Vector2 timelineZoomInControl, timelineFitControl, timelineSnapControl, timelineOptionsControl;

        private float TimelineToolbarHeight => JointInspectionActive || loopSelection ? 54f : 28f;
        private bool TimelineDragSnaps(Event input) => timelineSnap && !input.shift;

        private void DrawTimelineToolbar()
        {
            float width = Mathf.Max(0f, ActionColumnWidth - 12f);
            bool roomy = width >= TimelineFullLabelsWidth;
            bool inline = width >= TimelineInlineControlsWidth;
            bool stepButtons = width >= 236f;
            if (Event.current.type == EventType.Repaint)
            {
                timelinePreviousControl = timelineNextControl = Vector2.zero;
                timelineZoomInControl = timelineFitControl = timelineSnapControl = Vector2.zero;
            }

            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                if (stepButtons && TimelineToolbarButton(roomy ? "上一帧" : "‹", "上一帧（←） · Shift + ← 快退 5 帧", WorkbenchChrome.Button,
                    roomy ? 54f : 24f, ref timelinePreviousControl)) StepTimelineFrame(-1);

                string play = playing ? "暂停" : "播放";
                if (TimelineToolbarButton(roomy ? (playing ? "Ⅱ 暂停" : "▶ 播放") : play, play + "（空格）",
                    WorkbenchChrome.Primary, roomy ? 72f : stepButtons ? 48f : 42f, ref timelinePlayControl)) TogglePlayback();

                if (stepButtons && TimelineToolbarButton(roomy ? "下一帧" : "›", "下一帧（→） · Shift + → 快进 5 帧", WorkbenchChrome.Button,
                    roomy ? 54f : 24f, ref timelineNextControl)) StepTimelineFrame(1);

                WorkbenchChrome.Separate();
                DrawTimelineFrame(roomy, inline, stepButtons);

                if (inline)
                {
                    WorkbenchChrome.Separate();
                    DrawTimelineInlineTools(roomy);
                }
                GUILayout.FlexibleSpace();
                if (TimelineToolbarButton("选项", "播放速度、缩放、吸附、声音、循环和姿势关键帧", WorkbenchChrome.Secondary,
                    stepButtons ? 46f : 42f, ref timelineOptionsControl)) ShowTimelineToolbarMenu();
            }
            if (JointInspectionActive) DrawJointInspectionRange();
            else if (loopSelection) DrawTimelineLoopRange();
        }

        private bool TimelineToolbarButton(string text, string tooltip, GUIStyle style, float width, ref Vector2 probe)
        {
            var content = new GUIContent(text, tooltip);
            Rect rect = GUILayoutUtility.GetRect(content, style, GUILayout.Width(width));
            RecordTimelineControl(rect, ref probe);
            return GUI.Button(rect, content, style);
        }

        private void RecordTimelineControl(Rect rect, ref Vector2 probe)
        {
            if (Event.current.type == EventType.Repaint)
                probe = GUIUtility.GUIToScreenPoint(rect.center) - guiOrigin;
        }

        private void DrawTimelineFrame(bool roomy, bool inline, bool stepButtons)
        {
            GUILayout.Label(inline ? "当前帧" : "帧", WorkbenchChrome.Hint, GUILayout.Width(inline ? 34f : 13f));
            int current = ActionVisuals.Frame(seconds);
            const string fieldHelp = "输入帧编号后按 Enter 跳转";
            Rect rect = GUILayoutUtility.GetRect(GUIContent.none, WorkbenchChrome.Field, GUILayout.Width(stepButtons ? 41f : 37f));
            RecordTimelineControl(rect, ref timelineFrameControl);
            int frame = EditorGUI.DelayedIntField(rect, current, WorkbenchChrome.Field);
            GUI.Label(rect, new GUIContent(string.Empty, fieldHelp));
            if (frame != current)
            {
                StopPlayback();
                seconds = TimelineSeek(Mathf.Clamp(frame, 0, LastTimelineFrame) / 60f);
                RevealTimelineTime(seconds);
            }
            string count = $"/ {LastTimelineFrame}";
            GUILayout.Label(new GUIContent(roomy ? $"{count}  ·  {seconds:F2} 秒" : count, $"共 {LastTimelineFrame} 帧 · 当前 {seconds:F2} 秒"),
                WorkbenchChrome.Hint, GUILayout.Width(roomy ? 105f : stepButtons ? 44f : 33f));
        }

        private void DrawTimelineInlineTools(bool roomy)
        {
            if (roomy) GUILayout.Label("速度", WorkbenchChrome.Hint, GUILayout.Width(25f));
            int rate = speed == 1f ? 2 : speed == .5f ? 1 : 0;
            int next = WorkbenchChrome.Popup(rate, TimelineSpeedLabels, GUILayout.Width(64f));
            if (rate != next) SetTimelineSpeed(TimelineSpeeds[next]);

            WorkbenchChrome.Separate();
            if (GUILayout.Button(new GUIContent("−", "缩小时间轴（Ctrl 滚轮）"), WorkbenchChrome.Button, GUILayout.Width(24f))) ZoomTimeline(1.25f);
            if (TimelineToolbarButton("+", "放大时间轴（Ctrl 滚轮）", WorkbenchChrome.Button, 24f, ref timelineZoomInControl)) ZoomTimeline(.8f);
            if (TimelineToolbarButton("全段", "显示完整动作；F 聚焦选区或完整动作", WorkbenchChrome.Button, 42f, ref timelineFitControl))
                FitTimeline();

            var snap = new GUIContent("吸附", "拖动时贴合帧网格及附近事件，按住 Shift 临时关闭");
            Rect rect = GUILayoutUtility.GetRect(snap, WorkbenchChrome.Toggle, GUILayout.Width(43f));
            RecordTimelineControl(rect, ref timelineSnapControl);
            timelineSnap = GUI.Toggle(rect, timelineSnap, snap, WorkbenchChrome.Toggle);
            if (roomy)
            {
                bool nextSounds = GUILayout.Toggle(sounds, new GUIContent("声音", "播放动作时试听时间轴声音"), WorkbenchChrome.Toggle, GUILayout.Width(43f));
                if (nextSounds != sounds) ToggleTimelineSound();
            }
        }

        private void DrawTimelineLoopRange()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                GUILayout.Label("循环秒", WorkbenchChrome.Hint, GUILayout.Width(48f));
                float duration = Duration();
                EditorGUI.BeginChangeCheck();
                loopFrom = Mathf.Clamp(EditorGUILayout.DelayedFloatField(loopFrom, WorkbenchChrome.Field, GUILayout.Width(58f)), 0f, duration);
                GUILayout.Label("到", WorkbenchChrome.Hint, GUILayout.Width(14f));
                loopUntil = Mathf.Clamp(EditorGUILayout.DelayedFloatField(loopUntil > loopFrom ? loopUntil : duration,
                    WorkbenchChrome.Field, GUILayout.Width(58f)), loopFrom, duration);
                if (EditorGUI.EndChangeCheck()) RestartTimelineAudio();
            }
        }

        private void SetTimelineSpeed(float value)
        {
            speed = value;
            RestartTimelineAudio();
            Repaint();
        }

        private void ZoomTimeline(float factor)
        {
            float length = Mathf.Max(.04f, viewLength);
            float anchor = seconds >= viewStart && seconds <= viewStart + length ? seconds : viewStart + length * .5f;
            float ratio = (anchor - viewStart) / length;
            viewLength = Mathf.Clamp(length * factor, .04f, 120f);
            viewStart = Mathf.Max(-.1f, anchor - ratio * viewLength);
            Repaint();
        }

        private void ToggleTimelineSound()
        {
            sounds = !sounds;
            RestartTimelineAudio();
            Repaint();
        }

        private void ToggleTimelineLoop()
        {
            loopSelection = !loopSelection;
            RestartTimelineAudio();
            Repaint();
        }

        private void ToggleTimelineInspection()
        {
            jointInspection = !jointInspection;
            if (jointInspection)
            {
                if (loopUntil <= loopFrom) SetInspectionRange(0, LastTimelineFrame);
                loopSelection = true;
                seconds = TimelineSeek(seconds);
            }
            RestartTimelineAudio();
            Repaint();
        }

        private GenericMenu BuildTimelineToolbarMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent(playing ? "暂停（空格）" : "播放（空格）"), false, TogglePlayback);
            menu.AddItem(new GUIContent("逐帧/上一帧（←）"), false, () => StepTimelineFrame(-1));
            menu.AddItem(new GUIContent("逐帧/下一帧（→）"), false, () => StepTimelineFrame(1));
            menu.AddItem(new GUIContent("逐帧/快退 5 帧（Shift + ←）"), false, () => StepTimelineFrame(-TimelineFastStep));
            menu.AddItem(new GUIContent("逐帧/快进 5 帧（Shift + →）"), false, () => StepTimelineFrame(TimelineFastStep));
            menu.AddItem(new GUIContent("事件定位/上一个（↑）"), false, () => JumpTimelineEvent(false));
            menu.AddItem(new GUIContent("事件定位/下一个（↓）"), false, () => JumpTimelineEvent(true));
            menu.AddItem(new GUIContent("姿势关键帧/上一个"), false, () => JumpPose(false));
            menu.AddItem(new GUIContent("姿势关键帧/下一个"), false, () => JumpPose(true));
            for (int i = 0; i < TimelineSpeeds.Length; i++)
            {
                float rate = TimelineSpeeds[i];
                menu.AddItem(new GUIContent("播放速度/" + TimelineSpeedLabels[i]), speed == rate, () => SetTimelineSpeed(rate));
            }
            menu.AddItem(new GUIContent("时间轴缩放/放大"), false, () => ZoomTimeline(.8f));
            menu.AddItem(new GUIContent("时间轴缩放/缩小"), false, () => ZoomTimeline(1.25f));
            menu.AddItem(new GUIContent("时间轴缩放/显示完整动作"), false, () => { FitTimeline(); Repaint(); });
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("播放时跟随播放头"), followTimelinePlayback, () =>
            {
                followTimelinePlayback = !followTimelinePlayback;
                Repaint();
            });
            menu.AddItem(new GUIContent("拖动时吸附"), timelineSnap, () => { timelineSnap = !timelineSnap; Repaint(); });
            menu.AddItem(new GUIContent("试听声音"), sounds, ToggleTimelineSound);
            menu.AddItem(new GUIContent("循环选定区间"), loopSelection, ToggleTimelineLoop);
            if (!drawingGraphTimeline)
                menu.AddItem(new GUIContent("联合检查"), jointInspection, ToggleTimelineInspection);
            return menu;
        }

        private void ShowTimelineToolbarMenu() => BuildTimelineToolbarMenu().ShowAsContext();
    }
}
