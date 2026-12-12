using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private Vector2 previousEntryProbe, nextEntryProbe, nextActionProbe, trackGripProbe;

        public static void VerifyTimelineNavigation()
        {
            var w = CreateInstance<CombatWorkbench>();
            string key = w.FloatingLayoutKey;
            bool hadLayout = EditorPrefs.HasKey(key);
            string previous = EditorPrefs.GetString(key);
            void Paint() { w.PaintForCheck(); w.PaintForCheck(); }
            try
            {
                w.ShowUtility();
                w.position = new Rect(30, 30, 1240, 760);
                w.autoUiScale = false;
                w.uiScale = 1f;
                w.recoveryChecked = true;
                w.recovery = null;
                w.floatLayout = new FloatLayout();
                w.page = w.action = 0;
                w.EnsureDraft();
                w.baseline = w.jointInspection = w.loopSelection = false;
                w.hiddenRows.Clear();
                w.foldedTracks = 0;
                w.presentation.VisualActions.Clear();
                var score = w.EditableScore();
                score.Poses = Enumerable.Range(0, 28).Select(i => new ActionPoseKey
                    { Id = "dense-" + i, Time = (i == 12 ? 11 : i) / 60f }).ToArray();
                var range = new ActionEffectWindow { Start = .08f, End = .20f };
                score.Trails = new[] { range };
                var visuals = w.EnsureVisuals();
                for (int i = 0; i < 18; i++)
                {
                    var layer = MakeBuiltinEffect(i % 4, i, i + 7, false);
                    layer.Name += " " + (i + 1).ToString("00");
                    layer.Windows.Add(new FrameSpan { First = i + 8, End = i + 12 });
                    visuals.Objects.Add(layer);
                }
                w.OpenFloatingTool(FloatTool.Timeline);
                Paint();
                w.StoreGroupRect(w.GroupOf(FloatTool.Timeline), new Rect(32, 295, 1160, 370), false);
                w.FocusTrack(1);
                w.viewStart = 0;
                w.viewLength = .14f;
                Paint();
                int first = w.trackEntries.FindIndex(e => e.Id == "dense-11");
                Check(first >= 0, "Pose appears in the indexed timeline");
                w.LocateEntry(w.trackEntries[first]);
                Paint();
                w.VerifyFloatClick(w.nextEntryProbe);
                Check(w.entryIndex == first + 1 && w.selectedMark.Id == "dense-12", "Coincident events remain individually selectable");
                Check(w.seconds >= w.viewStart && w.seconds <= w.viewStart + w.viewLength, "Entry navigation reveals the chosen frame");
                w.VerifyFloatClick(w.previousEntryProbe);
                Check(w.entryIndex == first, "Previous returns to the other event on the same frame");
                w.FocusTrack(6);
                Paint();
                Check(w.trackEntries.Count == 1 && w.trackEntries[0].EndId == range.Id + ".end", "A range counts once");
                w.StepEntry(1);
                Paint();
                Check(w.selectedItems.SetEquals(new[] { range.Id + ".start", range.Id + ".end" }), "Navigation selects the entire range");
                w.FocusTrack(Rows.Length);
                Paint();
                float groupY = w.timelineRect.y + TimelineRulerHeight + (w.groupPositions[3] + .5f) * w.TrackHeight - w.verticalScroll.y;
                w.VerifyFloatClick(new Vector2(w.timelineRect.x + 8, groupY));
                Check(w.GroupFolded(3), "Clicking the effects disclosure folds every effect layer");
                int folded = w.scrollTrackCount;
                w.FocusTrack(Rows.Length + 17);
                Paint();
                Check(w.scrollTrackCount == folded + 17 && !w.GroupFolded(3), "Jumping expands the requested effect group");
                w.StepEntry(-1);
                Paint();
                Check(w.entryIndex == 1 && w.trackEntries.Count == 2 && w.selectedSpan == w.effectTracks.Last().Windows[1],
                    "The last effect window is selected by identity");
                foreach (int density in new[] { 0, 1, 2 })
                {
                    w.SetTrackDensity(density);
                    Paint();
                    Check(w.verticalScroll.y / w.TrackHeight + w.visibleTrackCount == w.scrollTrackCount,
                        "The final layer stays visible at every density");
                }
                var ruler = w.rulerProbe;
                w.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = w.timelineRect.center, delta = Vector2.down * 3 });
                Paint();
                Check(w.rulerProbe == ruler && w.verticalScroll.y / w.TrackHeight + w.visibleTrackCount < w.scrollTrackCount,
                    "Scrolling changes tracks without moving the ruler");
                var grip = w.trackGripProbe;
                var top = new Vector2(grip.x, w.timelineRect.y + TimelineRulerHeight);
                w.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = grip });
                w.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = top, delta = top - grip });
                w.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = top });
                Paint();
                Check(w.verticalScroll.y == 0 && w.rulerProbe == ruler, "Dragging the thumb reaches the first row");
                w.uiScale = 1.5f;
                w.StoreGroupRect(w.GroupOf(FloatTool.Timeline), new Rect(40, 150, 338, 242), false);
                w.FocusTrack(1);
                Paint();
                w.LocateEntry(w.trackEntries[first]);
                Paint();
                w.VerifyFloatClick(w.nextEntryProbe / w.layoutScale);
                Check(w.selectedMark.Id == "dense-12", "Compact event controls are accessible at 150%");
                w.uiScale = 1;
                w.StoreGroupRect(w.GroupOf(FloatTool.Timeline), new Rect(32, 295, 1160, 370), false);
                Paint();
                w.VerifyFloatClick(w.nextActionProbe);
                Check(w.action == 1 && !w.resourceAction, "Action navigation follows the action browser order");
                Debug.Log("WORKBENCH TIMELINE NAVIGATION VERIFIED");
            }
            finally
            {
                w.recovery = new RecoveryData();
                if (w.draft && w.presentation) w.Reload();
                w.Close();
                if (hadLayout) EditorPrefs.SetString(key, previous);
                else EditorPrefs.DeleteKey(key);
            }
        }
    }
}
