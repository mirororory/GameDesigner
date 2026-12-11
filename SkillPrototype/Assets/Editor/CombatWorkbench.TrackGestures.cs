using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const float TrackFrame = 1f / 60f;

        private static int TrackRangeSide(Rect bar, float pointer, bool startVisible, bool endVisible)
        {
            float handle = Mathf.Min(7f, bar.width * .25f);
            if (startVisible && pointer - bar.xMin < handle) return -1;
            if (endVisible && bar.xMax - pointer < handle) return 1;
            return 0;
        }

        private static void AddTrackRangeCursors(Rect bar, bool startVisible, bool endVisible)
        {
            float handle = Mathf.Min(7f, bar.width * .25f);
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.MoveArrow);
            if (startVisible) EditorGUIUtility.AddCursorRect(new Rect(bar.xMin, bar.y, handle, bar.height), MouseCursor.ResizeHorizontal);
            if (endVisible) EditorGUIUtility.AddCursorRect(new Rect(bar.xMax - handle, bar.y, handle, bar.height), MouseCursor.ResizeHorizontal);
        }

        private static int BeginTrackGestureUndo(UnityEngine.Object owner, string label)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.RegisterCompleteObjectUndo(owner, label);
            return group;
        }

        private void SetTrackSnapStatus(string label)
        {
            if (label != null) status = "吸附到 " + label;
            else if (status?.StartsWith("吸附到 ", StringComparison.Ordinal) == true) status = null;
        }

        private struct TrackRangeSnap
        {
            private readonly float origin, width, min, max, pixelsPerUnit;
            private float distance;
            internal float Position { get; private set; }
            internal string Label { get; private set; }

            internal TrackRangeSnap(float desired, float width, float min, float max, float pixelsPerUnit)
            {
                origin = Position = Mathf.Clamp(desired, min, max);
                this.width = width;
                this.min = min;
                this.max = max;
                this.pixelsPerUnit = pixelsPerUnit;
                distance = 7f;
                Label = null;
            }

            internal void Consider(float candidate, string title)
            {
                Match(candidate, title);
                if (width > 0f) Match(candidate - width, title);
            }

            private void Match(float candidate, string title)
            {
                if (candidate < min || candidate > max) return;
                float separation = Mathf.Abs(origin - candidate) * pixelsPerUnit;
                if (separation >= distance) return;
                distance = separation;
                Position = candidate;
                Label = title;
            }
        }
    }
}
