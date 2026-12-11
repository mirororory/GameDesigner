using System;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float MinUiScale = .7f, MaxUiScale = 2.5f;
        private const BindingFlags GuiClipFlags = BindingFlags.NonPublic | BindingFlags.Static;
        private static readonly Type GuiClipType = typeof(GUI).Assembly.GetType("UnityEngine.GUIClip");
        private static readonly Action<Matrix4x4, Rect> PushWorkspaceClip =
            (Action<Matrix4x4, Rect>)GuiClipType?.GetMethod("Internal_PushParentClip", GuiClipFlags, null,
                new[] { typeof(Matrix4x4), typeof(Rect) }, null)?.CreateDelegate(typeof(Action<Matrix4x4, Rect>));
        private static readonly Action PopWorkspaceClip =
            (Action)GuiClipType?.GetMethod("Internal_PopParentClip", GuiClipFlags)?.CreateDelegate(typeof(Action));
        private static readonly string[] UiScaleModes = { "自动", "手动" };
        private bool autoUiScale = true;
        private float uiScale = 1f, layoutScale = 1f;
        private Rect scaleWindow, scaleDesktopWindow, workspaceDisplay;
        private float scaleDensity;
        private float WorkspaceWidth => position.width / layoutScale;
        private float WorkspaceHeight => position.height / layoutScale - IssuesHeight;

        private WorkspaceScaleScope ScaleWorkspace() => new WorkspaceScaleScope(layoutScale, position.size);

        private readonly struct WorkspaceScaleScope : IDisposable
        {
            private readonly Matrix4x4 previousMatrix;
            private readonly bool hasParentClip;

            internal WorkspaceScaleScope(float scale, Vector2 windowSize)
            {
                previousMatrix = GUI.matrix;
                hasParentClip = PushWorkspaceClip != null && PopWorkspaceClip != null;
                var transform = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
                // The editor's parent clip transforms nested panel origins for both drawing and input.
                // GUI.matrix alone scales their contents but leaves their clip origins in window points.
                if (hasParentClip) PushWorkspaceClip(transform, new Rect(Vector2.zero, windowSize));
                else GUI.matrix = previousMatrix * transform;
            }

            public void Dispose()
            {
                if (hasParentClip) PopWorkspaceClip();
                GUI.matrix = previousMatrix;
            }
        }

        private void OnInspectorUpdate()
        {
            if (autoUiScale && position != scaleWindow) Repaint();
        }

        private void UpdateWorkspaceScale(bool draggingPanel = false)
        {
            if (Event.current.type != EventType.Layout || draggingPanel || GUIUtility.hotControl != 0) return;
            if (!autoUiScale)
            {
                layoutScale = uiScale;
                return;
            }

            scaleWindow = position;
            Vector2 corner = GUIUtility.GUIToScreenPoint(Vector2.zero);
            Vector2 opposite = GUIUtility.GUIToScreenPoint(scaleWindow.size);
            var desktopWindow = new Rect(corner, opposite - corner);
            float density = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            if (desktopWindow != scaleDesktopWindow || !Mathf.Approximately(density, scaleDensity))
            {
                // The editor's monitor query and GUIToScreenPoint share the desktop coordinate space.
                workspaceDisplay = FindWorkspaceDisplay(desktopWindow, workspaceDisplay,
                    InternalEditorUtility.GetBoundsOfDesktopAtPoint);
                scaleDesktopWindow = desktopWindow;
                scaleDensity = density;
            }

            float displayHeight = workspaceDisplay.height > 0 ? workspaceDisplay.height : Screen.currentResolution.height / density;
            // Scale monitor units back to GUI points if this editor view uses pixel desktop coordinates.
            if (workspaceDisplay.height > 0 && scaleWindow.height > 0 && desktopWindow.height > 0)
                displayHeight *= scaleWindow.height / desktopWindow.height;
            layoutScale = ResolveUiScale(autoUiScale, uiScale, displayHeight, scaleWindow.size);
        }

        private static Rect FindWorkspaceDisplay(Rect window, Rect previous, Func<Vector2, Rect> displayAt)
        {
            Rect best = default;
            float bestOverlap = 0f, previousOverlap = 0f;

            void Consider(Vector2 point)
            {
                Rect screen = displayAt(point);
                float width = Mathf.Max(0f, Mathf.Min(screen.xMax, window.xMax) - Mathf.Max(screen.xMin, window.xMin));
                float height = Mathf.Max(0f, Mathf.Min(screen.yMax, window.yMax) - Mathf.Max(screen.yMin, window.yMin));
                float overlap = width * height;
                if (screen == previous) previousOverlap = overlap;
                if (overlap <= bestOverlap) return;
                best = screen;
                bestOverlap = overlap;
            }

            // The previous screen wins within a small band around an even split.
            Consider(window.center);
            Consider(window.min + Vector2.one);
            Consider(new Vector2(window.xMax - 1f, window.yMin + 1f));
            Consider(new Vector2(window.xMin + 1f, window.yMax - 1f));
            Consider(window.max - Vector2.one);
            return previousOverlap > 0f && bestOverlap - previousOverlap <= window.width * window.height * .04f
                ? previous
                : best;
        }

        private static float ResolveUiScale(bool automatic, float manual, float displayHeight, Vector2 windowSize)
        {
            if (!automatic) return Mathf.Clamp(manual, MinUiScale, MaxUiScale);
            float preferred = displayHeight > 0f ? displayHeight / 1080f : 1f;
            float fit = Mathf.Min(windowSize.x / 760f, windowSize.y / 440f);
            float roundedPreferred = Mathf.Round(preferred * 20f) / 20f;
            float roundedFit = Mathf.Floor(fit * 20f) / 20f;
            return Mathf.Clamp(Mathf.Min(roundedPreferred, roundedFit), MinUiScale, MaxUiScale);
        }

        private void LoadUiScale()
        {
            autoUiScale = EditorPrefs.GetBool(StateKey + ".autoUiScale", true);
            uiScale = Mathf.Clamp(EditorPrefs.GetFloat(StateKey + ".uiScale", 1f), MinUiScale, MaxUiScale);
        }

        private void SetUiScaleMode(bool automatic)
        {
            autoUiScale = automatic;
            EditorPrefs.SetBool(StateKey + ".autoUiScale", automatic);
            Repaint();
        }

        private void SetUiScale(float value)
        {
            uiScale = Mathf.Clamp(value, MinUiScale, MaxUiScale);
            EditorPrefs.SetFloat(StateKey + ".uiScale", uiScale);
            SetUiScaleMode(false);
        }

        private void AddUiScaleMenu(GenericMenu menu)
        {
            menu.AddItem(new GUIContent("界面缩放/自动"), autoUiScale, () => SetUiScaleMode(true));
            menu.AddItem(new GUIContent("界面缩放/手动"), !autoUiScale, () => SetUiScaleMode(false));
            menu.AddItem(new GUIContent("界面缩放/70%"), !autoUiScale && Mathf.Approximately(uiScale, .7f), () => SetUiScale(.7f));
            for (float amount = .75f; amount <= MaxUiScale; amount += .25f)
            {
                float scale = amount;
                menu.AddItem(new GUIContent($"界面缩放/{scale:P0}"), !autoUiScale && Mathf.Approximately(uiScale, scale), () => SetUiScale(scale));
            }
        }
        private void DrawUiScale()
        {
            var label = new GUIContent($"{(autoUiScale ? "自动" : "手动")} {layoutScale:P0}", "界面缩放与双屏适配");
            Rect button = WorkbenchChrome.DropDownRect(label);
            if (WorkbenchChrome.DropDown(button, label))
                PopupWindow.Show(button, new ScalePopup(this));
        }

        private sealed class ScalePopup : PopupWindowContent
        {
            private readonly CombatWorkbench host;
            internal ScalePopup(CombatWorkbench host) { this.host = host; }
            public override Vector2 GetWindowSize() => new Vector2(238, 105);
            public override void OnGUI(Rect rect)
            {
                if (!host) return;
                using var panel = new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins);
                EditorGUILayout.LabelField("界面缩放", host.layoutScale.ToString("P0"), EditorStyles.boldLabel);
                bool automatic = WorkbenchChrome.Segments(host.autoUiScale ? 0 : 1, UiScaleModes, WorkbenchChrome.Tab) == 0;
                if (automatic != host.autoUiScale) host.SetUiScaleMode(automatic);
                using var manual = new EditorGUI.DisabledScope(host.autoUiScale);
                EditorGUI.BeginChangeCheck();
                float scale = WorkbenchChrome.Slider(host.uiScale, MinUiScale, MaxUiScale);
                if (EditorGUI.EndChangeCheck()) host.SetUiScale(scale);
                if (GUILayout.Button("恢复 100%", WorkbenchChrome.Button)) host.SetUiScale(1f);
            }
        }
    }
}
