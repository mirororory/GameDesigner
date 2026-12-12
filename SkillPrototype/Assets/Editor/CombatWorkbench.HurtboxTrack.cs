using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const string HurtboxDrag = "BladeLab.Workbench.Hurtbox";
        private string selectedHurtbox, selectedHurtWindow;
        private Vector2? hurtboxDragStart;

        private CombatBody PlayerCollisionPreview
        {
            get
            {
                var source = WorkbenchTrials.SelectedLevel;
                var layout = baseline ? source : WorkbenchDocumentStore.ExistingDraft(source) ?? source;
                if (!layout || layout.Data?.Elements == null) return default;
                return Array.Find(layout.Data.Elements, e => e.Kind == LevelElementKind.PlayerSpawn).ConfiguredActorCollision;
            }
        }

        private ActionHurtboxWindow[] CurrentHurtboxWindows =>
            Sword ? Shown.Get((SwordMove)action).Score?.HurtboxWindows ?? Array.Empty<ActionHurtboxWindow>() : Array.Empty<ActionHurtboxWindow>();

        private void DrawHurtboxInspector()
        {
            var body = PlayerCollisionPreview;
            var shapes = body.Enabled ? body.Hurtboxes ?? Array.Empty<CombatShape>() : Array.Empty<CombatShape>();
            var windows = CurrentHurtboxWindows;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("玩家受击关闭窗口", EditorStyles.miniBoldLabel);
            if (shapes.Length == 0)
                EditorGUILayout.LabelField("在试招关卡配置玩家出生点的受击形状。", EditorStyles.wordWrappedMiniLabel);
            else
            {
                int shapeIndex = Mathf.Max(0, Array.FindIndex(shapes, shape => shape.Id == selectedHurtbox));
                shapeIndex = WorkbenchChrome.Popup("受击形状", shapeIndex, shapes.Select(shape => shape.DisplayName).ToArray());
                selectedHurtbox = shapes[shapeIndex].Id;
                var label = new GUIContent("拖到受击轨 · 或点击在当前帧关闭");
                Rect rect = GUILayoutUtility.GetRect(label, WorkbenchChrome.Small);
                if (GUI.Button(rect, label, WorkbenchChrome.Small))
                    AddHurtboxWindow(selectedHurtbox, seconds);
                var evt = Event.current;
                if (evt.rawType == EventType.MouseDown && evt.button == 0 && rect.Contains(evt.mousePosition))
                    hurtboxDragStart = evt.mousePosition;
                if (evt.rawType == EventType.MouseUp) hurtboxDragStart = null;
                if (GUI.enabled && evt.rawType == EventType.MouseDrag && hurtboxDragStart.HasValue &&
                    Vector2.Distance(hurtboxDragStart.Value, evt.mousePosition) >= 4f)
                {
                    hurtboxDragStart = null;
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.SetGenericData(HurtboxDrag, selectedHurtbox);
                    DragAndDrop.StartDrag(shapes[shapeIndex].DisplayName);
                    if (evt.type != EventType.Used) evt.Use();
                }
            }
            if (windows.Length == 0) return;
            int index = Mathf.Max(0, Array.FindIndex(windows, w => w.Id == selectedHurtWindow));
            index = WorkbenchChrome.Popup("关闭窗口", index, windows.Select(w =>
            {
                var shape = Array.Find(shapes, item => item.Id == w.HurtboxId);
                return $"{shape.DisplayName ?? w.HurtboxId} · {ActionVisuals.Frame(w.Start)}f";
            }).ToArray());
            var selected = windows[index];
            selectedHurtWindow = selected.Id;
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle("启用关闭窗口", selected.Enabled);
            int start = Mathf.Clamp(EditorGUILayout.DelayedIntField("关闭始帧（含）", ActionVisuals.Frame(selected.Start), WorkbenchChrome.Number), 0, 35999);
            int end = Mathf.Clamp(EditorGUILayout.DelayedIntField("恢复帧（不含）", ActionVisuals.Frame(selected.End), WorkbenchChrome.Number), start + 1, 36000);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(draft, "编辑受击关闭窗口");
                selected.Enabled = enabled;
                selected.Start = start / 60f;
                selected.End = end / 60f;
                StopPlayback();
            }
            if (!GUILayout.Button("删除关闭窗口", WorkbenchChrome.Small)) return;
            Undo.RecordObject(draft, "删除受击关闭窗口");
            EditableScore().HurtboxWindows = windows.Where(window => window != selected).ToArray();
            selectedHurtWindow = null;
        }

        private void AddHurtboxWindow(string hurtboxId, float time)
        {
            Undo.RecordObject(draft, "添加受击关闭窗口");
            var score = EditableScore();
            int frame = Mathf.Max(0, Mathf.RoundToInt(time * 60f));
            float start = frame / 60f;
            var item = new ActionHurtboxWindow { HurtboxId = hurtboxId, Start = start, End = (frame + 6) / 60f };
            score.HurtboxWindows = (score.HurtboxWindows ?? Array.Empty<ActionHurtboxWindow>()).Append(item).ToArray();
            selectedHurtWindow = item.Id;
            StopPlayback();
            seconds = TimelineSeek(start);
            collisionExpanded = collisionHurt = true;
            Repaint();
        }

        private void DrawHurtboxLane(float length, float left)
        {
            if (!Sword || drawingGraphTimeline) return;
            var windows = CurrentHurtboxWindows;
            if (windows.Length == 0 && (!collisionExpanded || !PlayerCollisionPreview.Enabled)) return;
            Rect line = GUILayoutUtility.GetRect(80f, 20f, GUILayout.ExpandWidth(true));
            var track = new Rect(line.x + left, line.y, Mathf.Max(1f, line.width - left - 10f), line.height);
            WorkbenchChrome.Paint(line, WorkbenchChrome.BarColor);
            if (GUI.Button(new Rect(line.x + 7f, line.y, left - 12f, line.height),
                new GUIContent(TrackNumber(HurtLane) + "  免受击窗口", "区间内关闭指定的玩家受击部位"), WorkbenchChrome.Hint))
                FocusTrack(HurtLane);
            WorkbenchChrome.Paint(track, WorkbenchChrome.Recess);
            var evt = Event.current;
            if (!baseline && track.Contains(evt.mousePosition) &&
                (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform) &&
                DragAndDrop.GetGenericData(HurtboxDrag) is string hurtboxId)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                if (evt.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    AddHurtboxWindow(hurtboxId, viewStart + (evt.mousePosition.x - track.x) / track.width * length);
                }
                evt.Use();
            }
            GUI.BeginGroup(track);
            try
            {
                foreach (var window in windows)
                {
                    float x = (window.Start - viewStart) / length * track.width;
                    float width = Mathf.Max(5f, (window.End - window.Start) / length * track.width);
                    var rect = new Rect(x, 2f, width, 16f);
                    int start = ActionVisuals.Frame(window.Start), end = ActionVisuals.Frame(window.End);
                    DrawTimelineRange(rect, TrackColors[3], window.Enabled, window.Id == selectedHurtWindow,
                        width >= 56f ? $"{start}–{end} 帧" : "", $"关闭受击 [{start}, {end}) 帧", false, false);
                    if (!GUI.Button(rect, GUIContent.none, GUIStyle.none)) continue;
                    FocusTrack(HurtLane);
                    selectedHurtWindow = window.Id;
                    collisionExpanded = collisionHurt = jointInspection = true;
                    StopPlayback();
                    seconds = TimelineSeek(window.Start);
                    OpenFloatingTool(FloatTool.Parameters, keepOpen: false);
                }
            }
            finally { GUI.EndGroup(); }
        }
    }
}
