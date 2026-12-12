using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private readonly struct TabStrip
        {
            internal readonly Rect Area;
            internal readonly float Width;
            internal readonly int Start, Count;
            internal TabStrip(FloatFrame frame)
            {
                var group = frame.Group;
                var rect = frame.Rect;
                Area = new Rect(rect.x + 24f, rect.y + 4f, Mathf.Max(1f, rect.width - 103f), FloatHeader - 4f);
                Count = Mathf.Clamp(Mathf.FloorToInt(Area.width / 55f), 1, group.Visible.Count);
                Width = Mathf.Min(144f, Area.width / Count);
                group.First = Mathf.Clamp(group.First, 0, group.Visible.Count - Count);
                if (group.LastShown != frame.Tool || group.LastCount != Count)
                {
                    int slot = group.Visible.IndexOf(frame.Tool);
                    group.First = Mathf.Clamp(group.First, slot - Count + 1, slot);
                    group.LastShown = frame.Tool;
                    group.LastCount = Count;
                }
                Start = group.First;
            }

            internal Rect Cell(int index) => new Rect(Area.x + (index - Start) * Width, Area.y, Width, Area.height);
            internal int IndexAt(Vector2 point) => Area.Contains(point) && point.x < Area.x + Count * Width
                ? Start + Mathf.FloorToInt((point.x - Area.x) / Width) : -1;
            internal static Rect Close(Rect rect) => rect.width < 97f
                ? new Rect(rect.xMax - 16, rect.center.y - 8, 15, 16)
                : new Rect(rect.xMax - 21, rect.center.y - 8.5f, 17, 17);
        }

        private string PanelLabel(FloatTool tool) => tool switch
        {
            FloatTool.Parameters when floatPage == 1 => Configs[config],
            FloatTool.Scene when floatPage == 1 && config == 5 => "敌人预览",
            _ => FloatTitle(tool)
        };

        private static string PanelIcon(FloatTool tool) => tool switch
        {
            FloatTool.Scene or FloatTool.Objects => "cube",
            FloatTool.Sandbox => "lab",
            FloatTool.Dish => "dish",
            FloatTool.Assets => "folder",
            FloatTool.Resources => "tree",
            FloatTool.Timeline => "tracks",
            FloatTool.Graph => "nodes",
            FloatTool.Actions or FloatTool.Trial or FloatTool.Library => "play",
            FloatTool.AssetPreview or FloatTool.View => "frame",
            FloatTool.Level => "layers",
            FloatTool.Assistant => "chat",
            FloatTool.Issues or FloatTool.Recovery => "alert",
            _ => "sliders"
        };

        private static Rect HeaderButton(Rect rect, int i) => new Rect(rect.xMax - 8f - 23f * (i + 1), rect.y + 7f, 22f, 22f);
        private static void Rounded(Rect rect, Color color, float radius) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);

        // Animate only the visual gap. Hit testing stays on the original slot boundaries.
        private Rect InsertionGap(Rect rect, FloatingGroup group)
        {
            if (!dragStarted || dropFrame.Group != group) return rect;
            float t = Mathf.Clamp01((float)(EditorApplication.timeSinceStartup - insertionTime) / .095f);
            float shift = Mathf.SmoothStep(0, Mathf.Min(11f, rect.width * .13f), t);
            if (Mathf.Abs(rect.x - dropX) < .5f) rect.xMin += shift;
            if (Mathf.Abs(rect.xMax - dropX) < .5f) rect.xMax -= shift;
            if (t < 1f) Repaint();
            return rect;
        }

        private void DrawTabHeader(FloatFrame frame)
        {
            var group = frame.Group;
            var bar = FloatHeaderRect(frame.Rect);
            var strip = new TabStrip(frame);
            var input = Event.current;
            var grip = FloatTitleGrip(frame);
            var accent = WorkbenchChrome.Accent;
            var text = WorkbenchChrome.Text;
            var muted = Color.Lerp(text, WorkbenchChrome.Surface, .26f);
            bool over = HitFloatingTool(input.mousePosition) == frame.Tool && !floatDragging;
            bool full = maximizedGroup == group || focusWorkspace;
            if (input.type == EventType.Repaint)
            {
                WorkbenchChrome.Paint(new Rect(bar.x + 2, bar.y + 2, bar.width - 4, bar.height - 2), WorkbenchChrome.Recess);
                WorkbenchChrome.PaintTabRail(new Rect(bar.x + 2, strip.Area.y, bar.width - 4, strip.Area.height));
                for (int row = -1; row <= 1; row++)
                    for (int col = -1; col <= 1; col += 2)
                        WorkbenchChrome.Paint(new Rect(grip.center.x + col * 2 - 1, strip.Area.center.y + row * 4 - 1, 2, 2),
                            over && grip.Contains(input.mousePosition) ? accent : muted);
            }
            GUI.Label(grip, new GUIContent("", "拖动整组 · 双击最大化或还原"));
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.MoveArrow);
            for (int i = strip.Start; i < strip.Start + strip.Count; i++)
            {
                var tool = group.Visible[i];
                Rect tab = strip.Cell(i);
                bool active = tool == frame.Tool;
                bool hover = over && tab.Contains(input.mousePosition);
                bool close = tab.width >= 97f ? hover || active : hover && TabStrip.Close(tab).Contains(input.mousePosition);
                string title = PanelLabel(tool);
                GUI.Label(tab, new GUIContent("", title + " · 拖出拆分，拖入标签栏合并"));
                if (input.type != EventType.Repaint) continue;
                if (dragStarted && dragSource.Group == group && dragTab == tool)
                {
                    Rounded(new Rect(tab.x + 2, tab.y + 1, tab.width - 4, tab.height - 4), WorkbenchChrome.Divider, 5);
                    continue;
                }
                tab = InsertionGap(tab, group);
                var fill = new Rect(tab.x + 1, tab.y, tab.width - 2, tab.height);
                if (active)
                {
                    WorkbenchChrome.PaintActiveTab(fill);
                }
                else if (hover)
                {
                    fill.y += 2;
                    fill.height -= 6;
                    Rounded(fill, WorkbenchChrome.Surface, 5);
                }
                else if (i > strip.Start && group.Visible[i - 1] != frame.Tool)
                    WorkbenchChrome.Paint(new Rect(tab.x, tab.y + 7f, 1, 13), WorkbenchChrome.Divider);
                bool icon = tab.width >= 100f;
                if (icon)
                {
                    WorkbenchSceneIcons.Draw(new Rect(tab.x + 8, tab.center.y - 8, 16, 16), PanelIcon(tool), active ? text : muted);
                }
                float inset = icon ? 25f : tab.width >= 97f ? 22f : close ? 16f : 3f;
                var label = new Rect(tab.x + inset, tab.y, tab.width - inset * 2, tab.height);
                if (label.width < 46f) title = tool switch
                {
                    FloatTool.Assets => "资产", FloatTool.Resources => "资源", FloatTool.Library => "素材",
                    FloatTool.Scene => "场景", FloatTool.Sandbox => "测试", FloatTool.Dish => "菌皿",
                    _ => title
                };
                var content = new GUIContent(title);
                var style = label.width < 52f ? WorkbenchChrome.ShortTitle : WorkbenchChrome.TabTitle;
                while (title.Length > 1 && style.CalcSize(content).x > label.width)
                {
                    title = title.Substring(0, title.Length - 1);
                    content.text = title + "…";
                }
                Color previous = GUI.contentColor;
                GUI.contentColor = active || hover ? previous : previous * new Color(1, 1, 1, .77f);
                style.Draw(label, content, false, false, false, false);
                GUI.contentColor = previous;
                if (close)
                {
                    var x = TabStrip.Close(tab);
                    if (hover && x.Contains(input.mousePosition)) Rounded(x, WorkbenchChrome.Divider, 7);
                    GUI.Label(x, "×", WorkbenchChrome.TabTitle);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                var rect = HeaderButton(bar, i);
                if (input.type == EventType.Repaint && over && rect.Contains(input.mousePosition))
                    Rounded(rect, WorkbenchChrome.Divider, 4);
                string tip = i == 0 ? "标签列表与分组操作" : i == 1 ? full ? "还原" : "最大化" : frame.Collapsed ? "展开整组" : "折叠整组";
                GUI.Label(rect, new GUIContent("", tip));
                WorkbenchSceneIcons.Draw(new Rect(rect.center.x - 7, rect.center.y - 7, 14, 14),
                    i == 0 ? "more" : i == 1 ? full ? "restore" : "expand" : frame.Collapsed ? "plus" : "minus", muted);
            }
        }

        private void ToggleGroupSize(FloatFrame frame)
        {
            bool restore = maximizedGroup == frame.Group || focusWorkspace;
            focusWorkspace = false;
            maximizedGroup = restore ? null : frame.Group;
            FloatState(frame.Group.Anchor).Collapsed = false;
            Repaint();
        }

        private void ShowGroupMenu(FloatFrame frame, FloatTool tab)
        {
            var group = frame.Group;
            var menu = new WorkbenchMenu();
            foreach (var item in group.Visible)
                menu.AddItem(new GUIContent(PanelLabel(item)), item == frame.Tool, () => SelectPanel(group, item));
            menu.AddSeparator("");
            if (group.Visible.Count > 1)
                menu.AddItem(new GUIContent("移到独立浮块"), false, () =>
                {
                    var rect = frame.Rect;
                    rect.position += new Vector2(38, 38);
                    MoveTabs(frame, tab, default, 0, FitFloatingRect(rect, floatWorkspaceBounds, false));
                });
            menu.AddItem(new GUIContent("关闭标签"), false, () => ClosePanel(group, tab));
            if (group.Visible.Count > 1)
                menu.AddItem(new GUIContent("关闭其他标签"), false, () =>
                {
                    SelectPanel(group, tab);
                    foreach (var other in group.Tabs) if (other != tab) ClosePanel(group, other);
                });
            menu.AddItem(new GUIContent("关闭整组"), false, () =>
            {
                foreach (var other in group.Tabs) ClosePanel(group, other);
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("恢复默认布局"), false, RestoreFloatLayout);
            menu.ShowAsContext();
        }
    }
}
