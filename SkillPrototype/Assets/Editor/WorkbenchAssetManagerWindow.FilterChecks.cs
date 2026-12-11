using System;
using System.Linq;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssetManagerWindow
    {
        internal static void VerifyFilterPopup()
        {
            static void Require(bool condition, string description)
            {
                if (!condition) throw new InvalidOperationException(description);
            }

            var desktop = new Rect(-1536f, 52f, 1536f, 850f);
            var panel = new Rect(-1300f, 506f, 346f, 380f);
            var trigger = new Rect(-1250f, 536f, 64f, 22f);
            var details = new Rect(-1290f, 564f, 430f, 292f);
            Rect placed = PlaceAssetFilters(trigger, panel, desktop, details);
            Require(placed.yMax < trigger.yMin && !placed.Overlaps(details) &&
                desktop.Contains(placed.min) && desktop.Contains(placed.max), "A popup flips within a display at a negative desktop origin to leave details visible.");

            var tallDisplay = new Rect(0f, 0f, 1920f, 1080f);
            var shortBrowser = new Rect(24f, 470f, 346f, 195f);
            var shortBrowserButton = new Rect(75f, 504f, 64f, 22f);
            placed = PlaceAssetFilters(shortBrowserButton, shortBrowser, tallDisplay, default);
            Require(placed.yMin > shortBrowserButton.yMax && placed.height >= 425f && placed.yMax > shortBrowser.yMax,
                "A short browser still opens a full-height popup downward when both sides fit.");

            shortBrowser.y += 214f;
            shortBrowserButton.y += 214f;
            placed = PlaceAssetFilters(shortBrowserButton, shortBrowser, tallDisplay, default);
            Require(placed.yMax < shortBrowserButton.yMin && placed.height >= 425f,
                "The popup prefers the other side when only one side fits its full height.");

            var shortDisplay = new Rect(0f, 0f, 1200f, 610f);
            shortBrowser.y = 310f;
            shortBrowserButton.y = 331f;
            placed = PlaceAssetFilters(shortBrowserButton, shortBrowser, shortDisplay, default);
            Require(placed.yMax < shortBrowserButton.yMin && placed.height > 320f && placed.height < 425f,
                "When neither side fits, the popup opens on the side with more room.");
            var window = CreateInstance<WorkbenchAssetManagerWindow>();
            var narrow = new Rect(30f, 30f, 346f, 430f);
            window.standaloneVerification = true;
            try
            {
                window.position = narrow;
                window.ShowUtility();
                window.position = narrow;
                window.Navigate(Project);
                window.query = "type:声音";
                Render(window);
                var popup = Open();
                Require(popup.editorWindow.position.width <= window.position.width + 1f, "The popup fits the narrow asset browser.");
                Choose(popup, "类型/声音");
                Choose(popup, "状态/已入库");
                Choose(popup, "排序/按目录");
                window.Rebuild();
                Require(window.type == "声音" && window.state == 1 && window.sort == 1 && window.results.Length > 1 &&
                    window.results.All(item => item.Asset is AudioClip) && window.results.SequenceEqual(window.results.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase)),
                    "Chips apply immediately and preserve the other groups while the popup stays open.");
                popup.editorWindow.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition =
                    new Vector2(28f, popup.editorWindow.position.height * .65f), delta = new Vector2(0f, 5f) });
                Render(popup.editorWindow);
                Require(popup.ScrollPosition.y > 0f, "The wheel scrolls the options within the narrow popup.");

                Choose(popup, "目录/查找");
                foreach (char value in "combataudio") popup.editorWindow.SendEvent(Event.KeyboardEvent(value.ToString()));
                Render(popup.editorWindow);
                Choose(popup, "目录/Assets/Resources/CombatAudio");
                window.Rebuild();
                Require(window.directory == "Assets/Resources/CombatAudio" && window.results.Length > 0 &&
                    window.results.All(item => item.Path.StartsWith(window.directory + "/", StringComparison.OrdinalIgnoreCase)),
                    "Directory search leads to a directly applicable directory choice.");

                Choose(popup, "重置");
                Require(window.ActiveFilters == 0 && window.query == "type:声音", "Reset clears the filter choices and preserves search text.");
                popup.editorWindow.SendEvent(Event.KeyboardEvent("escape"));
                Require(window.assetFilters == null, "Escape dismisses the popup.");

                // Unity suppresses the same native popup anchor for 200 ms after dismissal.
                System.Threading.Thread.Sleep(225);

                window.position = new Rect(74f, 70f, 1050f, 680f);
                Render(window);
                popup = Open();
                Require(popup.editorWindow.position.width <= 355f, "A wide browser still opens a compact popup.");
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(window.position.width - 20f, window.position.height - 12f) });
                Require(window.assetFilters == null, "A pointer outside the popup dismisses it.");
                Debug.Log("WORKBENCH FILTER POPUP VERIFIED · narrow and wide, viewport and details, immediate grouped filters, scroll, search and dismissal");
            }
            finally { window.Close(); }

            AssetFilterPopup Open()
            {
                Click(window, window.filterTriggerForCheck.center);
                var current = window.assetFilters;
                Require(current?.editorWindow, "One click opens the anchored filters.");
                Render(current.editorWindow);
                return current;
            }

            static void Render(UnityEditor.EditorWindow view)
            {
                view.SendEvent(new Event { type = EventType.Layout });
                view.SendEvent(new Event { type = EventType.Repaint });
            }

            static void Click(UnityEditor.EditorWindow view, Vector2 point)
            {
                view.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
                view.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            }

            static void Choose(AssetFilterPopup popup, string key)
            {
                var view = popup.editorWindow;
                for (int attempt = 0; attempt < 16; attempt++)
                {
                    Render(view);
                    bool found = popup.ControlPoints.TryGetValue(key, out Vector2 point);
                    if (found && point.y >= (key == "重置" ? 0f : 34f) && point.y < view.position.height)
                    {
                        Click(view, point);
                        Require(view, "The popup remains open when an option is clicked.");
                        Render(view);
                        return;
                    }
                    float direction = found && point.y < 34f ? -1f : 1f;
                    view.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = new Vector2(25f, view.position.height * .65f),
                        delta = new Vector2(0f, direction * 4f) });
                }
                throw new InvalidOperationException($"The filter {key} could not be reached by scrolling.");
            }
        }
    }
}
