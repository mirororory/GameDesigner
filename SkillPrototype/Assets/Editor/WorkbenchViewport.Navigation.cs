using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private const string NavigationPreference = "BladeLab.Workbench.AxisNavigation";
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
        private bool axisNavigation = EditorPrefs.GetBool(NavigationPreference);
        private Quaternion orbitStart;
        private Vector2 navigationStart;
        private Vector3 navigationDirection;
        private bool navigationDragging;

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

        private void DrawViewNavigation(Rect view)
        {
            if (view.width < 135 || view.height < 108) return;
            var panel = new Rect(view.xMax - 114, view.y + 6, 108, 100);
            var style = new Rect(panel.x + 3, panel.y + 78, panel.width - 6, 20);
            var e = Event.current;
            bool inside = PointerVisible && panel.Contains(e.mousePosition);
            bool repaint = e.type == EventType.Repaint;
            bool nextMode = GUI.Toolbar(style, axisNavigation ? 1 : 0, NavigationModes, navigationModeStyle ??= CreateNavigationModeStyle()) == 1;
            if (nextMode != axisNavigation)
            {
                axisNavigation = nextMode;
                EditorPrefs.SetBool(NavigationPreference, axisNavigation);
            }

            var control = GUIUtility.GetControlID(FocusType.Passive, panel);
            var center = panel.position + new Vector2(54, 39);
            var inverse = Quaternion.Inverse(orbit);
            var picked = axisNavigation ? DrawAxisNavigator(center, inverse, inside, repaint)
                : DrawCubeNavigator(center, inverse, inside, repaint);
            bool overNavigator = picked != Vector3.zero || axisNavigation && (e.mousePosition - center).sqrMagnitude <= 64;
            if (inside && overNavigator && e.type == EventType.MouseDown && e.button == 0)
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

        private static Vector2 ScreenAxis(Vector3 cameraAxis) => new Vector2(cameraAxis.x, -cameraAxis.y);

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
            float radius = highlighted ? 10.5f : 9.5f;
            Handles.color = highlighted ? Color.white : color;
            Handles.DrawSolidDisc(center, Vector3.forward, radius);
            Handles.color = Color.Lerp(color, new Color(.055f, .08f, .10f), axis < 3 ? .69f : .88f);
            Handles.DrawSolidDisc(center, Vector3.forward, radius - (highlighted ? 2f : 1.4f));
            DrawAxisLabel(center, axis);
        }

        private Vector3 DrawAxisNavigator(Vector2 center, Quaternion inverse, bool inside, bool repaint)
        {
            var pointer = Event.current.mousePosition;
            var order = new int[6] { 0, 1, 2, 3, 4, 5 };
            Array.Sort(order, (a, b) => (inverse * NavigationAxes[b]).z.CompareTo((inverse * NavigationAxes[a]).z));
            for (int axis = 0; axis < 3; axis++)
            {
                Vector2 offset = ScreenAxis(inverse * NavigationAxes[axis]) * 27f;
                if (offset.sqrMagnitude < 144f)
                    offset = offset.sqrMagnitude < 1f ? new Vector2(8.5f, -8.5f) : offset.normalized * 12f;
                Vector2 nearestOffset = offset;
                float bestSpacing = 0;
                for (int step = 0; step <= 6; step++)
                {
                    float angle = (step + 1) / 2 * (step % 2 == 0 ? -30f : 30f);
                    Vector2 candidate = Quaternion.Euler(0, 0, angle) * (Vector3)offset;
                    if (step > 0) candidate = candidate.normalized * 27f;
                    float spacing = float.MaxValue;
                    for (int earlier = 0; earlier < axis; earlier++)
                    {
                        Vector2 other = navigationEnds[earlier] - center;
                        spacing = Mathf.Min(spacing, Mathf.Min((candidate - other).sqrMagnitude, (candidate + other).sqrMagnitude));
                    }
                    if (spacing <= bestSpacing) continue;
                    nearestOffset = candidate;
                    bestSpacing = spacing;
                    if (spacing >= 441f) break;
                }
                offset = nearestOffset;
                navigationEnds[axis] = center + offset;
                navigationEnds[axis + 3] = center - offset;
            }

            int hover = -1;
            float nearest = 10.5f;
            foreach (int i in order)
            {
                float distance = Vector2.Distance(navigationEnds[i], pointer);
                if (!inside || distance > nearest) continue;
                hover = i;
                nearest = distance;
            }
            if (repaint)
            {
                Handles.BeginGUI();
                foreach (int i in order)
                {
                    Handles.color = AxisColors[i % 3];
                    Handles.DrawAAPolyLine(1.5f, (Vector3)center, (Vector3)navigationEnds[i]);
                }
                foreach (int i in order)
                    if (i != hover) DrawAxisBall(navigationEnds[i], i, false);
                if (hover >= 0) DrawAxisBall(navigationEnds[hover], hover, true);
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
