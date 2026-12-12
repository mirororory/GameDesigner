using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private Rect sceneTooltipRectForCheck;
        private string sceneTooltipTextForCheck;

        public static void VerifySceneTools()
        {
            var window = CreateInstance<CombatWorkbench>();
            string key = window.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            try
            {
                window.ShowUtility();
                window.position = new Rect(45f, 40f, 1240f, 860f);
                window.autoUiScale = false;
                window.uiScale = 1f;
                window.recoveryChecked = true;
                window.floatLayout = new FloatLayout();
                window.page = window.action = 0;
                window.EnsureDraft();
                window.baseline = false;
                window.PaintForCheck(); window.PaintForCheck();
                var placement = window.FloatState(FloatTool.Scene);
                placement.Positioned = placement.UsesWorkspaceBounds = true;
                placement.Size = new Vector2(620f, 388f);
                placement.Offset = new Vector2(240f, 54f);
                window.OpenFloatingTool(FloatTool.Scene);
                window.SelectBuiltinVisual(VisualTarget.Character, "角色");
                window.PaintForCheck(); window.PaintForCheck();

                FloatFrame Scene() => window.floatFrames.Find(frame => frame.Tool == FloatTool.Scene);
                Rect Body() => FloatBodyRect(Scene().Rect);
                SceneToolRail Rail() => MeasureSceneTools(new Rect(Vector2.zero, Body().size));
                Vector2 Button(SceneTool tool)
                {
                    var rail = Rail();
                    for (int index = 0; index < rail.Count; index++)
                        if (rail.GetTool(index) == tool) return Body().position + rail.GetButton(index).center;
                    throw new System.InvalidOperationException($"Scene tool {tool} has no visible button");
                }
                void Click(SceneTool tool) => window.VerifyFloatClick(Button(tool));
                void MiddleDrag(Vector2 from, Vector2 to)
                {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 2, mousePosition = from * window.layoutScale });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 2, mousePosition = to * window.layoutScale, delta = (to - from) * window.layoutScale });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 2, mousePosition = to * window.layoutScale });
                    window.PaintForCheck();
                }

                Rect body = Body();
                var tools = Rail();
                Check(tools.InlineCount == 9 && !tools.HasOverflow && tools.Bounds.x > 0f &&
                    Mathf.Abs(tools.Bounds.center.y - body.height * .5f) < .05f && tools.Bounds.yMax < body.height,
                    "The full scene toolbar is centered at the left of the viewport");
                Click(SceneTool.Rotate);
                Check(window.rotateControl && !window.scaleObject, "The rotate icon selects the object rotation gizmo");
                Click(SceneTool.Scale);
                Check(window.scaleObject && window.viewport.ScaleObject, "The scale icon selects the object scale gizmo");
                Click(SceneTool.Select);
                Check(window.sceneSelectionOnly && window.ViewportObject?.Target == VisualTarget.Character &&
                    window.viewport.EditAttachment == null, "Select hides transform handles while retaining the selected character");
                Click(SceneTool.Bones);
                Check(window.BonesInScene && window.viewport.ActiveAttachment == null, "Bone mode reuses the current joint selection");
                window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = Button(SceneTool.Scale) * window.layoutScale });
                window.PaintForCheck();
                Check(window.sceneTooltipRectForCheck.width > 0f && window.sceneTooltipTextForCheck.Contains("关节"),
                    "The disabled scale icon renders a tooltip explaining the joint limit");
                window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = Body().center * window.layoutScale });
                window.PaintForCheck();
                Check(window.sceneTooltipRectForCheck.width == 0f, "The tooltip disappears when the mouse leaves the toolbar");
                Click(SceneTool.Move);
                Click(SceneTool.Scale);
                Check(window.BonesInScene && !window.scaleObject && !window.rotateControl, "A joint cannot enter object scaling");
                Click(SceneTool.Rotate);
                Check(window.BonesInScene && window.rotateControl, "A joint can use the same rotate control");
                window.seconds = .19f;
                window.PaintForCheck();
                Click(SceneTool.Pose);
                Check(window.Shown.Horizontal.Score?.Poses.Any(pose => Mathf.Abs(pose.Time - .19f) < .001f) == true,
                    "The pose icon records an actual keyframe at the current time");
                bool axes = window.localAxes;
                Click(SceneTool.Axes);
                Click(SceneTool.Snap);
                Check(window.localAxes != axes && window.angleSnap, "Coordinate space and snapping change the existing transform state");

                Vector2 overIcon = Button(SceneTool.Move);
                window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = overIcon * window.layoutScale });
                window.PaintForCheck();
                Rect caption = window.sceneTooltipRectForCheck;
                Check(window.sceneTooltipTextForCheck != null && window.sceneTooltipTextForCheck.Contains("移动 (W)") &&
                    caption.xMin > Rail().Bounds.xMax && caption.xMax < Body().width &&
                    caption.yMin >= 0f && caption.yMax <= Body().height, "The enabled tooltip renders beside the button inside the scene clip");
                Vector3 originalPan = window.viewport.CameraPanForCheck;
                MiddleDrag(overIcon, overIcon + new Vector2(36f, 13f));
                Check(window.viewport.CameraPanForCheck == originalPan, "Pressing over the toolbar never starts a camera pan");
                var openScene = Body().center + Vector2.right * 80f;
                MiddleDrag(openScene, overIcon);
                Check(Vector3.Distance(window.viewport.CameraPanForCheck, originalPan) > .01f,
                    "A camera pan started in the viewport continues when crossing the toolbar");
                Click(SceneTool.Frame);
                Check(window.viewport.CameraPanForCheck == Vector3.zero, "Frame Selection resets the camera offset");

                window.uiScale = 1.5f;
                placement.Size = new Vector2(340f, 130f);
                placement.Offset = new Vector2(24f, 38f);
                window.PaintForCheck(); window.PaintForCheck();
                var compact = Rail();
                Check(compact.HasOverflow && compact.InlineCount == 3 &&
                    compact.GetTool(0) == SceneTool.Move && compact.GetTool(1) == SceneTool.Rotate && compact.GetTool(2) == SceneTool.Scale,
                    "A short scaled viewport keeps the three transforms and moves secondary tools to its menu");
                Click(SceneTool.Move);
                Check(!window.rotateControl && !window.scaleObject, "A compact toolbar remains interactive at 150% zoom");
                var before = Body();
                window.VerifyFloatDrag(window.FloatTitleGrip(Scene()).center, new Vector2(25f, 19f));
                Check(Vector2.Distance(Body().position, before.position + new Vector2(25f, 19f)) < .05f &&
                    Rail().Bounds == compact.Bounds, "Dragging the 3D window carries the rail without changing its local position");
                var oldButton = Button(SceneTool.Rotate);
                var frame = Scene();
                window.VerifyFloatClick(TabStrip.Close(new TabStrip(frame).Cell(frame.Group.Visible.IndexOf(FloatTool.Scene))).center);
                window.VerifyFloatClick(oldButton);
                Check(!window.floatFrames.Exists(f => f.Tool == FloatTool.Scene) && !window.rotateControl, "Closing the scene removes its toolbar hit targets");
                Debug.Log("WORKBENCH SCENE TOOLS VERIFIED · positioning, real object and joint modes, pose editing, camera masking and crossing, compact 150%, close");
            }
            finally
            {
                window.recovery = new RecoveryData();
                window.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
