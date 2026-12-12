using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private bool captureAssetPreviewRow, captureAssetDetailsToggle;
        private Vector2? assetPreviewRowScreen, assetPreviewRowLocal;

        internal void CaptureAssetPreviewRowForCheck(Rect row, bool details = false)
        {
            if (captureAssetPreviewRow && details == captureAssetDetailsToggle &&
                Event.current.type == EventType.Repaint && !assetPreviewRowScreen.HasValue)
                assetPreviewRowScreen = GUIUtility.GUIToScreenPoint(row.center);
        }

        private void FinishAssetPreviewRowCaptureForCheck()
        {
            if (!captureAssetPreviewRow || Event.current.type != EventType.Repaint) return;
            assetPreviewRowLocal = assetPreviewRowScreen.HasValue ? GUIUtility.ScreenToGUIPoint(assetPreviewRowScreen.Value) : (Vector2?)null;
            assetPreviewRowScreen = null;
        }

        public static void VerifyAssetPreviewPlacement()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string storedLayout = EditorPrefs.GetString(key);
            void Draw() { w.PaintForCheck(); w.PaintForCheck(); }
            FloatFrame Frame(FloatTool tool)
            {
                int index = w.floatFrames.FindIndex(frame => frame.Tool == tool);
                Check(index >= 0, $"{tool} has a visible frame");
                return w.floatFrames[index];
            }
            void ClickAsset(int count = 1)
            {
                w.captureAssetPreviewRow = true;
                Draw();
                w.captureAssetPreviewRow = false;
                Check(w.assetPreviewRowLocal.HasValue && IsBrowser(w.HitFloatingTool(w.assetPreviewRowLocal.Value)),
                    "The asset fixture has a clickable row in the browser");
                var point = w.assetPreviewRowLocal.Value * w.layoutScale;
                w.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = count, mousePosition = point });
                w.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = count, mousePosition = point });
                Draw();
            }
            void ClosePreview()
            {
                var current = Frame(FloatTool.AssetPreview);
                w.VerifyFloatClick(TabStrip.Close(new TabStrip(current).Cell(0)).center);
                Check(!w.AssetPreviewVisible && !w.AssetPreviewInFrame, "Closing hides the preview immediately");
            }

            try
            {
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.ShowUtility();
                w.position = new Rect(40f, 40f, 1180f, 780f);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.page = 0;
                w.assetPanelTab = 0;
                w.recoveryChecked = true;
                w.recovery = null;
                w.floatLayout = new FloatLayout();
                Draw();
                Check(!w.AssetPreviewVisible, "The preview waits for a selection or explicit opening");

                w.OpenFloatingTool(FloatTool.Assets);
                w.OpenFloatingTool(FloatTool.Scene);
                Draw();
                w.ShowAssetPreview();
                Draw();
                FloatFrame preview = Frame(FloatTool.AssetPreview);
                Check(Vector2.Distance(preview.Rect.center, w.floatBounds.center) < .05f && preview.Rect.width <= 378f && preview.Rect.height <= 302f,
                    "The preview first opens small and centered on a wide workspace");
                Check(w.HitFloatingTool(preview.Rect.center) == FloatTool.AssetPreview && w.floatFocus == FloatTool.Scene,
                    "The first automatic preview is visible over the active scene and keeps its keyboard focus");

                w.OpenFloatingTool(FloatTool.Assets);
                Draw();
                w.ShowAssetPreview();
                Draw();
                Check(w.floatOrder[w.floatOrder.Count - 1] == FloatTool.Assets && Frame(FloatTool.AssetPreview).Rect == preview.Rect,
                    "Changing the selected asset keeps the preview layer and position");

                w.SetAssetPreviewVisible(true);
                Draw();
                w.VerifyFloatDrag(w.FloatTitleGrip(Frame(FloatTool.AssetPreview)).center, new Vector2(71f, -96f));
                Rect moved = Frame(FloatTool.AssetPreview).Rect;
                Check(Vector2.Distance(moved.position, preview.Rect.position + new Vector2(71f, -96f)) < .05f,
                    $"The preview can move independently {preview.Rect} to {moved}, group {w.GroupOf(FloatTool.AssetPreview).Anchor}");
                w.GetAssetManager().FilterBrowserForPreviewCheck("BehaviorTree");
                ClickAsset();
                w.OpenFloatingTool(FloatTool.View);
                Draw();
                Check(Frame(FloatTool.View).Rect.Overlaps(moved), "A second floating tool covers the open asset preview");
                ClickAsset();
                Check(w.floatOrder[w.floatOrder.Count - 1] == FloatTool.AssetPreview && Frame(FloatTool.AssetPreview).Rect == moved,
                    "Selecting an asset reveals the obscured preview without moving it");
                ClosePreview();
                ClickAsset();
                Check(w.AssetPreviewInFrame && Frame(FloatTool.AssetPreview).Rect == moved,
                    "Clicking the same project asset reopens the closed preview at the moved position");
                ClosePreview();
                EditorPrefs.SetString(key, EditorPrefs.GetString(key).TrimEnd('}') + ",\"SuppressAssetPreview\":true}");
                w.floatLayout = null;
                Draw();
                Check(!w.AssetPreviewInFrame, "A previously closed preview stays closed until the next explicit input");
                ClickAsset(2);
                Check(w.AssetPreviewInFrame && Frame(FloatTool.AssetPreview).Rect == moved && w.page == 0,
                    "Double-clicking the same asset ignores obsolete suppression in the saved layout and does not leave the current page");
                w.VerifyFloatClick(HeaderButton(moved, 2).center);
                Check(Frame(FloatTool.AssetPreview).Collapsed && !w.AssetPreviewInFrame, "Folding hides preview content");
                ClickAsset();
                Check(w.AssetPreviewInFrame && Frame(FloatTool.AssetPreview).Rect == moved,
                    "Clicking the current asset expands the folded preview again");

                var browserPlacement = w.FloatState(FloatTool.Assets);
                int browserIndex = w.floatLayout.Placements.IndexOf(browserPlacement);
                var previousBrowser = JsonUtility.FromJson<FloatPlacement>(JsonUtility.ToJson(browserPlacement));
                browserPlacement.Positioned = browserPlacement.UsesWorkspaceBounds = true;
                browserPlacement.Right = browserPlacement.Bottom = false;
                browserPlacement.Size = new Vector2(280f, 230f);
                browserPlacement.Offset = new Vector2(moved.xMax - 95f, moved.yMin + 110f) - w.floatWorkspaceBounds.min;
                w.BringForward(FloatTool.Assets);
                Draw();
                var overlap = new Vector2(moved.xMax - 35f, moved.yMin + 150f);
                Check(w.HitFloatingTool(overlap) == FloatTool.Assets, "The fixture browser covers the lower part of the preview");
                w.captureAssetDetailsToggle = w.captureAssetPreviewRow = true;
                Draw();
                w.captureAssetDetailsToggle = w.captureAssetPreviewRow = false;
                Check(w.assetPreviewRowLocal.HasValue && w.HitFloatingTool(w.assetPreviewRowLocal.Value) == FloatTool.AssetPreview,
                    "The fixed details toggle stays clickable above the overlap");
                w.VerifyFloatClick(w.assetPreviewRowLocal.Value);
                Check(w.GetAssetManager().DetailsExpandedForCheck && w.HitFloatingTool(overlap) == FloatTool.AssetPreview,
                    $"Opening details exposes their panel (expanded={w.GetAssetManager().DetailsExpandedForCheck}, front={w.HitFloatingTool(overlap)}, focus={w.floatFocus})");
                w.floatLayout.Placements[browserIndex] = previousBrowser;
                Draw();

                w.OpenActionAssets();
                w.libraryType = 0;
                w.assetQuery = "BehaviorTree";
                w.compatibleOnly = false;
                w.lastLibraryFilter = null;
                w.libraryScroll = Vector2.zero;
                ClosePreview();
                ClickAsset();
                var graph = w.librarySelection;
                Check(graph is WorkbenchGraph && w.AssetPreviewInFrame, "Clicking a graph in action assets opens preview");
                ClosePreview();
                ClickAsset(2);
                Check(w.librarySelection == graph && w.page == 0 && w.AssetPreviewInFrame,
                    "Double-clicking the same action asset reopens its preview and keeps the current page");
                w.assetQuery = EffectNames[0];
                w.libraryType = 5;
                w.lastLibraryFilter = null;
                w.libraryScroll = Vector2.zero;
                ClosePreview();
                ClickAsset();
                Check(w.libraryEffect == 0 && w.AssetPreviewInFrame, "Clicking a built-in effect opens preview");
                ClosePreview();
                ClickAsset(2);
                Check(w.libraryEffect == 0 && w.AssetPreviewInFrame, "Double-clicking the same built-in effect reopens preview");

                w.ClosePanel(w.GroupOf(FloatTool.Library), FloatTool.Library);
                Draw();
                Check(w.AssetPreviewInFrame, "Closing the asset browser leaves its separate preview available");

                w.RestoreFloatLayout();
                w.position = new Rect(40f, 40f, 610f, 505f);
                w.OpenFloatingTool(FloatTool.Assets);
                Draw();
                w.ShowAssetPreview();
                Draw();
                Rect assets = Frame(FloatTool.Assets).Rect;
                Check(!assets.Overlaps(Frame(FloatTool.AssetPreview).Rect) && w.HitFloatingTool(assets.center) == FloatTool.Assets,
                    "A compact layout keeps the asset list visible and clickable after auto preview");
                Debug.Log("WORKBENCH ASSET PREVIEW PLACEMENT VERIFIED · independent drag, compact layout, click and double-click reopen for project assets, action assets and built-in effects");
            }
            finally
            {
                w.recovery = new RecoveryData();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, storedLayout);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
