using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float NavBarMaxWidth = 790f, NavBarHeight = 34f, RecoveryBarHeight = 32f;
        private const float BarGrabWidth = 22f, BarEndPadding = 6f;
        private Rect floatShellRect, floatRecoveryRect;
        private FloatTool floatBarOrder = FloatTool.Recovery, floatBarFront, floatBarDragTool;
        private bool floatBarDragging;
        private Vector2 floatBarPointerStart;
        private Rect floatBarDragStart, floatBarDragRect;
        private float FloatBarReserve { get; set; }
        private float FloatShellContentWidth => FloatBarContentWidth(floatShellRect);
        private float FloatRecoveryContentWidth => FloatBarContentWidth(floatRecoveryRect);

        private static float FloatBarContentWidth(Rect rect) => Mathf.Max(0f, rect.width - BarGrabWidth - BarEndPadding);

        private void BuildFloatingBars()
        {
            floatBarFront = floatBarOrder;
            floatShellRect = BuildFloatingBar(FloatTool.Shell, NavBarMaxWidth, NavBarHeight, floatWorkspaceBounds.yMin);
            floatRecoveryRect = floatRecoveryVisible
                ? BuildFloatingBar(FloatTool.Recovery, 490f, RecoveryBarHeight, floatWorkspaceBounds.yMin + NavBarHeight + 6f)
                : default;
            FloatBarReserve = FloatMargin;
            Rect navForLayout = floatBarDragging && floatBarDragTool == FloatTool.Shell ? floatBarDragStart : floatShellRect;
            Rect recoveryForLayout = floatBarDragging && floatBarDragTool == FloatTool.Recovery ? floatBarDragStart : floatRecoveryRect;
            if (navForLayout.yMin < floatWorkspaceBounds.yMin + 8f) FloatBarReserve = navForLayout.yMax + 7f;
            if (floatRecoveryVisible && recoveryForLayout.yMin < floatWorkspaceBounds.yMin + NavBarHeight + 12f)
                FloatBarReserve = Mathf.Max(FloatBarReserve, recoveryForLayout.yMax + 7f);
        }

        private Rect BuildFloatingBar(FloatTool tool, float maxWidth, float height, float defaultY)
        {
            var state = FloatState(tool);
            float relativeWidth = floatWorkspaceBounds.width * (tool == FloatTool.Shell ? .92f : .84f);
            float width = Mathf.Min(maxWidth, Mathf.Min(floatWorkspaceBounds.width, Mathf.Max(210f, relativeWidth)));
            var size = new Vector2(width, Mathf.Min(height, floatWorkspaceBounds.height));
            Vector2 travel = floatWorkspaceBounds.size - size;
            if (floatBarDragging && floatBarDragTool == tool)
                return new Rect(ClampFloatingBar(floatBarDragRect.position, size), size);
            var position = state.Positioned
                ? floatWorkspaceBounds.position + Vector2.Scale(travel, state.Offset)
                : new Vector2(floatWorkspaceBounds.center.x - width * .5f, defaultY);
            return new Rect(ClampFloatingBar(position, size), size);
        }

        private Vector2 ClampFloatingBar(Vector2 position, Vector2 size) => new Vector2(
            Mathf.Clamp(position.x, floatWorkspaceBounds.xMin, floatWorkspaceBounds.xMax - size.x),
            Mathf.Clamp(position.y, floatWorkspaceBounds.yMin, floatWorkspaceBounds.yMax - size.y));

        private Rect FloatingBarRect(FloatTool tool) => tool == FloatTool.Shell ? floatShellRect : floatRecoveryRect;

        private static Rect FloatingBarGrip(Rect rect) => new Rect(rect.x + 1f, rect.y + 1f, BarGrabWidth - 2f, rect.height - 2f);

        private FloatTool? HitFloatingBar(Vector2 pointer)
        {
            bool shell = floatShellRect.Contains(pointer);
            bool recoveryBar = floatRecoveryVisible && floatRecoveryRect.Contains(pointer);
            if (shell && recoveryBar) return floatBarFront;
            if (shell) return FloatTool.Shell;
            return recoveryBar ? FloatTool.Recovery : (FloatTool?)null;
        }

        private void HandleFloatingBarGesture(Event input, FloatTool hover)
        {
            int control = GUIUtility.GetControlID(0x26C10E, FocusType.Passive);
            if (input.type == EventType.MouseDown && input.button == 0 && (hover == FloatTool.Shell || hover == FloatTool.Recovery))
            {
                var rect = FloatingBarRect(hover);
                if (!FloatingBarGrip(rect).Contains(input.mousePosition)) return;
                floatBarOrder = hover;
                floatBarDragTool = hover;
                floatBarPointerStart = input.mousePosition;
                floatBarDragStart = floatBarDragRect = rect;
                floatBarDragging = true;
                GUIUtility.hotControl = control;
                input.Use();
                return;
            }
            if (!floatBarDragging) return;
            bool ownsMouse = GUIUtility.hotControl == control;
            if (ownsMouse && input.type == EventType.MouseDrag)
            {
                floatBarDragRect.position = ClampFloatingBar(floatBarDragStart.position + input.mousePosition - floatBarPointerStart,
                    floatBarDragStart.size);
                input.Use();
                Repaint();
            }
            else if (input.type == EventType.MouseUp || input.type == EventType.Ignore)
            {
                if (floatBarDragRect.position != floatBarDragStart.position)
                {
                    var state = FloatState(floatBarDragTool);
                    var travel = floatWorkspaceBounds.size - floatBarDragRect.size;
                    var offset = floatBarDragRect.position - floatWorkspaceBounds.position;
                    state.Positioned = true;
                    state.Offset = new Vector2(travel.x > 0f ? offset.x / travel.x : .5f,
                        travel.y > 0f ? offset.y / travel.y : 0f);
                    SaveFloatLayout();
                }
                floatBarDragging = false;
                if (ownsMouse)
                {
                    GUIUtility.hotControl = 0;
                    if (input.type == EventType.MouseUp) input.Use();
                }
                Repaint();
            }
        }

        private void DrawFloatingBars(Event input, Func<FloatTool, bool> routesTo)
        {
            void Draw(FloatTool tool)
            {
                if (tool == FloatTool.Recovery && !floatRecoveryVisible) return;
                RouteFloatInput(input, routesTo(tool), () => DrawFloatingBar(tool));
            }
            Draw(floatBarFront == FloatTool.Shell ? FloatTool.Recovery : FloatTool.Shell);
            Draw(floatBarFront);
        }

        private void DrawFloatingBar(FloatTool tool)
        {
            Rect rect = FloatingBarRect(tool);
            Rect grip = FloatingBarGrip(rect);
            WorkbenchChrome.PaintFloatingSurface(rect, floatFocus == tool);
            Color gripColor = floatFocus == tool ? WorkbenchChrome.Accent : WorkbenchChrome.Divider;
            for (int row = -1; row <= 1; row++)
            {
                float y = grip.center.y + row * 4f - 1f;
                WorkbenchChrome.Paint(new Rect(grip.center.x - 3f, y, 2f, 2f), gripColor);
                WorkbenchChrome.Paint(new Rect(grip.center.x + 1f, y, 2f, 2f), gripColor);
            }
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.MoveArrow);
            GUI.Label(grip, new GUIContent(string.Empty, tool == FloatTool.Shell ? "拖动导航栏" : "拖动草稿提示"));
            var body = new Rect(rect.x + BarGrabWidth, rect.y + (rect.height - WorkbenchChrome.ControlHeight) * .5f,
                FloatBarContentWidth(rect), WorkbenchChrome.ControlHeight);
            DrawFloatingArea(body, tool == FloatTool.Shell ? DrawShellToolbar : DrawRecovery);
        }

        public static void VerifyFloatingStrips()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            try
            {
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.ShowUtility();
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.floatLayout = new FloatLayout();
                w.recoveryChecked = true;
                w.recovery = new RecoveryData { Title = "横斩", Timestamp = "2026-12-11 18:30", PendingPose = true };
                w.position = new Rect(40f, 40f, 1740f, 900f);
                w.uiScale = 1.6f;
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.floatShellRect.width <= NavBarMaxWidth && w.floatShellRect.width < w.WorkspaceWidth &&
                    Mathf.Approximately(w.floatShellRect.center.x, w.WorkspaceWidth * .5f),
                    "The centered navigation strip stays compact on a large 160% workspace");

                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.uiScale = 1f;
                w.PaintForCheck(); w.PaintForCheck();
                Rect nav = w.floatShellRect, recovery = w.floatRecoveryRect;
                Check(nav.width < w.WorkspaceWidth && Mathf.Approximately(nav.center.x, w.WorkspaceWidth * .5f) &&
                    Mathf.Approximately(recovery.center.x, w.WorkspaceWidth * .5f) && nav.yMax < recovery.yMin,
                    "Navigation and recovery are separate centered strips by default");

                Vector2 navOffset = new Vector2(46f, 115f);
                w.VerifyFloatDrag(FloatingBarGrip(nav).center, navOffset);
                Rect movedNav = w.floatShellRect;
                Check(Vector2.Distance(movedNav.position, nav.position + navOffset) < .05f && w.floatRecoveryRect == recovery,
                    "Dragging navigation keeps recovery in place");
                Vector2 recoveryOffset = new Vector2(-82f, 245f);
                w.VerifyFloatDrag(FloatingBarGrip(recovery).center, recoveryOffset);
                Rect movedRecovery = w.floatRecoveryRect;
                Check(Vector2.Distance(movedRecovery.position, recovery.position + recoveryOffset) < .05f && w.floatShellRect == movedNav,
                    "Dragging recovery keeps navigation in place");

                w.floatLayout = null;
                w.PaintForCheck(); w.PaintForCheck();
                Check(Vector2.Distance(w.floatShellRect.position, movedNav.position) < .05f &&
                    Vector2.Distance(w.floatRecoveryRect.position, movedRecovery.position) < .05f,
                    "Both strip positions survive reloading layout preferences");

                w.position = new Rect(40f, 40f, 520f, 480f);
                w.uiScale = 2.5f;
                w.PaintForCheck(); w.PaintForCheck();
                Check(w.FloatShellContentWidth < 250f && w.floatWorkspaceBounds.Contains(FloatingBarGrip(w.floatShellRect).center) &&
                    w.floatWorkspaceBounds.Contains(FloatingBarGrip(w.floatRecoveryRect).center), "Both strips stay accessible in a narrow scaled workspace");
                Vector2 grip = FloatingBarGrip(w.floatShellRect).center;
                Check(w.HitFloatingTool(grip) == FloatTool.Shell, "The scaled navigation grip receives its own input");
                float scaledY = w.floatShellRect.y;
                w.VerifyFloatDrag(grip, new Vector2(0f, -16f));
                Check(Mathf.Abs(w.floatShellRect.y - scaledY + 16f) < .1f, "Dragging a strip uses the applied GUI scale");
                Debug.Log("WORKBENCH FLOATING STRIPS VERIFIED · centered, independent dragging and restoration, compact menu and 250% drag");
            }
            finally
            {
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
