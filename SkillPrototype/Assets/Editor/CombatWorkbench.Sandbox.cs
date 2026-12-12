using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private WorkbenchViewport sandboxView;
        [SerializeField] private string sandboxSelectionId;
        [SerializeField] private SceneTool sandboxTool = SceneTool.Move;
        [SerializeField] private bool sandboxLocalAxes = true, sandboxAngleSnap;
        private SceneTool? sandboxHover;
        private Vector2 sandboxInspectorScroll;
        private WorkbenchSandbox.Item SandboxSelection => WorkbenchSandbox.instance.items.Find(item => item.Visual.Id == sandboxSelectionId);

        private void DrawSandbox(Rect view)
        {
            sandboxView ??= new WorkbenchViewport();
            var rail = MeasureSceneTools(view);
            HandleSceneToolKeys(false);
            sandboxView.SceneToolsClip = rail.Bounds;
            sandboxView.LocalAxes = sandboxLocalAxes;
            sandboxView.SnapAngle = sandboxAngleSnap;
            sandboxView.ScaleObject = sandboxTool == SceneTool.Scale;
            bool editable = sandboxTool != SceneTool.Select && !EditorApplication.isPlayingOrWillChangePlaymode;
            sandboxView.DrawSandboxScene(view, SandboxSelection, sandboxTool == SceneTool.Rotate, editable,
                SelectSandboxObject, (model, point) => AddSandboxObject(WorkbenchSandbox.Shape.Model, model.name, point, model));
            DrawSceneTools(view, rail, false);
            if (view.width > 340f && view.height > 130f)
                GUI.Label(new Rect(9f, view.height - 24f, view.width - 16f, 20f), "拖入模型或预制体 · 双击聚焦 · F 聚焦所选", EditorStyles.whiteMiniLabel);
            if (Event.current.type == EventType.MouseMove || GUI.changed) Repaint();
        }

        private void SelectSandboxObject(string id)
        {
            sandboxSelectionId = id;
            Repaint();
        }

        private void AddSandboxObject(WorkbenchSandbox.Shape shape, string label, Vector3 position, GameObject model = null)
        {
            var data = WorkbenchSandbox.instance;
            var item = new WorkbenchSandbox.Item(shape, label, position, Vector3.one, model);
            if (model)
            {
                item.Visual.Scale = model.transform.localScale;
                item.Visual.Euler = model.transform.localEulerAngles;
            }
            Undo.RecordObject(data, "添加测试对象");
            data.items.Add(item);
            SelectSandboxObject(item.Visual.Id);
        }

        private void SandboxAddMenu()
        {
            var menu = new WorkbenchMenu();
            void Add(WorkbenchSandbox.Shape shape, string label)
            {
                menu.AddItem(new GUIContent(label), false, () =>
                {
                    int i = WorkbenchSandbox.instance.items.Count;
                    AddSandboxObject(shape, label + " " + (i + 1), new Vector3((i % 3 - 1) * 1.2f, .5f, 2f + i / 3 - 1));
                    sandboxView?.FrameSandboxAfterSync();
                });
            }
            Add(WorkbenchSandbox.Shape.Block, "方块");
            Add(WorkbenchSandbox.Shape.Ball, "球体");
            Add(WorkbenchSandbox.Shape.Cylinder, "圆柱");
            menu.ShowAsContext();
        }

        private void DrawSandboxInspector()
        {
            var selected = SandboxSelection;
            if (selected == null) return;
            var data = WorkbenchSandbox.instance;
            var item = selected.Visual;
            using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
            WorkbenchChrome.Paint(GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true)), WorkbenchChrome.Divider);
            using var panel = new EditorGUILayout.VerticalScope(WorkbenchChrome.Bar);
            GUILayout.Space(4f);
            using var scroll = new EditorGUILayout.ScrollViewScope(sandboxInspectorScroll,
                GUILayout.Height(Mathf.Clamp(floatingBodySize.y * .47f, 78f, 110f)));
            sandboxInspectorScroll = scroll.scrollPosition;
            EditorGUI.BeginChangeCheck();
            string label = EditorGUILayout.DelayedTextField(item.Name, WorkbenchChrome.Field);
            GUILayout.Space(3f);
            Vector3 position = SandboxVectorField("位置", item.Position);
            Vector3 rotation = SandboxVectorField("旋转", item.Euler);
            Vector3 scale = SandboxVectorField("缩放", item.Scale);
            if (EditorGUI.EndChangeCheck())
            {
                data.RecordChange();
                if (!string.IsNullOrWhiteSpace(label)) item.Name = label.Trim();
                item.Position = position;
                item.Euler = rotation;
                item.Scale = scale;
                Repaint();
            }
            GUILayout.Space(2f);
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(selected.Hidden ? "显示" : "隐藏", WorkbenchChrome.Small))
            {
                data.RecordChange();
                selected.Hidden = !selected.Hidden;
                Repaint();
            }
            if (GUILayout.Button("聚焦", WorkbenchChrome.Small)) sandboxView?.FrameSandbox(selected);
            if (item.Model && GUILayout.Button("定位素材", WorkbenchChrome.Small)) EditorGUIUtility.PingObject(item.Model);
            if (GUILayout.Button("移除", WorkbenchChrome.Small))
            {
                Undo.RecordObject(data, "移除测试对象");
                data.items.Remove(selected);
                SelectSandboxObject(null);
            }
        }

        private static Vector3 SandboxVectorField(string label, Vector3 value)
        {
            var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            GUI.Label(new Rect(rect.x, rect.y, 34f, rect.height), label, WorkbenchChrome.Hint);
            rect.xMin += 34f;
            return EditorGUI.Vector3Field(rect, GUIContent.none, value);
        }

        private void SaveSandbox()
        {
            WorkbenchSandbox.instance.Persist();
            ShowNotification(new GUIContent("测试区已保存到本机"));
        }

        private void DisposeSandbox()
        {
            if (sandboxView == null) return;
            WorkbenchSandbox.instance.Persist();
            sandboxView.Dispose();
            sandboxView = null;
        }
    }
}
