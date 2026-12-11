using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private const string NavigationPreference = "BladeLab.Workbench.AxisNavigation";
        private const float NavigationInset = 6f, NavigationWidth = 108f, NavigationHeight = 100f;
        private const float AxisLength = 27f, AxisRadius = 9.5f, AxisHitRadius = 10.5f;
        private static readonly Vector3[] NavigationAxes =
        {
            Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back
        };
        private static readonly string[] AxisLabels = { "X", "Y", "Z", "-X", "-Y", "-Z" };
        private static readonly Color[] AxisColors =
        {
            new Color(.94f, .35f, .33f), new Color(.45f, .83f, .41f), new Color(.39f, .67f, 1f)
        };
        private static readonly GUIContent[] NavigationModes =
        {
            new GUIContent("立方体", "点击面、棱或角切换视角，按住拖动旋转"),
            new GUIContent("坐标轴", "点击轴端切换视角，按住拖动旋转")
        };

        private static GUIStyle axisLabelStyle;
        private GUIStyle navigationModeStyle;
        private readonly Vector2[] navigationEnds = new Vector2[6];
        private readonly int[] navigationOrder = { 0, 1, 2, 3, 4, 5 };
        private bool axisNavigation = EditorPrefs.GetBool(NavigationPreference);
        private Quaternion orbitStart;
        private Vector2 navigationStart;
        private Vector3 navigationDirection;
        private bool navigationDragging;
        private Rect navigationPanel;

        private static Quaternion PresetRotation(int index)
            => Quaternion.Euler(ViewAngles[index].y, ViewAngles[index].x, 0f);

        private static Quaternion OrbitFromPointer(Quaternion start, Vector2 delta)
            => start * Quaternion.Euler(delta.y * .5f, delta.x * .6f, 0f);

        private void ApplyOrbit(Quaternion rotation)
        {
            orbit = rotation;
            cameraAngle = -1;
            GUI.changed = true;
        }

        private static Vector2 NavigationPoint(Vector2 center, Vector3 local, float size)
            => center + new Vector2(local.x, -local.y) * size;

        private static Rect ViewNavigationPanel(Rect view)
            => view.width < 135f || view.height < 108f ? default :
                new Rect(view.xMax - NavigationWidth - NavigationInset, view.yMin + NavigationInset, NavigationWidth, NavigationHeight);

        private static Vector2 ViewNavigationCenter(Rect panel) => panel.position + new Vector2(panel.width * .5f, 39f);

        private void DrawViewNavigation()
        {
            var panel = navigationPanel;
            if (panel.width <= 0f) return;
            var style = new Rect(panel.x + 3, panel.y + 78, panel.width - 6, 20);
            var e = Event.current;
            bool inside = PointerInViewClip && panel.Contains(e.mousePosition);
            bool repaint = e.type == EventType.Repaint;
            bool nextMode;
            using (new EditorGUI.DisabledScope(e.isMouse && !PointerInViewClip))
                nextMode = GUI.Toolbar(style, axisNavigation ? 1 : 0, NavigationModes,
                    navigationModeStyle ??= CreateNavigationModeStyle()) == 1;
            if (nextMode != axisNavigation)
            {
                axisNavigation = nextMode;
                EditorPrefs.SetBool(NavigationPreference, axisNavigation);
            }

            var control = GUIUtility.GetControlID(FocusType.Passive, panel);
            var center = ViewNavigationCenter(panel);
            var inverse = Quaternion.Inverse(orbit);
            var picked = axisNavigation ? DrawAxisNavigator(center, inverse, inside, repaint)
                : DrawCubeNavigator(center, inverse, inside, repaint);
            bool overNavigator = picked != Vector3.zero || axisNavigation && (e.mousePosition - center).sqrMagnitude <= 64;
            if (inside && (e.type is EventType.DragUpdated or EventType.DragPerform))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                e.Use();
            }
            else if (inside && overNavigator && e.type == EventType.MouseDown && e.button == 0)
            {
                GUIUtility.hotControl = control;
                navigationStart = e.mousePosition;
                navigationDirection = picked;
                orbitStart = orbit;
                navigationDragging = false;
                e.Use();
            }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag)
            {
                Vector2 delta = e.mousePosition - navigationStart;
                navigationDragging |= delta.sqrMagnitude >= 16;
                if (navigationDragging) ApplyOrbit(OrbitFromPointer(orbitStart, delta));
                e.Use();
            }
            else if (GUIUtility.hotControl == control && (e.type == EventType.MouseUp || e.type == EventType.Ignore))
            {
                if (e.type == EventType.MouseUp && inside && !navigationDragging && navigationDirection != Vector3.zero)
                {
                    previousOrbit = orbit;
                    Vector3 forward = -navigationDirection.normalized;
                    Vector3 up = Mathf.Abs(forward.y) > .999f
                        ? (forward.y < 0 ? Vector3.forward : Vector3.back) : Vector3.up;
                    ApplyOrbit(Quaternion.LookRotation(forward, up));
                }
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        private static GUIStyle CreateNavigationModeStyle()
        {
            var style = new GUIStyle(GUIStyle.none)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = EditorStyles.miniLabel.fontSize
            };
            style.normal.textColor = new Color(.8f, .88f, .91f);
            style.hover.textColor = style.active.textColor = Color.white;
            style.onNormal.textColor = new Color(.49f, .93f, 1f);
            style.onHover.textColor = style.onActive.textColor = Color.white;
            return style;
        }

        private static void DrawAxisLabel(Vector2 center, int axis)
        {
            axisLabelStyle ??= new GUIStyle(EditorStyles.whiteMiniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                fontStyle = FontStyle.Bold
            };
            EditorGUI.DropShadowLabel(new Rect(center.x - 12, center.y - 8, 24, 16), AxisLabels[axis], axisLabelStyle);
        }

        private static void DrawAxisBall(Vector2 center, int axis, bool highlighted)
        {
            var color = AxisColors[axis % 3];
            Handles.color = highlighted ? Color.white : color;
            Handles.DrawSolidDisc(center, Vector3.forward, AxisRadius);
            Handles.color = Color.Lerp(color, new Color(.055f, .08f, .10f), axis < 3 ? .69f : .88f);
            Handles.DrawSolidDisc(center, Vector3.forward, AxisRadius - (highlighted ? 2f : 1.4f));
            DrawAxisLabel(center, axis);
        }

        private void ProjectNavigationAxes(Vector2 center, Quaternion inverse)
        {
            for (int axis = 0; axis < NavigationAxes.Length; axis++)
                navigationEnds[axis] = NavigationPoint(center, inverse * NavigationAxes[axis], AxisLength);
            Array.Sort(navigationOrder, (a, b) =>
            {
                int depth = (inverse * NavigationAxes[b]).z.CompareTo((inverse * NavigationAxes[a]).z);
                return depth != 0 ? depth : a.CompareTo(b);
            });
        }

        private int PickNavigationAxis(Vector2 pointer)
        {
            for (int i = navigationOrder.Length - 1; i >= 0; i--)
            {
                int axis = navigationOrder[i];
                if ((navigationEnds[axis] - pointer).sqrMagnitude <= AxisHitRadius * AxisHitRadius) return axis;
            }
            return -1;
        }

        private Vector3 DrawAxisNavigator(Vector2 center, Quaternion inverse, bool inside, bool repaint)
        {
            ProjectNavigationAxes(center, inverse);
            int hover = inside ? PickNavigationAxis(Event.current.mousePosition) : -1;
            if (repaint)
            {
                Handles.BeginGUI();
                foreach (int i in navigationOrder)
                {
                    if (navigationEnds[i] == center) continue;
                    Handles.color = AxisColors[i % 3];
                    Handles.DrawAAPolyLine(1.5f, (Vector3)center, (Vector3)navigationEnds[i]);
                }
                foreach (int i in navigationOrder)
                    DrawAxisBall(navigationEnds[i], i, i == hover);
                Handles.EndGUI();
            }
            return hover < 0 ? Vector3.zero : NavigationAxes[hover];
        }

        private static Vector3 DrawCubeNavigator(Vector2 center, Quaternion inverse, bool inside, bool repaint)
        {
            const float size = 21f;
            const float edge = .7f;
            var pointer = Event.current.mousePosition;
            Vector3 picked = Vector3.zero;
            if (repaint) Handles.BeginGUI();
            for (int face = 0; face < NavigationAxes.Length; face++)
            {
                var normal = NavigationAxes[face];
                float depth = (inverse * normal).z;
                if (depth >= -.015f) continue;
                var u = Mathf.Abs(normal.y) > .5f ? Vector3.right : Vector3.Cross(Vector3.up, normal);
                var v = Vector3.Cross(normal, u);
                var bounds = new[] { -1f, -edge, edge, 1f };
                for (int x = 0; x < 3; x++)
                for (int y = 0; y < 3; y++)
                {
                    Vector2 Corner(int a, int b) => NavigationPoint(center, inverse * (normal + u * bounds[a] + v * bounds[b]), size);
                    var a = Corner(x, y); var b = Corner(x + 1, y);
                    var c = Corner(x + 1, y + 1); var d = Corner(x, y + 1);
                    bool hover = inside && InsideQuad(pointer, a, b, c, d);
                    if (hover) picked = normal + (x - 1) * u + (y - 1) * v;
                    if (!repaint) continue;
                    float shade = x == 1 && y == 1 ? .24f - depth * .13f : .18f - depth * .10f;
                    Handles.color = hover ? new Color(.35f, .69f, .76f) : new Color(shade, shade + .055f, shade + .085f);
                    Handles.DrawAAConvexPolygon(a, b, c, d);
                    Handles.color = new Color(.09f, .13f, .16f, .75f);
                    Handles.DrawAAPolyLine(1.25f, a, b, c, d, a);
                }
                if (repaint && depth < -.28f)
                {
                    var at = NavigationPoint(center, inverse * normal, size);
                    DrawAxisLabel(at, face);
                }
            }
            if (repaint) Handles.EndGUI();
            return picked;
        }

        private static bool InsideQuad(Vector2 point, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float Side(Vector2 from, Vector2 to)
            {
                Vector2 edge = to - from, offset = point - from;
                return edge.x * offset.y - edge.y * offset.x;
            }
            float x = Side(a, b), y = Side(b, c), z = Side(c, d), w = Side(d, a);
            return (x >= 0 && y >= 0 && z >= 0 && w >= 0) || (x <= 0 && y <= 0 && z <= 0 && w <= 0);
        }
    }
}
