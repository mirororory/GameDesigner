using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private const float RotationRadius = .58f;
        private const float RotationBallRadius = .0215f;
        private const float RotationBallPickRadius = .043f;
        private Mesh rotationSphere, rotationLine, rotationRing, rotationTicks;
        private Material rotationBallMaterial, rotationGuideMaterial;
        private CommandBuffer rotationBallPass;
        private readonly MaterialPropertyBlock rotationTint = new MaterialPropertyBlock();

        private Transform PoseJoint() => fighter.HumanJoint(poseControl)
            ?? (poseControl == 6 || poseControl == 2 ? fighter.SocketTransform(VisualSocket.RightHand)
                : poseControl == 1 ? fighter.SocketTransform(VisualSocket.Head)
                : poseControl == 3 ? fighter.SocketTransform(VisualSocket.LeftHand) : fighter.transform);

        private static Quaternion RotationGuideFrame(Quaternion basis, int axis)
        {
            Vector3 normal = basis * NavigationAxes[axis];
            Vector3 radial = basis * NavigationAxes[(axis + 1) % 3];
            return Quaternion.LookRotation(normal, Vector3.Cross(normal, radial));
        }

        private static Vector3 RotationBallCenter(Vector3 center, Quaternion basis, int handle, float turn = 0)
        {
            Vector3 radial = RotationGuideFrame(basis, handle / 2) * RotationGuidePoint(turn, RotationRadius);
            return center + (handle % 2 == 0 ? -radial : radial);
        }

        private int PickRotationBall(Rect view, Vector3 center, Quaternion basis)
        {
            if (!view.Contains(Event.current.mousePosition) || !PointerVisible) return -1;
            Ray ray = ScreenRay(view, Event.current.mousePosition);
            int hit = -1;
            float nearest = float.MaxValue;
            bool nearestIsVisible = false;
            for (int handle = 0; handle < 6; handle++)
            {
                Vector3 toCenter = RotationBallCenter(center, basis, handle) - ray.origin;
                float along = Vector3.Dot(toCenter, ray.direction);
                float radiusSquared = RotationBallRadius * RotationBallRadius;
                float distanceSquared = (toCenter - ray.direction * along).sqrMagnitude;
                if (along <= 0 || distanceSquared > RotationBallPickRadius * RotationBallPickRadius) continue;
                bool visibleHit = distanceSquared <= radiusSquared;
                float depth = along - Mathf.Sqrt(Mathf.Max(0, radiusSquared - distanceSquared));
                if ((nearestIsVisible && !visibleHit) || (visibleHit == nearestIsVisible && depth >= nearest)) continue;
                nearestIsVisible = visibleHit;
                nearest = depth;
                hit = handle;
            }
            return hit;
        }

        private Vector2 RotationDragDirection(Rect view, Vector3 center, Quaternion basis, int handle)
        {
            Vector3 end = RotationBallCenter(center, basis, handle);
            Vector3 tangent = Vector3.Cross(basis * NavigationAxes[handle / 2], end - center);
            Vector2 direction = Project(view, end + tangent) - Project(view, end);
            // A tangent seen end-on has almost no screen direction.
            if (direction.sqrMagnitude < 4f)
                direction = Vector2.Perpendicular(Project(view, end) - Project(view, center));
            return direction.sqrMagnitude < .001f ? (handle % 2 == 0 ? Vector2.left : Vector2.right) : direction.normalized;
        }

        private bool HandleRotationDrag(Event input, bool objectMode)
        {
            bool pointerMoved = input.type == EventType.MouseDrag;
            bool controlChanged = IsTransformCtrlEvent(input);
            if (!pointerMoved && !controlChanged) return false;

            if (controlChanged) transformCtrlHeld = input.type == EventType.KeyDown;
            bool snap = transformCtrlHeld || pointerMoved && input.control;
            if (rotationSnapActive && !snap) accumulatedAngle = dragAngle - rotationStartAngle;
            if (pointerMoved)
            {
                float step = Vector2.Dot(input.mousePosition - previousDragPointer, dragScreenDirection);
                previousDragPointer = input.mousePosition;
                accumulatedAngle += step * (input.shift ? .2f : 1f);
            }

            if (pointerMoved || snap && !rotationSnapActive)
            {
                float angle = rotationStartAngle + accumulatedAngle;
                dragAngle = snap ? Mathf.Round(angle) : SnapAngle ? Mathf.Round(angle / 15f) * 15f : angle;
                var result = (Quaternion.AngleAxis(dragAngle - rotationStartAngle, rotationAxisInParent) * rotationStart).eulerAngles;
                lastRotation = (VisualKey, ActiveAttachment, objectMode ? -1 : poseControl, rotationAxisInParent, result, dragAngle);
                if (objectMode) { EditAttachment?.Invoke(); ActiveAttachment.Euler = result; }
                else poseChanged(CombatWorkbench.SetControl(poseDragValue, poseControl, true, result));
            }
            rotationSnapActive = snap;
            GUI.changed = true;
            input.Use();
            return true;
        }

        private void DrawWorldRotationGizmo(Rect view)
        {
            rotationBallPass?.Clear();
            if (!rotatePose || ActiveAttachment != null && ScaleObject || PickPivot || trajectoryEditMode != 0
                || collisionEditGuide.HasValue && ChangeCollisionShape != null) return;
            Transform target = ActiveAttachment != null ? TransformFor(ActiveAttachment) : null;
            bool objectMode = ActiveAttachment != null;
            if (objectMode ? EditAttachment == null || !target || !target.gameObject.activeInHierarchy
                : poseChanged == null || poseControl < 0 || !showActor) return;

            Vector3 center = objectMode ? target.TransformPoint(ActiveAttachment.Pivot) : fighter.ControlPosition(poseControl);
            Quaternion basis = LocalAxes ? (objectMode ? target.rotation : PoseJoint().rotation) : Quaternion.identity;
            bool editing = drag == Drag.Pose && rotationHandle >= 0;
            if (editing) { center = fixedPivot; basis = dragBasis; }
            int highlighted = editing ? rotationHandle : drag == Drag.None ? PickRotationBall(view, center, basis) : -1;
            EnsureRotationMeshes();
            BeginRotationBallPass(rotationBallPass);
            float turn = editing ? dragAngle - rotationStartAngle : 0;
            for (int handle = 0; handle < 6; handle++)
            {
                Color color = AxisColors[handle / 2];
                if (handle % 2 == 0) color = Color.Lerp(color, new Color(.055f, .08f, .10f), .35f);
                if (highlighted == handle) color = Color.Lerp(color, Color.white, .47f);
                rotationTint.SetColor("_Color", color);
                float ballTurn = editing && handle / 2 == highlighted / 2 ? turn : 0;
                rotationBallPass.DrawMesh(rotationSphere, SphereMatrix(RotationBallCenter(center, basis, handle, ballTurn), RotationBallRadius),
                    rotationBallMaterial, 0, 0, rotationTint);
            }
            if (highlighted < 0) return;

            int axis = highlighted / 2;
            Quaternion frame = RotationGuideFrame(basis, axis);
            Matrix4x4 placement = Matrix4x4.TRS(center, frame, Vector3.one);
            rotationTint.SetColor("_Color", AxisColors[axis]);
            renderer.DrawMesh(rotationRing, placement, rotationGuideMaterial, 0, rotationTint);
            if (!editing)
            {
                DrawRotationLine(RotationRadiusLine(center, basis, highlighted), axis);
                return;
            }
            float zeroTick = (highlighted % 2 == 0 ? 180f : 0f) - rotationStartAngle;
            Quaternion tickFrame = frame * Quaternion.AngleAxis(zeroTick, Vector3.forward);
            renderer.DrawMesh(rotationTicks, Matrix4x4.TRS(center, tickFrame, Vector3.one), rotationGuideMaterial, 0, rotationTint);
            DrawRotationLine(RotationDiameter(center, basis, axis, turn), axis);
        }

        private void DrawRotationLine(Matrix4x4 placement, int axis)
        {
            rotationTint.SetColor("_Color", Color.Lerp(AxisColors[axis], Color.white, .35f));
            rotationBallPass.DrawMesh(rotationLine, placement, rotationGuideMaterial, 0, 0, rotationTint);
        }

        private static Matrix4x4 RotationRadiusLine(Vector3 center, Quaternion basis, int handle)
        {
            float side = handle % 2 == 0 ? -1f : 1f;
            return RotationDiameter(center, basis, handle / 2, 0)
                * Matrix4x4.TRS(Vector3.right * (side * .25f), Quaternion.identity, new Vector3(.5f, 1, 1));
        }

        private static Matrix4x4 RotationDiameter(Vector3 center, Quaternion basis, int axis, float turn)
        {
            Quaternion frame = RotationGuideFrame(basis, axis) * Quaternion.AngleAxis(turn, Vector3.forward);
            return Matrix4x4.TRS(center, frame, new Vector3(2f * RotationRadius, .009f, .009f));
        }

        private static void BeginRotationBallPass(CommandBuffer pass)
        {
            // Preserve the scene color, then let only the balls write and test this depth buffer.
            pass.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            pass.ClearRenderTarget(true, false, Color.clear);
        }

        private static Matrix4x4 SphereMatrix(Vector3 center, float radius)
            => Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * (radius * 2f));

        private void EnsureRotationMeshes()
        {
            if (rotationRing) return;
            rotationSphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            rotationLine = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var gloss = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/WorkbenchRotationBall.shader");
            rotationBallMaterial = new Material(gloss) { hideFlags = HideFlags.HideAndDontSave };
            rotationBallPass = new CommandBuffer { name = "Workbench rotation handle depth" };
            renderer.camera.AddCommandBuffer(CameraEvent.AfterEverything, rotationBallPass);
            rotationGuideMaterial = new Material(Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave };
            rotationRing = BuildRotationMesh(false);
            rotationTicks = BuildRotationMesh(true);
        }

        private void DisposeRotationMeshes()
        {
            if (rotationBallPass != null)
            {
                if (renderer.camera) renderer.camera.RemoveCommandBuffer(CameraEvent.AfterEverything, rotationBallPass);
                rotationBallPass.Release();
                rotationBallPass = null;
            }
            ArenaArtParts.DestroyOwned(rotationRing);
            ArenaArtParts.DestroyOwned(rotationTicks);
            ArenaArtParts.DestroyOwned(rotationBallMaterial);
            ArenaArtParts.DestroyOwned(rotationGuideMaterial);
            rotationRing = rotationTicks = null;
            rotationBallMaterial = rotationGuideMaterial = null;
        }

        private static Vector3 RotationGuidePoint(float degrees, float radius)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(radians) * radius, Mathf.Sin(radians) * radius, 0);
        }

        private static Mesh BuildRotationMesh(bool ticks)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            void AddQuad(Vector3 from, Vector3 to, Vector3 side)
            {
                int start = vertices.Count;
                vertices.Add(from - side);
                vertices.Add(from + side);
                vertices.Add(to + side);
                vertices.Add(to - side);
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3,
                    start, start + 2, start + 1, start, start + 3, start + 2 });
            }

            int count = ticks ? 72 : 144;
            float increment = 360f / count;
            for (int i = 0; i < count; i++)
            {
                float angle = i * increment;
                float tickLength = i % 18 == 0 ? .086f : i % 6 == 0 ? .061f : .035f;
                Vector3 from = RotationGuidePoint(angle, RotationRadius);
                Vector3 to = ticks ? RotationGuidePoint(angle, RotationRadius - tickLength)
                    : RotationGuidePoint(angle + increment, RotationRadius);
                float halfWidth = ticks && i % 6 != 0 ? .0038f : .006f;
                AddQuad(from, to, Vector3.Cross((to - from).normalized, Vector3.forward) * halfWidth);
                AddQuad(from, to, Vector3.forward * halfWidth);
            }
            var mesh = new Mesh { name = ticks ? "Workbench rotation ticks" : "Workbench rotation circle", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private void DrawRotationAngle(Rect view)
        {
            if (drag != Drag.Pose || rotationHandle < 0 || Event.current.type != EventType.Repaint) return;
            Vector3 ball = RotationBallCenter(fixedPivot, dragBasis, rotationHandle, dragAngle - rotationStartAngle);
            Vector2 at = Project(view, ball + (ball - fixedPivot).normalized * .1f);
            EditorGUI.DropShadowLabel(new Rect(at.x + 5f, at.y - 9f, 100f, 18f),
                rotationSnapActive ? $"{dragAngle:0}° · 吸附" : $"{dragAngle:0.#}°", EditorStyles.whiteMiniLabel);
        }
    }
}
