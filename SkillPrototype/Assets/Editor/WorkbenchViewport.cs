using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport : IDisposable
    {
        private static readonly string[] Angles = { "斜视", "侧视", "俯视", "正面" };
        private static readonly string[] MotionPatterns = { "持续输入", "松键制动", "后退转前进" };
        private static readonly Vector2[] ViewAngles =
        {
            new Vector2(-145f, 34f), new Vector2(-90f, 12f),
            new Vector2(0f, 90f), new Vector2(180f, 8f)
        };
        private static readonly Color TargetColor = new Color(1f, .75f, .43f);
        private static readonly Color ReachColor = new Color(.31f, .93f, .82f);
        private static readonly Color ShotColor = new Color(1f, .51f, .70f);
        private static readonly Color GhostColor = new Color(.52f, .86f, 1f, .16f);
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);

        private PreviewRenderUtility renderer;
        private PracticeGame game;
        private FighterArt fighter;
        private DummyArt dummy;
        private Material guideMaterial;
        private LineRenderer targetRing, gunTargetLine, muzzleAxis, motionLine, bladeTrace;
        private readonly List<LineRenderer> volleyLines = new List<LineRenderer>(8);
        private readonly LineRenderer[] feet = new LineRenderer[2];
        private Renderer[] fighterViews, dummyViews;
        private MeshFilter[] poseParts;
        private readonly List<(Mesh mesh, Matrix4x4 matrix)> ghost = new List<(Mesh, Matrix4x4)>();
        private readonly MaterialPropertyBlock ghostTint = new MaterialPropertyBlock();
        private CombatPresentation presentation;
        private RigAdjustment? editPose;
        private Action<RigAdjustment> poseChanged;
        private Action<int> poseSelected;
        private int poseControl = -1;
        private bool rotatePose;
        internal bool ScaleObject;
        internal string VisualKey, HiddenObject, SoloEffect;
        internal Action ExitSolo;
        internal float PreviewHit = -1;
        internal WorkbenchEffectContact EffectPreviewContact { get; private set; }
        internal Transform InspectAttachment(string id) => fighter ? fighter.AttachmentTransform(id) : null;
        internal Transform InspectEffect(string id) => fighter ? fighter.EffectTransform(id) : null;
        internal bool LocalAxes = true, SnapAngle;
        internal VisualAttachment ActiveAttachment;
        internal Action EditAttachment;
        internal VisualSocket DropSocket { get; private set; }
        private Quaternion dragBasis, dragParent;
        private Vector3 attachmentStart, attachmentEuler, attachmentScale, dragAxis, fixedPivot;
        private float dragAngle, rotationStartAngle;
        private Vector3 rotationAxisInParent;
        private Quaternion rotationStart;
        private (string action, VisualAttachment attachment, int joint, Vector3 axis, Vector3 euler, float angle) lastRotation;
        private Vector2 previousDragPointer;
        private float accumulatedAngle;
        private bool transformCtrlHeld, rotationSnapActive;
        private bool orbitPointerMoved;
        private Quaternion previousOrbit = PresetRotation(0);
        internal void RestoreView()
        {
            var old = orbit; orbit = previousOrbit; previousOrbit = old;
            cameraAngle = -1; cameraPan = Vector3.zero; focusJoint = false;
        }
        internal void FrameScene(bool useSelection)
        {
            focusJoint = useSelection && (ActiveAttachment != null || poseControl >= 0);
            zoom = focusJoint ? .65f : 1f;
            cameraPan = Vector3.zero;
            cameraAngle = -1;
        }
        private bool focusJoint;
        private RigAdjustment poseDragValue;
        private Plane poseDragPlane;
        private int poseAxis = -1, rotationHandle = -1;
        private Vector2 dragScreenDirection;
        internal void SetPoseEditing(RigAdjustment? value, Action<RigAdjustment> changed, int selection, bool rotation, Action<int> selected = null)
        {
            editPose = value; poseChanged = changed; poseControl = selection; rotatePose = rotation;
            poseSelected = selected;
            if (fighter) fighter.EditorPoseOverride = value;
        }
        private int cameraAngle, dragControl;
        private Drag drag;
        internal bool TransformDragging => drag == Drag.Pose;
        private Rect previousRect = new Rect(0f, 0f, 300f, 210f);
        private Quaternion orbit = PresetRotation(0);
        private Vector3 cameraPan;
        internal Rect InputLocalClip, SceneToolsClip;
        private bool PointerInViewClip => InputLocalClip.width <= 0 || InputLocalClip.Contains(Event.current.mousePosition);
        private bool PointerVisible => PointerInViewClip && !SceneToolsClip.Contains(Event.current.mousePosition) &&
            (Event.current.type == EventType.ScrollWheel || !navigationPanel.Contains(Event.current.mousePosition));
        internal Vector3 CameraPanForCheck => cameraPan;
        private Rect localViewForInputCheck;
        private Vector2 localPoseForInputCheck;

        internal Rect ViewForCheck { get; private set; }
        internal Vector2 HandScreenPoint { get; private set; }
        private Vector3 dragStart, dragDirection;
        private float dragReach, dragScale;
        private float zoom = 1f;
        private bool showGuide = true, showTarget = true, showActor = true, showEffects = true;
        private bool showFeet, showGhost, showBlade;
        private bool showGunTarget = true, showMuzzleAxis = true, showVolley = true;
        private MotionPattern motionPattern;
        private float motionSpeed, distanceAfterRelease;
        private GunSequence gunSequence;
        private GunSettings sampledGun;
        private MovementSettings sampledMotion;
        private GunPreviewOptions sampledOptions;
        private string sampledGunEffects, sampledGunFeedback;
        private int sampledGunEffectLayers;
        private Vector3 sampledTarget;
        private float gunCursor, lastGunTime, gunRemainder;
        private ReachHandle reach;
        private PracticeSettingsData swordData;
        private Vector3 swordTarget;

        private enum Drag { None, Orbit, Pan, Target, Reach, Pose }
        private enum MotionPattern { Constant, Release, Reverse }

        private readonly struct ReachHandle
        {
            public readonly Vector3 Origin, Direction;
            public readonly float Effective, Authored;
            public Vector3 Tip => Origin + Direction * Effective;

            public ReachHandle(Vector3 origin, Vector3 direction, float effective, float authored)
            {
                Origin = origin;
                Direction = direction;
                Effective = effective;
                Authored = authored;
            }
        }

        public static float SecondJumpTime(MovementSettings motion) => PracticeGame.WorkbenchSecondJumpTime(motion);
        public const float MotionInputChangeTime = .45f;

        private static bool IsGroundMotion(string action) => action == "Walk" || action == "Run";

        public bool HasMotionInputChange(string action) => IsGroundMotion(action) && motionPattern != MotionPattern.Constant;
        public string MotionInputChangeLabel => motionPattern == MotionPattern.Release ? "松键" : "转为前进";

        public float SelectedMotionDuration(string action, MovementSettings motion)
        {
            if (!HasMotionInputChange(action)) return MotionDuration(action, motion);
            bool running = action == "Run";
            float maxSpeed = running ? motion.SprintSpeed : motion.WalkSpeed;
            float minBrake = running ? Mathf.Min(motion.SprintBraking, motion.WalkBraking) : motion.WalkBraking;
            float afterChange = motionPattern == MotionPattern.Reverse ? maxSpeed * motion.BackSpeed / minBrake + .35f
                : maxSpeed / minBrake + .12f;
            return Mathf.Max(1f, MotionInputChangeTime + afterChange);
        }

        public static float MotionDuration(string action, MovementSettings motion)
        {
            switch (action)
            {
                case "Life": return 4;
                case "Roll": return motion.Roll.Duration;
                case "Dash": return PracticeGame.StreakDuration;
                case "Walk":
                case "Run": return 1f;
                case "Jump": return motion.JumpDuration + PracticeGame.LandingDuration;
                case "ChargeJump":
                    return motion.JumpChargeSeconds
                    + Mathf.Sqrt(2f * motion.ChargedJumpApex / motion.RiseGravity)
                    + Mathf.Sqrt(2f * motion.ChargedJumpApex / motion.FallGravity) + PracticeGame.LandingDuration;
                case "DoubleJump":
                    float second = SecondJumpTime(motion);
                    float remainingRise = motion.RiseSeconds - second;
                    float jumpY = motion.JumpApex - .5f * motion.RiseGravity * remainingRise * remainingRise;
                    return second + Mathf.Sqrt(2f * motion.DoubleJumpApex / motion.RiseGravity)
                        + Mathf.Sqrt(2f * (jumpY + motion.DoubleJumpApex) / motion.FallGravity) + PracticeGame.LandingDuration;
                default: return 0f;
            }
        }

        public void SetPresentation(CombatPresentation value)
        {
            bool changed = !ReferenceEquals(presentation, value);
            presentation = value;
            if (game != null) game.SetPresentationOverride(value);
            if (changed) gunSequence = null;
        }

        public void Draw(Rect rect, string action, PracticeSettingsData data, float seconds, float charge,
            GunPreviewOptions gunOptions, ref Vector2 targetXZ, Action<float> setReach = null, bool showToolbar = true)
        {
            if (showToolbar && Event.current.type == EventType.Layout) rect = previousRect;
            if (rect.width < 40f || rect.height < 72f) return;
            previousRect = rect;

            bool sword = Enum.TryParse(action, out SwordMove move);
            GunKind gun = action == "Pistol" ? GunKind.Pistol : action == "MachineGun" ? GunKind.MachineGun : GunKind.None;
            bool groundMotion = IsGroundMotion(action);
            float top = showToolbar ? DrawToolbar(rect, gun != GunKind.None, groundMotion) : 0f;
            var view = new Rect(rect.x, rect.y + top, rect.width, rect.height - top);
            navigationPanel = ViewNavigationPanel(view);
            ViewForCheck = new Rect(GUIUtility.GUIToScreenPoint(view.min), GUIUtility.GUIToScreenPoint(view.max) - GUIUtility.GUIToScreenPoint(view.min));
            var target = new Vector3(targetXZ.x, 0f, targetXZ.y);
            Vector3 direction = TravelDirection(gunOptions);
            if (Event.current.type == EventType.Repaint)
            {
                localViewForInputCheck = view;
                RestorePreviewTransforms();
                EnsureScene(data);
                DrawSupportModel(action=="Life");
                fighter.PreviewRig=default;
                fighter.ContactSurfaces=Surfaces;
                fighter.ExternalVisualClock = true;
                fighter.HiddenAttachment = HiddenObject;
                fighter.SetContacts(null,false,false,0,presentation);
                fighter.SetVisualTime(presentation, VisualKey ?? action, seconds);
                fighter.EditorPoseOverride = editPose;
                CompleteClippingScan(data, action, gun, sword, move, gunOptions, direction, target, charge);
                bool arrow = presentation && presentation.SwordEquipment && presentation.SwordEquipment.FiresArrow(move);
                game.ShowSector = sword && data.Get(move).Score?.UseAttackShapes != true &&
                    (JointInspection ? showCollision && !arrow && move != SwordMove.Wave : showGuide);
                fighter.ClearEffectHistory();
                int historyStart = fighter.FirstEffectHistoryFrame(ActionVisuals.Frame(seconds));
                for (int frame = historyStart; frame < ActionVisuals.Frame(seconds); frame++)
                {
                    SampleTake(data, action, gun, sword, move, gunOptions, direction, target, charge, frame / 60f, false);
                    fighter.CaptureEffectPose();
                }
                SampleFrame(data, action, gun, sword, move, gunOptions, direction, target, charge, seconds);
                if (historyStart < int.MaxValue) fighter.CaptureEffectPose();
                EffectPreviewContact = PreviewHit >= 0f
                    ? new WorkbenchEffectContact(PreviewHit, dummy.transform.position, fighter.transform.forward, true)
                    : gun != GunKind.None ? game.SampledEffectContact : default;
                fighter.VisualContact = EffectPreviewContact;
                if (ReceiptEffectContacts != null) SampleReceiptContacts(seconds);
                else if (PreviewHit < 0f && gun != GunKind.None) game.CopyPreviewEffectContacts(fighter);
                else
                {
                    fighter.EffectContacts.Clear();
                    if (EffectPreviewContact.Valid) fighter.EffectContacts.Add(EffectPreviewContact);
                }
                fighter.VisualEffectMove = move;
                fighter.VisualEffectGun = gun == GunKind.None ? GunKind.Pistol : gun;
                fighter.ApplyEffectFrame(showEffects || SoloEffect != null, SoloEffect);
                if (PreviewHit >= 0f)
                {
                    dummy.ResetPose();
                    if (seconds >= PreviewHit)
                    { dummy.Strike(Vector3.forward, 1f, game.DummyChipEffect(false)); dummy.Tick(seconds - PreviewHit); }
                }
                ApplyPreviewTransforms();
                SetVisibility();
                if (sword) game.ShowWorkbenchPreviewArrow(!JointInspection || showProjectile);
                UpdateJointGuides(sword, move, data, seconds);
                SampleCollisionGuides(sword, move, data, seconds);

                Vector3 motionEnd = MotionEnd(data, action, direction, fighter.transform.position);
                reach = FindReach(data, action, gun, sword, move, direction);
                Vector3 actor = game.IsPosePreview ? fighter.PreviewFeet : fighter.transform.position;
                UpdateGuides(gun, sword, target, actor);
                if (drag != Drag.Target && drag != Drag.Reach && drag != Drag.Pose)
                    PlaceCamera(view, target, motionEnd, sword, move);
                Render(view);
                if (JointInspection) DrawJointGuides(view);
                DrawCollisionGuides(view);
                HandScreenPoint = GUIUtility.GUIToScreenPoint(Project(view, fighter.ControlPosition(2)));
            }

            int control = GUIUtility.GetControlID(FocusType.Passive, view);
            if (renderer == null) return;
            if (action=="Life") DrawRestGuides(view);
            if (DrawContactHandle(view)) return;
            bool collisionEditing = HandleCollisionGuide(view);
            bool trajectoryEditing = !collisionEditing && DrawTrajectoryOverlay(view);
            if (PointerVisible && view.Contains(Event.current.mousePosition))
            {
                DropSocket = VisualSocket.Ground;
                float nearest = 35;
                foreach (VisualSocket socket in new[] { VisualSocket.RightHand, VisualSocket.LeftHand, VisualSocket.Head, VisualSocket.Body })
                {
                    var distance = Vector2.Distance(Project(view, fighter.SocketTransform(socket).position), Event.current.mousePosition);
                    if (distance < nearest) { nearest = distance; DropSocket = socket; }
                }
                if (DragAndDrop.objectReferences.Length > 0 || DragAndDrop.paths.Length > 0 ||
                    DragAndDrop.GetGenericData("BladeLab.Workbench.BuiltinEffect") is int)
                {
                    var pos = DropSocket == VisualSocket.Ground ? Event.current.mousePosition : Project(view, fighter.SocketTransform(DropSocket).position);
                    DrawHandle(pos, Color.cyan, true, DropSocket switch { VisualSocket.RightHand => "挂到右手", VisualSocket.LeftHand => "挂到左手", VisualSocket.Head => "挂到头部", VisualSocket.Body => "挂到身体", _ => "放置道具" });
                }
                if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F && !EditorGUIUtility.editingTextField)
                { FrameScene(!Event.current.shift); Event.current.Use(); }
            }
            if (!trajectoryEditing && !collisionEditing)
            {
                if (PickPivot) PickInView(view);
                else PickCharacterJoint(view);
                if (ActiveAttachment != null ? EditAttachment != null : poseChanged != null && poseControl >= 0)
                    DrawPoseHandle(view, control);
                if (!PickPivot) PickInView(view);
            }
            bool reachVisible = ActiveAttachment == null && showGuide && reach.Effective > 0f && setReach != null;
            DrawHandles(view, control, ref targetXZ, target, reachVisible, setReach);
            if (groundMotion)
            {
                var stats = new Rect(view.x + 8f, view.y + 4f, view.width - 16f, 20f);
                string sample = $"实际速度 {motionSpeed:0.00} m/s";
                if (motionPattern == MotionPattern.Release) sample += $"  ·  松键后行程 {distanceAfterRelease:0.00} m";
                GUI.Label(stats, sample, EditorStyles.whiteMiniLabel);
            }
            if (view.height >= 100f && view.width >= 260f)
            {
                var hint = new Rect(view.x + 8f, view.yMax - 25f, view.width - 16f, 20f);
                GUI.Label(hint, reachVisible ? "中键平移 · 右键旋转 · 滚轮缩放"
                    : "Shift+右键平移 · 右键旋转 · 滚轮缩放", EditorStyles.whiteMiniLabel);
            }
            DrawViewNavigation();
        }

        internal Vector3 GroundSnapOffset(int control)
        {
            Vector3 point = fighter.ControlPosition(control);
            return fighter.transform.InverseTransformVector(Vector3.up * (-point.y));
        }

        private void DrawPoseHandle(Rect view, int control)
        {
            Event e = Event.current;
            string[] names = { "胸口", "头", "右腕", "左腕", "左踝", "右踝", "武器", "右肩", "右肘", "左肩", "左肘", "左髋", "左膝", "右髋", "右膝" };
            int[,] bones = { { 0, 1 }, { 0, 7 }, { 7, 8 }, { 8, 2 }, { 0, 9 }, { 9, 10 }, { 10, 3 }, { 0, 11 }, { 11, 12 }, { 12, 4 }, { 0, 13 }, { 13, 14 }, { 14, 5 }, { 2, 6 } };
            var attachment = ActiveAttachment == null ? null : TransformFor(ActiveAttachment);
            bool objectMode = ActiveAttachment != null;
            bool scaling = objectMode && ScaleObject;
            bool rotating = rotatePose && !scaling;
            if (objectMode && (!attachment || !attachment.gameObject.activeInHierarchy)) return;

            if (!objectMode && e.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                Handles.color = new Color(.42f, .88f, .88f, .65f);
                for (int b = 0; b < bones.GetLength(0); b++)
                    Handles.DrawAAPolyLine(2f, (Vector3)Project(view, fighter.ControlPosition(bones[b, 0])),
                        (Vector3)Project(view, fighter.ControlPosition(bones[b, 1])));
                Handles.EndGUI();
            }

            Vector3 point = objectMode ? attachment.TransformPoint(ActiveAttachment.Pivot) : fighter.ControlPosition(poseControl);
            var joint = objectMode ? null : PoseJoint();
            Quaternion basis = LocalAxes || scaling ? (objectMode ? attachment.rotation : joint.rotation) : Quaternion.identity;
            if (drag == Drag.Pose)
            {
                basis = dragBasis;
                if (rotating) point = fixedPivot;
            }
            Vector2 screen = Project(view, point);
            bool inside = PointerVisible && view.Contains(e.mousePosition);
            float centerDistance = Vector2.Distance(e.mousePosition, screen);
            int nearbyJoint = -1;
            int hoveredRotationHandle = -1;
            int hoveredAxis = -1;
            Vector2 screenDirection = Vector2.zero;
            if (!objectMode)
            {
                int nearest = -1;
                float nearestDistance = 12;
                for (int i = 0; i < names.Length; i++)
                {
                    Vector2 at = Project(view, fighter.ControlPosition(i));
                    if (!view.Contains(at)) continue;
                    float distance = Vector2.Distance(e.mousePosition, at);
                    if (i != poseControl) DrawHandle(at, new Color(.5f, .8f, .85f), false, inside && distance < 12 ? names[i] : "");
                    if (inside && distance < nearestDistance) { nearest = i; nearestDistance = distance; }
                }
                if (nearest != poseControl && centerDistance > 9) nearbyJoint = nearest;
                if (e.type == EventType.ContextClick && inside && !orbitPointerMoved)
                {
                    var menu = new WorkbenchMenu();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (Vector2.Distance(Project(view, fighter.ControlPosition(i)), e.mousePosition) > 24) continue;
                        int selected = i;
                        menu.AddItem(new GUIContent(names[i]), poseControl == i, () => poseSelected?.Invoke(selected));
                    }
                    if (menu.GetItemCount() > 0) { menu.ShowAsContext(); e.Use(); }
                }
            }

            localPoseForInputCheck = screen;
            if (!rotating && view.Contains(screen))
                DrawHandle(screen, new Color(.98f, .67f, .32f), drag == Drag.Pose && poseAxis < 0,
                    (objectMode ? ActiveAttachment.Name : names[poseControl]) + (scaling ? " · 缩放" : " · 移动"));
            if (rotating)
            {
                if (inside && drag == Drag.None) hoveredRotationHandle = PickRotationBall(view, point, basis);
                if (hoveredRotationHandle >= 0) screenDirection = RotationDragDirection(view, point, basis, hoveredRotationHandle);
                DrawRotationAngle(view);
                if (hoveredRotationHandle >= 0) hoveredAxis = hoveredRotationHandle / 2;
            }
            else
                hoveredAxis = DrawTransformAxes(view, point, basis, inside, scaling, out screenDirection);

            if (e.type == EventType.MouseDown && e.button == 0 && inside && drag == Drag.None)
            {
                if (nearbyJoint >= 0 && hoveredAxis < 0)
                {
                    poseSelected?.Invoke(nearbyJoint);
                    e.Use();
                    return;
                }
                if (hoveredAxis < 0 && (rotating || centerDistance >= 12))
                {
                    if (!objectMode && rotating && centerDistance < 12) e.Use();
                    return;
                }
                GUIUtility.hotControl = control;
                poseAxis = hoveredAxis;
                rotationHandle = hoveredRotationHandle;
                dragScreenDirection = screenDirection;
                if (!objectMode) poseDragValue = editPose ?? fighter.CurrentAdjustment;
                dragBasis = basis;
                attachmentStart = ActiveAttachment?.Position ?? Vector3.zero;
                attachmentEuler = ActiveAttachment?.Euler ?? Vector3.zero;
                attachmentScale = ActiveAttachment?.Scale ?? Vector3.one;
                Vector3 authoredEuler = objectMode ? attachmentEuler : CombatWorkbench.ControlValue(poseDragValue, poseControl, true);
                rotationStart = Quaternion.Euler(authoredEuler);
                dragParent = (objectMode ? attachment.rotation : joint.rotation) * Quaternion.Inverse(rotationStart);
                if (objectMode) dragSpace = AttachmentSpace(ActiveAttachment, attachment, dragParent);
                fixedPivot = point;
                dragAxis = basis * NavigationAxes[Mathf.Max(0, poseAxis)];
                previousDragPointer = e.mousePosition;
                GUI.FocusControl(null);
                transformCtrlHeld = e.control;
                linearSnapActive = false;
                linearMoveInput = linearMoveApplied = Vector3.zero;
                linearScaleInput = 0;
                linearScaleApplied = 1f;
                linearGuideLength = TransformAxisLength(view);
                accumulatedAngle = 0;
                if (rotating)
                {
                    rotationSnapActive = false;
                    rotationAxisInParent = Quaternion.Inverse(dragParent) * dragAxis;
                    int jointIndex = objectMode ? -1 : poseControl;
                    bool continuing = lastRotation.action == VisualKey && lastRotation.attachment == ActiveAttachment
                        && lastRotation.joint == jointIndex && lastRotation.euler == authoredEuler
                        && Vector3.Dot(lastRotation.axis, rotationAxisInParent) > .9999f;
                    dragAngle = rotationStartAngle = continuing ? lastRotation.angle : SignedAxisAngle(rotationStart, rotationAxisInParent);
                }
                poseDragPlane = new Plane(renderer.camera.transform.forward, point);
                drag = Drag.Pose;
                e.Use();
            }
            if (drag != Drag.Pose || GUIUtility.hotControl != control) return;
            if (rotating ? HandleRotationDrag(e, objectMode) : HandleLinearTransformDrag(e, view, objectMode, scaling)) return;
            if (e.type == EventType.MouseUp || e.type == EventType.Ignore)
            {
                drag = Drag.None;
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        internal void DrawViewportToolbar(Rect rect, bool gun, bool groundMotion)
        {
            if (rect.width >= 200f) DrawToolbar(rect, gun, groundMotion);
        }

        private float DrawToolbar(Rect rect, bool gun, bool groundMotion)
        {
            const float rowHeight = WorkbenchChrome.BarHeight;
            float angleWidth = Mathf.Min(164f, rect.width * .51f);
            var cameras = new Rect(rect.x + 3f, rect.y + 1f, angleWidth, WorkbenchChrome.ControlHeight);
            bool wide = rect.width >= 605f;
            WorkbenchChrome.Paint(new Rect(rect.x, rect.y, rect.width, wide ? rowHeight : rowHeight * 2), WorkbenchChrome.BarColor);
            int next = GUI.Toolbar(cameras, cameraAngle, Angles, WorkbenchChrome.Tab);
            if (Event.current.type == EventType.ContextClick && cameras.Contains(Event.current.mousePosition))
            { var old = orbit; orbit = previousOrbit; previousOrbit = old; cameraAngle = -1; Event.current.Use(); }
            if (next != cameraAngle && next >= 0) { previousOrbit = orbit; focusJoint = false; cameraAngle = next; orbit = PresetRotation(next); zoom = 1f; cameraPan = Vector3.zero; }
            float visibilityWidth = Mathf.Min(48f, (rect.xMax - cameras.xMax - 7f) / 3f);
            var toggle = new Rect(cameras.xMax + 5f, cameras.y, visibilityWidth, WorkbenchChrome.ControlHeight);
            showActor = GUI.Toggle(toggle, showActor, "角色", WorkbenchChrome.Button);
            toggle.x += toggle.width;
            if (SoloEffect != null)
            {
                if (GUI.Button(toggle, new GUIContent("还原", "退出特效单独预览"), WorkbenchChrome.Secondary)) ExitSolo?.Invoke();
            }
            else showEffects = GUI.Toggle(toggle, showEffects, "特效", WorkbenchChrome.Button);
            toggle.x += toggle.width;
            showTarget = GUI.Toggle(toggle, showTarget, "靶子", WorkbenchChrome.Button);
            toggle = new Rect(wide ? toggle.xMax + 6f : cameras.x, wide ? cameras.y : cameras.y + rowHeight, 41f, WorkbenchChrome.ControlHeight);
            showGuide = GUI.Toggle(toggle, showGuide, "范围", WorkbenchChrome.Button);
            toggle.x += toggle.width;
            showFeet = GUI.Toggle(toggle, showFeet, "落脚", WorkbenchChrome.Button);
            toggle.x += toggle.width;
            toggle.width = 76f;
            showGhost = GUI.Toggle(toggle, showGhost, "前后帧残影", WorkbenchChrome.Button);
            toggle.x += toggle.width;
            toggle.width = 66f;
            showBlade = GUI.Toggle(toggle, showBlade, "刀锋轨迹", WorkbenchChrome.Button);
            var extra = new Rect(rect.x, rect.y + (wide ? rowHeight : rowHeight * 2), rect.width, WorkbenchChrome.ControlHeight);
            if (JointInspection)
            {
                WorkbenchChrome.Paint(new Rect(extra.x, extra.y, extra.width, rowHeight), WorkbenchChrome.BarColor);
                DrawJointGuideToggles(extra);
                extra.y += rowHeight;
            }
            if (!gun && !groundMotion) return extra.y - rect.y + 2f;
            WorkbenchChrome.Paint(new Rect(extra.x, extra.y, extra.width, rowHeight), WorkbenchChrome.BarColor);
            if (groundMotion)
                motionPattern = (MotionPattern)GUI.Toolbar(extra, (int)motionPattern, MotionPatterns, WorkbenchChrome.Tab);
            else
            {
                extra.width /= 3f;
                showGunTarget = GunGuideToggle(extra, showGunTarget, "鼠标目标", TargetColor);
                extra.x += extra.width;
                showMuzzleAxis = GunGuideToggle(extra, showMuzzleAxis, "实时枪口轴", ReachColor);
                extra.x += extra.width;
                showVolley = GunGuideToggle(extra, showVolley, "最近实弹", ShotColor);
            }
            return extra.yMax - rect.y + 3f;
        }

        private static bool GunGuideToggle(Rect rect, bool visible, string label, Color color)
        {
            bool next = GUI.Toggle(rect, visible, label, WorkbenchChrome.Button);
            if (visible && Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(rect.x + 4f, rect.yMax - 3f, rect.width - 8f, 2f), color);
            return next;
        }

        private void EnsureScene(PracticeSettingsData data)
        {
            if (renderer != null && game && fighter && dummy && renderer.camera) return;
            Dispose();
            CreatePreviewRenderer();
            var root = CreatePreviewFloor();
            BuildCombatScene(root, data);
        }

        private void CreatePreviewRenderer()
        {
            renderer = new PreviewRenderUtility();
            renderer.ambientColor = new Color(.31f, .37f, .40f);
            renderer.lights[0].transform.rotation = Quaternion.Euler(49f, -34f, 0f);
            renderer.lights[0].color = new Color(1f, .89f, .77f);
            renderer.lights[0].intensity = 1.14f;
            renderer.lights[1].transform.rotation = Quaternion.Euler(34f, 147f, 0f);
            renderer.lights[1].color = new Color(.58f, .78f, 1f);
            renderer.lights[1].intensity = .70f;

            Camera camera = renderer.camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.08f, .12f, .14f);
            camera.orthographic = true;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 120f;
        }

        private GameObject CreatePreviewFloor()
        {
            var root = EditorUtility.CreateGameObjectWithHideFlags("Combat workbench preview", HideFlags.HideAndDontSave);
            renderer.AddSingleGO(root);
            Transform floor = ArenaArtParts.Child(root.transform, "Workbench floor").transform;
            floor.localPosition = Vector3.down * .02f;
            floor.localScale = new Vector3(10f, 1f, 10f);
            floor.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("New-Plane.fbx");
            floor.gameObject.AddComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/PracticeFloor.mat");
            return root;
        }

        private void BuildCombatScene(GameObject root, PracticeSettingsData data)
        {
            var camera = renderer.camera;
            game = root.AddComponent<PracticeGame>();
            fighter = ArenaArtParts.Child(root.transform, "Workbench fighter").AddComponent<FighterArt>();
            dummy = ArenaArtParts.Child(root.transform, "Workbench target").AddComponent<DummyArt>();
            dummy.transform.position = Vector3.forward * 2.2f;
            fighter.Build();
            dummy.Build();
            fighterViews = fighter.GetComponentsInChildren<Renderer>(true);
            dummyViews = dummy.GetComponentsInChildren<Renderer>(true);
            var parts = new List<MeshFilter>();
            foreach (Renderer view in fighterViews)
                if (IsBody(view) && view.TryGetComponent(out MeshFilter part)) parts.Add(part);
            poseParts = parts.ToArray();
            game.InitializeWorkbench(fighter, dummy, camera, data);
            game.SetPresentationOverride(presentation);

            guideMaterial = new Material(Resources.Load<Shader>("PracticeSector")) { hideFlags = HideFlags.HideAndDontSave };
            targetRing = NewGuide(root.transform, "Target ground ring", TargetColor, .027f, 36, true);
            gunTargetLine = NewGuide(root.transform, "Mouse target direction", TargetColor, .019f, 2, false);
            muzzleAxis = NewGuide(root.transform, "Live barrel axis", ReachColor, .025f, 2, false);
            motionLine = NewGuide(root.transform, "Movement path", ReachColor, .026f, 2, false);
            bladeTrace = NewGuide(root.transform, "Sampled blade trajectory", new Color(1f, .80f, .43f, .82f), .032f, 13, false);
            ghostTint.SetColor("_Color", GhostColor);
            feet[0] = NewGuide(root.transform, "Left boot contact", ReachColor, .025f, 16, true);
            feet[1] = NewGuide(root.transform, "Right boot contact", TargetColor, .025f, 16, true);
        }

        private LineRenderer NewGuide(Transform parent, string name, Color color, float width, int count, bool loop)
        {
            var line = ArenaArtParts.Child(parent, name).AddComponent<LineRenderer>();
            line.sharedMaterial = guideMaterial;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_Color", color);
            line.SetPropertyBlock(tint);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = count;
            line.widthMultiplier = width;
            return line;
        }

        private void SampleFrame(PracticeSettingsData data, string action, GunKind gun, bool sword, SwordMove move,
            GunPreviewOptions options, Vector3 direction, Vector3 target, float charge, float seconds)
        {
            ghost.Clear();
            if (showGhost)
            {
                SampleTake(data, action, gun, sword, move, options, direction, target, charge, seconds + PracticeGame.StepSeconds, false);
                foreach (MeshFilter part in poseParts) if (part.gameObject.activeInHierarchy) ghost.Add((part.sharedMesh, part.transform.localToWorldMatrix));
                float previous = Mathf.Max(0f, seconds - PracticeGame.StepSeconds);
                SampleTake(data, action, gun, sword, move, options, direction, target, charge, previous, false);
                foreach (MeshFilter part in poseParts)
                    if (part.gameObject.activeInHierarchy)
                        ghost.Add((part.sharedMesh, part.transform.localToWorldMatrix));
            }

            bladeTrace.enabled = showBlade && sword && seconds > 0f && (!JointInspection || !game.WorkbenchPreviewArrow);
            if (bladeTrace.enabled)
            {
                for (int i = 0; i < bladeTrace.positionCount - 1; i++)
                {
                    float time = Mathf.Max(0f, seconds - (bladeTrace.positionCount - 1 - i) * PracticeGame.StepSeconds);
                    if (fighter.ExternalVisualClock) fighter.SetVisualTime(presentation, VisualKey ?? action, time);
                    SampleSword(data, move, options, target, charge, time, false);
                    bladeTrace.SetPosition(i, fighter.BladeTipPosition);
                }
            }
            SampleTake(data, action, gun, sword, move, options, direction, target, charge, seconds);
            if (bladeTrace.enabled) bladeTrace.SetPosition(bladeTrace.positionCount - 1, fighter.BladeTipPosition);
        }

        private void SampleTake(PracticeSettingsData data, string action, GunKind gun, bool sword, SwordMove move,
            GunPreviewOptions options, Vector3 direction, Vector3 target, float charge, float seconds, bool sampleEffects = true)
        {
            if (fighter.ExternalVisualClock) fighter.SetVisualTime(presentation, VisualKey ?? action, seconds);
            if (gun != GunKind.None) SampleGun(data, gun, options, target, seconds);
            else if (sword) SampleSword(data, move, options, target, charge, seconds, sampleEffects);
            else SampleMotion(data, action, direction, target, seconds);
        }

        private static bool IsBody(Renderer view) => view.shadowCastingMode != ShadowCastingMode.Off;

        private void SetVisibility()
        {
            bool nativeEffectsVisible = showEffects && SoloEffect == null;
            foreach (Renderer view in fighterViews) if (view) view.forceRenderingOff = IsBody(view) ? (!fighter.IsEquipmentRenderer(view) && (fighter.HasCharacter || !fighter.BodyVisible)) || !showActor : !nativeEffectsVisible;
            foreach (Renderer view in dummyViews) view.forceRenderingOff = IsBody(view) ? !showTarget : !nativeEffectsVisible;
            game.SetWorkbenchEffectsVisible(nativeEffectsVisible);
            if (SoloEffect != null) fighter.UnmaskEffectLayer(SoloEffect);
        }

        private void SampleGun(PracticeSettingsData data, GunKind gun, GunPreviewOptions options, Vector3 target, float seconds)
        {
            swordData = null;
            GunSettings tune = data.GetGun(gun);
            string effects = JsonUtility.ToJson(game.Presentation.Effects);
            string feedback = JsonUtility.ToJson(game.Presentation.Feedback);
            int layerOverrides = (fighter.ReplacesEffect(BuiltinWorkbenchEffect.Tracer) ? 1 : 0)
                | (fighter.ReplacesEffect(BuiltinWorkbenchEffect.GunImpact) ? 2 : 0)
                | (fighter.ReplacesEffect(BuiltinWorkbenchEffect.WoodChips) ? 4 : 0)
                | (fighter.ReplacesEffect(BuiltinWorkbenchEffect.Muzzle) ? 8 : 0);
            bool changed = gunSequence == null || game.SelectedGun != gun || !tune.Equals(sampledGun)
                || !data.Motion.Equals(sampledMotion) || !options.Equals(sampledOptions) || target != sampledTarget
                || effects != sampledGunEffects || feedback != sampledGunFeedback || layerOverrides != sampledGunEffectLayers;
            if (!changed && seconds == lastGunTime) return;

            if (changed || seconds < lastGunTime || gunRemainder > .0000002f)
            {
                if (changed) gunSequence = new GunSequence(options, tune, gun);
                sampledGun = tune;
                sampledMotion = data.Motion;
                sampledOptions = options;
                sampledTarget = target;
                sampledGunEffects = effects;
                sampledGunFeedback = feedback;
                sampledGunEffectLayers = layerOverrides;
                game.SelectGun(gun);
                game.ResetWorkbenchTake(data, target);
                gunSequence.Prepare(game, Vector3.zero, Quaternion.identity, target, game.CaptureGunSequenceSeed());
                gunCursor = -1f;
            }

            float end = Mathf.Clamp(seconds, 0f, gunSequence.Duration);
            gunSequence.PlayTo(game, target, ref gunCursor, end);
            gunRemainder = end - gunCursor;
            if (gunRemainder > .0000002f) gunSequence.SampleMotion(game, target, gunRemainder);
            lastGunTime = seconds;
        }

        private void SampleSword(PracticeSettingsData data, SwordMove move, GunPreviewOptions options,
            Vector3 target, float charge, float seconds, bool sampleEffects = true)
        {
            gunSequence = null;
            if (swordData != data || swordTarget != target || game.SelectedMove != move)
            {
                game.SelectMove(move);
                game.ResetWorkbenchTake(data, target);
                swordData = data;
                swordTarget = target;
            }
            game.SampleWorkbenchSword(move, options, charge, seconds, sampleEffects);
        }

        private void SampleMotion(PracticeSettingsData data, string action, Vector3 direction, Vector3 target, float seconds)
        {
            swordData = null;
            gunSequence = null;
            game.SelectGun(GunKind.None);
            game.ResetWorkbenchTake(data, target);
            seconds = Mathf.Clamp(seconds, 0f, SelectedMotionDuration(action, data.Motion));
            switch (action)
            {
                case "Life": PreviewRest(seconds);break;
                case "Roll":
                    fighter.transform.rotation = Quaternion.LookRotation(direction == Vector3.zero ? Vector3.forward : direction);
                    game.BeginRollPreview(seconds);
                    break;
                case "Dash":
                    game.TryDashTo((direction == Vector3.zero ? Vector3.forward : direction) * data.DashRange);
                    game.AdvanceWorkbenchMotion(seconds, Vector3.zero, false);
                    break;
                case "Walk":
                case "Run":
                    SampleGroundMotion(seconds, direction == Vector3.zero ? Vector3.forward : direction, action == "Run");
                    break;
                case "Jump":
                    game.TryJump(direction);
                    game.AdvanceWorkbenchMotion(seconds, direction, false);
                    break;
                case "DoubleJump":
                    game.TryJump(direction);
                    float secondJump = SecondJumpTime(data.Motion);
                    game.AdvanceWorkbenchMotion(Mathf.Min(seconds, secondJump), direction, false);
                    if (seconds < secondJump) break;
                    game.TryJump(direction);
                    game.AdvanceWorkbenchMotion(seconds - secondJump, direction, false);
                    break;
                case "ChargeJump":
                    game.BeginChargedJump(direction);
                    float release = data.Motion.JumpChargeSeconds;
                    game.AdvanceWorkbenchMotion(Mathf.Min(seconds, release), Vector3.zero, false);
                    if (seconds < release) break;
                    game.ReleaseChargedJump(direction);
                    game.AdvanceWorkbenchMotion(seconds - release, direction, false);
                    break;
            }
        }

        private void SampleGroundMotion(float seconds, Vector3 direction, bool sprint)
        {
            distanceAfterRelease = 0f;
            switch (motionPattern)
            {
                case MotionPattern.Release:
                    game.AdvanceWorkbenchMotion(Mathf.Min(seconds, MotionInputChangeTime), direction, sprint);
                    float remaining = seconds - MotionInputChangeTime;
                    while (remaining > .000001f)
                    {
                        Vector3 from = fighter.transform.position;
                        float tick = game.WorldVelocity.sqrMagnitude > .000001f ? Mathf.Min(remaining, PracticeGame.StepSeconds) : remaining;
                        game.AdvanceWorkbenchMotion(tick, Vector3.zero, false);
                        distanceAfterRelease += Vector3.Distance(from, fighter.transform.position);
                        remaining -= tick;
                    }
                    break;
                case MotionPattern.Reverse:
                    game.AdvanceWorkbenchMotion(Mathf.Min(seconds, MotionInputChangeTime), Vector3.back, sprint);
                    game.AdvanceWorkbenchMotion(Mathf.Max(0f, seconds - MotionInputChangeTime), Vector3.forward, sprint);
                    break;
                default:
                    game.AdvanceWorkbenchMotion(seconds, direction, sprint);
                    break;
            }
            motionSpeed = game.WorldVelocity.magnitude;
        }

        private static Vector3 TravelDirection(GunPreviewOptions options)
        {
            if (options.Gait == GunPreviewGait.Standing) return Vector3.zero;
            if (options.Gait == GunPreviewGait.Backward) return Vector3.back;
            return options.Side < 0 ? Vector3.left : Vector3.right;
        }

        private Vector3 MotionEnd(PracticeSettingsData data, string action, Vector3 direction, Vector3 actual)
        {
            if (IsGroundMotion(action) && motionPattern == MotionPattern.Reverse) direction = Vector3.forward;
            if (direction == Vector3.zero && (action == "Dash" || action == "Roll" || action == "Walk" || action == "Run"))
                direction = Vector3.forward;
            switch (action)
            {
                case "Roll": return direction * data.Motion.Roll.Distance;
                case "Dash": return direction * data.DashRange;
                case "Walk": return direction * data.Motion.WalkSpeed;
                case "Run": return direction * data.Motion.SprintSpeed;
                default: return actual;
            }
        }

        private ReachHandle FindReach(PracticeSettingsData data, string action, GunKind gun, bool sword, SwordMove move,
            Vector3 direction)
        {
            if (sword)
            {
                SlashSettings settings = data.Get(move);
                Vector3 origin = game.SwordGuideOrigin;
                Vector3 forward = fighter.transform.forward;
                if (move != SwordMove.Wave && move != SwordMove.Spin)
                {
                    origin += settings.HitOffset(forward);
                    forward = Quaternion.AngleAxis(settings.HitYaw, Vector3.up) * forward;
                }
                return new ReachHandle(origin, forward, game.PreviewFootprint.Reach,
                    move == SwordMove.Wave ? settings.WaveRange : settings.Radius);
            }
            if (gun != GunKind.None)
            {
                GunTrajectory path = game.CurrentGunAim.Trajectory;
                return new ReachHandle(new Vector3(path.Origin.x, .03f, path.Origin.z), path.Direction, path.Range, path.Range);
            }
            float distance = action == "Roll" ? data.Motion.Roll.Distance : action == "Dash" ? data.DashRange : 0f;
            return new ReachHandle(Vector3.zero, direction == Vector3.zero ? Vector3.forward : direction, distance, distance);
        }

        private void UpdateGuides(GunKind gun, bool sword, Vector3 target, Vector3 actor)
        {
            targetRing.enabled = showTarget && showGuide;
            if (targetRing.enabled) PlaceRing(targetRing, target, .44f, .44f);

            UpdateGunGuides(gun != GunKind.None, target);
            Vector3 groundActor = new Vector3(actor.x, .044f, actor.z);
            motionLine.enabled = showGuide && !sword && gun == GunKind.None && groundActor.sqrMagnitude > .01f;
            if (motionLine.enabled)
            {
                motionLine.SetPosition(0, Vector3.up * .044f);
                motionLine.SetPosition(1, groundActor);
            }
            for (int i = 0; i < feet.Length; i++)
            {
                bool planted = fighter.GetFootSupport(i == 0, out Vector3 sole);
                feet[i].enabled = showFeet && (planted || sole.y < .105f);
                if (feet[i].enabled) PlaceRing(feet[i], sole, .090f, .155f);
            }

            if (sword) game.RefreshWorkbenchGuides();
        }

        private void UpdateGunGuides(bool gun, Vector3 target)
        {
            gunTargetLine.enabled = gun && showGuide && showGunTarget;
            muzzleAxis.enabled = gun && showGuide && showMuzzleAxis;
            if (gunTargetLine.enabled)
            {
                gunTargetLine.SetPosition(0, fighter.GunMuzzlePosition);
                gunTargetLine.SetPosition(1, target + Vector3.up * .04f);
            }
            if (muzzleAxis.enabled)
            {
                muzzleAxis.SetPosition(0, fighter.GunMuzzlePosition);
                muzzleAxis.SetPosition(1, fighter.GunMuzzlePosition + fighter.GunBarrelAxis * 2.4f);
            }

            int pellets = gun && (JointInspection ? showProjectile : showGuide && showVolley) ? game.WorkbenchVolleyCount : 0;
            while (volleyLines.Count < pellets)
                volleyLines.Add(NewGuide(game.transform, "Last fired pellet path", ShotColor, .030f, 33, false));
            for (int pellet = 0; pellet < volleyLines.Count; pellet++)
            {
                LineRenderer line = volleyLines[pellet];
                line.enabled = pellet < pellets;
                if (!line.enabled) continue;
                GunTrajectory path = game.WorkbenchPelletPath(pellet, out float span);
                for (int i = 0; i < line.positionCount; i++)
                    line.SetPosition(i, path.Position(span * i / (line.positionCount - 1)));
            }
        }

        private static void PlaceRing(LineRenderer line, Vector3 center, float width, float length)
        {
            center.y = .041f;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = (2f * Mathf.PI) * i / line.positionCount;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * width, 0f, Mathf.Sin(angle) * length));
            }
        }

        private void PlaceCamera(Rect view, Vector3 target, Vector3 motionEnd, bool sword, SwordMove move)
        {
            Camera camera = renderer.camera;
            Vector3 actor = game.IsPosePreview ? fighter.PreviewFeet : fighter.transform.position;
            var bounds = new Bounds(Vector3.up * .85f, new Vector3(1.5f, 1.7f, 1.5f));
            bounds.Encapsulate(actor + Vector3.up * 1.8f);
            bounds.Encapsulate(motionEnd + Vector3.up * 1.3f);
            if (showTarget) bounds.Encapsulate(target + Vector3.up * 1.6f);
            if (showGuide && !sword && reach.Effective > 0f) bounds.Encapsulate(reach.Tip);
            if (showGuide && sword)
            {
                Vector3 origin = reach.Origin;
                float radius = reach.Effective;
                bounds.Encapsulate(origin);
                bounds.Encapsulate(reach.Tip);
                if (move == SwordMove.Spin) bounds.Encapsulate(origin - reach.Direction * radius);
                if (move == SwordMove.Spin || move == SwordMove.Horizontal)
                {
                    float edge = move == SwordMove.Spin ? 90f : Mathf.Min(90f, game.PreviewFootprint.Angle * .5f);
                    bounds.Encapsulate(origin + Quaternion.AngleAxis(edge, Vector3.up) * reach.Direction * radius);
                    bounds.Encapsulate(origin + Quaternion.AngleAxis(-edge, Vector3.up) * reach.Direction * radius);
                }
            }
            Quaternion rotation = orbit;
            Vector3? selectionCenter = ActiveAttachment != null ? TransformFor(ActiveAttachment)?.position :
                poseControl >= 0 ? fighter.ControlPosition(poseControl) : null;
            Vector3 center = (focusJoint ? selectionCenter ?? bounds.center : bounds.center) + cameraPan;
            camera.transform.SetPositionAndRotation(center + rotation * Vector3.back * 35f, rotation);
            camera.transform.position += game.CameraShake;
            camera.aspect = view.width / view.height;
            Vector3 extents = bounds.extents;
            Vector3 right = camera.transform.right, up = camera.transform.up;
            float halfWidth = Mathf.Abs(right.x) * extents.x + Mathf.Abs(right.y) * extents.y + Mathf.Abs(right.z) * extents.z;
            float halfHeight = Mathf.Abs(up.x) * extents.x + Mathf.Abs(up.y) * extents.y + Mathf.Abs(up.z) * extents.z;
            camera.orthographicSize = Mathf.Max(1.45f, Mathf.Max(halfHeight, halfWidth / camera.aspect) * 1.13f) * zoom;
        }

        private void Render(Rect view)
        {
            renderer.BeginPreview(view, GUIStyle.none);
            Texture texture;
            try
            {
                foreach (var (mesh, matrix) in ghost)
                    renderer.DrawMesh(mesh, matrix, guideMaterial, 0, ghostTint);
                DrawDropGhost();
                DrawWorldRotationGizmo(view);
                renderer.Render(false, false);
            }
            finally { texture = renderer.EndPreview(); }
            GUI.DrawTexture(view, texture, ScaleMode.StretchToFill, false);
        }

        private void DrawHandles(Rect view, int control, ref Vector2 targetXZ, Vector3 target, bool reachVisible, Action<float> setReach)
        {
            Vector2 targetPoint = Project(view, target + Vector3.up * .03f);
            Vector2 reachPoint = Project(view, reach.Tip);
            bool targetHandle = showTarget && ActiveAttachment == null;
            bool targetHit = targetHandle && Vector2.Distance(Event.current.mousePosition, targetPoint) < 14f;
            bool reachHit = reachVisible && Vector2.Distance(Event.current.mousePosition, reachPoint) < 13f;
            if (targetHandle && view.Contains(targetPoint)) DrawHandle(targetPoint, TargetColor, targetHit, "靶点");
            if (reachVisible && view.Contains(reachPoint)) DrawHandle(reachPoint, ReachColor, reachHit, "范围");

            Event e = Event.current;
            bool inside = view.Contains(e.mousePosition) && PointerVisible;
            if (e.type == EventType.MouseDown && inside && (e.button == 2 || e.button == 1 || e.button == 0 && (reachHit || targetHit)))
            {
                if (e.button == 1) orbitPointerMoved = false;
                GUIUtility.hotControl = dragControl = control;
                drag = e.button == 2 || e.button == 1 && e.shift ? Drag.Pan : e.button == 1 ? Drag.Orbit : targetHit ? Drag.Target : Drag.Reach;
                if (drag == Drag.Reach)
                {
                    Ray ray = ScreenRay(view, e.mousePosition);
                    Ground.Raycast(ray, out float distance);
                    dragStart = ray.GetPoint(distance);
                    dragDirection = reach.Direction;
                    dragReach = reach.Authored;
                    dragScale = reach.Authored / reach.Effective;
                }
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && drag != Drag.None && GUIUtility.hotControl == dragControl)
            {
                if (drag == Drag.Pan)
                {
                    orbitPointerMoved = true;
                    Camera c = renderer.camera;
                    cameraPan += (c.transform.up * e.delta.y - c.transform.right * e.delta.x) * (2f * c.orthographicSize / view.height);
                }
                else if (drag == Drag.Orbit)
                {
                    orbitPointerMoved = true;
                    ApplyOrbit(OrbitFromPointer(orbit, e.delta));
                }
                else
                {
                    Ray ray = ScreenRay(view, e.mousePosition);
                    if (Ground.Raycast(ray, out float distance))
                    {
                        Vector3 world = ray.GetPoint(distance);
                        if (drag == Drag.Reach)
                            setReach?.Invoke(dragReach + Vector3.Dot(world - dragStart, dragDirection) * dragScale);
                        else if (drag == Drag.Target)
                            targetXZ = new Vector2(Mathf.Clamp(world.x, -PracticeGame.ArenaHalfWidth, PracticeGame.ArenaHalfWidth),
                                Mathf.Clamp(world.z, -PracticeGame.ArenaHalfDepth, PracticeGame.ArenaHalfDepth));
                    }
                }
                GUI.changed = true;
                e.Use();
            }
            else if ((e.type == EventType.MouseUp || e.type == EventType.Ignore) && drag != Drag.None && GUIUtility.hotControl == dragControl)
            {
                GUIUtility.hotControl = 0;
                drag = Drag.None;
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && inside)
            {
                zoom = Mathf.Clamp(zoom * Mathf.Pow(1.08f, e.delta.y), .28f, 3.8f);
                cameraAngle = -1;
                GUI.changed = true;
                e.Use();
            }
        }

        private static void DrawHandle(Vector2 point, Color color, bool hover, string label)
        {
            Rect button = new Rect(point.x - 5f, point.y - 5f, 10f, 10f);
            EditorGUIUtility.AddCursorRect(new Rect(point.x - 14f, point.y - 14f, 28f, 28f), MouseCursor.MoveArrow);
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(new Rect(button.x - 2f, button.y - 2f, 14f, 14f), new Color(.07f, .12f, .13f));
            EditorGUI.DrawRect(button, hover ? Color.white : color);
            GUI.Label(new Rect(point.x + 10f, point.y - 10f, 120f, 20f), label, EditorStyles.whiteMiniLabel);
        }

        private Vector2 Project(Rect view, Vector3 world)
        {
            Vector3 point = renderer.camera.WorldToViewportPoint(world);
            return new Vector2(view.x + point.x * view.width, view.y + (1f - point.y) * view.height);
        }

        private Ray ScreenRay(Rect view, Vector2 point)
            => renderer.camera.ViewportPointToRay(new Vector3((point.x - view.x) / view.width, 1f - (point.y - view.y) / view.height));

        private sealed class SkeletonInputCheck : EditorWindow
        {
            internal WorkbenchViewport Preview;
            internal RigAdjustment Pose;
            internal bool Changed;
            internal bool Rotate = true;
            internal int Joint = 7;
            internal bool JointsActive = true;
            internal bool RestPreview;
            private Vector2 target = new Vector2(0, 1.8f);
            private PracticeSettingsData settings;
            private void OnEnable() { Preview = new WorkbenchViewport(); settings = PracticeSettingsData.FromShared(SlashSettings.Default, false); }
            private void OnGUI()
            {
                Preview.SetPoseEditing(Changed ? (RigAdjustment?)Pose : null,
                    JointsActive ? p => { Pose = p; Changed = true; } : (Action<RigAdjustment>)null,
                    Joint, Rotate, joint => { Joint = joint; JointsActive = true; Preview.ActiveAttachment = null; });
                Preview.Draw(new Rect(0, 0, position.width, position.height), RestPreview?"Life":"Horizontal", settings, RestPreview?1.25f:.2f, 0,
                    new GunPreviewOptions(), ref target, null);
            }
            private void OnDisable() => Preview.Dispose();
        }

        internal static void VerifyPoseInput()
        {
            var window = ScriptableObject.CreateInstance<SkeletonInputCheck>();
            try
            {
                window.minSize = new Vector2(800, 640);
                window.ShowUtility();
                window.position = new Rect(50, 50, 800, 640);
                GUIUtility.hotControl = 0;
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
                var preview = window.Preview;
                Rect view = preview.localViewForInputCheck;
                Vector2 center = preview.localPoseForInputCheck;
                void DragPointer(Vector2 start, Vector2 end)
                {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = start });
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = end, delta = end - start });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = end });
                }
                DragPointer(center, center + Vector2.right * 25);
                Verify(!window.Changed, "Dragging the joint center must not start rotation.");

                Vector3 jointCenter = preview.fighter.ControlPosition(window.Joint);
                Quaternion jointBasis = preview.PoseJoint().rotation;
                Vector2 jointEnd = preview.Project(view, RotationBallCenter(jointCenter, jointBasis, 1));
                Vector2 jointDirection = preview.RotationDragDirection(view, jointCenter, jointBasis, 1);
                DragPointer(jointEnd, jointEnd + jointDirection * 25);
                Verify(window.Changed && Mathf.Abs(preview.dragAngle - 25) < .01f,
                    "Dragging the three-dimensional ball must rotate the joint in a fixed direction.");

                var selection = new VisualAttachment { Target = VisualTarget.Character, Name = "角色", Pivot = Vector3.up };
                var untouched = new VisualAttachment { Target = VisualTarget.PracticeTarget, Name = "靶子" };
                preview.ActiveAttachment = selection;
                preview.EditAttachment = () => { };
                window.Rotate = false;
                window.SendEvent(new Event { type = EventType.Repaint });
                center = preview.localPoseForInputCheck;
                DragPointer(center, center + new Vector2(25, 10));
                Verify(selection.Position.sqrMagnitude > .0001f && untouched.Position == Vector3.zero,
                    "Moving must affect only the selected object.");
                preview.ScaleObject = true;
                window.SendEvent(new Event { type = EventType.Repaint });
                center = preview.localPoseForInputCheck;
                DragPointer(center, center + new Vector2(25, 0));
                Verify(selection.Scale.x > 1 && selection.Scale.x == selection.Scale.y && untouched.Scale == Vector3.one,
                    "The center scale handle must scale only the selected object uniformly.");

                preview.ScaleObject = false;
                preview.LocalAxes = false;
                selection.Position = Vector3.zero;
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector3 testPivot = preview.TransformFor(selection).TransformPoint(selection.Pivot);
                Vector2 xMoveTip = preview.axisTips[0];
                Vector2 movePixels = preview.Project(view, testPivot + Vector3.right) - preview.Project(view, testPivot);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = xMoveTip });
                Verify(preview.poseAxis == 0 && preview.TransformDragging, "The X move handle must select only the X ruler.");
                Vector2 moveEnd = xMoveTip + movePixels * .347f;
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = moveEnd });
                Verify(Mathf.Abs(preview.linearMoveApplied.x - .347f) < .0001f, "Move readout must use the drag origin.");
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.LeftControl });
                Verify(Vector3.Distance(preview.linearMoveApplied, Vector3.right * .3f) < .0001f
                    && Vector3.Distance(selection.Position, preview.dragSpace.MultiplyVector(Vector3.right * .3f)) < .0001f,
                    "Ctrl must snap the actual object translation on the selected axis.");
                window.SendEvent(new Event { type = EventType.Repaint });
                window.SendEvent(new Event { type = EventType.KeyUp, keyCode = KeyCode.LeftControl });
                moveEnd += movePixels * .019f;
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = moveEnd });
                Verify(Mathf.Abs(preview.linearMoveApplied.x - .319f) < .0001f, "Releasing Ctrl must continue from the snapped position.");
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = moveEnd });

                window.SendEvent(new Event { type = EventType.Repaint });
                center = preview.localPoseForInputCheck;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = center });
                float pointsPerMeter = view.height / (2f * preview.renderer.camera.orthographicSize);
                moveEnd = center + new Vector2(.31f, .22f) * pointsPerMeter;
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = moveEnd });
                Vector3 freeMove = preview.linearMoveApplied;
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.LeftControl });
                var expected = new Vector3(SnapLinear(freeMove.x), SnapLinear(freeMove.y), SnapLinear(freeMove.z));
                Verify(expected.sqrMagnitude > .01f && Vector3.Distance(preview.linearMoveApplied, expected) < .0001f,
                    "Ctrl must snap every component of the center translation.");
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = moveEnd });

                preview.ScaleObject = true;
                selection.Scale = new Vector3(2, 3, 4);
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector2 xScaleTip = preview.axisTips[0];
                Vector2 scalePixels = (xScaleTip - preview.localPoseForInputCheck).normalized;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = xScaleTip });
                Vector2 scaleEnd = xScaleTip + scalePixels * (Mathf.Log(1.26f) / .014f);
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = scaleEnd });
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.LeftControl });
                Verify(Mathf.Abs(preview.linearScaleApplied - 1.3f) < .0001f
                    && Vector3.Distance(selection.Scale, new Vector3(2.6f, 3, 4)) < .0001f,
                    "Ctrl must snap the selected scale axis relative to its initial scale.");
                window.SendEvent(new Event { type = EventType.Repaint });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = scaleEnd });

                selection.Scale = new Vector3(2, 3, 4);
                window.SendEvent(new Event { type = EventType.Repaint });
                center = preview.localPoseForInputCheck;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = center });
                scaleEnd = center + Vector2.right * (Mathf.Log(1.26f) / .014f);
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = scaleEnd, modifiers = EventModifiers.Control });
                Verify(Vector3.Distance(selection.Scale, new Vector3(2.6f, 3.9f, 5.2f)) < .0001f,
                    "Ctrl must snap all axes proportionally on the center scale handle.");
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = scaleEnd });

                preview.ScaleObject = false;
                preview.LocalAxes = false;
                preview.orbit = PresetRotation(2);
                window.Rotate = true;
                window.SendEvent(new Event { type = EventType.Repaint });
                center = preview.localPoseForInputCheck;
                Vector3 TargetPivot() => preview.TransformFor(selection).TransformPoint(selection.Pivot);
                Vector2 End(int handle) => preview.Project(view, RotationBallCenter(TargetPivot(), Quaternion.identity, handle));
                Vector2 Direction(int handle) => preview.RotationDragDirection(view, TargetPivot(), Quaternion.identity, handle);
                Vector2 positiveEnd = End(3), negativeEnd = End(2);
                Vector2 positiveDrag = Direction(3);
                DragPointer(negativeEnd, negativeEnd + positiveDrag * 25);
                Verify(preview.poseAxis == 1 && Mathf.Abs(preview.dragAngle + 25) < .01f,
                    "The opposite ball on the view-aligned Y axis must turn in the opposite direction.");
                selection.Euler = Vector3.zero;
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector2 pointer = positiveEnd;
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = pointer });
                Verify(preview.poseAxis == 1 && preview.TransformDragging, "The top view must capture the Y-axis end ball.");
                for (int i = 1; i <= 15; i++)
                {
                    pointer = positiveEnd + positiveDrag * (25 * i);
                    window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = pointer });
                    Verify(Mathf.Abs(preview.dragAngle - 25 * i) < .01f, $"Rotation changed direction at {preview.dragAngle:F1}°.");
                }
                float turn = preview.dragAngle - preview.rotationStartAngle;
                Vector3 rotatingPivot = preview.fixedPivot;
                Quaternion rotatingBasis = preview.dragBasis;
                var diameter = RotationDiameter(rotatingPivot, rotatingBasis, preview.poseAxis, turn);
                var firstBall = RotationBallCenter(rotatingPivot, rotatingBasis, 2, turn);
                var secondBall = RotationBallCenter(rotatingPivot, rotatingBasis, 3, turn);
                Verify(Vector3.Distance(secondBall, RotationBallCenter(rotatingPivot, rotatingBasis, 3)) > .05f,
                    "The active balls must turn with the object during a drag.");
                Verify(Vector3.Distance(diameter.MultiplyPoint3x4(Vector3.left * .5f), firstBall) < .00001f
                    && Vector3.Distance(diameter.MultiplyPoint3x4(Vector3.right * .5f), secondBall) < .00001f,
                    "The rotating diameter must join both ball centers.");
                window.SendEvent(new Event { type = EventType.Repaint });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = pointer });
                Verify(Mathf.Abs(Mathf.DeltaAngle(0, selection.Euler.y) - 15) < 1,
                    "Rotation must continue past a full turn and update the selected object.");

                Vector3 targetPivot = TargetPivot();
                var ballCenters = new Vector3[6];
                for (int handle = 0; handle < ballCenters.Length; handle++)
                {
                    int axis = handle / 2;
                    float angle = handle % 2 == 0 ? 180 : 0;
                    ballCenters[handle] = RotationBallCenter(targetPivot, Quaternion.identity, handle);
                    Vector3 ringPoint = targetPivot + RotationGuideFrame(Quaternion.identity, axis) * RotationGuidePoint(angle, RotationRadius);
                    Verify(Vector3.Distance(ballCenters[handle], ringPoint) < .00001f,
                        "Every sphere center must be on its three-dimensional ring.");
                }
                preview.orbit = PresetRotation(0);
                window.SendEvent(new Event { type = EventType.Repaint });
                for (int handle = 0; handle < ballCenters.Length; handle++)
                    Verify(Vector3.Distance(ballCenters[handle], RotationBallCenter(TargetPivot(), Quaternion.identity, handle)) < .00001f,
                        "Orbiting the camera must leave the world-space rotation balls in place.");
                Verify(Vector2.Distance(positiveEnd, End(3)) > 3f,
                    "Orbiting the camera must project the same sphere to a different screen position.");

                selection.Euler = Vector3.zero;
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector2 xEnd = End(1), xDrag = Direction(1);
                DragPointer(xEnd, xEnd + xDrag * 12);
                Verify(Mathf.Abs(preview.dragAngle - 12) < .01f && Mathf.Abs(selection.Euler.x - 12) < .01f,
                    "The first X drag must store and display 12 degrees.");
                window.SendEvent(new Event { type = EventType.Repaint });
                xEnd = End(1);
                xDrag = Direction(1);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = xEnd });
                Verify(Mathf.Abs(preview.dragAngle - 12) < .01f, "The next X drag must start at the stored angle.");
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0,
                    mousePosition = xEnd + xDrag * 3.6f, modifiers = EventModifiers.Control });
                Verify(Mathf.Abs(preview.dragAngle - 16) < .01f && Mathf.Abs(selection.Euler.x - 16) < .01f,
                    "Ctrl must snap the resulting absolute angle to a whole degree.");
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = xEnd + xDrag * 3.6f });

                window.SendEvent(new Event { type = EventType.Repaint });
                xEnd = End(1);
                xDrag = Direction(1);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = xEnd });
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = xEnd + xDrag * 2.4f });
                Verify(Mathf.Abs(preview.dragAngle - 18.4f) < .01f, "Without Ctrl, the angle must remain fractional.");
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.LeftControl });
                Verify(preview.rotationSnapActive && Mathf.Abs(preview.dragAngle - 18) < .01f,
                    "Pressing Ctrl mid-drag must snap even with a stationary pointer.");
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = xEnd + xDrag * 4.7f });
                Verify(Mathf.Abs(preview.dragAngle - 21) < .01f && Mathf.Abs(selection.Euler.x - 21) < .01f,
                    "The Ctrl key must keep snapping even if mouse events carry no modifier flag.");
                window.SendEvent(new Event { type = EventType.KeyUp, keyCode = KeyCode.LeftControl });
                Verify(!preview.rotationSnapActive && Mathf.Abs(preview.dragAngle - 21) < .01f,
                    "Releasing Ctrl must preserve the last snapped angle.");
                window.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = xEnd + xDrag * 5 });
                Verify(Mathf.Abs(preview.dragAngle - 21.3f) < .01f, "Unsnapped motion must continue from the last snapped angle.");
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = xEnd + xDrag * 5 });

                var hoverCenter = TargetPivot();
                var hoverLine = RotationRadiusLine(hoverCenter, Quaternion.identity, 1);
                Verify(Vector3.Distance(hoverLine.MultiplyPoint3x4(Vector3.left * .5f), hoverCenter) < .00001f
                    && Vector3.Distance(hoverLine.MultiplyPoint3x4(Vector3.right * .5f),
                        RotationBallCenter(hoverCenter, Quaternion.identity, 1)) < .00001f,
                    "The hover line must join only the center and the hovered ball.");

                preview.axisNavigation = false;
                preview.orbit = PresetRotation(2);
                window.SendEvent(new Event { type = EventType.Repaint });
                view = preview.localViewForInputCheck;
                var anchoredPanel = preview.navigationPanel;
                Verify(Mathf.Approximately(view.xMax - anchoredPanel.xMax, NavigationInset) &&
                    Mathf.Approximately(anchoredPanel.yMin - view.yMin, NavigationInset) &&
                    anchoredPanel.size == new Vector2(NavigationWidth, NavigationHeight),
                    $"The navigator must be anchored to the local rendered viewport. View={view}, navigator={anchoredPanel}.");
                var navigationCenter = ViewNavigationCenter(anchoredPanel);
                Vector2 cubeEdge = navigationCenter + new Vector2(18, 0);
                Quaternion coveredOrbit = preview.orbit;
                preview.InputLocalClip = new Rect(view.x, view.y, view.width * .5f, view.height);
                DragPointer(cubeEdge, cubeEdge);
                Verify(preview.navigationPanel == anchoredPanel && Quaternion.Angle(preview.orbit, coveredOrbit) < .01f,
                    "Blocking the navigator's pointer region must neither move the cube nor change the camera.");
                preview.InputLocalClip = default;
                var zoomBefore = preview.zoom;
                window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = navigationCenter, delta = Vector2.up });
                Verify(preview.zoom > zoomBefore && preview.navigationPanel == anchoredPanel,
                    "Scrolling over the cube must zoom the camera while the cube stays fixed.");
                DragPointer(cubeEdge, cubeEdge);
                Vector3 cubeDirection = preview.orbit * Vector3.back;
                Verify(cubeDirection.x > .6f && cubeDirection.y > .6f, $"Clicking a cube edge must select a diagonal view. Camera {cubeDirection}, picked {preview.navigationDirection}, start {preview.navigationStart}, requested {cubeEdge}, moved {preview.navigationDragging}, view {view}.");

                preview.orbit = Quaternion.identity;
                window.SendEvent(new Event { type = EventType.Repaint });
                DragPointer(navigationCenter, navigationCenter);
                Verify(preview.navigationDirection == Vector3.back && AxisLabels[5] == "-Z",
                    "The negative Z cube face must show -Z and select the matching side.");

                preview.orbit = Quaternion.LookRotation(-cubeDirection, Vector3.up);
                preview.axisNavigation = true;
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector2 axisEnd = preview.navigationEnds[5];
                DragPointer(axisEnd, axisEnd);
                Verify(Vector3.Dot(preview.orbit * Vector3.back, Vector3.back) > .999f,
                    "Clicking a negative axis must select its orthogonal view.");

                Quaternion top = PresetRotation(2);
                Quaternion beyondTop = OrbitFromPointer(top, new Vector2(0, 36));
                Verify((top * Vector3.forward).z > -.001f && (beyondTop * Vector3.forward).z < -.2f,
                    "Camera must continue past the top preset.");
                Vector3 moved = Quaternion.Inverse(OrbitFromPointer(Quaternion.identity, new Vector2(10, 10))) * Vector3.back;
                Verify(moved.x > 0 && moved.y < 0, "Camera drag must follow screen directions.");
                preview.orbit = PresetRotation(0);
                preview.ActiveAttachment = null;
                window.JointsActive = false;
                preview.axisNavigation = false;
                window.SendEvent(new Event { type = EventType.Repaint });
                Vector2 head = preview.Project(view, preview.fighter.ControlPosition(1));
                preview.PreviewObjectPicked = kind =>
                {
                    if (kind == VisualTarget.Character) preview.ActiveAttachment = selection;
                };
                void ClickActor(int clicks)
                {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = clicks, mousePosition = head });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = clicks, mousePosition = head });
                }
                ClickActor(1);
                Verify(preview.ActiveAttachment == selection, "Single-clicking the character must select its whole-object tools.");
                ClickActor(2);
                Verify(preview.ActiveAttachment == null && window.JointsActive && window.Joint == 1,
                    "Double-clicking the character must open joint tools and select the clicked joint.");

                float normalViewMajor = RulerMajorStep(120);
                Verify(Mathf.Abs(normalViewMajor / RulerSubdivisions(normalViewMajor, 120) - .05f) < .0001f,
                    "A typically zoomed ruler must show .05-unit minor graduations.");
                float closeViewMajor = RulerMajorStep(600);
                Verify(Mathf.Abs(closeViewMajor / RulerSubdivisions(closeViewMajor, 600) - .01f) < .0001f,
                    "The zoomed-in ruler must show .01-unit minor graduations.");
                float distantViewMajor = RulerMajorStep(30);
                Verify(distantViewMajor * 30 >= 56f && distantViewMajor / RulerSubdivisions(distantViewMajor, 30) * 30 <= 11f,
                    "A distant ruler must retain fine ticks without crowding numeric labels.");
                Debug.Log("WORKBENCH VIEWPORT INPUT VERIFIED. Fine move and scale graduations, Ctrl snapping, and world rotation verified.");
            }
            finally { window.Close(); }
        }

        public static void VerifyBatch()
        {
            foreach (var view in new[] { new Rect(0f, 0f, 260f, 160f), new Rect(230f, 114f, 850f, 440f) })
            {
                var panel = ViewNavigationPanel(view);
                Verify(view.xMax - panel.xMax == NavigationInset && panel.yMin - view.yMin == NavigationInset &&
                    panel.size == new Vector2(NavigationWidth, NavigationHeight),
                    "The navigator keeps its size and top-right inset when the 3D pane moves or resizes.");
            }
            Scene active = SceneManager.GetActiveScene();
            bool dirtyBefore = active.isDirty;
            int rootsBefore = active.rootCount;
            var viewport = new WorkbenchViewport();
            var axisCenter = new Vector2(200f, 90f);
            var previousAxisEnds = new Vector2[NavigationAxes.Length];
            for (int step = -20; step <= 20; step++)
            {
                viewport.ProjectNavigationAxes(axisCenter, Quaternion.Euler(0f, step * .05f, 0f));
                if (step != -20)
                    for (int axis = 0; axis < previousAxisEnds.Length; axis++)
                        Verify(Vector2.Distance(previousAxisEnds[axis], viewport.navigationEnds[axis]) < .03f,
                            "The axis endpoints must move continuously through an overlap.");
                if (step == 0)
                    Verify(viewport.navigationEnds[2] == axisCenter && viewport.navigationEnds[5] == axisCenter &&
                        viewport.PickNavigationAxis(axisCenter) == 5,
                        "Coincident Z endpoints stay at their projection and the nearer ball receives the click.");
                Array.Copy(viewport.navigationEnds, previousAxisEnds, previousAxisEnds.Length);
            }
            viewport.ProjectNavigationAxes(axisCenter, Quaternion.Euler(0f, 180f, 0f));
            Verify(viewport.PickNavigationAxis(axisCenter) == 2, "Reversing the camera also reverses which coincident ball is clickable.");
            Debug.Log("WORKBENCH VIEW NAVIGATION VERIFIED · fixed viewport corner, continuous axis projection, depth-ordered hit");
            var data = PracticeSettingsData.FromShared(SlashSettings.Default, false);
            var target = new Vector3(1.4f, 0f, 2.3f);
            var options = new GunPreviewOptions
            {
                Gait = GunPreviewGait.SideWalk,
                Side = -1,
                StartAmmo = 8,
                Mode = GunPreviewMode.Burst,
                Aim = true
            };
            var disposable = new HashSet<Object>();
            Scene previewScene = default;

            try
            {
                viewport.EnsureScene(data);
                previewScene = viewport.renderer.camera.scene;
                Verify(EditorSceneManager.IsPreviewScene(previewScene), "Camera must render an isolated preview scene.");
                CombatWorkbench.VerifyCombatRules(viewport.game, viewport.dummy.transform, data);

                foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
                {
                    SlashSettings slash = data.Get(move);
                    float time = (move == SwordMove.Spin ? slash.ChargeSeconds : slash.Windup) + .06f;
                    viewport.SampleSword(data, move, options, target, .65f, time);
                    Vector3 bladeTip = viewport.fighter.BladeTipPosition;
                    viewport.SampleSword(data, move, options, target, .65f, 0f);
                    viewport.SampleSword(data, move, options, target, .65f, time);
                    Verify(Vector3.Distance(bladeTip, viewport.fighter.BladeTipPosition) < .0001f,
                        $"{move} must reproduce the pose after seeking backwards.");
                }

                viewport.SampleSword(data, SwordMove.Horizontal, options, target, 0, data.Horizontal.Windup);
                Vector3 plainTip = viewport.fighter.BladeTipPosition;
                data.Horizontal.Score = new ActionScore
                {
                    Poses = new[]
                    {new ActionPoseKey {Time=data.Horizontal.Windup,Pose=new RigAdjustment {RightHand=Vector3.up*.12f}}}
                };
                viewport.SampleSword(data, SwordMove.Horizontal, options, target, 0, data.Horizontal.Windup);
                Verify(Mathf.Abs(viewport.fighter.BladeTipPosition.y - plainTip.y - .12f) < .002f,
                    "Authored hand target must move the actual sampled blade.");
                data.Horizontal.Score.Poses[0].Pose = new RigAdjustment { RightUpperEuler = new Vector3(0, 90, 0), LeftThighEuler = new Vector3(35, 0, 0) };
                viewport.SampleSword(data, SwordMove.Horizontal, options, target, 0, data.Horizontal.Windup);
                Verify(Vector3.Distance(viewport.fighter.BladeTipPosition, plainTip) > .1f, $"Shoulder FK must move the actual weapon with the hand. original={plainTip} actual={viewport.fighter.BladeTipPosition} adjustment={viewport.fighter.CurrentAdjustment.RightUpperEuler}");
                Vector3 knee = viewport.fighter.ControlPosition(12);
                data.Horizontal.Score.Poses[0].Pose = default;
                viewport.SampleSword(data, SwordMove.Horizontal, options, target, 0, data.Horizontal.Windup);
                Verify(Vector3.Distance(knee, viewport.fighter.ControlPosition(12)) > .05f, "Hip FK must move its downstream knee.");
                var curve = new ActionScore { Poses = new[] { new ActionPoseKey { Time = 0, Interpolation = PoseInterpolation.Bezier, HandOutTangent = Vector3.up }, new ActionPoseKey { Time = 1, HandInTangent = Vector3.up } } };
                Verify(Mathf.Abs(curve.SamplePose(.5f).RightHand.y - .75f) < .001f, "Bezier tangents must bend the hand trajectory at runtime.");
                string curveJson = JsonUtility.ToJson(curve);
                Verify(Mathf.Abs(JsonUtility.FromJson<ActionScore>(curveJson).SamplePose(.5f).RightHand.y - .75f) < .001f, "Trajectory survives serialization.");
                data.Horizontal.Score = null;
                var equipment = ScriptableObject.CreateInstance<WeaponActionSet>();
                var presentation = ScriptableObject.CreateInstance<CombatPresentation>();
                var sourceModel = ArenaArtParts.Child(viewport.game.transform, "Test weapon source");
                sourceModel.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                sourceModel.AddComponent<MeshRenderer>().sharedMaterial = viewport.guideMaterial;
                sourceModel.SetActive(false);
                equipment.Model = sourceModel;
                equipment.LocalPosition = new Vector3(.04f, .02f, .03f);
                presentation.SwordEquipment = equipment;
                viewport.SetPresentation(presentation);
                viewport.SampleSword(data, SwordMove.Horizontal, options, target, 0, .12f);
                Transform attached = null;
                foreach (var node in viewport.fighter.GetComponentsInChildren<Transform>(true))
                    if (node.name == "Equipped weapon") attached = node;
                Verify(attached && attached.localPosition == equipment.LocalPosition && attached.parent.name.Contains("hand", StringComparison.OrdinalIgnoreCase),
                    "Weapon model must attach to the hand at the authored grip.");
                viewport.SetPresentation(null);
                Object.DestroyImmediate(sourceModel); Object.DestroyImmediate(presentation); Object.DestroyImmediate(equipment);
                Debug.Log("WORKBENCH V2 DIRECT POSE AND EQUIPMENT VERIFIED");

                foreach (GunKind gun in new[] { GunKind.Pistol, GunKind.MachineGun })
                {
                    const float midpoint = .137f;
                    viewport.SampleGun(data, gun, options, target, .05f);
                    viewport.SampleGun(data, gun, options, target, midpoint);
                    Vector3 muzzle = viewport.fighter.GunMuzzlePosition;
                    Vector3 fighterPosition = viewport.fighter.transform.position;
                    int ammo = viewport.game.GunAmmo;
                    Verify(viewport.game.GunShotCount > 0, $"{gun} must fire during the preview.");
                    viewport.SampleGun(data, gun, options, target, .30f);
                    viewport.SampleGun(data, gun, options, target, 0f);
                    viewport.SampleGun(data, gun, options, target, midpoint);
                    Verify(Vector3.Distance(muzzle, viewport.fighter.GunMuzzlePosition) < .0001f
                        && Vector3.Distance(fighterPosition, viewport.fighter.transform.position) < .0001f
                        && ammo == viewport.game.GunAmmo, $"{gun} must reproduce muzzle, travel and ammo across seeks.");
                }

                GunSettings spread = data.GetGun(GunKind.MachineGun);
                GunSettings original = spread;
                spread.BulletsPerShot = 3;
                spread.SpreadDegrees = 24f;
                data.SetGun(GunKind.MachineGun, spread);
                viewport.SampleGun(data, GunKind.MachineGun, options, target, .04f);
                viewport.UpdateGunGuides(true, target);
                Verify(viewport.game.WorkbenchVolleyCount == 3 && viewport.volleyLines.Count == 3
                    && Vector3.Angle(viewport.game.WorkbenchPelletPath(0, out _).Direction,
                        viewport.game.WorkbenchPelletPath(2, out _).Direction) > 23.9f,
                    "The last shot guide must use actual pellet spread.");
                Verify(Vector3.Distance(viewport.gunTargetLine.GetPosition(1), target + Vector3.up * .04f) < .0001f
                    && Vector3.Distance(viewport.muzzleAxis.GetPosition(1) - viewport.muzzleAxis.GetPosition(0),
                        viewport.fighter.GunBarrelAxis * 2.4f) < .0001f,
                    "The mouse target and barrel guides must reflect their separate live inputs.");
                data.SetGun(GunKind.MachineGun, original);

                foreach (string action in new[] { "Roll", "Dash", "Walk", "Run", "Jump", "DoubleJump", "ChargeJump" })
                {
                    float seconds = action == "DoubleJump" ? SecondJumpTime(data.Motion) + .06f : MotionDuration(action, data.Motion) * .55f;
                    viewport.SampleMotion(data, action, Vector3.left, target, seconds);
                    Vector3 actor = viewport.game.IsPosePreview ? viewport.fighter.PreviewFeet : viewport.fighter.transform.position;
                    Verify(actor.sqrMagnitude > .0001f, $"{action} must move the preview fighter.");
                }

                foreach (string action in new[] { "Walk", "Run" })
                {
                    viewport.motionPattern = MotionPattern.Release;
                    viewport.SampleMotion(data, action, Vector3.left, target, MotionInputChangeTime);
                    float moving = viewport.motionSpeed;
                    viewport.SampleMotion(data, action, Vector3.left, target, MotionInputChangeTime + .20f);
                    Verify(viewport.motionSpeed < moving && viewport.distanceAfterRelease > .01f,
                        $"{action} release must measure real braking travel.");
                    viewport.motionPattern = MotionPattern.Reverse;
                    viewport.SampleMotion(data, action, Vector3.left, target, MotionInputChangeTime - .01f);
                    Verify(viewport.game.WorldVelocity.z < -.05f, $"{action} reversal must begin moving backwards.");
                    viewport.SampleMotion(data, action, Vector3.left, target, MotionInputChangeTime + .30f);
                    Verify(viewport.game.WorldVelocity.z > .05f, $"{action} reversal must drive forwards after switching input.");
                }
                viewport.motionPattern = MotionPattern.Constant;

                viewport.showGhost = viewport.showBlade = true;
                float traceTime = data.Get(SwordMove.Horizontal).Windup + .04f;
                viewport.SampleFrame(data, "Horizontal", GunKind.None, true, SwordMove.Horizontal, options,
                    Vector3.left, target, .65f, traceTime);
                Verify(viewport.ghost.Count > 0 && viewport.bladeTrace.enabled
                    && Vector3.Distance(viewport.bladeTrace.GetPosition(0), viewport.fighter.BladeTipPosition) > .03f,
                    "The previous frame and sampled blade trajectory must capture different poses.");
                viewport.showActor = false;
                viewport.showEffects = true;
                viewport.SetVisibility();
                foreach (Renderer view in viewport.fighterViews)
                    Verify(view.forceRenderingOff == IsBody(view), "Hiding the fighter must preserve its effects.");
                viewport.showActor = true;
                viewport.showEffects = false;
                viewport.SetVisibility();
                foreach (Renderer view in viewport.fighterViews)
                    Verify(view.forceRenderingOff != IsBody(view), "Hiding effects must preserve the fighter.");

                foreach (Transform node in viewport.game.GetComponentsInChildren<Transform>(true))
                    Verify(node.gameObject.scene == previewScene, $"{node.name} escaped the preview scene.");
                foreach (MeshFilter filter in viewport.game.GetComponentsInChildren<MeshFilter>(true))
                    AddTransient(filter.sharedMesh, disposable);
                foreach (Renderer view in viewport.game.GetComponentsInChildren<Renderer>(true))
                    foreach (Material surface in view.sharedMaterials) AddTransient(surface, disposable);
                Verify(active == SceneManager.GetActiveScene() && active.isDirty == dirtyBefore && active.rootCount == rootsBefore,
                    "Sampling changed the active scene.");
            }
            finally
            {
                viewport.Dispose();
            }

            Verify(!previewScene.IsValid(), "Closing the viewport left its preview scene open.");
            foreach (Object asset in disposable) Verify(asset == null, "Closing the viewport leaked a mesh or material.");
            Verify(active == SceneManager.GetActiveScene() && active.isDirty == dirtyBefore && active.rootCount == rootsBefore,
                "Closing the viewport changed the active scene.");
            Debug.Log("BLADE LAB WORKBENCH VIEWPORT VERIFIED");
        }

        private static void AddTransient(Object resource, HashSet<Object> disposable)
        {
            if (resource != null && !EditorUtility.IsPersistent(resource)) disposable.Add(resource);
        }

        private static void Verify(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal void VerifySceneAlive()
        {
            Verify(renderer != null && renderer.camera && game && fighter && dummy,
                "Preview camera and actors must survive or be rebuilt after play mode.");
            Verify(fighter.GetComponentsInChildren<MeshRenderer>().Length > 0,
                "The rebuilt fighter must include visible mesh parts.");
        }

        public void Dispose()
        {
            if (renderer == null) return;
            if (drag != Drag.None && GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            drag = Drag.None;
            if (game != null) game.ReleaseWorkbench();
            ReleaseSandboxModels();
            seatArt?.Release();seatArt=null;seatPieces=null;
            ArenaArtParts.DestroyOwned(guideMaterial);
            DisposeRotationMeshes();
            renderer.Cleanup();
            renderer = null;
            game = null;
            fighter = null;
            dummy = null;
            gunSequence = null;
            swordData = null;
            ghost.Clear();
            volleyLines.Clear();
        }
    }
}
