using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyTabGroups()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool restore = EditorPrefs.HasKey(key);
            string previous = EditorPrefs.GetString(key);
            void Draw() { w.PaintForCheck(); w.PaintForCheck(); }
            FloatFrame Frame(FloatTool tool)
            {
                var frame = w.floatFrames.Find(f => f.Tool == tool);
                Check(frame.Group != null, "Expected active panel " + tool);
                return frame;
            }
            Vector2 Tab(FloatTool tool)
            {
                var group = w.GroupOf(tool);
                var frame = Frame(group.Active);
                return new TabStrip(frame).Cell(group.Visible.IndexOf(tool)).center;
            }
            void Drag(Vector2 from, Vector2 to) => w.VerifyFloatDrag(from, to - from);
            void Place(FloatTool tool, Rect rect) => w.StoreGroupRect(w.GroupOf(tool), rect, false);
            try
            {
                w.ShowUtility();
                w.position = new Rect(30, 30, 1520, 885);
                w.autoUiScale = false;
                w.uiScale = 1;
                w.recoveryChecked = true;
                w.recovery = null;
                w.floatLayout = new FloatLayout();
                w.FloatState(FloatTool.Parameters).Closed = true;
                w.FloatState(FloatTool.Timeline).Closed = true;
                w.FloatState(FloatTool.DishInspector).Closed = true;
                w.SwitchPage(SandboxPage, false);
                Draw();
                Place(FloatTool.Assets, new Rect(14, 85, 332, 660));
                Place(FloatTool.Scene, new Rect(362, 85, 770, 660));
                Draw();
                Drag(Tab(FloatTool.Resources), new Vector2(1208, 100));
                Check(Frame(FloatTool.Resources).Group != Frame(FloatTool.Assets).Group, "Split leaves both browsers visible");
                Check(Frame(FloatTool.Resources).Rect.x > Frame(FloatTool.Sandbox).Rect.xMax, "Torn tab follows the pointer");
                w.VerifyFloatClick(Tab(FloatTool.Library));
                Frame(FloatTool.Library);
                w.VerifyFloatClick(Tab(FloatTool.Assets));
                Frame(FloatTool.Assets);
                var before = Frame(FloatTool.Resources);
                Drag(w.FloatTitleGrip(before).center, Frame(FloatTool.Assets).Rect.center);
                Check(Frame(FloatTool.Resources).Group != Frame(FloatTool.Assets).Group, "Content drop keeps both panels independent");
                Drag(w.FloatTitleGrip(Frame(FloatTool.Resources)).center, Tab(FloatTool.Assets) + Vector2.right * 18);
                Check(w.GroupOf(FloatTool.Resources) == w.GroupOf(FloatTool.Assets), "Header drop merges groups");
                Check(Frame(FloatTool.Resources).Group.Tabs[1] == FloatTool.Resources, "Insertion slot respected");
                Drag(Tab(FloatTool.Library), Tab(FloatTool.Assets) - Vector2.right * 20);
                Check(Frame(FloatTool.Library).Group.Tabs[0] == FloatTool.Library, "Horizontal reorder");
                w.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Tab, control = true });
                Draw();
                Frame(FloatTool.Assets);
                var start = Tab(FloatTool.Resources);
                w.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = start });
                w.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = start + Vector2.down * 90 });
                w.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
                Draw();
                Check(!w.floatDragging && w.GroupOf(FloatTool.Assets) == w.GroupOf(FloatTool.Resources), "Escape leaves source intact");
                Drag(Tab(FloatTool.Resources), new Vector2(1208, 100));
                w.SelectSandboxObject(WorkbenchSandbox.instance.items.FirstOrDefault(i => i.Shape == WorkbenchSandbox.Shape.Ball)?.Visual.Id);
                Draw();
                w.CaptureWindow("tabs-browser");
                Place(FloatTool.Sandbox, new Rect(360, 85, 770, 324));
                Draw();
                Drag(Tab(FloatTool.Scene), new Vector2(412, 475));
                Place(FloatTool.Scene, new Rect(360, 421, 382, 324));
                Draw();
                Drag(Tab(FloatTool.Dish), new Vector2(808, 475));
                Place(FloatTool.Dish, new Rect(754, 421, 376, 324));
                Draw();
                foreach (var view in new[] { FloatTool.Dish, FloatTool.Scene, FloatTool.Sandbox })
                {
                    w.VerifyFloatClick(w.FloatTitleGrip(Frame(view)).center);
                    Check(w.sceneTab == TabForView(view), "Resource tree follows " + view);
                }
                w.CaptureWindow("tabs-views");
                var saved = Frame(FloatTool.Dish).Rect;
                w.SaveFloatLayout();
                w.floatLayout = null;
                Draw();
                Check(Frame(FloatTool.Dish).Rect == saved && w.GroupOf(FloatTool.Library) == w.GroupOf(FloatTool.Assets),
                    "Group geometry and membership survive reload");
                w.VerifyFloatClick(HeaderButton(Frame(FloatTool.Resources).Rect, 1).center);
                Check(w.floatFrames.Count == 1 && Frame(FloatTool.Resources).Rect == w.floatBounds, "Maximize");
                w.VerifyFloatClick(HeaderButton(Frame(FloatTool.Resources).Rect, 1).center);
                Check(Frame(FloatTool.Dish).Rect == saved, "Restore");
                Drag(w.FloatTitleGrip(Frame(FloatTool.Assets)).center, Tab(FloatTool.Resources));
                Check(w.GroupOf(FloatTool.Library) == w.GroupOf(FloatTool.Resources), "Merging moves every tab");
                Check(w.floatLayout.Groups.SelectMany(group => group.Tabs).Distinct().Count() == PanelTools.Length &&
                    w.floatLayout.Groups.Sum(group => group.Tabs.Count) == PanelTools.Length, "Each tool occurs exactly once");
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 1.6f, 2f })
                {
                    w.uiScale = scale;
                    Draw();
                    foreach (var frame in w.floatFrames)
                        Check(w.floatWorkspaceBounds.Contains(w.FloatTitleGrip(frame).center), "Reachable tab grip at " + scale);
                }
                Debug.Log("WORKBENCH TAB GROUPS VERIFIED");
            }
            finally
            {
                w.Close();
                if (restore) EditorPrefs.SetString(key, previous);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
