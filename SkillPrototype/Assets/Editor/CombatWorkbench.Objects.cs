using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private bool pickAttachmentPivot;
        private FrameSpan draggingSpan;
        private int spanSide, spanStart, spanEnd, spanPointer, spanUndo;
        private string poseClipboard;
        private RigAdjustment clipboardPose;
        private int clipboardJoint;
        [SerializeField] private bool attachmentTransformOpen = true;
        [SerializeField] private bool attachmentVisibilityOpen = true;

        private VisualAttachment pendingViewportObject;
        private string pendingVisualKey;
        private bool scaleObject, pointerWasOverPreview;
        private VisualAttachment ViewportObject => SelectedObject ??
            (pendingVisualKey == VisualKey ? pendingViewportObject : null);

        private static readonly string[] JointTransformTools = { "移动 W", "旋转 E" };
        private static readonly string[] ObjectTransformTools = { "移动 W", "旋转 E", "缩放 R" };

        private void DrawViewportTransformToolbar()
        {
            bool objectMode = ViewportObject != null;
            using (new EditorGUI.DisabledScope(baseline || (!objectMode && !editControls)
                || (objectMode && lockedObjects.Contains(ViewportObject.Id))))
            {
                int selected = objectMode && scaleObject ? 2 : rotateControl ? 1 : 0;
                int next = WorkbenchChrome.Segments(selected, objectMode ? ObjectTransformTools : JointTransformTools, WorkbenchChrome.Toggle);
                if (next != selected)
                {
                    scaleObject = next == 2;
                    rotateControl = next == 1;
                }
                localAxes = GUILayout.Toggle(localAxes, new GUIContent(localAxes ? "本地轴" : "世界轴",
                    "切换旋转所使用的坐标系"), WorkbenchChrome.Toggle, GUILayout.Width(54));
            }
        }

        private void SelectBuiltinVisual(VisualTarget target, string label)
        {
            var existing = Visuals?.Objects.Find(item => item.Target == target);
            if (existing != null) SelectActionObject(existing.Id);
            else if (ViewportObject?.Target != target)
            {
                SelectActionObject(null);
                pendingVisualKey = VisualKey;
                pendingViewportObject = new VisualAttachment { Name = label, Target = target, Socket = VisualSocket.Body };
            }
            pickAttachmentPivot = false;
            Repaint();
        }

        private void EditViewportObject()
        {
            EditVisuals("调整预览对象");
            if (pendingViewportObject == null || ViewportObject != pendingViewportObject) return;
            var item = pendingViewportObject;
            EnsureVisuals().Objects.Add(item);
            SelectActionObject(item.Id);
        }

        private void DrawObjects()
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(libraryScroll))
            {
                libraryScroll = scroll.scrollPosition;
                var actor = (GameObject)EditorGUILayout.ObjectField("角色", presentation.Character, typeof(GameObject), false);
                if (actor != presentation.Character) SetCharacter(actor);
                HandleDrop(GUILayoutUtility.GetLastRect(), null, seconds, false, true);
                if (SelectedObject != null && GUILayout.Button("选择角色骨骼", WorkbenchChrome.Standard)) { SelectActionJoint(editControl); pickAttachmentPivot = false; }
                if (GUILayout.Button("添加内置对象显隐轨…", WorkbenchChrome.Small))
                {
                    var menu = new GenericMenu();
                    void Add(VisualTarget target, string label)
                    {
                        menu.AddItem(new GUIContent(label), false, () =>
                        {
                            EditVisuals("绑定内置对象"); var seq = EnsureVisuals();
                            var binding = seq.Objects.Find(o => o.Target == target);
                            if (binding == null)
                            {
                                binding = new VisualAttachment { Name = label, Target = target, Socket = target == VisualTarget.Character ? VisualSocket.Body : VisualSocket.RightHand };
                                seq.Objects.Add(binding);
                            }
                            SelectActionObject(binding.Id);
                        });
                    }
                    Add(VisualTarget.Character, "角色"); Add(VisualTarget.EquippedWeapon, "当前装备"); Add(VisualTarget.BladeTrail, "内置刀光"); Add(VisualTarget.PracticeTarget, "靶子");
                    menu.ShowAsContext();
                }
                foreach (VisualSocket socket in Enum.GetValues(typeof(VisualSocket)))
                {
                    Rect row = GUILayoutUtility.GetRect(45, 23, GUILayout.ExpandWidth(true));
                    GUI.Box(row, SocketLabels[(int)socket], WorkbenchChrome.Compact);
                    HandleDrop(row, socket, seconds, false);
                    if (Visuals == null) continue;
                    foreach (var obj in Visuals.Objects.Where(o => o.Socket == socket))
                        if (GUILayout.Toggle(obj.Id == selectedObjectId, (obj.Model || obj.Target != VisualTarget.Model ? "" : "缺失 · ") + obj.Name, WorkbenchChrome.Row))
                            SelectActionObject(obj.Id);
                }
                if (Visuals != null)
                foreach (var clip in Visuals.Clips)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button((clip.Animation ? clip.Animation.name : clip.Sound ? clip.Sound.name : "缺失素材") + " · " + clip.First + "f", WorkbenchChrome.Small))
                        { seconds = clip.First / 60f; StopPlayback(); }
                        if (GUILayout.Button("×", WorkbenchChrome.Standard, GUILayout.Width(22))) { EditVisuals("移除素材片段"); Visuals.Clips.Remove(clip); GUIUtility.ExitGUI(); }
                    }
                    if (!clip.Animation && !clip.Sound)
                    {
                        var replacement = EditorGUILayout.ObjectField("重新绑定", null, typeof(UnityEngine.Object), false);
                        if (replacement is AnimationClip or AudioClip && WorkbenchAssetCatalog.IsUsable(replacement))
                        { EditVisuals("重新绑定缺失片段"); clip.Animation = replacement as AnimationClip; clip.Sound = replacement as AudioClip; }
                    }
                    int first = EditorGUILayout.DelayedIntField("起始帧", clip.First, WorkbenchChrome.Number);
                    if (first != clip.First) { EditVisuals("移动素材片段"); clip.First = Mathf.Max(0, first); }
                }
            }
        }
        private static string PathOf(VisualAttachment obj) => "角色 / " + SocketLabels[(int)obj.Socket] + " / " + obj.Name;
        private void DrawAttachmentInspector(VisualAttachment obj)
        {
            GUILayout.Label(PathOf(obj), EditorStyles.wordWrappedMiniLabel);
            bool locked = lockedObjects.Contains(obj.Id);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(locked, "锁定编辑", WorkbenchChrome.Toggle) != locked)
                { if (locked) lockedObjects.Remove(obj.Id); else lockedObjects.Add(obj.Id); }
                bool hidden = hiddenObject == obj.Id;
                if (GUILayout.Toggle(hidden, "仅预览隐藏", WorkbenchChrome.Toggle) != hidden) hiddenObject = hidden ? null : obj.Id;
            }
            if (obj.Target == VisualTarget.Effect) DrawEffectSolo(obj);
            using (new EditorGUI.DisabledScope(locked || baseline))
            {
                if (obj.Target == VisualTarget.Effect)
                    DrawEffectInspector(obj);
                else if (obj.Target == VisualTarget.Model)
                    DrawModelAttachmentFields(obj);
                if (obj == SelectedObject && Sword && obj.Target == VisualTarget.Model && obj.Socket == VisualSocket.RightHand && obj.Model)
                    DrawTrajectoryTools(obj);
                if (obj.Target != VisualTarget.Model && obj.Target != VisualTarget.Effect)
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 position = EditorGUILayout.Vector3Field("预览位置 (m)", obj.Position);
                    Vector3 rotation = EditorGUILayout.Vector3Field("预览旋转 (°)", obj.Euler);
                    Vector3 scale = EditorGUILayout.Vector3Field("预览缩放", obj.Scale);
                    if (EditorGUI.EndChangeCheck())
                    {
                        EditVisuals("调整预览对象");
                        obj.Position = position; obj.Euler = rotation; obj.Scale = scale;
                    }
                }
            }
            attachmentVisibilityOpen = EditorGUILayout.Foldout(attachmentVisibilityOpen, "预览与显隐", true, WorkbenchChrome.Foldout);
            using (new EditorGUI.DisabledScope(locked || baseline))
            {
                if (attachmentVisibilityOpen) DrawAttachmentVisibility(obj);
                GUILayout.Space(5f);
                string removeLabel = obj.Target == VisualTarget.Effect ? "移除特效层" : "移除附件";
                if (GUILayout.Button(removeLabel, WorkbenchChrome.Danger, GUILayout.ExpandWidth(true)) &&
                    EditorUtility.DisplayDialog($"{removeLabel}「{obj.Name}」？", "将从当前动作草稿移除此绑定。可用撤销恢复。", removeLabel, "取消"))
                {
                    EditVisuals(removeLabel);
                    EnsureVisuals().Objects.Remove(obj);
                    if (selectedObjectId == obj.Id) selectedObjectId = null;
                    if (pinnedObject == obj.Id) { pinnedSequence = null; pinnedObject = null; }
                    GUIUtility.ExitGUI();
                }
            }
        }
        private void DrawModelAttachmentFields(VisualAttachment obj)
        {
            EditorGUI.BeginChangeCheck();
            string title = EditorGUILayout.TextField("名称", obj.Name, WorkbenchChrome.Field);
            var model = (GameObject)EditorGUILayout.ObjectField("模型", obj.Model, typeof(GameObject), false);
            var socket = (VisualSocket)WorkbenchChrome.Popup("挂点", (int)obj.Socket, SocketLabels);
            bool basicsChanged = EditorGUI.EndChangeCheck();
            attachmentTransformOpen = EditorGUILayout.Foldout(attachmentTransformOpen, "变换", true, WorkbenchChrome.Foldout);
            Vector3 position = obj.Position, rotation = obj.Euler, scale = obj.Scale, pivot = obj.Pivot;
            EditorGUI.BeginChangeCheck();
            if (attachmentTransformOpen)
            {
                position = EditorGUILayout.Vector3Field("握点位置 (m)", position);
                rotation = EditorGUILayout.Vector3Field("绕握点旋转 (°)", rotation);
                scale = EditorGUILayout.Vector3Field("缩放", scale);
                pivot = EditorGUILayout.Vector3Field("模型局部枢轴", pivot);
                if (GUILayout.Button("恢复模型原点", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true)))
                { pivot = Vector3.zero; GUI.changed = true; }
            }
            if (EditorGUI.EndChangeCheck() || basicsChanged)
            {
                if (model && !WorkbenchAssetCatalog.IsUsable(model))
                {
                    status = "请先在资产管理器中手动入库。";
                    return;
                }
                EditVisuals("编辑附件");
                obj.Name = title; obj.Model = model; obj.Socket = socket;
                obj.Position = position + Quaternion.Euler(rotation) * Vector3.Scale(pivot - obj.Pivot, scale);
                obj.Euler = rotation; obj.Scale = scale; obj.Pivot = pivot;
            }
            if (attachmentTransformOpen && obj == SelectedObject)
                pickAttachmentPivot = GUILayout.Toggle(pickAttachmentPivot, pickAttachmentPivot ? "请点模型表面设置轴心" : "在模型上点选轴心",
                    WorkbenchChrome.Toggle, GUILayout.ExpandWidth(true));
        }

        private void DrawAttachmentVisibility(VisualAttachment obj)
        {
            int frame = ActionVisuals.Frame(seconds);
            bool visible = obj.Target == VisualTarget.Effect
                ? WorkbenchEffectTiming.Sample(obj, seconds, viewport?.EffectPreviewContact ?? default, out _)
                : obj.Visible(frame);
            GUILayout.Label($"第 {frame} 帧 · " + (visible ? "显示" : "隐藏"), EditorStyles.boldLabel);
            if (GUILayout.Button("从当前帧显示", WorkbenchChrome.Button, GUILayout.ExpandWidth(true)))
            {
                EditVisuals("添加显示区间");
                obj.Windows.Add(new FrameSpan { First = frame, End = Mathf.Max(frame + 1, Mathf.CeilToInt(Duration() * 60)) });
            }
            if (GUILayout.Button("从当前帧隐藏", WorkbenchChrome.Button, GUILayout.ExpandWidth(true)))
            {
                EditVisuals("设置隐藏帧");
                if (obj.Windows.Count == 0) obj.Windows.Add(new FrameSpan { First = 0, End = frame });
                else foreach (var span in obj.Windows)
                    if (span.Contains(frame)) span.End = frame;
            }
            foreach (var span in obj.Windows)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    int first = EditorGUILayout.DelayedIntField(span.First, WorkbenchChrome.Number);
                    GUILayout.Label("到", GUILayout.Width(16));
                    int end = EditorGUILayout.DelayedIntField(span.End, WorkbenchChrome.Number);
                    if (first != span.First || end != span.End)
                    { EditVisuals("修改显隐帧"); span.First = Mathf.Max(0, first); span.End = Mathf.Max(span.First, end); }
                    if (GUILayout.Button("×", WorkbenchChrome.Standard, GUILayout.Width(22))) { EditVisuals("删除区间"); obj.Windows.Remove(span); GUIUtility.ExitGUI(); }
                }
            }
        }

        private void DrawObjectTrack(VisualAttachment obj, Rect row, float length)
        {
            int control = GUIUtility.GetControlID(FocusType.Passive, row);
            float X(int frame) => row.x + (frame / 60f - viewStart) * row.width / length;
            var e = Event.current;
            int frameAt = Mathf.Max(0, Mathf.RoundToInt((viewStart + (e.mousePosition.x-row.x) / row.width * length) * 60));
            if (obj.Windows.Count == 0) GUI.Label(row, obj.Name + (obj.Target == VisualTarget.Effect ? " · 无区间" : " · 全程显示"), EditorStyles.centeredGreyMiniLabel);
            foreach (var span in obj.Windows)
            {
                if (span.End <= span.First) continue;
                float left = X(span.First), right = X(span.End);
                if (right < row.x || left > row.xMax) continue;
                var bar = Rect.MinMaxRect(Mathf.Max(row.x,left),row.y + 2,Mathf.Min(row.xMax,Mathf.Max(left+2,right)),row.yMax-2);
                EditorGUI.DrawRect(bar, obj.Target == VisualTarget.Effect && !obj.EffectEnabled ? new Color(.26f,.27f,.30f) : new Color(.17f,.46f,.42f));
                float gripWidth = Mathf.Min(3, bar.width * .5f);
                if (left >= row.x)
                {
                    var grip = new Rect(bar.x, bar.y, gripWidth, bar.height);
                    EditorGUI.DrawRect(grip, new Color(.58f,.85f,.79f));
                    if (!lockedObjects.Contains(obj.Id) && !baseline) EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeHorizontal);
                }
                if (right <= row.xMax)
                {
                    var grip = new Rect(bar.xMax - gripWidth, bar.y, gripWidth, bar.height);
                    EditorGUI.DrawRect(grip, new Color(.58f,.85f,.79f));
                    if (!lockedObjects.Contains(obj.Id) && !baseline) EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeHorizontal);
                }
                GUI.Label(bar, new GUIContent(obj.Name + $"  [{span.First}, {span.End})",
                    $"首次可见帧 {span.First} · 首次不可见帧 {span.End}"), EditorStyles.whiteMiniLabel);
                if (!bar.Contains(e.mousePosition) || e.type != EventType.MouseDown || e.button != 0 || lockedObjects.Contains(obj.Id) || baseline) continue;
                Undo.IncrementCurrentGroup(); spanUndo = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(presentation, "拖动显隐区间");
                selectedObjectId = obj.Id;
                StopPlayback();
                draggingSpan = span; spanPointer = frameAt; spanStart = span.First; spanEnd = span.End;
                float fromLeft = Mathf.Abs(e.mousePosition.x - left);
                float fromRight = Mathf.Abs(e.mousePosition.x - right);
                spanSide = Mathf.Min(fromLeft, fromRight) >= 7f ? 0 : fromLeft <= fromRight ? -1 : 1;
                if (JointInspectionActive && spanSide != 0) seconds = (spanSide < 0 ? span.First : span.End) / 60f;
                GUIUtility.hotControl = control; e.Use();
            }
            if (draggingSpan == null || GUIUtility.hotControl != control) return;
            if (e.type == EventType.MouseDrag)
            {
                int delta = frameAt - spanPointer;
                bool snap = obj.Target == VisualTarget.Effect && !e.shift && spanSide != 0;
                float pixelsPerFrame = row.width / (length * 60f);
                if (spanSide <= 0) draggingSpan.First = snap ? SnapEffectEdge(spanStart + delta, 0, spanEnd - 1, pixelsPerFrame)
                    : Mathf.Clamp(spanStart + delta, 0, spanSide == 0 ? int.MaxValue : spanEnd - 1);
                if (spanSide >= 0) draggingSpan.End = snap ? SnapEffectEdge(spanEnd + delta, spanStart + 1, int.MaxValue, pixelsPerFrame)
                    : spanSide == 0 ? draggingSpan.First + spanEnd - spanStart : Mathf.Max(spanStart + 1, spanEnd + delta);
                if (JointInspectionActive) seconds = (spanSide > 0 ? draggingSpan.End : draggingSpan.First) / 60f;
                e.Use(); Repaint();
            }
            if (e.type == EventType.MouseUp || e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (e.type == EventType.KeyDown) Undo.RevertAllDownToGroup(spanUndo); else Undo.CollapseUndoOperations(spanUndo);
                draggingSpan = null; GUIUtility.hotControl = 0; e.Use();
            }
        }
        private void DrawPoseInspector(int fixedJoint = -1)
        {
            int joint = fixedJoint >= 0 ? fixedJoint : editControl;
            if (viewport != null && GUILayout.Button("返回上个视角", WorkbenchChrome.Small)) viewport.RestoreView();
            if (viewport != null)
            {
                if (GUILayout.Button(viewport.PreviewHit < 0 ? "在此帧预览受击" : $"取消模拟受击 · {ActionVisuals.Frame(viewport.PreviewHit)}f", WorkbenchChrome.Small))
                    viewport.PreviewHit = viewport.PreviewHit < 0 ? seconds : -1f;
            }
            DrawPoseTools(fixedJoint);
            if (fixedJoint < 0) { DrawBoneTree(); joint = editControl; }
            if (Sword) DrawTrajectoryTools(null);
            using (new EditorGUILayout.HorizontalScope())
            {
                localAxes = GUILayout.Toggle(localAxes, localAxes ? "本地轴" : "世界轴", WorkbenchChrome.Standard);
                angleSnap = GUILayout.Toggle(angleSnap, "15° 吸附", WorkbenchChrome.Standard);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("复制姿势", WorkbenchChrome.Standard))
                { clipboardPose = poseDirty ? poseDraft : SampleCurrentPose(); clipboardJoint = joint; poseClipboard = Id; }
                using (new EditorGUI.DisabledScope(poseClipboard == null))
                {
                    if (GUILayout.Button("贴关节", WorkbenchChrome.Standard)) ChangePoseDraft(SetControl(poseDirty ? poseDraft : SampleCurrentPose(), joint, rotateControl, ControlValue(clipboardPose, clipboardJoint, rotateControl)));
                    if (GUILayout.Button("贴全身", WorkbenchChrome.Standard)) ChangePoseDraft(clipboardPose);
                }
            }
        }
        private RigAdjustment SampleCurrentPose() => (Sword && action < 4 ? Shown.Get((SwordMove)action).Score : Visuals?.Pose)?.SamplePose(seconds) ?? default;
        private void DrawSideSplitter(bool left)
        {
            var rect = GUILayoutUtility.GetRect(4,4,GUILayout.Width(4),GUILayout.ExpandHeight(true));
            WorkbenchChrome.Paint(new Rect(rect.center.x, rect.y, 1f, rect.height), WorkbenchChrome.Divider);
            EditorGUIUtility.AddCursorRect(rect,MouseCursor.ResizeHorizontal);
            int control = GUIUtility.GetControlID(FocusType.Passive, rect);
            var e = Event.current;
            if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition))
            { GUIUtility.hotControl = control; e.Use(); }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag)
            { if (left) leftWidth = Mathf.Clamp(leftWidth + e.delta.x,120,360); else rightWidth = Mathf.Clamp(rightWidth - e.delta.x,185,420); e.Use(); Repaint(); }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
        }
    }
}
