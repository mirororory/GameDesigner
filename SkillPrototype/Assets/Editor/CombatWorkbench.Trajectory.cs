using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool trajectoryExpanded;
        [SerializeField] private int trajectoryMode, trajectoryPoint;
        private ActionScore ShownTrajectoryScore => Sword ? Shown.Get((SwordMove)action).Score : null;
        private float TrajectoryClockOffset => Id == "Spin" ? Shown.Get(SwordMove.Spin).ChargeSeconds : 0f;
        private static readonly string[] TrajectorySpaces = { "角色局部", "世界", "目标局部" };
        private static readonly string[] BladeOrientations = { "逐点朝向", "沿曲线切线" };

        private void ConfigureTrajectoryViewport()
        {
            viewport.HighlightBone = boneTreeExpanded && ViewportObject == null ? selectedBoneKey : null;
            var selected = SelectedObject;
            bool unsupported = selected != null && (selected.Socket != VisualSocket.RightHand || selected.Target != VisualTarget.Model || !selected.Model);
            var attachment = unsupported ? null : selected ?? ActiveMarkerAttachment();
            bool editable = !baseline && (attachment == null || !lockedObjects.Contains(attachment.Id));
            var source = ReadMarkers(attachment);
            viewport.SetTrajectoryEditing(Sword ? ShownTrajectoryScore?.WeaponTrajectory : null,
                Sword && trajectoryExpanded && editable && !unsupported ? trajectoryMode : 0, trajectoryPoint, attachment?.Id, source,
                index => { trajectoryPoint = index; Repaint(); },
                editable ? (label, change) => EditTrajectory(label, change) : null,
                editable ? (label, change) => EditMarkers(attachment, label, change) : null, Repaint);
        }

        private VisualAttachment ActiveMarkerAttachment()
        {
            string id = viewport?.TrajectoryWeaponAttachmentId;
            return string.IsNullOrEmpty(id) ? null : Visuals?.Objects.Find(o => o.Id == id);
        }

        private WeaponMarkers ReadMarkers(VisualAttachment attachment)
        {
            if (attachment != null) return attachment.Markers;
            var set = ShownPresentation.SwordEquipment;
            return set && set.Model ? set.Markers : ShownTrajectoryScore?.WeaponMarkers;
        }

        private void EditTrajectory(string label, Action<BladeTrajectory> edit)
        {
            StopPlayback();
            baseline = false;
            Undo.RecordObject(draft, label);
            var score = EditableScore();
            score.WeaponTrajectory ??= new BladeTrajectory();
            edit(score.WeaponTrajectory);
            Repaint();
        }

        private void EditMarkers(VisualAttachment attachment, string label, Action<WeaponMarkers> edit)
        {
            StopPlayback();
            baseline = false;
            if (attachment != null)
            {
                EditVisuals(label);
                attachment.Markers ??= WeaponMarkers.Default();
                edit(attachment.Markers);
            }
            else if (presentation.SwordEquipment && presentation.SwordEquipment.Model)
            {
                var set = presentation.SwordEquipment;
                Undo.RecordObject(set, label);
                set.Markers ??= WeaponMarkers.Default();
                edit(set.Markers);
                EditorUtility.SetDirty(set);
            }
            else
            {
                Undo.RecordObject(draft, label);
                var score = EditableScore();
                score.WeaponMarkers ??= WeaponMarkers.Default();
                edit(score.WeaponMarkers);
            }
            Repaint();
        }

        private void DrawTrajectoryTools(VisualAttachment attachment)
        {
            trajectoryExpanded = EditorGUILayout.Foldout(trajectoryExpanded, "武器标记与剑尖轨迹", true, WorkbenchChrome.Foldout);
            if (!trajectoryExpanded) return;
            using (new EditorGUI.DisabledScope(baseline))
            {
                var mode = WorkbenchChrome.Segments(trajectoryMode, new[] { "浏览", "编辑曲线", "校正标记", "画线" }, WorkbenchChrome.Small);
                if (mode != trajectoryMode) { trajectoryMode = mode; StopPlayback(); Repaint(); }
                if (trajectoryMode == 2)
                {
                    DrawWeaponMarkers(attachment ?? ActiveMarkerAttachment());
                    return;
                }
                DrawBladeTrajectory();
            }
        }

        private void DrawWeaponMarkers(VisualAttachment attachment)
        {
            var markers = ReadMarkers(attachment) ?? new WeaponMarkers();
            using var changes = new EditorGUI.ChangeCheckScope();
            bool enabled = EditorGUILayout.Toggle("使用校准", markers.Enabled);
            Vector3 primary = EditorGUILayout.Vector3Field("主手握点", markers.PrimaryGrip);
            Vector3 support = EditorGUILayout.Vector3Field("副手握点", markers.SupportGrip);
            Vector3 guard = EditorGUILayout.Vector3Field("护手", markers.Guard);
            Vector3 tip = EditorGUILayout.Vector3Field("剑尖", markers.Tip);
            Vector3 edge = EditorGUILayout.Vector3Field("刃向", markers.EdgeDirection);
            Vector3 up = EditorGUILayout.Vector3Field("剑面朝上", markers.UpDirection);
            if (changes.changed)
                EditMarkers(attachment, "校正武器标记", value =>
                {
                    value.Enabled = enabled; value.PrimaryGrip = primary; value.SupportGrip = support; value.Guard = guard;
                    value.Tip = tip; value.EdgeDirection = edge; value.UpDirection = up;
                });
            EditorGUILayout.LabelField("模型局部坐标。可在预览中直接拖动点与方向。", EditorStyles.wordWrappedMiniLabel);
            if (attachment == null && presentation.SwordEquipment && presentation.SwordEquipment.Model &&
                GUILayout.Button("保存共享武器标记", WorkbenchChrome.Small))
                AssetDatabase.SaveAssetIfDirty(presentation.SwordEquipment);
        }

        private BladeTrajectoryDiagnostics layoutDiagnostics;

        private void DrawBladeTrajectory()
        {
            BladeTrajectory path = ShownTrajectoryScore?.WeaponTrajectory;
            if (path == null)
            {
                if (GUILayout.Button("创建剑尖曲线", WorkbenchChrome.Standard))
                {
                    var settings = Shown.Get((SwordMove)action);
                    float now = Mathf.Max(0f, seconds - TrajectoryClockOffset);
                    var point = viewport?.CaptureTrajectoryPoint(BladeTrajectorySpace.Fighter, 0f) ??
                        new BladeTrajectoryPoint { Position = new Vector3(.3f, 1.15f, 1.7f) };
                    EditTrajectory("创建剑尖曲线", value =>
                    {
                        value.Enabled = true; value.Start = now; value.End = Mathf.Max(now + 1f / 60f, settings.Windup);
                        value.Points = new[] { point, new BladeTrajectoryPoint { Time = 1f, Position = point.Position + Vector3.left * .3f, EdgeEuler = point.EdgeEuler } };
                    });
                    trajectoryMode = 1;
                }
                return;
            }

            using (var changes = new EditorGUI.ChangeCheckScope())
            {
                bool enabled = EditorGUILayout.Toggle("启用曲线", path.Enabled);
                var space = (BladeTrajectorySpace)WorkbenchChrome.Popup("坐标空间", (int)path.Space, TrajectorySpaces);
                var orientation = (BladeOrientationMode)WorkbenchChrome.Popup("武器朝向", (int)path.Orientation, BladeOrientations);
                Vector3 tangentUp = orientation == BladeOrientationMode.PathTangent
                    ? EditorGUILayout.Vector3Field("切线参考上方", path.TangentUp) : path.TangentUp;
                bool tangentUpChanged = tangentUp != path.TangentUp;
                float start = EditorGUILayout.DelayedFloatField("开始 (秒)", path.Start, WorkbenchChrome.Number);
                float end = EditorGUILayout.DelayedFloatField("结束 (秒)", path.End, WorkbenchChrome.Number);
                var progress = EditorGUILayout.CurveField("时间 → 进度", path.Progress ?? AnimationCurve.Linear(0f, 0f, 1f, 1f),
                    Color.cyan, new Rect(0f, 0f, 1f, 1f));
                float chest = EditorGUILayout.Slider("胸部跟随", path.ChestFollow, 0f, 1f);
                float support = EditorGUILayout.Slider("副手跟随", path.SupportHand, 0f, 1f);
                Vector3 rightElbow = EditorGUILayout.Vector3Field("右肘偏移", path.RightElbow);
                Vector3 leftElbow = EditorGUILayout.Vector3Field("左肘偏移", path.LeftElbow);
                if (changes.changed)
                    EditTrajectory("编辑剑尖曲线", value =>
                    {
                        if (tangentUpChanged) value.TangentUp = tangentUp;
                        if (space != value.Space && viewport != null) viewport.ConvertTrajectorySpace(value, space);
                        value.Enabled = enabled; value.Space = space; value.Start = Mathf.Max(0f, start);
                        value.End = Mathf.Max(value.Start + 1f / 60f, end); value.Progress = progress;
                        value.Orientation = orientation;
                        value.ChestFollow = chest; value.SupportHand = support; value.RightElbow = rightElbow; value.LeftElbow = leftElbow;
                    });
            }
            if (TrajectoryClockOffset > 0f)
                EditorGUILayout.LabelField("回旋轨迹从松开蓄力计时。", EditorStyles.wordWrappedMiniLabel);
            DrawTrajectoryFeet(path);
            DrawTrajectoryPoint(path);
            if (viewport != null)
            {
                if (Event.current.type == EventType.Layout) layoutDiagnostics = viewport.TrajectoryStatus;
                var d = layoutDiagnostics;
                if (d.Active)
                {
                    if (!d.HasTarget) EditorGUILayout.HelpBox("当前没有轨迹目标。", MessageType.Warning);
                    if (!d.MarkersValid) EditorGUILayout.HelpBox("校正当前武器的护手、剑尖与刃向。", MessageType.Warning);
                    if (!d.RightArmAvailable) EditorGUILayout.HelpBox("当前角色缺少完整的右臂骨骼。", MessageType.Warning);
                    EditorGUILayout.LabelField($"剑尖偏差 {d.TipError * 100:F1} cm · 刃向偏差 {d.EdgeError:F1}°", EditorStyles.wordWrappedMiniLabel);
                    if (path.SupportHand > 0f)
                        EditorGUILayout.LabelField(d.SupportArmAvailable ? $"副手偏差 {d.SupportError * 100:F1} cm" : "副手骨骼不可用", EditorStyles.wordWrappedMiniLabel);
                    if (path.LockLeftFoot || path.LockRightFoot)
                        EditorGUILayout.LabelField($"脚锁偏差 左 {d.LeftFootError * 100:F1} / 右 {d.RightFootError * 100:F1} cm", EditorStyles.wordWrappedMiniLabel);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("上一帧", WorkbenchChrome.Small)) ScrubTrajectory(-1);
                if (GUILayout.Button("下一帧", WorkbenchChrome.Small)) ScrubTrajectory(1);
            }
        }

        private void DrawTrajectoryFeet(BladeTrajectory path)
        {
            var space = (BladeTrajectorySpace)WorkbenchChrome.Popup("脚锁空间", (int)path.FootSpace, TrajectorySpaces);
            if (space != path.FootSpace)
                EditTrajectory("更改脚锁空间", value =>
                {
                    if (viewport != null)
                    {
                        value.LeftFootAnchor = viewport.ConvertTrajectoryPosition(value.LeftFootAnchor, value.FootSpace, space);
                        value.RightFootAnchor = viewport.ConvertTrajectoryPosition(value.RightFootAnchor, value.FootSpace, space);
                    }
                    value.FootSpace = space;
                });
            DrawFoot(true, path.LockLeftFoot, path.LeftFootAnchor);
            DrawFoot(false, path.LockRightFoot, path.RightFootAnchor);
            void DrawFoot(bool left, bool locked, Vector3 anchor)
            {
                bool next = EditorGUILayout.Toggle(left ? "锁左脚" : "锁右脚", locked);
                if (next != locked) SetFoot(next, next ? viewport?.CaptureFootAnchor(left, space) ?? anchor : anchor);
                if (!locked) return;
                var value = EditorGUILayout.Vector3Field(left ? "左脚锚点" : "右脚锚点", anchor);
                if (value != anchor) SetFoot(true, value);
                if (viewport != null && GUILayout.Button(left ? "记录当前左脚位置" : "记录当前右脚位置", WorkbenchChrome.Small))
                    SetFoot(true, viewport.CaptureFootAnchor(left, space));
                void SetFoot(bool active, Vector3 point) => EditTrajectory("更改脚锁", trajectory =>
                {
                    if (left) { trajectory.LockLeftFoot = active; trajectory.LeftFootAnchor = point; }
                    else { trajectory.LockRightFoot = active; trajectory.RightFootAnchor = point; }
                });
            }
        }

        private void DrawTrajectoryPoint(BladeTrajectory path)
        {
            var points = path.Points ?? Array.Empty<BladeTrajectoryPoint>();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("记录当前剑尖", WorkbenchChrome.Small) && viewport != null)
                {
                    var point = viewport.CaptureTrajectoryPoint(path.Space, path.ProgressAt(seconds - TrajectoryClockOffset));
                    if (point != null)
                        EditTrajectory("记录当前剑尖", value =>
                        {
                            value.Points = points.Where(p => p != null && Mathf.Abs(p.Time - point.Time) > .0001f)
                                .Append(point).OrderBy(p => p.Time).ToArray();
                            trajectoryPoint = Array.IndexOf(value.Points, point);
                        });
                }
                using (new EditorGUI.DisabledScope(points.Length == 0 || trajectoryPoint < 0 || trajectoryPoint >= points.Length))
                    if (GUILayout.Button("删除点", WorkbenchChrome.Small))
                        EditTrajectory("删除曲线点", value =>
                        {
                            value.Points = points.Where((_, i) => i != trajectoryPoint).ToArray();
                            trajectoryPoint = Mathf.Clamp(trajectoryPoint, 0, value.Points.Length - 1);
                        });
            }
            if (points.Length == 0) return;
            trajectoryPoint = WorkbenchChrome.Popup("控制点", Mathf.Clamp(trajectoryPoint, 0, points.Length - 1), points.Select((p, i) => $"{i + 1} · {p.Time:P1}").ToArray());
            var current = points[trajectoryPoint];
            using var fields = new EditorGUI.ChangeCheckScope();
            float time = EditorGUILayout.Slider("路径进度", current.Time, 0f, 1f);
            Vector3 position = EditorGUILayout.Vector3Field("剑尖位置", current.Position);
            Vector3 into = EditorGUILayout.Vector3Field("入切线偏移", current.InTangent);
            Vector3 away = EditorGUILayout.Vector3Field("出切线偏移", current.OutTangent);
            Vector3 edge = path.Orientation == BladeOrientationMode.Keyframed
                ? EditorGUILayout.Vector3Field("刃向旋转", current.EdgeEuler) : current.EdgeEuler;
            float roll = path.Orientation == BladeOrientationMode.PathTangent
                ? EditorGUILayout.FloatField("刀刃滚转 (°)", current.Roll, WorkbenchChrome.Number) : current.Roll;
            if (fields.changed)
                EditTrajectory("编辑曲线点", _ =>
                {
                    current.Time = time; current.Position = position; current.InTangent = into; current.OutTangent = away;
                    current.EdgeEuler = edge; current.Roll = roll;
                });
            EditorGUILayout.LabelField("编辑曲线时拖动控制点与切线。画线时在预览中拖动绘制。", EditorStyles.wordWrappedMiniLabel);
        }

        private void ScrubTrajectory(int step)
        {
            StopPlayback();
            seconds = Mathf.Clamp((Mathf.Round(seconds * 60f) + step) / 60f, 0f, Duration());
            Repaint();
        }
    }
}
