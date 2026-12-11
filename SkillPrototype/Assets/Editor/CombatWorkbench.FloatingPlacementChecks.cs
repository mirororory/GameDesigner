using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyFloatingPlacement()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            Rect Frame(FloatTool tool)
            {
                int index = w.floatFrames.FindIndex(frame => frame.Tool == tool);
                Check(index >= 0, $"{tool} is visible after opening");
                return w.floatFrames[index].Rect;
            }
            void Centered(FloatTool tool)
            {
                Rect rect = Frame(tool);
                Check(Vector2.Distance(rect.center, w.floatBounds.center) < .05f && w.HitFloatingTool(rect.center) == tool,
                    $"{tool} opens centered and receives input in front");
            }

            try
            {
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.ShowUtility();
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.page = 0;
                w.recoveryChecked = true;
                w.recovery = null;
                w.issueScope = 3;
                w.floatLayout = new FloatLayout();
                w.PaintForCheck(); w.PaintForCheck();
                Rect nav = w.floatShellRect;

                foreach (var tool in new[] { FloatTool.Scene, FloatTool.Actions, FloatTool.Objects, FloatTool.View,
                             FloatTool.Graph, FloatTool.Level, FloatTool.Trial, FloatTool.Assistant, FloatTool.Petri, FloatTool.Issues })
                {
                    w.OpenFloatingTool(tool);
                    w.PaintForCheck(); w.PaintForCheck();
                    Centered(tool);
                }

                w.OpenEquipmentSettings();
                w.PaintForCheck(); w.PaintForCheck();
                Centered(FloatTool.Parameters);
                w.FloatState(FloatTool.Parameters).Closed = true;
                w.OpenFloatingPage(1);
                w.PaintForCheck(); w.PaintForCheck();
                Centered(FloatTool.Parameters);
                w.OpenFloatingTool(FloatTool.Objects);
                w.PaintForCheck(); w.PaintForCheck();
                Centered(FloatTool.Objects);
                w.OpenFloatingPage(1);
                w.PaintForCheck(); w.PaintForCheck();
                Centered(FloatTool.Parameters);

                w.OpenFloatingTool(FloatTool.Assets);
                w.PaintForCheck(); w.PaintForCheck();
                Check(Mathf.Approximately(Frame(FloatTool.Assets).xMin, w.floatBounds.xMin), "Asset management opens on the left");
                w.OpenFloatingTool(FloatTool.Timeline);
                w.PaintForCheck(); w.PaintForCheck();
                Rect timeline = Frame(FloatTool.Timeline);
                Check(Mathf.Abs(timeline.center.x - w.floatBounds.center.x) < .05f &&
                    Mathf.Approximately(timeline.yMax, w.floatBounds.yMax), "The timeline opens centered at the bottom");
                Check(w.floatShellRect == nav, "Opening panels leaves the navigation strip in place");

                var position = w.FloatState(FloatTool.Actions);
                position.Positioned = true;
                position.Offset = new Vector2(34f, 51f);
                position.Size = new Vector2(320f, 240f);
                position.Closed = true;
                w.OpenFloatingTool(FloatTool.Actions);
                w.PaintForCheck(); w.PaintForCheck();
                var placed = Frame(FloatTool.Actions);
                Check(placed.position == w.floatBounds.position + position.Offset && placed.size == position.Size,
                    "Reopening preserves the user's position and size");
                w.floatLayout = null;
                w.PaintForCheck(); w.PaintForCheck();
                Check(Frame(FloatTool.Actions) == placed, "A saved custom placement still wins over the centered default");

                w.position = new Rect(40f, 40f, 610f, 505f);
                w.OpenFloatingTool(FloatTool.View);
                w.PaintForCheck(); w.PaintForCheck();
                Centered(FloatTool.View);
                Debug.Log("WORKBENCH FLOATING PLACEMENT VERIFIED · open centered, assets left, timeline bottom center, custom placement preserved and compact access");
            }
            finally
            {
                w.recovery = new RecoveryData();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
