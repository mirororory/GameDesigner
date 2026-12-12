using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyWorkbenchMenus()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool restore = EditorPrefs.HasKey(key);
            string previous = EditorPrefs.GetString(key);
            try
            {
                void CheckDrop<T>(params int[] pages) where T : ScriptableObject
                {
                    var asset = CreateInstance<T>();
                    try
                    {
                        for (int i = 0; i < ShellPages.Length; i++)
                            Check(AcceptShellDrop(asset, i) == pages.Contains(i), "Drop " + typeof(T).Name + " on " + ShellPages[i]);
                    }
                    finally { DestroyImmediate(asset); }
                }
                CheckDrop<WorkbenchGraph>(GraphPage);
                CheckDrop<SkillDefinition>(GraphPage);
                CheckDrop<LevelLayout>(LevelPage);
                CheckDrop<EnemyArchetype>(LevelPage);
                CheckDrop<SlashDefinition>(0);
                CheckDrop<WeaponActionSet>(0, 1);
                CheckDrop<PetriDishLayout>();
                w.ShowUtility();
                w.position = new Rect(40, 40, 1130, 760);
                w.autoUiScale = false;
                w.floatLayout = new FloatLayout();
                w.recoveryChecked = true;
                w.recovery = null;
                w.page = w.action = 0;
                w.sceneTab = SceneTab.Current;
                foreach (float scale in new[] { .7f, 1, 1.25f, 1.6f, 2, 2.5f })
                {
                    w.uiScale = scale;
                    w.PaintForCheck();
                    w.PaintForCheck();
                    var nav = w.floatShellRect;
                    Check(nav.width <= 420 && Mathf.Abs(nav.center.x - w.WorkspaceWidth * .5f) < 1, "Compact floating bar");
                    var all = w.BuildShellMenu(-1, true).Items;
                    Check(all.Select(i => i.Title).SequenceEqual(MenuTitles), "Five groups in narrow mode");
                    foreach (var pageTitle in ShellPages)
                        Check(all.SelectMany(i => i.Children).Count(i => i.Title == pageTitle) == 1, "Unique page " + pageTitle);
                    Check(all[1].Children.Any(i => i.Title == "动作" && i.Checked), "Check current action");
                    var bounds = w.position.size;
                    foreach (var corner in new[] { Vector2.zero, bounds, new Vector2(0, bounds.y), new Vector2(bounds.x, 0) })
                    foreach (bool child in new[] { false, true })
                    {
                        var placed = WorkbenchMenu.Place(new Rect(corner, Vector2.zero), new Vector2(490, 420) * scale, bounds, child, 3);
                        Check(placed.xMin >= 0 && placed.yMin >= 0 && placed.xMax <= bounds.x && placed.yMax <= bounds.y, "Clamp at corners");
                    }
                    var point = new Vector2(nav.x + 22 + 53 + (w.FloatShellContentWidth - 129) * .3f, nav.center.y) * scale;
                    w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = point });
                    w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = point });
                    Check(WorkbenchMenu.Selected(w, 1) && w.rootVisualElement.Q("menu-pane") != null, "Open creation menu at " + scale);
                    var overlay = w.rootVisualElement.Q("workbench-menu");
                    var tools = point + Vector2.right * ((w.FloatShellContentWidth - 129) * .4f * scale);
                    using (var move = MouseMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = tools }))
                        overlay.SendEvent(move);
                    Check(WorkbenchMenu.Selected(w, 3), "Hover across the menu bar at " + scale);
                    using (var outside = MouseDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = Vector2.zero }))
                        overlay.SendEvent(outside);
                    Check(w.rootVisualElement.Q("menu-pane") == null, "Close without leftover overlay");
                }
                w.uiScale = 1;
                w.PaintForCheck();
                w.PaintForCheck();
                void Press(KeyCode keyCode)
                {
                    using var keyEvent = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = keyCode });
                    w.rootVisualElement.Q("workbench-menu").SendEvent(keyEvent);
                }
                var menu = w.BuildShellMenu(4, false);
                menu.Show(w, new Rect(100, 20, 44, 24));
                Press(KeyCode.DownArrow);
                Press(KeyCode.RightArrow);
                Check(w.rootVisualElement.Query("menu-pane").ToList().Count == 2, "Open panel submenu");
                Press(KeyCode.Escape);
                Check(w.rootVisualElement.Query("menu-pane").ToList().Count == 1, "Escape closes only the submenu");
                Press(KeyCode.Escape);
                Check(w.rootVisualElement.Q("workbench-menu") == null, "Escape closes root");

                int selected = -1;
                var list = new WorkbenchMenu();
                for (int i = 0; i < 36; i++)
                {
                    int value = i;
                    list.Add("带有路径的动作/变体 " + i, i == 34, () => selected = value, literal: true);
                }
                list.Show(w, new Rect(100, 20, 44, 24));
                w.rootVisualElement.Q<TextField>("menu-search").value = "变体 27";
                Press(KeyCode.Return);
                Check(selected == 27, "Filter and invoke the exact action");

                var speedPoint = w.timelineSpeedControl;
                w.speed = 1f;
                w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = speedPoint });
                w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = speedPoint });
                Check(w.rootVisualElement.Q("menu-pane") != null, "Open speed dropdown");
                Press(KeyCode.UpArrow);
                Press(KeyCode.Return);
                Check(w.speed == .5f, "Deliver dropdown choice to the original timeline");
                w.speed = 1f;
                w.position = new Rect(40, 40, 520, 540);
                w.uiScale = 2.5f;
                w.PaintForCheck();
                w.PaintForCheck();
                var compact = w.floatShellRect;
                var narrowPoint = new Vector2(compact.x + 57, compact.center.y) * w.layoutScale;
                w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = narrowPoint });
                w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = narrowPoint });
                Check(w.rootVisualElement.Q("menu-pane") != null && WorkbenchMenu.Selected(w, 0), "Reach all groups in narrow windows");
                Press(KeyCode.Escape);
                Debug.Log("WORKBENCH MENUS VERIFIED");
            }
            finally
            {
                w.recovery = new RecoveryData();
                w.Close();
                if (restore) EditorPrefs.SetString(key, previous);
                else EditorPrefs.DeleteKey(key);
            }
            VerifyUiScale();
            VerifyFloatingStrips();
            VerifyTabGroups();
            VerifyTimelineToolbar();
            VerifyTimelineNavigation();
            VerifyTimelineKeyboard();
            if (Application.isBatchMode) VerifyTimelinePointerInteractions();
            VerifySceneGestures();
            VerifySceneTools();
            WorkbenchAssetManagerWindow.VerifyFilterPopup();
            Debug.Log("WORKBENCH MENU REGRESSION VERIFIED");
        }
    }
}
