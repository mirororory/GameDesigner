using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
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
                Check(w.AssetPreviewEnabled && !w.AssetPreviewVisible, "The preview waits for a selection or explicit opening");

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
                w.VerifyFloatDrag(w.FloatTitleGrip(Frame(FloatTool.AssetPreview)).center, new Vector2(71f, -62f));
                Rect moved = Frame(FloatTool.AssetPreview).Rect;
                Check(Vector2.Distance(moved.position, preview.Rect.position + new Vector2(71f, -62f)) < .05f,
                    "The preview can move independently");
                w.VerifyFloatClick(new Vector2(moved.xMax - 14f, moved.yMin + 13f));
                Check(!w.AssetPreviewEnabled && !w.AssetPreviewVisible && !w.AssetPreviewInFrame, "Closing the preview disables automatic reopening");
                w.floatLayout = null;
                Draw();
                w.ShowAssetPreview();
                Draw();
                Check(!w.AssetPreviewInFrame, "The closed preference survives layout reload");
                w.SetAssetPreviewVisible(true);
                Draw();
                Check(w.AssetPreviewEnabled && Frame(FloatTool.AssetPreview).Rect == moved, "Explicit reopening restores the moved position");
                w.VerifyFloatClick(new Vector2(moved.xMax - 37f, moved.yMin + 13f));
                w.ShowAssetPreview();
                Draw();
                Check(Frame(FloatTool.AssetPreview).Collapsed && !w.AssetPreviewInFrame && w.AssetPreviewEnabled,
                    "Selection changes leave a folded preview folded");
                w.SetAssetPreviewVisible(true);
                w.FloatState(FloatTool.Assets).Closed = true;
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
                Debug.Log("WORKBENCH ASSET PREVIEW PLACEMENT VERIFIED · layer and focus, centered and compact placement, drag, close, fold and reopen");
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
