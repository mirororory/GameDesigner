using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum SceneTool { Select, Move, Rotate, Scale, Bones, Pose, Frame, Axes, Snap, More }
        private static readonly SceneTool[] SceneToolOrder =
        {
            SceneTool.Select, SceneTool.Move, SceneTool.Rotate, SceneTool.Scale,
            SceneTool.Bones, SceneTool.Pose, SceneTool.Frame, SceneTool.Axes, SceneTool.Snap
        };
        private static readonly string[] SceneToolIcons =
            { "select", "move", "rotate", "scale", "bones", "pose", "frame", "axes", "snap", "more" };
        private const float SceneToolPadding = 4f, SceneToolGroupGap = 5f;
        private bool sceneSelectionOnly;
        private SceneTool? hoveredSceneTool;
        private ref SceneTool? ToolHover => ref (drawSceneTab == SceneTab.Sandbox ? ref sandboxHover : ref hoveredSceneTool);
        private ref bool ToolLocalAxes => ref (drawSceneTab == SceneTab.Sandbox ? ref sandboxLocalAxes : ref localAxes);
        private ref bool ToolSnap => ref (drawSceneTab == SceneTab.Sandbox ? ref sandboxAngleSnap : ref angleSnap);
        private GUIStyle sceneToolTooltipStyle;

        private readonly struct SceneToolRail
        {
            public readonly Rect Bounds;
            public readonly int First, InlineCount;
            private readonly float cell;
            private readonly bool grouped;
            public bool HasOverflow => First != 0 || InlineCount < SceneToolOrder.Length;
            public int Count => InlineCount + (HasOverflow ? 1 : 0);

            public SceneToolRail(Rect bounds, int first, int inlineCount, float cell, bool grouped)
            {
                Bounds = bounds;
                First = first;
                InlineCount = inlineCount;
                this.cell = cell;
                this.grouped = grouped;
            }

            public SceneTool GetTool(int index) => index < InlineCount ? SceneToolOrder[First + index] : SceneTool.More;

            public Rect GetButton(int index)
            {
                float gap = grouped ? SceneToolGroupGap * ((index >= 4 ? 1f : 0f) + (index >= 6 ? 1f : 0f)) : 0f;
                return new Rect(Bounds.x + SceneToolPadding, Bounds.y + SceneToolPadding + cell * index + gap, cell, cell);
            }
        }

        private static SceneToolRail MeasureSceneTools(Rect view)
        {
            if (view.width < 72f || view.height < 72f) return default;
            float space = view.height - 12f - 2f * SceneToolPadding;
            float cell = Mathf.Min(28f, Mathf.Floor(space / 4f));
            int slots = Mathf.Clamp(Mathf.FloorToInt(space / cell), 4, SceneToolOrder.Length);
            bool fitsAll = slots == SceneToolOrder.Length;
            bool grouped = fitsAll && space >= cell * slots + SceneToolGroupGap * 2f;
            int first = slots == 4 ? 1 : 0;
            int inline = fitsAll ? slots : slots - 1;
            float height = slots * cell + SceneToolPadding * 2f + (grouped ? SceneToolGroupGap * 2f : 0f);
            var bounds = new Rect(view.x + 9f, view.center.y - height * .5f, cell + SceneToolPadding * 2f, height);
            return new SceneToolRail(bounds, first, inline, cell, grouped);
        }

        private bool ReadOnlyScene => floatPage != 0 || baseline || EditorApplication.isPlayingOrWillChangePlaymode;
        private bool BonesInScene => ViewportObject == null && editControls && !sceneSelectionOnly;

        private bool SceneToolAvailable(SceneTool tool)
        {
            if (tool == SceneTool.Frame || tool == SceneTool.More) return true;
            if (drawSceneTab == SceneTab.Sandbox)
                return tool != SceneTool.Bones && tool != SceneTool.Pose && !EditorApplication.isPlayingOrWillChangePlaymode;
            if (tool == SceneTool.Select) return floatPage == 0;
            if (ReadOnlyScene) return false;
            if (tool != SceneTool.Move && tool != SceneTool.Rotate && tool != SceneTool.Scale) return true;
            var attachment = ViewportObject;
            if (attachment != null) return !lockedObjects.Contains(attachment.Id);
            return tool != SceneTool.Scale || !BonesInScene;
        }

        private bool SceneToolSelected(SceneTool tool) => drawSceneTab == SceneTab.Sandbox && tool <= SceneTool.Scale
            ? sandboxTool == tool : tool switch
        {
            SceneTool.Select => sceneSelectionOnly,
            SceneTool.Move => !sceneSelectionOnly && !rotateControl && !scaleObject,
            SceneTool.Rotate => !sceneSelectionOnly && rotateControl && !scaleObject,
            SceneTool.Scale => !sceneSelectionOnly && scaleObject,
            SceneTool.Bones => BonesInScene,
            SceneTool.Pose => poseDirty,
            SceneTool.Axes => ToolLocalAxes,
            SceneTool.Snap => ToolSnap,
            _ => false
        };

        private static string SceneToolName(SceneTool tool) => tool switch
        {
            SceneTool.Select => "选择",
            SceneTool.Move => "移动",
            SceneTool.Rotate => "旋转",
            SceneTool.Scale => "缩放",
            SceneTool.Bones => "骨架调整",
            SceneTool.Pose => "记录姿势",
            SceneTool.Frame => "聚焦或复位",
            SceneTool.Axes => "切换本地轴与世界轴",
            SceneTool.Snap => "15° 旋转吸附",
            _ => "更多工具"
        };

        private string SceneToolTooltip(SceneTool tool)
        {
            if (!SceneToolAvailable(tool))
            {
                if (drawSceneTab == SceneTab.Sandbox)
                    return SceneToolName(tool) + (tool == SceneTool.Bones || tool == SceneTool.Pose ? " · 请在动作场景使用" : " · 退出试玩后可编辑");
                string detail = ReadOnlyScene ? "切回动作草稿可编辑" :
                    tool == SceneTool.Scale && BonesInScene ? "关节支持移动和旋转，选择对象可缩放" : "所选对象已锁定";
                return SceneToolName(tool) + " · " + detail;
            }
            return tool switch
            {
                SceneTool.Select => "选择 · 单击场景中的对象，收起变换手柄",
                SceneTool.Move => "移动 (W) · 拖动所选对象或关节的轴",
                SceneTool.Rotate => "旋转 (E) · 拖动所选对象或关节的圆环",
                SceneTool.Scale => "缩放 (R) · 拖动所选对象的轴",
                SceneTool.Bones => BonesInScene ? "退出骨架调整" : "骨架调整 · 双击角色可选择关节",
                SceneTool.Pose => "在当前时间轴记录姿势",
                SceneTool.Frame => floatPage == 0 || drawSceneTab == SceneTab.Sandbox ? "聚焦所选 (F) · Shift 点击恢复全景" : "恢复全景 (F)",
                SceneTool.Axes => ToolLocalAxes ? "当前为本地轴 · 点击切换到世界轴" : "当前为世界轴 · 点击切换到本地轴",
                SceneTool.Snap => ToolSnap ? "15° 旋转吸附已开启" : "开启 15° 旋转吸附",
                _ => "更多场景工具"
            };
        }

        private void DrawSceneTools(Rect view, SceneToolRail rail, bool enemy)
        {
            if (Event.current.type == EventType.Repaint)
            {
                sceneTooltipRectForCheck = default;
                sceneTooltipTextForCheck = null;
            }
            if (rail.Bounds.width <= 0f) return;
            var input = Event.current;
            var previousHover = ToolHover;
            if (input.type is EventType.MouseMove or EventType.MouseLeaveWindow or EventType.Ignore ||
                input.rawType is EventType.MouseDown or EventType.MouseDrag or EventType.ScrollWheel or EventType.DragUpdated)
                ToolHover = null;
            WorkbenchChrome.PaintFloatingSurface(rail.Bounds, false);
            for (int index = 0; index < rail.Count; index++)
            {
                var tool = rail.GetTool(index);
                var button = rail.GetButton(index);
                bool available = SceneToolAvailable(tool);
                bool selected = available && SceneToolSelected(tool);
                if (input.type == EventType.MouseMove && button.Contains(input.mousePosition))
                    ToolHover = tool;
                bool pressed;
                using (new EditorGUI.DisabledScope(!available))
                    pressed = GUI.Button(button, GUIContent.none, WorkbenchChrome.Button);
                if (input.type == EventType.Repaint)
                {
                    if (selected)
                    {
                        var highlight = new Rect(button.x + 1f, button.y + 1f, button.width - 2f, button.height - 2f);
                        GUI.DrawTexture(highlight, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                            Color.Lerp(WorkbenchChrome.Surface, WorkbenchChrome.Accent, .20f), 0f, 4f);
                    }
                    float iconSize = Mathf.Min(21f, button.width - 4f);
                    var iconBounds = new Rect(button.center - Vector2.one * (iconSize * .5f), Vector2.one * iconSize);
                    Color ink = !available ? Color.Lerp(WorkbenchChrome.Surface, WorkbenchChrome.Text, .56f) :
                        selected ? WorkbenchChrome.Accent : button.Contains(input.mousePosition)
                            ? Color.Lerp(WorkbenchChrome.Text, WorkbenchChrome.Accent, .35f) : WorkbenchChrome.Text;
                    WorkbenchSceneIcons.Draw(iconBounds, SceneToolIcons[(int)tool], ink);
                }
                if (!pressed) continue;
                if (tool == SceneTool.More) OpenSceneToolMenu(rail, button, enemy, input.shift);
                else UseSceneTool(tool, enemy, input.shift);
            }
            if (previousHover != ToolHover) Repaint();
            DrawSceneToolTooltip(view, rail);
            if (!rail.Bounds.Contains(input.mousePosition)) return;
            if (input.type is EventType.DragUpdated or EventType.DragPerform)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                input.Use();
            }
            else if (input.type is EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag or EventType.ScrollWheel or EventType.ContextClick)
                input.Use();
        }

        private void DrawSceneToolTooltip(Rect view, SceneToolRail rail)
        {
            if (Event.current.type != EventType.Repaint || !ToolHover.HasValue) return;
            int hoveredIndex = 0;
            while (hoveredIndex < rail.Count && rail.GetTool(hoveredIndex) != ToolHover.Value) hoveredIndex++;
            if (hoveredIndex == rail.Count) return;
            const float margin = 6f, offset = 8f, pad = 8f;
            float x = rail.Bounds.xMax + offset;
            float space = view.xMax - x - margin;
            if (space < 50f) return;
            var style = sceneToolTooltipStyle ??= new GUIStyle(WorkbenchChrome.Hint) { wordWrap = true };
            style.normal.textColor = WorkbenchChrome.Text;
            var text = new GUIContent(SceneToolTooltip(ToolHover.Value));
            float width = Mathf.Min(Mathf.Min(320f, space), style.CalcSize(text).x + pad * 2f);
            float height = Mathf.Min(view.height - margin * 2f, Mathf.Ceil(style.CalcHeight(text, width - pad * 2f)) + 10f);
            float y = Mathf.Clamp(rail.GetButton(hoveredIndex).center.y - height * .5f, view.yMin + margin, view.yMax - height - margin);
            var rect = new Rect(x, y, width, height);
            WorkbenchChrome.PaintFloatingSurface(rect, false);
            GUI.Label(new Rect(rect.x + pad, rect.y + 5f, rect.width - pad * 2f, rect.height - 10f), text, style);
            sceneTooltipRectForCheck = rect;
            sceneTooltipTextForCheck = text.text;
        }

        private void OpenSceneToolMenu(SceneToolRail rail, Rect button, bool enemy, bool wholeScene)
        {
            var menu = new WorkbenchMenu();
            var view = drawSceneTab;
            for (int index = 0; index < SceneToolOrder.Length; index++)
            {
                if (index >= rail.First && index < rail.First + rail.InlineCount) continue;
                var tool = SceneToolOrder[index];
                var label = new GUIContent(SceneToolName(tool));
                if (SceneToolAvailable(tool))
                    menu.AddItem(label, SceneToolSelected(tool), () =>
                    {
                        var previous = drawSceneTab;
                        drawSceneTab = view;
                        try { UseSceneTool(tool, enemy, wholeScene); }
                        finally { drawSceneTab = previous; }
                    });
                else menu.AddDisabledItem(label);
            }
            menu.DropDown(button);
        }

        private void UseSceneTool(SceneTool tool, bool enemy, bool wholeScene = false)
        {
            if (!SceneToolAvailable(tool)) return;
            if (drawSceneTab == SceneTab.Sandbox && tool <= SceneTool.Scale)
            {
                sandboxTool = tool;
                Repaint();
                return;
            }
            switch (tool)
            {
                case SceneTool.Select:
                    sceneSelectionOnly = true;
                    pickAttachmentPivot = false;
                    break;
                case SceneTool.Move:
                case SceneTool.Rotate:
                case SceneTool.Scale:
                    SetSceneTransform(tool);
                    break;
                case SceneTool.Bones:
                    if (BonesInScene) { editControls = false; sceneSelectionOnly = true; }
                    else SelectActionJoint(editControl);
                    break;
                case SceneTool.Pose:
                    RecordPose();
                    break;
                case SceneTool.Frame:
                    if (drawSceneTab == SceneTab.Sandbox) sandboxView?.FrameSandbox(wholeScene ? null : SandboxSelection);
                    else if (enemy) enemyPreview.FrameScene();
                    else viewport?.FrameScene(floatPage == 0 && !wholeScene && (ViewportObject != null || BonesInScene));
                    break;
                case SceneTool.Axes:
                    ToolLocalAxes = !ToolLocalAxes;
                    break;
                case SceneTool.Snap:
                    ToolSnap = !ToolSnap;
                    break;
            }
            Repaint();
        }

        private void SetSceneTransform(SceneTool tool)
        {
            sceneSelectionOnly = false;
            pickAttachmentPivot = false;
            rotateControl = tool == SceneTool.Rotate;
            scaleObject = tool == SceneTool.Scale;
            if (scaleObject && ViewportObject == null) editControls = false;
        }

        private void HandleSceneToolKeys(bool enemy)
        {
            Event input = Event.current;
            if (input.type != EventType.KeyDown || input.control || input.command || input.alt ||
                EditorGUIUtility.editingTextField || GUIUtility.hotControl != 0) return;
            SceneTool? tool = input.keyCode switch
            {
                KeyCode.W => SceneTool.Move,
                KeyCode.E => SceneTool.Rotate,
                KeyCode.R => SceneTool.Scale,
                KeyCode.F => SceneTool.Frame,
                _ => null
            };
            if (!tool.HasValue || !SceneToolAvailable(tool.Value)) return;
            UseSceneTool(tool.Value, enemy, input.shift);
            input.Use();
        }
    }
}
