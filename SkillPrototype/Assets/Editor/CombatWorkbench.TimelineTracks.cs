using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private static readonly int[] CoreTrackOrder = { 0, 1, 2, 3, 4, 7, 5, 6 };
        private static readonly string[] TrackGroups = { "动作", "战斗", "声音与特效", "特效层" };
        private static readonly string[] DensityNames = { "紧凑", "标准", "宽松" };
        [SerializeField] private int trackDensity = 1;
        private int foldedTracks, pendingTrackReveal = -1, visibleTrackCount, scrollTrackCount;
        private readonly int[] groupPositions = new int[4];
        private float scrollGripOffset;
        private float TrackHeight => trackDensity == 0 ? 20f : trackDensity == 2 ? 34f : TimelineRowHeight;
        private static int TrackGroup(int track) => track < 2 ? 0 : track == 5 || track == 6 ? 2 : track < Rows.Length ? 1 : 3;
        private bool GroupFolded(int group) => (foldedTracks & (1 << group)) != 0;
        private void ExpandTrack(int track)
        {
            hiddenRows.Remove(track);
            foldedTracks &= ~(1 << TrackGroup(track));
        }

        private void LayoutTracks(float height)
        {
            Array.Fill(rowPositions, -1);
            Array.Fill(groupPositions, -1);
            scrollTrackCount = 0;
            int capacity = Mathf.Max(1, Mathf.FloorToInt(height / TrackHeight));
            if (capacity != visibleTrackCount && pendingTrackReveal < 0 && activeTrack >= 0 &&
                (visibleTrackCount > 0 || hasSelected || selectedObjectId != null || capacity <= 1) &&
                !GroupFolded(TrackGroup(activeTrack)) && !hiddenRows.Contains(activeTrack))
                pendingTrackReveal = activeTrack;
            visibleTrackCount = capacity;
            foreach (int track in trackOrder)
            {
                if (track < 0 || hiddenRows.Contains(track)) continue;
                int group = TrackGroup(track);
                if (groupPositions[group] < 0)
                {
                    groupPositions[group] = scrollTrackCount;
                    if (GroupFolded(group)) scrollTrackCount++;
                }
                if (GroupFolded(group)) continue;
                if (track < Rows.Length) rowPositions[track] = scrollTrackCount;
                scrollTrackCount++;
            }
            int first = Mathf.RoundToInt(verticalScroll.y / TrackHeight);
            if (pendingTrackReveal >= 0)
            {
                int target = pendingTrackReveal < Rows.Length ? rowPositions[pendingTrackReveal]
                    : groupPositions[3] + pendingTrackReveal - Rows.Length;
                if (target >= 0) first = Mathf.Clamp(first, target - visibleTrackCount + 1, target);
                pendingTrackReveal = -1;
            }
            SetFirstTrack(first);
        }

        private void SetFirstTrack(int first)
        {
            verticalScroll.y = Mathf.Clamp(first, 0, Mathf.Max(0, scrollTrackCount - visibleTrackCount)) * TrackHeight;
        }

        private void DrawTrackScrollbar(Rect content, float ruler)
        {
            if (scrollTrackCount <= visibleTrackCount) return;
            var rail = new Rect(content.xMax, content.y + ruler, 9, content.height - ruler);
            int control = GUIUtility.GetControlID(FocusType.Passive, rail);
            int max = scrollTrackCount - visibleTrackCount;
            float height = Mathf.Clamp(rail.height * visibleTrackCount / scrollTrackCount, 12f, rail.height - 1);
            float travel = rail.height - height;
            float top = rail.y + travel * verticalScroll.y / (TrackHeight * max);
            RecordTimelineControl(new Rect(rail.x, top, rail.width, height), ref trackGripProbe);
            var e = Event.current;
            bool hot = GUIUtility.hotControl == control;
            WorkbenchChrome.Paint(rail, WorkbenchChrome.Recess);
            PaintTimelineShape(new Rect(rail.x + 2, top, 5, height),
                hot || rail.Contains(e.mousePosition) ? WorkbenchChrome.Accent : WorkbenchChrome.Hint.normal.textColor, 2f);
            if (e.type == EventType.MouseDown && e.button == 0 && rail.Contains(e.mousePosition))
            {
                float offset = e.mousePosition.y - top;
                scrollGripOffset = offset >= 0 && offset <= height ? offset : height * .5f;
                GUIUtility.hotControl = control;
            }
            else if (hot && (e.type == EventType.MouseUp || e.type == EventType.Ignore && !floatInputSuppressed))
            {
                GUIUtility.hotControl = 0;
                e.Use();
                return;
            }
            else if (!hot || e.type != EventType.MouseDrag) return;
            SetFirstTrack(Mathf.RoundToInt((e.mousePosition.y - rail.y - scrollGripOffset) * max / travel));
            e.Use();
            Repaint();
        }

        private void DrawTrackGroups(Rect area, Rect content, float ruler, float height)
        {
            for (int group = 0; group < TrackGroups.Length; group++)
            {
                int position = groupPositions[group];
                if (position < 0) continue;
                float y = area.y + ruler + position * height - verticalScroll.y;
                if (y < area.y + ruler || y + height > content.yMax + .01f) continue;
                bool folded = GroupFolded(group);
                var rect = new Rect(area.x, y, 15, height);
                if (folded)
                {
                    int count = 0;
                    foreach (int track in trackOrder)
                        if (track >= 0 && TrackGroup(track) == group && !hiddenRows.Contains(track)) count++;
                    rect.width = content.xMax - area.x;
                    WorkbenchChrome.Paint(rect, WorkbenchChrome.BarColor);
                    GUI.Label(new Rect(area.x + 18, y, rect.width - 20, height), $"{TrackGroups[group]}   ·   {count} 轨", WorkbenchChrome.Hint);
                }
                if (GUI.Button(rect, new GUIContent("", (folded ? "展开" : "折叠") + TrackGroups[group]), GUIStyle.none))
                {
                    foldedTracks ^= 1 << group;
                    Repaint();
                }
                if (folded) GUI.Label(new Rect(area.x, y, 15, height), "›", WorkbenchChrome.TabTitle);
                else WorkbenchChrome.PaintCaret(new Rect(area.x, rect.center.y - 8, 15, 16));
            }
        }

        private void ShowTrackMenu()
        {
            var menu = new WorkbenchMenu();
            foreach (int track in trackOrder)
            {
                string label = TrackNumber(track) + "   " + TrackName(track).Replace('/', '／');
                if (track >= Rows.Length && effectTracks.Count > 12) label = "特效层/" + label;
                menu.AddItem(new GUIContent(label), track == activeTrack, () => FocusTrack(track));
            }
            menu.AddSeparator("");
            for (int i = 0; i < TrackGroups.Length; i++)
            {
                int group = i;
                if (groupPositions[group] < 0) continue;
                menu.AddItem(new GUIContent("折叠分组/" + TrackGroups[group]), GroupFolded(group),
                    () => { foldedTracks ^= 1 << group; Repaint(); });
            }
            foreach (int track in CoreTrackOrder)
                menu.AddItem(new GUIContent("轨道显示/" + Rows[track]), !hiddenRows.Contains(track),
                    () => { if (!hiddenRows.Remove(track)) hiddenRows.Add(track); Repaint(); });
            menu.AddItem(new GUIContent("展开并显示全部"), false, () => { foldedTracks = 0; hiddenRows.Clear(); Repaint(); });
            AddDensityItems(menu);
            menu.ShowAsContext();
        }

        private void AddDensityItems(WorkbenchMenu menu)
        {
            for (int i = 0; i < DensityNames.Length; i++)
            {
                int index = i;
                menu.AddItem(new GUIContent("轨道密度/" + DensityNames[i]), trackDensity == i, () => SetTrackDensity(index));
            }
        }

        private void SetTrackDensity(int index)
        {
            float first = verticalScroll.y / TrackHeight;
            trackDensity = index;
            verticalScroll.y = first * TrackHeight;
            if (activeTrack >= 0 && !GroupFolded(TrackGroup(activeTrack))) pendingTrackReveal = activeTrack;
            Repaint();
        }
    }
}
