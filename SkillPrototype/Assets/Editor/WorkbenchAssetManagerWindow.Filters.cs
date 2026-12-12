using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssetManagerWindow
    {
        private AssetFilterPopup assetFilters;
        private Rect filterTriggerForCheck;

        private int ActiveFilters => (string.IsNullOrEmpty(type) ? 0 : 1) + (state == 0 ? 0 : 1) +
            (sort == 0 ? 0 : 1) + (string.IsNullOrEmpty(directory) ? 0 : 1);

        private void DrawFilterButton()
        {
            int active = ActiveFilters;
            var content = new GUIContent(active == 0 ? "筛选" : $"筛选 {active}", "类型、状态、排序和目录");
            var style = active == 0 ? WorkbenchChrome.Button : WorkbenchChrome.Secondary;
            Rect button = GUILayoutUtility.GetRect(content, style);
            if (standaloneVerification && Event.current.type == EventType.Repaint) filterTriggerForCheck = button;
            if (!GUI.Button(button, content, style)) return;
            if (assetFilters?.editorWindow) CloseAssetFilters();
            else ShowAssetFilters(button);
        }

        private void ShowAssetFilters(Rect trigger)
        {
            Rect anchor = WorkbenchChrome.ScreenBounds(trigger);
            Rect panel = WorkbenchChrome.ScreenBounds(new Rect(Vector2.zero, assetBrowserSize));
            Rect display = InternalEditorUtility.GetBoundsOfDesktopAtPoint(anchor.center);
            Rect details = host ? host.AssetPreviewScreenBounds : default;
            Rect placement = PlaceAssetFilters(anchor, panel, display, details);
            var popup = new AssetFilterPopup(this, placement.size);
            PopupWindow.Show(GUIUtility.ScreenToGUIRect(new Rect(placement.position, Vector2.zero)), popup);
        }

        internal void CloseAssetFilters()
        {
            if (assetFilters?.editorWindow) assetFilters.editorWindow.Close();
            assetFilters = null;
        }

        private static Rect PlaceAssetFilters(Rect trigger, Rect panel, Rect display, Rect details)
        {
            const float border = 4f, minimumRoom = 124f, maxHeight = 425f;
            if (display.width < 1f || display.height < 1f) display = panel;
            float width = Mathf.Max(1f, Mathf.Min(354f, panel.width - 2f * border, display.width - 2f * border));
            float x = Mathf.Clamp(trigger.xMin, panel.xMin + border, Mathf.Max(panel.xMin + border, panel.xMax - width - border));
            x = Mathf.Clamp(x, display.xMin + border, display.xMax - width - border);
            float belowStart = trigger.yMax + border, aboveEnd = trigger.yMin - border;
            float below = Mathf.Max(0f, display.yMax - border - belowStart);
            float above = Mathf.Max(0f, aboveEnd - display.yMin - border);

            if (details.width > 0f && x < details.xMax && x + width > details.xMin)
            {
                float clearBelow = details.yMax > belowStart ? Mathf.Min(below, Mathf.Max(0f, details.yMin - border - belowStart)) : below;
                float clearAbove = details.yMin < aboveEnd ? Mathf.Min(above, Mathf.Max(0f, aboveEnd - details.yMax - border)) : above;
                if (Mathf.Max(clearBelow, clearAbove) >= minimumRoom)
                {
                    below = clearBelow;
                    above = clearAbove;
                }
            }

            bool openBelow = below >= maxHeight || above < maxHeight && below >= above;
            float height = Mathf.Max(1f, Mathf.Min(maxHeight, openBelow ? below : above));
            float y = Mathf.Clamp(openBelow ? belowStart : aboveEnd - height, display.yMin + border, display.yMax - height - border);
            return new Rect(x, y, width, height);
        }

        private sealed class AssetFilterPopup : PopupWindowContent
        {
            private const float Inset = 8f, Header = 34f, GroupLabel = 21f, Chip = 24f, Gap = 3f, DirectoryPitch = 24f;
            private readonly WorkbenchAssetManagerWindow owner;
            private readonly Vector2 size;
            private readonly string[] typeLabels, allDirectories;
            private string[] visibleDirectories;
            private string directoryQuery = "";
            private Vector2 scroll;
            internal readonly Dictionary<string, Vector2> ControlPoints = new Dictionary<string, Vector2>();
            internal Vector2 ScrollPosition => scroll;
            private Vector2 popupOrigin;

            public AssetFilterPopup(WorkbenchAssetManagerWindow owner, Vector2 size)
            {
                this.owner = owner;
                this.size = size;
                typeLabels = new[] { "全部类型" }.Concat(owner.types).ToArray();
                allDirectories = owner.FilterDirectories();
                visibleDirectories = allDirectories;
            }

            public override Vector2 GetWindowSize() => size;
            public override void OnOpen() => owner.assetFilters = this;

            public override void OnClose()
            {
                if (!owner || owner.assetFilters != this) return;
                owner.assetFilters = null;
                owner.Repaint();
            }

            public override void OnGUI(Rect rect)
            {
                var input = Event.current;
                if (!owner || input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
                {
                    if (input.type == EventType.KeyDown) input.Use();
                    editorWindow.Close();
                    return;
                }
                if (owner.standaloneVerification && input.type == EventType.Repaint)
                {
                    popupOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                    ControlPoints.Clear();
                }

                WorkbenchChrome.Paint(rect, WorkbenchChrome.MenuSurface);
                var header = new Rect(rect.x, rect.y, rect.width, Header);
                WorkbenchChrome.Paint(new Rect(header.x + Inset, header.yMax - 1f, header.width - 2f * Inset, 1f), WorkbenchChrome.Divider);
                GUI.Label(new Rect(Inset, 0f, rect.width - 68f, Header), "资产筛选", EditorStyles.boldLabel);
                var reset = new Rect(rect.width - 58f, 5f, 49f, 23f);
                RecordControl("重置", reset);
                using (new EditorGUI.DisabledScope(owner.ActiveFilters == 0))
                    if (GUI.Button(reset, "重置", WorkbenchChrome.Button))
                    {
                        owner.type = owner.directory = "";
                        owner.state = owner.sort = 0;
                        owner.ApplyFilters();
                    }

                Rect viewport = new Rect(rect.x + 1f, header.yMax, rect.width - 2f, Mathf.Max(1f, rect.height - Header - 3f));
                float width = Mathf.Max(1f, viewport.width - 17f);
                float usable = Mathf.Max(1f, width - 2f * Inset);
                int columns = Mathf.Clamp(Mathf.FloorToInt((usable + Gap) / 90f), 1, 3);
                float height = Inset + GroupHeight(typeLabels.Length, columns) + GroupHeight(States.Length, columns) +
                    GroupHeight(Sorts.Length, columns) + GroupLabel + 26f + Mathf.Max(2, visibleDirectories.Length + 1) * DirectoryPitch + Inset;
                scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, width, height));
                try
                {
                    float y = Inset;
                    y = DrawGroup("类型", typeLabels, Mathf.Max(0, Array.IndexOf(typeLabels, owner.type)), columns, usable, y,
                        option => owner.type = option == 0 ? "" : typeLabels[option]);
                    y = DrawGroup("状态", States, owner.state, columns, usable, y, option => owner.state = option);
                    y = DrawGroup("排序", Sorts, owner.sort, columns, usable, y, option => owner.sort = option);
                    DrawDirectoryList(usable, y, viewport.height);
                }
                finally { GUI.EndScrollView(); }
            }

            private static float GroupHeight(int count, int columns) => GroupLabel + ((count + columns - 1) / columns) * (Chip + Gap) + 5f;

            private float DrawGroup(string title, string[] labels, int selected, int columns, float width, float y, Action<int> choose)
            {
                GUI.Label(new Rect(Inset, y, width, GroupLabel), title, EditorStyles.miniBoldLabel);
                float chipWidth = (width - (columns - 1) * Gap) / columns;
                for (int i = 0; i < labels.Length; i++)
                {
                    var chip = new Rect(Inset + (i % columns) * (chipWidth + Gap), y + GroupLabel + (i / columns) * (Chip + Gap), chipWidth, Chip);
                    RecordControl(title + "/" + labels[i], chip);
                    bool active = i == selected;
                    if (GUI.Toggle(chip, active, new GUIContent(labels[i], labels[i]), WorkbenchChrome.Toggle) && !active)
                    {
                        choose(i);
                        owner.ApplyFilters();
                    }
                }
                return y + GroupHeight(labels.Length, columns);
            }

            private void DrawDirectoryList(float width, float y, float viewportHeight)
            {
                GUI.Label(new Rect(Inset, y, width, GroupLabel), "目录", EditorStyles.miniBoldLabel);
                var search = new Rect(Inset, y + GroupLabel, width, 22f);
                RecordControl("目录/查找", search);
                const string searchControl = "asset-filter-directory";
                GUI.SetNextControlName(searchControl);
                string query = EditorGUI.TextField(search, directoryQuery, WorkbenchChrome.Field);
                if (query.Length == 0 && GUI.GetNameOfFocusedControl() != searchControl)
                    GUI.Label(new Rect(search.x + 6f, search.y, search.width - 12f, search.height), "查找目录", WorkbenchChrome.Hint);
                if (query != directoryQuery)
                {
                    directoryQuery = query;
                    visibleDirectories = query.Length == 0 ? allDirectories : allDirectories.Where(path =>
                        path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                }
                y += GroupLabel + 26f;
                int first = Mathf.Max(0, Mathf.FloorToInt((scroll.y - y) / DirectoryPitch));
                int end = Mathf.Min(visibleDirectories.Length + 1, Mathf.CeilToInt((scroll.y + viewportHeight - y) / DirectoryPitch));
                for (int i = first; i < end; i++)
                {
                    string path = i == 0 ? "" : visibleDirectories[i - 1];
                    int parent = path.LastIndexOf('/');
                    string label = i == 0 ? "全部目录" : parent < 0 ? path : path.Substring(parent + 1) + "  ·  " + path.Substring(0, parent);
                    var option = new Rect(Inset, y + i * DirectoryPitch, width, DirectoryPitch - 2f);
                    RecordControl("目录/" + path, option);
                    bool selected = path == owner.directory;
                    if (GUI.Toggle(option, selected, new GUIContent(label, i == 0 ? label : path + "（包含子目录）"), WorkbenchChrome.Row) && !selected)
                    {
                        owner.directory = path;
                        owner.ApplyFilters();
                    }
                }
                if (visibleDirectories.Length == 0 && first <= 1)
                    GUI.Label(new Rect(Inset, y + DirectoryPitch, width, DirectoryPitch), "没有匹配的目录", WorkbenchChrome.Hint);
            }

            private void RecordControl(string key, Rect rect)
            {
                if (owner.standaloneVerification && Event.current.type == EventType.Repaint)
                    ControlPoints[key] = GUIUtility.GUIToScreenPoint(rect.center) - popupOrigin;
            }
        }
    }
}
