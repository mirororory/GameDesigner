using System;
using UnityEngine;

namespace BladeLab
{
    public enum GripHand { 右手, 左手, 释放换手 }
    public enum StaffGrip { 单手正握, 单手反握, 单手侧持, 单手高举, 双手前持, 双手斜持, 双手高举, 双手抡转, 驻地持杖 }
    public enum StaffIdle { 自然垂杖, 驻杖站立, 肩扛长杖, 双手抱杖 }
    public enum StaffWalk { 提杖, 斜持, 拖后 }
    public enum StaffLoop { 手腕画圈, 头顶画圈, 侧面画圈, 双手旋杖, 前方描绘 }
    public enum StaffRelease { 指向前方, 快速点射, 向前甩杖, 双手前推, 向上挑起, 双手举天, 向下顿杖, 横向扫杖 }
    [CreateAssetMenu(menuName = "Blade Lab/魔法/持握动作")]
    public sealed class StaffPoseProfile : MagicAsset
    {
        [InspectorName("主手")] public GripHand Hand;
        [InspectorName("持握方式")] public StaffGrip Grip;
        [InspectorName("待机")] public StaffIdle Idle;
        [InspectorName("行走")] public StaffWalk Walk;
        [InspectorName("引导")] public StaffLoop Loop;
        [InspectorName("单发释放")] public StaffRelease Bolt=StaffRelease.向前甩杖;
        [InspectorName("范围释放")] public StaffRelease Rain=StaffRelease.向上挑起;
        [InspectorName("角度调整")] public Vector3 Tilt;
        [InspectorName("轨迹偏移")] public Vector3 Offset;
        [Range(.2f,2),InspectorName("画圈幅度")] public float Radius=1;
        [Range(0,1),InspectorName("重心转移")] public float Lean=.6f;
        [InspectorName("主手滑动 / 米")] public AnimationCurve Slide=AnimationCurve.Linear(0,0,1,0);
        [InspectorName("副手握力")] public AnimationCurve Support=AnimationCurve.Linear(0,1,1,1);
        [InspectorName("躯干借力")] public AnimationCurve Torso=AnimationCurve.EaseInOut(0,0,1,1);
        [InspectorName("杖头轨迹")] public AnimationCurve Swing=AnimationCurve.EaseInOut(0,0,1,1);
        [InspectorName("宝石发光")] public AnimationCurve Glow=AnimationCurve.Linear(0,.4f,1,1.5f);
    }
}
