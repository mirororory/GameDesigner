using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BladeLab.Editor
{
    // Keep literal asset names separate from command paths. Only command paths create submenus.
    internal sealed partial class WorkbenchMenu
    {
        internal sealed class Item
        {
            internal string Title, Hint, Tooltip;
            internal bool Checked;
            internal Action Run, Drop;
            internal Func<VisualElement> Custom;
            internal readonly List<Item> Children = new();
            internal bool Enabled => Run != null || Children.Count != 0;
        }

        internal readonly List<Item> Items = new();
        internal int GetItemCount() => CountCommands(Items);
        private static int CountCommands(List<Item> items) =>
            items.Sum(i => i.Children.Count > 0 ? CountCommands(i.Children) : i.Title == null ? 0 : 1);
        internal void AddItem(GUIContent content, bool check, Action run) =>
            Add(content.text, check, run, tooltip: content.tooltip);
        internal void AddDisabledItem(GUIContent content) => AddItem(content, false, null);
        internal void AddSeparator(string path) => Branch(path.TrimEnd('/')).Add(new Item());

        private List<Item> Branch(string path)
        {
            var list = Items;
            if (string.IsNullOrEmpty(path)) return list;
            foreach (var segment in path.Split('/'))
            {
                var parent = list.Find(i => i.Title == segment && i.Children.Count > 0);
                if (parent == null) list.Add(parent = new Item { Title = segment });
                list = parent.Children;
            }
            return list;
        }

        internal Item Add(string path, bool check, Action run, string hint = null, string tooltip = null, bool literal = false)
        {
            int split = literal ? -1 : path.LastIndexOf('/');
            var list = split < 0 ? Items : Branch(path.Substring(0, split));
            var item = new Item { Title = path.Substring(split + 1), Hint = hint, Tooltip = tooltip, Checked = check, Run = run };
            list.Add(item);
            return item;
        }

        internal void AddCustom(string path, Func<VisualElement> build) =>
            Branch(path).Add(new Item { Custom = build });

        // IMGUI areas, scaled panels and GraphView all report positions in different coordinate spaces.
        internal readonly struct Scope : IDisposable
        {
            private readonly EditorWindow previous;
            private readonly Vector2 origin;
            private readonly float scale;
            internal Scope(EditorWindow host, float factor = 1f)
            {
                previous = current;
                origin = screenOrigin;
                scale = currentScale;
                current = host;
                screenOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                currentScale = factor;
                if (active?.host == host && (!Mathf.Approximately(active.scale, factor) || active.size != host.position.size))
                    active.Close();
            }
            public void Dispose() { clickedButton = null; current = previous; screenOrigin = origin; currentScale = scale; }
        }

        private static EditorWindow current;
        private static Vector2 screenOrigin;
        private static float currentScale = 1;
        private static Session active;
        private static Session callback;
        internal static void Dismiss(EditorWindow host) { if (active?.host == host) active.Close(); }
        internal static Rect Anchor(Rect local)
        {
            var rect = WorkbenchChrome.ScreenBounds(local);
            rect.position -= screenOrigin;
            return rect;
        }

        private static Rect? clickedButton;
        internal static void AnchorNextMenu(Rect rect) => clickedButton = Anchor(rect);

        internal void ShowAsContext()
        {
            if (clickedButton is Rect button && current)
            {
                clickedButton = null;
                Show(current, button, currentScale);
            }
            else if (callback != null) Show(callback.host, callback.lastRow, callback.scale);
            else if (current && Event.current != null)
                Show(current, Anchor(new Rect(Event.current.mousePosition, Vector2.zero)), currentScale);
        }
        internal void DropDown(Rect button) => Show(current, Anchor(button), currentScale);
        internal void Show(EditorWindow host, Rect anchor, float scale = 1, Rect[] bar = null,
            int selected = -1, Func<int, WorkbenchMenu> build = null, bool dragging = false)
        {
            if (!host || Items.Count == 0) return;
            active?.Close();
            active = new Session(host, scale, bar, selected, build, dragging);
            active.Open(this, anchor);
        }

        internal static Rect Place(Rect anchor, Vector2 size, Vector2 bounds, bool child, float gap)
        {
            float w = Mathf.Min(size.x, bounds.x), h = Mathf.Min(size.y, bounds.y);
            float x = child ? anchor.xMax + gap : anchor.x;
            float y = child ? anchor.y - gap : anchor.yMax + gap;
            if (child && x + w > bounds.x && anchor.x > bounds.x - anchor.xMax) x = anchor.x - w - gap;
            if (!child && y + h > bounds.y && anchor.y > bounds.y - anchor.yMax) y = anchor.y - h - gap;
            return new Rect(Mathf.Clamp(x, 0, bounds.x - w), Mathf.Clamp(y, 0, bounds.y - h), w, h);
        }

        private sealed class Session
        {
            internal readonly EditorWindow host;
            internal readonly Vector2 size;
            internal readonly float scale;
            internal Rect lastRow;
            private readonly VisualElement overlay = new() { name = "workbench-menu", focusable = true };
            private readonly List<Pane> panes = new();
            internal readonly Rect[] bar;
            private readonly Func<int, WorkbenchMenu> build;
            private readonly bool dragging;
            internal int selected;
            private IVisualElementScheduledItem pending;
            private readonly Focusable previous;

            internal Session(EditorWindow owner, float factor, Rect[] tabs, int index, Func<int, WorkbenchMenu> factory, bool drag)
            {
                host = owner;
                scale = factor;
                size = host.position.size;
                bar = tabs;
                selected = index;
                build = factory;
                dragging = drag;
                previous = host.rootVisualElement.focusController?.focusedElement;
                overlay.style.position = Position.Absolute;
                overlay.style.left = overlay.style.right = overlay.style.top = overlay.style.bottom = 0;
                overlay.RegisterCallback<MouseDownEvent>(e =>
                {
                    if (e.target != overlay) return;
                    e.StopImmediatePropagation();
                    Close();
                });
                overlay.RegisterCallback<WheelEvent>(e => e.StopPropagation());
                overlay.RegisterCallback<MouseMoveEvent>(e =>
                {
                    if (bar == null || dragging || build == null) return;
                    for (int i = 0; i < bar.Length; i++)
                        if (i != selected && bar[i].Contains(e.mousePosition)) { Switch(i); break; }
                });
                overlay.RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
                overlay.RegisterCallback<DetachFromPanelEvent>(_ => { if (active == this) active = null; });
                if (dragging)
                {
                    overlay.RegisterCallback<DragExitedEvent>(_ => Close());
                    overlay.RegisterCallback<DragUpdatedEvent>(e =>
                    {
                        if (!panes.Any(p => p.box.worldBound.Contains(e.mousePosition)) && !new Rect(bar[selected].x, bar[selected].y - 5 * scale, bar[selected].width, bar[selected].height + 10 * scale).Contains(e.mousePosition))
                            Close();
                    });
                    overlay.RegisterCallback<DragPerformEvent>(_ => Close());
                }
            }

            internal void Open(WorkbenchMenu menu, Rect anchor)
            {
                host.rootVisualElement.Add(overlay);
                overlay.Focus();
                AddPane(menu.Items, anchor);
                overlay.schedule.Execute(() =>
                {
                    if (!host || host != EditorWindow.focusedWindow) Close();
                    else if (overlay.parent != null && overlay.parent.ElementAt(overlay.parent.childCount - 1) != overlay)
                        overlay.BringToFront();
                }).Every(100);
                host.Repaint();
            }

            internal void Close()
            {
                pending?.Pause();
                if (active != this) return;
                active = null;
                overlay.RemoveFromHierarchy();
                if (host && host == EditorWindow.focusedWindow && previous is VisualElement element && element.panel != null) element.Focus();
                if (host) host.Repaint();
            }

            private void Trim(int depth)
            {
                pending?.Pause();
                while (panes.Count > depth)
                {
                    panes[^1].box.RemoveFromHierarchy();
                    panes.RemoveAt(panes.Count - 1);
                }
            }

            private void Switch(int index)
            {
                Trim(0);
                selected = index;
                AddPane(build(index).Items, bar[index]);
                host.Repaint();
            }

            private void AddPane(List<Item> items, Rect rect)
            {
                var pane = new Pane(this, items, panes.Count);
                panes.Add(pane);
                pane.Display(rect);
            }

            private void Key(KeyDownEvent e)
            {
                if (panes.Count == 0) return;
                var pane = panes[^1];
                switch (e.keyCode)
                {
                    case KeyCode.Escape:
                        if (panes.Count == 1) Close();
                        else { Trim(panes.Count - 1); overlay.Focus(); }
                        break;
                    case KeyCode.DownArrow: pane.Move(1); break;
                    case KeyCode.UpArrow: pane.Move(-1); break;
                    case KeyCode.Return:
                    case KeyCode.KeypadEnter: pane.Activate(); break;
                    case KeyCode.LeftArrow:
                    case KeyCode.RightArrow:
                        if (pane.search != null && !string.IsNullOrEmpty(pane.search.value)) return;
                        bool right = e.keyCode == KeyCode.RightArrow;
                        if (right && pane.HasChild) pane.Activate();
                        else if (!right && panes.Count > 1) { Trim(panes.Count - 1); overlay.Focus(); }
                        else if (bar != null && !dragging && bar.Length > 1) Switch((selected + (right ? 1 : -1) + bar.Length) % bar.Length);
                        break;
                    default: return;
                }
                e.StopImmediatePropagation();
                e.PreventDefault();
            }

            private sealed class Pane
            {
                private readonly Session session;
                private readonly int depth;
                private readonly List<Item> items;
                private readonly ScrollView scroll = new(ScrollViewMode.Vertical);
                private readonly List<VisualElement> rows = new();
                private Label empty;
                internal readonly VisualElement box = new() { name = "menu-pane" };
                internal readonly TextField search;
                private int cursor = -1;
                private Rect placement;
                private float S => session.scale;
                internal bool HasChild => cursor >= 0 && items[cursor].Children.Count > 0;

                internal Pane(Session session, List<Item> items, int depth)
                {
                    this.session = session;
                    this.items = items;
                    this.depth = depth;
                    if (items.Count > 14) search = new TextField { name = "menu-search", tooltip = "搜索菜单" };
                }

                private static void Round(IStyle style, float r)
                {
                    style.borderBottomLeftRadius = style.borderBottomRightRadius =
                        style.borderTopLeftRadius = style.borderTopRightRadius = r;
                }

                private Label Text(string title, Color ink, float size)
                {
                    var label = new Label(title) { pickingMode = PickingMode.Ignore };
                    label.style.color = ink;
                    label.style.fontSize = size * S;
                    label.style.unityTextAlign = TextAnchor.MiddleLeft;
                    label.style.marginLeft = label.style.marginRight = 0;
                    label.style.paddingLeft = label.style.paddingRight = 0;
                    label.style.whiteSpace = WhiteSpace.NoWrap;
                    return label;
                }

                internal void Display(Rect anchor)
                {
                    float width = Mathf.Max(238 * S, depth == 0 && session.bar == null ? anchor.width : 0);
                    float height = 10 * S;
                    var style = box.style;
                    style.position = Position.Absolute;
                    Round(style, 6 * S);
                    style.backgroundColor = WorkbenchChrome.MenuSurface;
                    style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 1;
                    style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = WorkbenchChrome.Divider;
                    style.paddingLeft = style.paddingRight = style.paddingTop = style.paddingBottom = 4 * S;
                    var shadow = new VisualElement { pickingMode = PickingMode.Ignore };
                    shadow.style.position = Position.Absolute;
                    shadow.style.left = shadow.style.right = -2;
                    shadow.style.bottom = -5 * S;
                    shadow.style.height = 5 * S;
                    Round(shadow.style, 4 * S);
                    shadow.style.backgroundColor = new Color(0,0,0,.14f);
                    box.Add(shadow);
                    if (search != null)
                    {
                        var line = new VisualElement();
                        line.style.flexDirection = FlexDirection.Row;
                        line.style.height = 31 * S;
                        line.style.flexShrink = 0;
                        line.style.alignItems = Align.Center;
                        line.Add(Text(" 搜索 ", WorkbenchChrome.MenuMuted, 11));
                        line.Add(search);
                        search.style.flexGrow = 1;
                        search.style.fontSize = 12 * S;
                        search.style.height = 23 * S;
                        var input = search.Q("unity-text-input");
                        if (input != null)
                        {
                            input.style.backgroundColor = WorkbenchChrome.Recess;
                            input.style.color = WorkbenchChrome.Text;
                            Round(input.style, 4 * S);
                        }
                        search.RegisterValueChangedCallback(e => Filter(e.newValue));
                        box.Add(line);
                        height += 31 * S;
                    }
                    box.Add(scroll);
                    scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                    scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
                    scroll.style.flexGrow = 1;
                    scroll.RegisterCallback<WheelEvent>(_ => session.Trim(depth + 1));
                    for (int i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        var row = BuildRow(i, item);
                        rows.Add(row);
                        scroll.Add(row);
                        row.style.flexShrink = 0;
                        if (item.Title != null)
                        {
                            width = Mathf.Max(width, (64 + item.Title.Sum(c => c > 255 ? 13 : 8) + (item.Hint?.Length ?? 0) * 8) * S);
                            height += 26 * S;
                        }
                        else height += (item.Custom == null ? 9 : 34) * S;
                    }
                    if (search != null)
                    {
                        empty = Text("   无匹配项", WorkbenchChrome.MenuMuted, 12);
                        empty.style.height = 26 * S;
                        empty.style.display = DisplayStyle.None;
                        scroll.Add(empty);
                    }
                    var rect = Place(anchor, new Vector2(Mathf.Min(width, 490 * S), Mathf.Min(height, 420 * S)), session.size, depth > 0, 3 * S);
                    placement = rect;
                    style.left = rect.x;
                    style.top = rect.y;
                    style.width = rect.width;
                    style.height = rect.height;
                    session.overlay.Add(box);
                    box.RegisterCallback<MouseEnterEvent>(_ => session.pending?.Pause());
                    if (search != null) search.Focus();
                    else session.overlay.Focus();
                    int selected = items.FindIndex(i => i.Checked && i.Enabled);
                    if (selected >= 0)
                    {
                        cursor = selected;
                        box.schedule.Execute(() => { if (cursor == selected && rows[selected].panel != null) scroll.ScrollTo(rows[selected]); });
                    }
                }

                private VisualElement BuildRow(int i, Item item)
                {
                    if (item.Custom != null) return item.Custom();
                    var row = new VisualElement();
                    if (item.Title == null)
                    {
                        row.style.height = 1;
                        row.style.marginTop = row.style.marginBottom = (9 * S - 1) * .5f;
                        row.style.marginLeft = row.style.marginRight = 6 * S;
                        row.style.backgroundColor = WorkbenchChrome.Divider;
                        return row;
                    }
                    row.style.height = 26 * S;
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.alignItems = Align.Center;
                    row.style.paddingLeft = row.style.paddingRight = 9 * S;
                    Round(row.style, 4 * S);
                    bool danger = item.Title.Contains("删除") || item.Title.Contains("丢弃") || item.Title.Contains("回收");
                    var mark = Text(item.Checked ? "✓" : "", WorkbenchChrome.Accent, 13);
                    mark.style.width = 22 * S;
                    mark.style.flexShrink = 0;
                    row.Add(mark);
                    var title = Text(item.Title, danger ? WorkbenchChrome.MenuDanger : WorkbenchChrome.Text, 12);
                    title.style.flexGrow = 1;
                    title.style.overflow = Overflow.Hidden;
                    title.style.textOverflow = TextOverflow.Ellipsis;
                    row.Add(title);
                    row.tooltip = item.Tooltip ?? (item.Title.Length > 26 ? item.Title : null);
                    bool sub = item.Children.Count > 0;
                    if (sub || item.Hint != null)
                    {
                        var hint = Text(sub ? "›" : item.Hint, WorkbenchChrome.MenuMuted, sub ? 17 : 11);
                        hint.style.flexShrink = 0;
                        hint.style.marginLeft = 8 * S;
                        row.Add(hint);
                    }
                    if (session.dragging)
                    {
                        if (item.Drop == null) row.style.opacity = .38f;
                        else
                        {
                            row.style.backgroundColor = WorkbenchChrome.MenuSelected;
                            row.RegisterCallback<DragUpdatedEvent>(e => { DragAndDrop.visualMode = DragAndDropVisualMode.Link; e.StopPropagation(); });
                            row.RegisterCallback<DragPerformEvent>(e =>
                            {
                                e.StopPropagation();
                                DragAndDrop.AcceptDrag();
                                session.Close();
                                item.Drop();
                                session.host.Repaint();
                            });
                        }
                        return row;
                    }
                    if (!item.Enabled) row.style.opacity = .42f;
                    row.RegisterCallback<MouseEnterEvent>(_ =>
                    {
                        session.pending?.Pause();
                        // Keep the parent open while crossing a neighbouring row on the way into its submenu.
                        session.pending = row.schedule.Execute(() =>
                        {
                            Select(i);
                            session.Trim(depth + 1);
                            if (sub) Activate();
                        }).StartingIn(session.panes.Count > depth + 1 ? 260 : sub ? 180 : 0);
                        if (session.panes.Count == depth + 1) Select(i);
                    });
                    row.RegisterCallback<MouseDownEvent>(e =>
                    {
                        e.StopPropagation();
                        if (e.button != 0 || !item.Enabled) return;
                        Select(i);
                        Activate();
                    });
                    return row;
                }

                private void Filter(string query)
                {
                    session.Trim(depth + 1);
                    Select(-1);
                    for (int i = 0; i < rows.Count; i++)
                        rows[i].style.display = string.IsNullOrEmpty(query) || items[i].Title?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                            ? DisplayStyle.Flex : DisplayStyle.None;
                    Move(1);
                    empty.style.display = cursor < 0 && rows.All(row => row.style.display.value == DisplayStyle.None) ? DisplayStyle.Flex : DisplayStyle.None;
                }

                private void Select(int i)
                {
                    if (cursor >= 0) rows[cursor].style.backgroundColor = Color.clear;
                    cursor = i;
                    if (cursor >= 0 && items[cursor].Enabled) rows[cursor].style.backgroundColor = WorkbenchChrome.MenuHover;
                }

                internal void Move(int direction)
                {
                    session.pending?.Pause();
                    int index = cursor < 0 && direction < 0 ? 0 : cursor;
                    for (int n = 0; n < items.Count; n++)
                    {
                        index = (index + direction + items.Count) % items.Count;
                        if (!items[index].Enabled || rows[index].style.display.value == DisplayStyle.None) continue;
                        Select(index);
                        scroll.ScrollTo(rows[index]);
                        return;
                    }
                }

                internal void Activate()
                {
                    if (cursor < 0 || !items[cursor].Enabled || session.dragging) return;
                    var item = items[cursor];
                    var rect = rows[cursor].worldBound;
                    // A keyboard command may arrive before UI Toolkit has laid out the first frame.
                    if (!(rect.width > 0 && rect.height > 0))
                    {
                        float y = placement.y + (search != null ? 36 : 5) * S;
                        for (int i = 0; i < cursor; i++)
                            y += (items[i].Custom != null ? 34 : items[i].Title == null ? 9 : 26) * S;
                        rect = new Rect(placement.x, y, placement.width, 26 * S);
                    }
                    else
                    {
                        rect.x = placement.x;
                        rect.width = placement.width;
                    }
                    session.Trim(depth + 1);
                    if (HasChild) session.AddPane(item.Children, rect);
                    else
                    {
                        session.lastRow = rect;
                        session.Close();
                        callback = session;
                        try { item.Run(); }
                        finally { callback = null; if (session.host) session.host.Repaint(); }
                    }
                }
            }
        }

        internal static bool Selected(EditorWindow host, int index) =>
            active?.host == host && active.bar != null && active.selected == index;
    }
}
