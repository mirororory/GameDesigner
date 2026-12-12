using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private Matrix4x4 dragSpace;
        private readonly Vector2[] axisTips = new Vector2[3];
        private readonly List<(Transform target, Vector3 position, Quaternion rotation, Vector3 scale)> previewTransforms
            = new List<(Transform, Vector3, Quaternion, Vector3)>();

        private Transform TransformFor(VisualAttachment item) => item.Target switch
        {
            VisualTarget.Effect => fighter.EffectTransform(item.Id),
            VisualTarget.Model => sandboxRoot ? sandboxSelection : fighter.AttachmentTransform(item.Id),
            VisualTarget.PracticeTarget => dummy ? dummy.transform : null,
            _ => fighter.WorkbenchVisualTransform(item.Target)
        };

        private Matrix4x4 AttachmentSpace(VisualAttachment item, Transform attachment, Quaternion rotation)
        {
            if (item.Target == VisualTarget.Model && item.Socket == VisualSocket.Ground) return Matrix4x4.identity;
            var parent = attachment.parent;
            if (!parent) return Matrix4x4.Rotate(Quaternion.Inverse(rotation));
            return Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.Inverse(parent.rotation) * rotation)) * parent.worldToLocalMatrix;
        }

        private void RestorePreviewTransforms()
        {
            for (int i = previewTransforms.Count - 1; i >= 0; i--)
            {
                var original = previewTransforms[i];
                if (!original.target) continue;
                original.target.SetLocalPositionAndRotation(original.position, original.rotation);
                original.target.localScale = original.scale;
            }
            previewTransforms.Clear();
        }

        private void ApplyPreviewTransforms()
        {
            if (fighter.VisualSequence == null) return;
            foreach (var item in fighter.VisualSequence.Objects)
            {
                if (item.Target == VisualTarget.Model || item.Target == VisualTarget.Effect
                    || (item.Position == Vector3.zero && item.Euler == Vector3.zero && item.Scale == Vector3.one)) continue;
                var target = TransformFor(item);
                if (!target) continue;
                Vector3 position = target.localPosition, scale = target.localScale;
                Quaternion rotation = target.localRotation;
                previewTransforms.Add((target, position, rotation, scale));
                target.SetLocalPositionAndRotation(position + rotation * item.LocalOrigin, rotation * Quaternion.Euler(item.Euler));
                target.localScale = Vector3.Scale(scale, item.Scale);
            }
        }

        private static float SignedAxisAngle(Quaternion rotation, Vector3 axis)
        {
            float component = Vector3.Dot(new Vector3(rotation.x, rotation.y, rotation.z), axis);
            if (Mathf.Abs(component) + Mathf.Abs(rotation.w) < .00001f) return 0;
            return Mathf.DeltaAngle(0, 2f * Mathf.Atan2(component, rotation.w) * Mathf.Rad2Deg);
        }

        private const float LinearSnapStep = .1f;
        private Vector3 linearMoveInput, linearMoveApplied;
        private float linearScaleInput, linearScaleApplied, linearGuideLength;
        private bool linearSnapActive;

        private static bool IsTransformCtrlEvent(Event input)
            => (input.type == EventType.KeyDown || input.type == EventType.KeyUp)
                && (input.keyCode == KeyCode.LeftControl || input.keyCode == KeyCode.RightControl);

        private float TransformAxisLength(Rect view) => renderer.camera.orthographicSize * 95f / view.height;

        private static float SnapLinear(float value) => Mathf.Round(value / LinearSnapStep) * LinearSnapStep;

        private bool HandleLinearTransformDrag(Event input, Rect view, bool objectMode, bool scaling)
        {
            bool pointerMoved = input.type == EventType.MouseDrag;
            bool controlChanged = IsTransformCtrlEvent(input);
            if (!pointerMoved && !controlChanged) return false;

            if (controlChanged) transformCtrlHeld = input.type == EventType.KeyDown;
            bool snap = transformCtrlHeld || pointerMoved && input.control;
            if (linearSnapActive && !snap)
            {
                linearMoveInput = linearMoveApplied;
                linearScaleInput = Mathf.Log(linearScaleApplied);
            }
            if (pointerMoved)
            {
                Vector2 pixels = input.mousePosition - previousDragPointer;
                if (scaling)
                {
                    float signedPixels = poseAxis < 0 ? pixels.x - pixels.y : Vector2.Dot(pixels, dragScreenDirection);
                    linearScaleInput = Mathf.Clamp(linearScaleInput + signedPixels * .014f, Mathf.Log(.01f), Mathf.Log(100f));
                }
                else if (poseAxis >= 0)
                {
                    Vector2 projectedAxis = Project(view, fixedPivot + dragAxis) - Project(view, fixedPivot);
                    linearMoveInput += dragAxis * (Vector2.Dot(pixels, projectedAxis) / Mathf.Max(1f, projectedAxis.sqrMagnitude));
                }
                else
                {
                    var previousRay = ScreenRay(view, previousDragPointer);
                    var ray = ScreenRay(view, input.mousePosition);
                    if (poseDragPlane.Raycast(previousRay, out float previousDepth) && poseDragPlane.Raycast(ray, out float depth))
                        linearMoveInput += ray.GetPoint(depth) - previousRay.GetPoint(previousDepth);
                }
                previousDragPointer = input.mousePosition;
            }

            if (pointerMoved || snap && !linearSnapActive)
            {
                if (scaling)
                {
                    float factor = Mathf.Exp(linearScaleInput);
                    linearScaleApplied = snap ? Mathf.Max(LinearSnapStep, SnapLinear(factor)) : factor;
                    Vector3 scale = attachmentScale;
                    if (poseAxis < 0) scale *= linearScaleApplied;
                    else scale[poseAxis] *= linearScaleApplied;
                    EditAttachment?.Invoke();
                    ActiveAttachment.Scale = scale;
                }
                else
                {
                    linearMoveApplied = linearMoveInput;
                    if (snap)
                    {
                        Vector3 delta = Quaternion.Inverse(dragBasis) * linearMoveInput;
                        linearMoveApplied = dragBasis * new Vector3(SnapLinear(delta.x), SnapLinear(delta.y), SnapLinear(delta.z));
                    }
                    if (objectMode)
                    {
                        EditAttachment?.Invoke();
                        ActiveAttachment.Position = attachmentStart + dragSpace.MultiplyVector(linearMoveApplied);
                    }
                    else
                    {
                        Vector3 delta = Vector3.ClampMagnitude(fighter.transform.InverseTransformVector(linearMoveApplied), .6f);
                        linearMoveApplied = fighter.transform.TransformVector(delta);
                        var start = CombatWorkbench.ControlValue(poseDragValue, poseControl, false);
                        poseChanged(CombatWorkbench.SetControl(poseDragValue, poseControl, false, start + delta));
                    }
                }
            }
            linearSnapActive = snap;
            GUI.changed = true;
            input.Use();
            return true;
        }

        private const float RulerSmallestStep = .01f;

        private static float RulerMajorStep(float pointsPerUnit)
        {
            float step = Mathf.Max(RulerSmallestStep, 56f / pointsPerUnit);
            float decade = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(step)));
            float normalized = step / decade;
            return decade * (normalized <= 1f ? 1f : normalized <= 2f ? 2f : normalized <= 5f ? 5f : 10f);
        }

        private static int RulerSubdivisions(float majorStep, float pointsPerUnit)
        {
            int limit = majorStep * pointsPerUnit >= 110f ? 20 : 10;
            return Mathf.Clamp(Mathf.RoundToInt(majorStep / RulerSmallestStep), 1, limit);
        }

        private void DrawTransformRuler(Rect view, Vector3 point, Quaternion basis, int axis, bool scaling, bool dragging, bool labels)
        {
            float handleLength = dragging ? linearGuideLength : TransformAxisLength(view);
            Vector3 origin = dragging ? fixedPivot : point;
            Vector3 direction = basis * NavigationAxes[axis];
            if (scaling) origin += direction * handleLength;
            Vector2 zero = Project(view, origin) - view.position;
            Vector2 pixelsPerMeter = Project(view, origin + direction) - Project(view, origin);
            float pixels = pixelsPerMeter.magnitude;
            if (pixels < .001f) return;

            float distance = dragging ? scaling ? handleLength * (linearScaleApplied - 1f)
                : Vector3.Dot(linearMoveApplied, direction) : 0f;
            float metersPerUnit = scaling ? handleLength : 1f;
            float pointsPerUnit = pixels * metersPerUnit;
            float majorStep = RulerMajorStep(pointsPerUnit);
            int subdivisions = RulerSubdivisions(majorStep, pointsPerUnit);
            float unitStep = majorStep / subdivisions;
            float tickSpacing = unitStep * pointsPerUnit;
            Vector2 along = pixelsPerMeter / pixels;
            Vector2 tickDirection = Vector2.Perpendicular(along);
            Vector2 halfView = view.size * .5f;
            float middle = Vector2.Dot(halfView - zero, along);
            float halfRange = Vector2.Dot(halfView, new Vector2(Mathf.Abs(along.x), Mathf.Abs(along.y)));
            float from = middle - halfRange, to = middle + halfRange;
            int firstTick = Mathf.CeilToInt(from / tickSpacing), lastTick = Mathf.FloorToInt(to / tickSpacing);
            var bounds = new Rect(0, 0, view.width, view.height);
            Color color = AxisColors[axis];
            Handles.color = new Color(color.r, color.g, color.b, .68f);
            Handles.DrawAAPolyLine(1.25f, (Vector3)(zero + along * from), (Vector3)(zero + along * to));
            for (int tick = firstTick; tick <= lastTick; tick++)
            {
                Vector2 at = zero + along * (tick * tickSpacing);
                if (!bounds.Contains(at)) continue;
                bool major = tick % subdivisions == 0;
                bool midpoint = subdivisions > 2 && subdivisions % 2 == 0 && tick % (subdivisions / 2) == 0;
                float half = tick == 0 ? 8f : major ? 6f : midpoint ? 4.5f : 2.8f;
                Handles.color = new Color(color.r, color.g, color.b, major ? .96f : midpoint ? .83f : .72f);
                Handles.DrawAAPolyLine(major ? 1.6f : 1f, (Vector3)(at - tickDirection * half), (Vector3)(at + tickDirection * half));
                if (!labels || !major) continue;

                float value = tick * unitStep;
                if (scaling && value < -1f) continue;
                string label = scaling ? $"×{1f + value:0.##}" : $"{value:+0.##;-0.##;0}";
                Vector2 text = at + tickDirection * 10f;
                EditorGUI.DropShadowLabel(new Rect(text.x + 2, text.y - 8, 54, 17), label, EditorStyles.whiteMiniLabel);
            }
            if (!dragging || poseAxis != axis) return;

            Handles.color = Color.white;
            Vector2 marker = zero + pixelsPerMeter * distance;
            Handles.DrawAAPolyLine(2f, (Vector3)(marker - tickDirection * 7), (Vector3)(marker + tickDirection * 7));
        }

        private void DrawLinearReadout(Rect view, Vector3 current, bool scaling)
        {
            float distance = poseAxis >= 0 ? Vector3.Dot(linearMoveApplied, dragAxis) : linearMoveApplied.magnitude;
            string readout = scaling
                ? $"{linearGuideLength * (linearScaleApplied - 1):+0.00;-0.00;0.00} m · ×{linearScaleApplied:0.00}"
                : $"{distance:+0.00;-0.00;0.00} m";
            Vector3 point = scaling ? fixedPivot + (poseAxis >= 0 ? dragAxis : dragBasis * Vector3.right) * (linearGuideLength * linearScaleApplied)
                : current;
            Vector2 at = Project(view, point);
            var label = new Rect(Mathf.Clamp(at.x + 12, view.x + 5, Mathf.Max(view.x + 5, view.xMax - 145)),
                Mathf.Clamp(at.y + 12, view.y, Mathf.Max(view.y, view.yMax - 20)), 140, 20);
            EditorGUI.DropShadowLabel(label, linearSnapActive ? readout + " · 吸附" : readout, EditorStyles.whiteMiniLabel);
        }

        private int DrawTransformAxes(Rect view, Vector3 point, Quaternion basis, bool hitTest, bool scaling, out Vector2 tangent)
        {
            Vector2 center = Project(view, point);
            bool dragging = drag == Drag.Pose;
            float length = dragging ? linearGuideLength : TransformAxisLength(view);
            float tolerance = 8;
            int hover = -1;
            tangent = Vector2.zero;
            for (int axis = 0; axis < 3; axis++)
            {
                float factor = dragging && scaling && (poseAxis < 0 || poseAxis == axis) ? linearScaleApplied : 1f;
                Vector2 tip = axisTips[axis] = Project(view, point + basis * NavigationAxes[axis] * (length * factor));
                Vector2 line = tip - center;
                if (!hitTest || line.sqrMagnitude < 144 || Vector2.Distance(center, Event.current.mousePosition) < 13) continue;
                float t = Mathf.Clamp(Vector2.Dot(Event.current.mousePosition - center, line) / line.sqrMagnitude, .25f, 1f);
                float distance = Vector2.Distance(Event.current.mousePosition, center + line * t);
                if (distance >= tolerance) continue;
                tolerance = distance;
                hover = axis;
                tangent = line.normalized;
            }
            if (Event.current.type == EventType.Repaint)
            {
                int highlighted = dragging ? poseAxis : hover;
                bool centerHighlighted = highlighted < 0 && (dragging || hitTest && Vector2.Distance(center, Event.current.mousePosition) < 12f);
                if (highlighted >= 0 || centerHighlighted)
                {
                    GUI.BeginClip(view);
                    Handles.BeginGUI();
                    for (int axis = 0; axis < 3; axis++)
                        if (axis == highlighted || centerHighlighted) DrawTransformRuler(view, point, basis, axis, scaling, dragging, axis == highlighted);
                    Handles.EndGUI();
                    GUI.EndClip();
                }
                Handles.BeginGUI();
                for (int axis = 0; axis < 3; axis++)
                {
                    Vector2 tip = axisTips[axis], direction = (tip - center).normalized;
                    if ((tip - center).sqrMagnitude < 144) continue;
                    Handles.color = axis == highlighted || centerHighlighted ? Color.white : AxisColors[axis];
                    Handles.DrawAAPolyLine(2.5f, (Vector3)center, (Vector3)tip);
                    if (scaling) EditorGUI.DrawRect(new Rect(tip.x - 4, tip.y - 4, 8, 8), Handles.color);
                    else
                    {
                        Vector2 side = Vector2.Perpendicular(direction) * 4;
                        Handles.DrawAAConvexPolygon(tip + direction * 4, tip - direction * 6 + side, tip - direction * 6 - side);
                    }
                }
                Handles.EndGUI();
                if (dragging) DrawLinearReadout(view, point, scaling);
            }
            return hover;
        }
    }
}
