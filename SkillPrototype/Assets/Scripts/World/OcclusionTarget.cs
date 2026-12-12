using System;
using UnityEngine;

namespace BladeLab
{
    public enum OcclusionMode { Auto, Whole, Local, CutWall, FollowFloor, Always }
    public enum SurfaceRole { Auto, Floor, Wall, Roof, Stair, Prop }

    [Serializable]
    public struct VisibilitySettings
    {
        public float Fade, Restore, Delay, Margin, CameraTime;
        public VisibilitySettings Effective => Fade > 0 ? this : new VisibilitySettings
        {
            Fade = .12f, Restore = .25f, Delay = .10f, Margin = .25f, CameraTime = .35f
        };
    }

    [Serializable]
    public struct OcclusionTarget
    {
        public string Building, Room;
        public int Floor;
        public SurfaceRole Role;
        public OcclusionMode Mode;
        public float BaseHeight;
        public const string Tower = "A  高塔";

        public OcclusionTarget Resolve(LevelElementKind kind)
        {
            var result = this;
            result.Floor = Mathf.Max(1, Floor);
            if (Role == SurfaceRole.Auto)
                result.Role = kind switch
                {
                    LevelElementKind.Floor => SurfaceRole.Floor,
                    LevelElementKind.Wall => SurfaceRole.Wall,
                    _ => SurfaceRole.Stair
                };
            return result;
        }

        // Course parts share the exact same visibility contract as hand-authored geometry.
        public static OcclusionTarget CoursePart(int zone, string name, float y, TrainingCourse data)
        {
            if (zone != 0) return new OcclusionTarget {
                Role = zone == 1 || zone == 4 ? SurfaceRole.Stair : SurfaceRole.Prop
            };
            var role = name switch
            {
                "楼板" or "侧廊" => SurfaceRole.Floor,
                "门柱" or "入口立边" or "警示带" or "层标线" => SurfaceRole.Wall,
                "折返平台" or "上行" or "折返" => SurfaceRole.Stair,
                _ => SurfaceRole.Prop
            };
            int floor = 1 + Mathf.FloorToInt(y / data.TowerHeight);
            if (role == SurfaceRole.Floor) floor++;
            if (name == "承重柱") floor = 1;
            return new OcclusionTarget { Building = Tower, Room = "大厅", Floor = floor, Role = role };
        }
    }
}
