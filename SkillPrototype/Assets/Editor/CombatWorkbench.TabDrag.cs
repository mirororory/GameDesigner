using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private FloatFrame dragSource, dropFrame;
        private FloatTool dragTab;
        private bool dragStarted;
        private int dropIndex;
        private float dropX;
        private double nextTabScroll, insertionTime;

        private void HandleFloatingGesture(Event input, FloatTool hover)
        {
            int control = GUIUtility.GetControlID(0x381771, FocusType.Passive);
            var pointer = input.mousePosition;
            if (floatDragging)
            {
                if (input.type == EventType.Ignore || input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape ||
                    GUIUtility.hotControl != 0 && GUIUtility.hotControl != floatDragControl)
                {
                    CancelPanelDrag();
                    if (input.type == EventType.KeyDown) input.Use();
                    return;
                }
                if (input.type != EventType.MouseDrag && !(input.type == EventType.MouseUp && input.button == 0)) return;
                GUIUtility.hotControl = floatDragControl = control;
                dragStarted |= (pointer - floatPointerStart).sqrMagnitude >= 25f;
                if (dragStarted) UpdatePanelDrag(pointer);
                if (input.type == EventType.MouseUp)
                {
                    if (!dragStarted && dragTab != FloatTool.None)
                    {
                        if (IsView(dragTab) && sceneTab != TabForView(dragTab)) RecordNavigation();
                        SelectPanel(dragSource.Group, dragTab);
                    }
                    else if (dragStarted)
                    {
                        maximizedGroup = null;
                        focusWorkspace = false;
                        if (floatResizeEdges != ResizeEdges.None)
                        {
                            StoreGroupRect(dragSource.Group, floatDragRect, false);
                            BringForward(dragSource.Tool);
                        }
                        else MoveTabs(dragSource, dragTab, dropFrame, dropIndex, floatDragRect);
                        SaveFloatLayout();
                    }
                    else
                    {
                        if (IsView(dragSource.Tool)) TrackScene(dragSource.Tool);
                        BringForward(dragSource.Tool);
                        SaveFloatLayout();
                    }
                    CancelPanelDrag();
                }
                input.Use();
                Repaint();
                return;
            }
            if (input.type == EventType.KeyDown && input.control && input.keyCode == KeyCode.Tab &&
                panelGroups.TryGetValue(floatFocus, out var focused) && focused.Visible.Count > 1)
            {
                int count = focused.Visible.Count;
                int next = (focused.Visible.IndexOf(floatFocus) + (input.shift ? -1 : 1) + count) % count;
                SelectPanel(focused, focused.Visible[next]);
                input.Use();
                return;
            }
            if (input.type is not (EventType.MouseDown or EventType.ContextClick or EventType.ScrollWheel)) return;
            var frame = floatFrames.Find(f => f.Tool == hover);
            if (frame.Group == null) return;
            var group = frame.Group;
            var header = FloatHeaderRect(frame.Rect);
            bool inHeader = header.Contains(pointer);
            var edges = maximizedGroup != null || focusWorkspace ? ResizeEdges.None : GetResizeEdges(frame, pointer);
            if (!inHeader && edges == ResizeEdges.None) return;
            var strip = new TabStrip(frame);
            int index = strip.IndexAt(pointer);
            var tab = index < 0 ? FloatTool.None : group.Visible[index];
            if (input.type == EventType.ScrollWheel)
            {
                if (!inHeader) return;
                group.First = Mathf.Clamp(group.First + (input.delta.y > 0 ? 1 : -1), 0, group.Visible.Count - strip.Count);
                input.Use();
                Repaint();
                return;
            }
            if (input.type == EventType.ContextClick)
            {
                if (inHeader) { ShowGroupMenu(frame, index < 0 ? frame.Tool : tab); input.Use(); }
                return;
            }
            if (input.button == 2 && index >= 0)
            {
                ClosePanel(group, tab);
                input.Use();
                return;
            }
            if (input.button != 0 || GUIUtility.hotControl != 0) return;
            if (edges == ResizeEdges.None)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (!HeaderButton(header, i).Contains(pointer)) continue;
                    if (i == 0)
                    {
                        WorkbenchMenu.AnchorNextMenu(HeaderButton(header, i));
                        ShowGroupMenu(frame, frame.Tool);
                    }
                    else if (i == 1) ToggleGroupSize(frame);
                    else
                    {
                        focusWorkspace = false;
                        maximizedGroup = null;
                        FloatState(group.Anchor).Collapsed = !frame.Collapsed;
                        SaveFloatLayout();
                    }
                    input.Use();
                    Repaint();
                    return;
                }
                if (index >= 0 && TabStrip.Close(strip.Cell(index)).Contains(pointer))
                {
                    ClosePanel(group, tab);
                    input.Use();
                    return;
                }
                if (index < 0 && input.clickCount == 2)
                {
                    ToggleGroupSize(frame);
                    input.Use();
                    return;
                }
            }
            dragSource = frame;
            dragTab = edges == ResizeEdges.None ? tab : FloatTool.None;
            floatDragStart = floatDragRect = frame.Rect;
            floatPointerStart = pointer;
            floatDragTool = group.Anchor;
            floatDragging = true;
            floatResizeEdges = edges;
            floatDragCollapsed = frame.Collapsed;
            GUIUtility.hotControl = floatDragControl = control;
            input.Use();
        }

        private void CancelPanelDrag()
        {
            if (GUIUtility.hotControl == floatDragControl) GUIUtility.hotControl = 0;
            floatDragControl = 0;
            floatDragging = dragStarted = floatPressed = false;
            dragSource = dropFrame = default;
            Repaint();
        }

        private void OnLostFocus()
        {
            WorkbenchMenu.Dismiss(this);
            if (floatDragging) CancelPanelDrag();
        }

        private void UpdatePanelDrag(Vector2 pointer)
        {
            MoveOrResizeFloatingPanel(pointer);
            var previous = dropFrame.Group;
            float previousX = dropX;
            dropFrame = default;
            if (floatResizeEdges != ResizeEdges.None) return;
            if (dragTab != FloatTool.None && dragSource.Group.Tabs.Count > 1)
            {
                var rect = floatDragStart;
                if (floatDragCollapsed) rect.height = Mathf.Max(FloatState(floatDragTool).Size.y, 220f);
                rect.position = pointer - new Vector2(57f, 15f);
                floatDragRect = FitFloatingRect(rect, floatWorkspaceBounds, false);
            }
            if (HitFloatingBar(pointer).HasValue || FloatFooterRect.Contains(pointer)) return;
            for (int i = floatFrames.Count - 1; i >= 0; i--)
            {
                var frame = floatFrames[i];
                bool source = frame.Group == dragSource.Group;
                if (source && (dragTab == FloatTool.None || frame.Group.Tabs.Count == 1)) continue;
                var bar = FloatHeaderRect(frame.Rect);
                if (source)
                {
                    bar.yMin -= 14;
                    bar.yMax += 14;
                }
                if (!bar.Contains(pointer))
                {
                    if (frame.Rect.Contains(pointer)) return;
                    continue;
                }
                var strip = new TabStrip(frame);
                var group = frame.Group;
                if (group.Visible.Count > strip.Count && EditorApplication.timeSinceStartup >= nextTabScroll)
                {
                    if (pointer.x < strip.Area.x + 12) group.First = Mathf.Max(0, group.First - 1);
                    else if (pointer.x > strip.Area.xMax - 12) group.First = Mathf.Min(group.Visible.Count - strip.Count, group.First + 1);
                    nextTabScroll = EditorApplication.timeSinceStartup + .18;
                    strip = new TabStrip(frame);
                }
                int slot = Mathf.Clamp(Mathf.RoundToInt((pointer.x - strip.Area.x) / strip.Width), 0, strip.Count);
                int visible = slot + strip.Start;
                dropIndex = visible == group.Visible.Count ? group.Tabs.Count : group.Tabs.IndexOf(group.Visible[visible]);
                dropX = strip.Area.x + slot * strip.Width;
                if (previous != group || previousX != dropX) insertionTime = EditorApplication.timeSinceStartup;
                dropFrame = frame;
                return;
            }
        }

        private void DrawTabDragPreview()
        {
            if (!dragStarted || floatResizeEdges != ResizeEdges.None || Event.current.type != EventType.Repaint) return;
            var color = WorkbenchChrome.Accent;
            bool insert = dropFrame.Group != null;
            var rect = insert ? FloatHeaderRect(dropFrame.Rect) : floatDragRect;
            Rounded(rect, new Color(color.r, color.g, color.b, .13f), 6);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 1.5f, 6);
            if (insert)
            {
                WorkbenchChrome.Paint(new Rect(dropX - 1, rect.y + 3, 3, rect.height - 5), color);
                Rounded(new Rect(dropX - 3, rect.y + 1, 7, 7), color, 3);
            }
            var mouse = Event.current.mousePosition;
            var label = new Rect(Mathf.Min(mouse.x + 13, floatWorkspaceBounds.xMax - 140),
                Mathf.Min(mouse.y + 16, floatWorkspaceBounds.yMax - 29), 140, 29);
            Rounded(label, WorkbenchChrome.Surface, 5);
            GUI.Label(new Rect(label.x + 9, label.y, label.width - 12, label.height),
                (insert ? dropFrame.Group == dragSource.Group ? "排序 · " : "合并 · " : "浮动 · ") +
                (dragTab == FloatTool.None ? dragSource.Group.Visible.Count + " 个标签" : PanelLabel(dragTab)), EditorStyles.boldLabel);
        }
    }
}
