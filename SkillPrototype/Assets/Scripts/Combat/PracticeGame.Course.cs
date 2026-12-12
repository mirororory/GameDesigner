using UnityEngine;

namespace BladeLab
{
    public enum PlayerStance { Standing, Crouching, Prone }

    public sealed partial class PracticeGame
    {
        private static readonly CombatBody CrouchBody = CombatBody.Create(.28f, 1);
        private static readonly CombatBody ProneBody = CombatBody.Create(.28f, .65f);
        public PlayerStance Stance { get; private set; }
        public TrainingCourse Course => practiceLevel ? practiceLevel.Course : null;
        public int CurrentZone => Course == null ? -1 : PostureCourse.Contains(fighter.position) ? 7 : CharacterCourse.Contains(fighter.position) ? 6 : TrainingCourse.Zone(fighter.position);
        public string RangeHit { get; private set; }
        public string CourseResult { get; private set; }
        public float PeakHeight { get; private set; }
        public float JumpDistance { get; private set; }
        private Vector3 launchPoint;
        private float peak, fallHeight;
        private bool measuring;
        private int testZone = -1, testLane, enteringSide;
        private bool stayedInLane;
        private int lastZone = -1, lastLane;

        public bool TryStance(PlayerStance stance)
        {
            if (Rest.Active || Vaulting || !practiceLevel || !environment || Paused || IsAirborne || ActionState != FighterAction.Free || JumpHoldActive || SpellCast?.Busy == true)
                return false;
            PlayerStance next = Stance == stance ? PlayerStance.Standing : stance;
            CombatBody body = BodyFor(next);
            if (next < Stance && !environment.CanOccupy(fighter.position,
                body.Enabled ? body.Radius : environment.PlayerRadius, body.Enabled ? body.Height : environment.PlayerHeight))
            {
                CourseResult = "上方空间不足";
                return false;
            }
            Rest.AutomaticLow=false;
            Stance = next;
            CourseResult = null;
            Pose(0,0);
            return true;
        }

        private CombatBody BodyFor(PlayerStance stance) => stance switch
        {
            PlayerStance.Crouching => CrouchBody,
            PlayerStance.Prone => ProneBody,
            _ => practiceLevel ? practiceLevel.Spawn.ConfiguredActorCollision : default
        };

        internal int CourseLane(int zone)
        {
            if (zone < 2 || zone > 4) return 0;
            float x = fighter.position.x - TrainingCourse.Center(zone).x;
            int count = zone == 2 ? 8 : zone == 3 ? 6 : 7;
            float pitch = Course.Lane(zone,1) - Course.Lane(zone,0);
            return Mathf.Clamp(Mathf.RoundToInt((x - Course.Lane(zone,0))/pitch),0,count-1);
        }

        // A navigation event is part of the take, even when issued between input frames.
        internal void GoToZone(int zone, int lane = 0)
        {
            if (Course == null || zone < -1 || zone > 7) return;
            if (workbenchTrial != null && playingTake == null)
            {
                recordedTake ??= new TrialControlTake { Start = workbenchClock };
                recordedTake.Frames.Add(new TrialControlFrame { Inputs = TakeInput.Navigate, Zone = zone, Lane = lane });
            }
            LevelElement spawn = practiceLevel.Spawn;
            if (zone >= 0) spawn.Position = zone==7 ? PostureCourse.Spawn : zone==6 ? CharacterCourse.Spawn : Course.Start(zone,lane);
            spawn.Rotation = Vector3.zero;
            SetLevelCheckpoint(spawn);
            ResetTrial(keepRange: zone >= 0 && zone != 5);
            SetExploration(zone>=6 || Tuning.StartExploring);
            lastZone = zone;
            lastLane = lane;
        }

        private void TrackCourse(Vector3 previous)
        {
            int zone = CurrentZone;
            int lane = CourseLane(zone);
            Vector3 p = fighter.position;
            if (zone >= 0 && (zone != lastZone || lane != lastLane))
            {
                lastZone = zone;
                lastLane = lane;
                CourseResult = null;
            }
            if (!measuring && (IsAirborne || previous.y > p.y+.31f))
            {
                CourseResult = null;
                launchPoint = previous;
                peak = previous.y;
                measuring = true;
            }
            if (measuring)
            {
                peak = Mathf.Max(peak,p.y);
                PeakHeight = peak-launchPoint.y;
                JumpDistance = Ground(p-launchPoint).magnitude;
                fallHeight = peak - p.y;
                if (!IsAirborne)
                {
                    measuring = false;
                    if (TrainingCourse.Zone(launchPoint) == 4)
                    {
                        var local = p-TrainingCourse.Center(4);
                        bool same = Mathf.Abs(launchPoint.x-Course.Start(4,lane).x) <= Course.DeckWidth*.5f;
                        bool landed = zone == 4 && same && local.z >= Course.Gaps[lane]-2.8f &&
                            local.z <= Course.Gaps[lane]+.5f && Mathf.Abs(local.x-Course.Lane(4,lane)) <= Course.DeckWidth*.5f &&
                            Mathf.Abs(p.y-Course.DeckHeight)<.05f && launchPoint.z <= TrainingCourse.Center(4).z-2.75f &&
                            Mathf.Abs(launchPoint.y-Course.DeckHeight)<.05f;
                        CourseResult = landed ? "成功落台" : "未落到目标台";
                    }
                }
            }
            if (zone != testZone || lane != testLane)
            {
                testZone = zone;
                testLane = lane;
                enteringSide = 0;
            }
            if (zone != 2 && zone != 3) return;
            float depth = zone==2 ? Course.Thickness : Course.DoorDepth;
            float width = zone==2 ? Course.Pitch-.25f : Course.DoorWidth;
            Vector3 offset = p - TrainingCourse.Center(zone);
            bool aligned = Mathf.Abs(offset.x-Course.Lane(zone,lane)) <= width*.5f;
            if (Mathf.Abs(offset.z) <= depth*.5f+.29f)
            {
                if (zone == 2 && aligned && !IsAirborne && p.y < .05f && Mathf.Abs(offset.z) >= depth*.5f &&
                    Vector3.Dot(DesiredWorldDirection,Vector3.forward)*enteringSide<0) CourseResult="墙体阻挡";
                stayedInLane &= aligned && (zone!=3 || p.y < .05f);
                return;
            }
            int side = offset.z < 0 ? -1 : 1;
            if (side == -enteringSide && stayedInLane && aligned)
                CourseResult = zone==2 ? "已越过墙体" : "成功通过门洞";
            enteringSide = side;
            stayedInLane = aligned;
        }

        internal string CourseReading()
        {
            if (CurrentZone==7)
            {
                var p=fighter.position-PostureCourse.Spawn;
                var infoH=p.z<4 ? "矮凳 · 长椅 · 木椅 · 高凳 · 吧椅 · 沙发" : p.z<8 ?
                    "矮墙 · 跨坐墙 · 高墙 · 窄沿 · 靠墙" : p.z<12 ? "床 · 栏杆 · 书桌 · 滑动凳":"低门  1.18 / 0.95 / 0.75 m";
                return "H  生活与姿态    "+infoH+"    长按 B / R3";
            }
            if (CurrentZone==6) return "G  身体协调    " + (TraversalStatus ?? "朝矮墙按跳跃翻越") + "    Y 切换视角";
            int zone=CurrentZone, lane=CourseLane(zone);
            float y=fighter.position.y;
            string jump=$"峰值 {PeakHeight:F2} m   水平 {JumpDistance:F2} m";
            string state=Stance==PlayerStance.Prone ? "趴行" : Stance==PlayerStance.Crouching ? "蹲行" : "站立";
            PlayerCapsule(out _,out float height);
            string info = zone switch
            {
                0 => $"{(y >= Course.TowerHeight*Course.Floors-.05f ? "屋顶" : $"{1+Mathf.FloorToInt((y+.01f)/Course.TowerHeight)} 层")}   标高 {y:F2} m   下落 {fallHeight:F2} m",
                1 => $"{Mathf.Clamp(1+Mathf.FloorToInt((y+.01f)/Course.SpiralHeight),1,4)} 层   踏步 {Course.SpiralHeight/Course.Steps:F2} m   标高 {y:F2} m",
                2 => $"{lane+1:00}   墙高 {Course.Walls[lane]:F2} m   {jump}",
                3 => $"{lane+1:00}   净高 {Course.Doors[lane]:F2} m   {state} {height:F2} m   B 蹲 / N 趴",
                4 => $"{lane+1:00}   间距 {Course.Gaps[lane]:F2} m   {jump}",
                5 => RangeHit ?? "Z / X 切换装备    横移靶 F07 – F09",
                _ => "中央通道    从下方导航前往任一区域"
            };
            return $"{(zone<0 ? "综合测试场" : TrainingCourse.Names[zone])}   {info}   {CourseResult}";
        }
    }
}
