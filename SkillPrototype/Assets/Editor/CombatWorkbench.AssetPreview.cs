using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private int drawnAssetPreviewTab = -1;

        internal bool AssetPreviewEnabled => !ReadFloatLayout().SuppressAssetPreview;

        internal bool AssetPreviewVisible
        {
            get
            {
                var preview = FloatState(FloatTool.AssetPreview);
                return !preview.Closed && !preview.Collapsed && !(focusWorkspace && page == 0);
            }
        }

        private bool AssetPreviewInFrame => floatFrames.Exists(frame => frame.Tool == FloatTool.AssetPreview && !frame.Collapsed);

        internal void ShowAssetPreview()
        {
            if (!AssetPreviewEnabled) return;
            var placement = FloatState(FloatTool.AssetPreview);
            if (!placement.Closed) return;
            placement.Closed = false;
            placement.OpenAcrossModes = true;
            floatOrder.Remove(FloatTool.AssetPreview);
            floatOrder.Add(FloatTool.AssetPreview);
            SaveFloatLayout();
            Repaint();
        }

        internal void SetAssetPreviewVisible(bool visible)
        {
            ReadFloatLayout().SuppressAssetPreview = !visible;
            if (visible)
            {
                OpenFloatingTool(FloatTool.AssetPreview);
                return;
            }
            FloatState(FloatTool.AssetPreview).Closed = true;
            SuspendAssetPreviewContent();
            SaveFloatLayout();
            Repaint();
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
