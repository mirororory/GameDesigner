using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float MinUiScale = .7f, MaxUiScale = 2.5f;
        private float uiScale = 1f, layoutScale = 1f;
        private float WorkspaceWidth => position.width / layoutScale;
        private float WorkspaceHeight => position.height / layoutScale - IssuesHeight;
        #if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MonitorRect { public int Left, Top, Right, Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public MonitorRect Bounds, WorkArea; public int Flags; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern System.IntPtr GetActiveWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern System.IntPtr MonitorFromWindow(System.IntPtr window, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool GetMonitorInfo(System.IntPtr monitor, ref MonitorInfo info);
#endif
        private float RecommendedScale()
        {
            int screenHeight = Screen.currentResolution.height;
#if UNITY_EDITOR_WIN
            var monitor = MonitorFromWindow(GetActiveWindow(), 2);
            var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) screenHeight = info.Bounds.Bottom - info.Bounds.Top;
#endif
            float density = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float preferred = Mathf.Max(1f, screenHeight / (1080f * density));
            float fit = Mathf.Min(position.width / 760f, position.height / 440f);
            return Mathf.Clamp(Mathf.Round(Mathf.Min(preferred, fit) * 20f) / 20f, MinUiScale, MaxUiScale);
        }
        private void LoadUiScale() => uiScale = Mathf.Clamp(EditorPrefs.GetFloat(StateKey + ".uiScale", 1f), MinUiScale, MaxUiScale);
        private void SetUiScale(float value)
        {
            uiScale = Mathf.Clamp(value, MinUiScale, MaxUiScale);
            EditorPrefs.SetFloat(StateKey + ".uiScale", uiScale);
            Repaint();
        }
        private void DrawUiScale()
        {
            var label = new GUIContent($"{uiScale:P0}", "调整界面缩放");
            Rect button = WorkbenchChrome.DropDownRect(label);
            if (WorkbenchChrome.DropDown(button, label))
                PopupWindow.Show(button, new ScalePopup(this));
        }

        private sealed class ScalePopup : PopupWindowContent
        {
            private readonly CombatWorkbench host;
            internal ScalePopup(CombatWorkbench host) { this.host = host; }
            public override Vector2 GetWindowSize() => new Vector2(238, 88);
            public override void OnGUI(Rect rect)
            {
                if (!host) return;
                using var panel = new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins);
                EditorGUILayout.LabelField("界面缩放", host.uiScale.ToString("P0"), EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                float scale = WorkbenchChrome.Slider(host.uiScale, MinUiScale, MaxUiScale);
                if (EditorGUI.EndChangeCheck()) host.SetUiScale(scale);
                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button("一键推荐", WorkbenchChrome.Secondary)) host.SetUiScale(host.RecommendedScale());
                if (GUILayout.Button("恢复 100%", WorkbenchChrome.Button)) host.SetUiScale(1f);
            }
        }
    }
}
