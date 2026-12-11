using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool editControls, rotateControl = true, poseDirty;
        [SerializeField] private int editControl = 2;
        [SerializeField] private RigAdjustment poseDraft;
        [SerializeField] private float poseDraftTime;
        internal static readonly string[] ControlNames = { "骨盆 / 脊柱", "头部", "右腕 / 手部目标", "左腕 / 手部目标", "左踝 / 脚部目标", "右踝 / 脚部目标", "武器", "右肩 / 上臂", "右肘 / 前臂", "左肩 / 上臂", "左肘 / 前臂", "左髋 / 大腿", "左膝 / 小腿", "右髋 / 大腿", "右膝 / 小腿" };

        private void DrawPoseTools(int fixedJoint = -1)
        {
            using (new EditorGUILayout.VerticalScope())
            {
                editControls = GUILayout.Toggle(editControls, "摆姿势", EditorStyles.miniButton, GUILayout.Width(56));
                if (!editControls) return;
                if (fixedJoint >= 0) EditorGUILayout.LabelField(ControlNames[fixedJoint]);
                else
                {
                    int next = EditorGUILayout.Popup(editControl, ControlNames);
                    if (next != editControl) SelectActionJoint(next);
                }
                rotateControl = GUILayout.Toolbar(rotateControl ? 1 : 0, new[] { "移动", "旋转" }, EditorStyles.miniButton) == 1;
                using (new EditorGUI.DisabledScope(false))
                {
                    if (GUILayout.Button("记录", EditorStyles.miniButton, GUILayout.Width(40))) RecordPose();
                    if (poseDirty && GUILayout.Button("放弃", EditorStyles.miniButton, GUILayout.Width(40))) poseDirty = false;
                }
            }
            if (poseDirty)
            {
                EditorGUILayout.LabelField($"待记录姿势在 {poseDraftTime:F3}s；可以自由拖动时间轴。", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("返回待记录帧", EditorStyles.miniButton)) seconds = poseDraftTime;
            }
            if (editControls)
            {
                EditorGUILayout.LabelField("肩/髋旋转带动整段肢体；肘/膝控制弯曲。W 移动，E 旋转。", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("左脚贴地", EditorStyles.miniButton)) SnapFoot(4);
                    if (GUILayout.Button("右脚贴地", EditorStyles.miniButton)) SnapFoot(5);
                }
                if (!poseDirty) poseDraft = SampleCurrentPose();
                using (new EditorGUI.DisabledScope(false))
                {
                    EditorGUI.BeginChangeCheck();
                    var displayedPose = poseDirty && Mathf.Abs(seconds - poseDraftTime) > .0001f ? SampleCurrentPose() : poseDraft;
                    int joint = fixedJoint >= 0 ? fixedJoint : editControl;
                    Vector3 value = ControlValue(displayedPose, joint, rotateControl);
                    value = EditorGUILayout.Vector3Field(rotateControl ? "旋转偏移 (°)" : "位置偏移 (m)", value);
                    if (EditorGUI.EndChangeCheck()) ChangePoseDraft(SetControl(displayedPose, joint, rotateControl, value));
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("镜像姿势", EditorStyles.miniButton))
                        {
                            var p = displayedPose;
                            Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
                            (p.RightHand, p.LeftHand) = (Mirror(p.LeftHand), Mirror(p.RightHand));
                            (p.RightFoot, p.LeftFoot) = (Mirror(p.LeftFoot), Mirror(p.RightFoot));
                            (p.RightShoulder, p.LeftShoulder) = (Mirror(p.LeftShoulder), Mirror(p.RightShoulder));
                            (p.RightElbow, p.LeftElbow) = (Mirror(p.LeftElbow), Mirror(p.RightElbow));
                            (p.RightKnee, p.LeftKnee) = (Mirror(p.LeftKnee), Mirror(p.RightKnee));
                            Vector3 MirrorEuler(Vector3 v) => new Vector3(v.x, -v.y, -v.z);
                            (p.RightUpperEuler, p.LeftUpperEuler) = (MirrorEuler(p.LeftUpperEuler), MirrorEuler(p.RightUpperEuler));
                            (p.RightLowerEuler, p.LeftLowerEuler) = (MirrorEuler(p.LeftLowerEuler), MirrorEuler(p.RightLowerEuler));
                            (p.RightThighEuler, p.LeftThighEuler) = (MirrorEuler(p.LeftThighEuler), MirrorEuler(p.RightThighEuler));
                            (p.RightShinEuler, p.LeftShinEuler) = (MirrorEuler(p.LeftShinEuler), MirrorEuler(p.RightShinEuler));
                            (p.RightFootEuler, p.LeftFootEuler) = (MirrorEuler(p.LeftFootEuler), MirrorEuler(p.RightFootEuler));
                            p.ChestEuler = MirrorEuler(p.ChestEuler); p.HeadEuler = MirrorEuler(p.HeadEuler); p.HeadOffset = Mirror(p.HeadOffset); p.Hips = Mirror(p.Hips);
                            (p.RightWristEuler, p.LeftHandEuler) = (MirrorEuler(p.LeftHandEuler), MirrorEuler(p.RightWristEuler));
                            p.GripEuler = MirrorEuler(p.GripEuler); p.GripOffset = Mirror(p.GripOffset);
                            p.WeaponEuler = new Vector3(p.WeaponEuler.x, -p.WeaponEuler.y, -p.WeaponEuler.z);
                            ChangePoseDraft(p);
                        }
                        if (GUILayout.Button("重置当前关节", EditorStyles.miniButton)) ChangePoseDraft(SetControl(displayedPose, joint, rotateControl, Vector3.zero));
                        if (GUILayout.Button("清除整姿势", EditorStyles.miniButton)) ChangePoseDraft(default);
                    }
                }
            }
        }

        private void SnapFoot(int foot)
        {
            if (viewport == null) return;
            var pose = poseDirty && Mathf.Abs(seconds - poseDraftTime) < .0001f ? poseDraft : SampleCurrentPose();
            Vector3 value = ControlValue(pose, foot, false);
            value += viewport.GroundSnapOffset(foot);
            ChangePoseDraft(SetControl(pose, foot, false, value));
        }

        private void ChangePoseDraft(RigAdjustment pose)
        {
            StopPlayback();
            baseline = false;
            if (poseDirty && Mathf.Abs(seconds - poseDraftTime) > .0001f) RecordPose();
            if (!poseDirty) poseDraftTime = seconds;
            poseDraft = pose; poseDirty = true; Repaint();
        }

        private void RecordPose()
        {
            baseline = false;
            Undo.RecordObject(Sword && action < 4 ? (UnityEngine.Object)draft : presentation, "记录当前姿势");
            float t = poseDirty ? poseDraftTime : seconds;
            var score = Sword && action < 4 ? EditableScore() : EnsureVisuals().Pose;
            if (Sword && action < 4) SeedPoseEndpoints(score);
            var key = score.Poses.FirstOrDefault(p => Mathf.Abs(p.Time - t) < .00001f);
            if (key == null)
            {
                key = new ActionPoseKey { Time = t };
                score.Poses = score.Poses.Append(key).ToArray();
            }
            key.Pose = poseDirty ? poseDraft : score.SamplePose(t);
            selectedItems.Clear(); selectedItems.Add(key.Id); hasSelected = false; poseDirty = false;
        }

        private bool ResolvePoseDraft()
        {
            if (!poseDirty) return true;
            int result = EditorUtility.DisplayDialogComplex("当前姿势尚未记录", "先处理当前帧的姿势调整。", "记录", "取消切换", "放弃调整");
            if (result == 1) return false;
            if (result == 0) RecordPose(); else poseDirty = false;
            return true;
        }

        internal static Vector3 ControlValue(RigAdjustment p, int control, bool rotation)
        {
            if (rotation) return control switch { 7 => p.RightUpperEuler, 8 => p.RightLowerEuler, 9 => p.LeftUpperEuler, 10 => p.LeftLowerEuler, 11 => p.LeftThighEuler, 12 => p.LeftShinEuler, 13 => p.RightThighEuler, 14 => p.RightShinEuler, 0 => p.ChestEuler, 1 => p.HeadEuler, 2 => p.RightWristEuler, 6 => p.GripEuler, 3 => p.LeftHandEuler, 4 => p.LeftFootEuler, 5 => p.RightFootEuler, _ => p.WeaponEuler };
            return control switch { 7 => p.RightShoulder, 8 => p.RightElbow, 9 => p.LeftShoulder, 10 => p.LeftElbow, 11 => p.Hips, 12 => p.LeftKnee, 13 => p.Hips, 14 => p.RightKnee, 0 => p.Hips, 1 => p.HeadOffset, 2 => p.RightHand, 3 => p.LeftHand, 4 => p.LeftFoot, 5 => p.RightFoot, 6 => p.GripOffset, _ => p.RightHand };
        }

        internal static RigAdjustment SetControl(RigAdjustment p, int control, bool rotation, Vector3 value)
        {
            if (rotation)
            {
                switch (control)
                {
                    case 7: p.RightUpperEuler = value; break;
                    case 8: p.RightLowerEuler = value; break;
                    case 9: p.LeftUpperEuler = value; break;
                    case 10: p.LeftLowerEuler = value; break;
                    case 11: p.LeftThighEuler = value; break;
                    case 12: p.LeftShinEuler = value; break;
                    case 13: p.RightThighEuler = value; break;
                    case 14: p.RightShinEuler = value; break;
                    case 0: p.ChestEuler = value; break;
                    case 1: p.HeadEuler = value; break;
                    case 2: p.RightWristEuler = value; break;
                    case 6: p.GripEuler = value; break;
                    case 3: p.LeftHandEuler = value; break;
                    case 4: p.LeftFootEuler = value; break;
                    case 5: p.RightFootEuler = value; break;
                    default: p.WeaponEuler = value; break;
                }
                return p;
            }
            switch (control)
            {
                case 7: p.RightShoulder = value; break;
                case 8: p.RightElbow = value; break;
                case 9: p.LeftShoulder = value; break;
                case 10: p.LeftElbow = value; break;
                case 12: p.LeftKnee = value; break;
                case 14: p.RightKnee = value; break;
                case 0: case 11: case 13: p.Hips = value; break;
                case 1: p.HeadOffset = value; break;
                case 6: p.GripOffset = value; break;
                case 2: p.RightHand = value; break;
                case 3: p.LeftHand = value; break;
                case 4: p.LeftFoot = value; break;
                case 5: p.RightFoot = value; break;
            }
            return p;
        }
    }
}
