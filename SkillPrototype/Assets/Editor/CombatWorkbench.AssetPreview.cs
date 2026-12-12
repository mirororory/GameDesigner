using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private Rect assetPreviewScreenBounds;
        internal Rect AssetPreviewScreenBounds => AssetPreviewInFrame ? assetPreviewScreenBounds : default;
        private int drawnAssetPreviewTab = -1;
        private bool finishAssetPreviewPress;

        internal bool AssetPreviewVisible
        {
            get
            {
                var preview = FloatState(FloatTool.AssetPreview);
                var group = GroupOf(FloatTool.AssetPreview);
                return group.Active == FloatTool.AssetPreview && !preview.Closed && !FloatState(group.Anchor).Collapsed && !(focusWorkspace && page == 0);
            }
        }

        private bool AssetPreviewInFrame => floatFrames.Exists(frame => frame.Tool == FloatTool.AssetPreview && !frame.Collapsed);

        internal void ShowAssetPreview(bool library = false)
        {
            assetPanelTab = library ? 1 : 0;
            var group = GroupOf(FloatTool.AssetPreview);
            var placement = FloatState(FloatTool.AssetPreview);
            if (AssetPreviewVisible && !AssetPreviewNeedsRaising()) return;
            if (floatPressed && IsBrowser(floatPressedTool) && GroupOf(floatPressedTool) == group) return;
            ActivatePanel(group, FloatTool.AssetPreview);
            FloatState(group.Anchor).Collapsed = false;
            placement.Closed = placement.Collapsed = false;
            placement.OpenAcrossModes = true;
            finishAssetPreviewPress = floatPressed && IsBrowser(floatPressedTool);
            RaiseAssetPreview();
            SaveFloatLayout();
            Repaint();
        }

        private bool AssetPreviewNeedsRaising()
        {
            int previewIndex = floatFrames.FindIndex(frame => frame.Tool == FloatTool.AssetPreview);
            if (previewIndex < 0) return true;
            var rect = floatFrames[previewIndex].Rect;
            for (int i = 0; i < floatFrames.Count; i++)
            {
                if (i == previewIndex) continue;
                var other = floatFrames[i];
                // On mouse-up the browser itself will be raised after drawing its content.
                bool willCover = i > previewIndex || floatPressed && IsBrowser(floatPressedTool) && IsBrowser(other.Tool);
                if (willCover && other.Rect.Overlaps(rect)) return true;
            }
            return false;
        }

        private bool RaiseAssetPreview()
        {
            var order = floatOrder;
            var anchor = GroupOf(FloatTool.AssetPreview).Anchor;
            if (order.Count > 0 && order[order.Count - 1] == anchor) return false;
            order.Remove(anchor);
            order.Add(anchor);
            return true;
        }

        private bool CompleteAssetPreviewPress()
        {
            if (!finishAssetPreviewPress) return false;
            finishAssetPreviewPress = false;
            return AssetPreviewVisible && RaiseAssetPreview();
        }

        internal void SetAssetPreviewVisible(bool visible)
        {
            if (visible)
            {
                OpenFloatingTool(FloatTool.AssetPreview);
                return;
            }
            ClosePanel(GroupOf(FloatTool.AssetPreview), FloatTool.AssetPreview);
        }

        private Rect DefaultAssetPreviewRect(FloatPlacement placement, bool compact)
        {
            float width = Mathf.Clamp(floatBounds.width * .36f, 285f, 378f);
            float height = Mathf.Clamp(floatBounds.height * .42f, 185f, 302f);
            var rect = FitFloatingRect(new Rect(Vector2.zero, new Vector2(width, height)), floatBounds, placement.Collapsed);
            rect.center = floatBounds.center;
            if (!compact) return rect;

            var browser = floatFrames.Find(frame => frame.Tool == FloatTool.Assets);
            if (browser.Tool != FloatTool.Assets || !rect.Overlaps(browser.Rect)) return rect;

            Rect above = floatBounds, below = floatBounds;
            above.yMax = Mathf.Clamp(browser.Rect.yMin - FloatMargin, floatBounds.yMin, floatBounds.yMax);
            below.yMin = Mathf.Clamp(browser.Rect.yMax + FloatMargin, floatBounds.yMin, floatBounds.yMax);
            Rect freeArea = above.height >= below.height ? above : below;
            if (freeArea.height >= (placement.Collapsed ? FloatHeader : 125f))
            {
                rect.height = Mathf.Min(rect.height, freeArea.height);
                rect.center = freeArea.center;
            }
            return rect;
        }

        private void DrawAssetPreviewContent()
        {
            if ((Event.current.type == EventType.Layout || drawnAssetPreviewTab < 0) && drawnAssetPreviewTab != assetPanelTab)
            {
                if (drawnAssetPreviewTab == 0 && assetManager) assetManager.SuspendPreview();
                if (drawnAssetPreviewTab == 1) StopActionLibraryPreview();
                drawnAssetPreviewTab = assetPanelTab;
            }
            if (drawnAssetPreviewTab == 1) DrawActionLibraryPreview();
            else GetAssetManager().DrawAssetPreviewPanel(floatingBodySize);
        }

        private void SuspendAssetPreviewContent()
        {
            if (assetManager) assetManager.SuspendPreview();
            StopActionLibraryPreview();
            drawnAssetPreviewTab = -1;
        }
    }
}
