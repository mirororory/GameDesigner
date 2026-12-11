using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private static readonly GUIContent TrajectoryHint = new GUIContent(
            "拖动绘制曲线 · 画面平面经过当前剑尖");
        private static readonly string[] MarkerLabels = { "主手", "副手", "护手", "剑尖", "刃向", "朝上" };
        private static readonly Color PathColor = new Color(.34f, .91f, 1f);
        private readonly Vector3[] pathScreen = new Vector3[65];
        private readonly List<Vector3> drawnPath = new List<Vector3>();
        private BladeTrajectory trajectory;
        private WeaponMarkers markerEditProfile;
        private string markerAttachment;
        private int trajectoryEditMode, trajectorySelectedPoint;
        private Action<int> selectTrajectoryPoint;
        private Action<string, Action<BladeTrajectory>> writeTrajectory;
        private Action<string, Action<WeaponMarkers>> writeMarkers;
        private Action repaintTrajectory;
        private Plane trajectoryPlane;
        private Pose trajectoryDragFrame;
        private Matrix4x4 markerWorldToLocal;
        private Vector3 trajectoryDragOffset;
        private Vector2 drawingPointer;
        private int trajectoryDragHandle = -1, trajectoryDragPoint, trajectoryUndo;
        private Quaternion drawingEdge;

        internal BladeTrajectoryDiagnostics TrajectoryStatus => fighter ? fighter.TrajectoryDiagnostics : default;
        internal string TrajectoryWeaponAttachmentId => fighter ? fighter.TrajectoryWeaponAttachmentId : null;

        internal void SetTrajectoryEditing(BladeTrajectory value, int mode, int selected, string attachment, WeaponMarkers profile,
            Action<int> select, Action<string, Action<BladeTrajectory>> editPath, Action<string, Action<WeaponMarkers>> editMarkers,
            Action repaint)
        {
            trajectory = value; trajectoryEditMode = mode; trajectorySelectedPoint = selected;
            markerAttachment = attachment; markerEditProfile = profile;
            selectTrajectoryPoint = select; writeTrajectory = editPath; writeMarkers = editMarkers;
            repaintTrajectory = repaint;
        }

        private Pose TrajectoryCoordinates(BladeTrajectorySpace space) => fighter
            ? fighter.TrajectoryFrame(space) : new Pose(Vector3.zero, Quaternion.identity);
        private static Vector3 ToWorld(Pose frame, Vector3 point) => frame.position + frame.rotation * point;
        private static Vector3 ToPath(Pose frame, Vector3 point) => Quaternion.Inverse(frame.rotation) * (point - frame.position);

        internal Vector3 ConvertTrajectoryPosition(Vector3 point, BladeTrajectorySpace from, BladeTrajectorySpace to)
            => ToPath(TrajectoryCoordinates(to), ToWorld(TrajectoryCoordinates(from), point));

        internal void ConvertTrajectorySpace(BladeTrajectory path, BladeTrajectorySpace space)
        {
            if (path.Points == null) return;
            Pose from = TrajectoryCoordinates(path.Space), to = TrajectoryCoordinates(space);
            var rotation = Quaternion.Inverse(to.rotation) * from.rotation;
            path.TangentUp = rotation * path.TangentUp;
            foreach (var point in path.Points)
            {
                if (point == null) continue;
                point.Position = ToPath(to, ToWorld(from, point.Position));
                point.InTangent = rotation * point.InTangent;
                point.OutTangent = rotation * point.OutTangent;
                point.EdgeEuler = (rotation * Quaternion.Euler(point.EdgeEuler)).eulerAngles;
            }
        }

        internal BladeTrajectoryPoint CaptureTrajectoryPoint(BladeTrajectorySpace space, float progress)
        {
            if (!fighter) return null;
            Pose frame = TrajectoryCoordinates(space);
            var (model, markers) = fighter.CurrentWeaponMarkers;
            Quaternion edge = fighter.transform.rotation;
            Vector3 point = fighter.BladeTipPosition;
            if (model)
            {
                point = model.TransformPoint(markers.Tip);
                if (WeaponMarkers.TryBasis(point - model.TransformPoint(markers.Guard), model.TransformVector(markers.EdgeDirection),
                    model.TransformVector(markers.UpDirection), out var orientation))
                    edge = orientation;
            }
            return new BladeTrajectoryPoint
            {
                Time = progress, Position = ToPath(frame, point), EdgeEuler = (Quaternion.Inverse(frame.rotation) * edge).eulerAngles
            };
        }

        internal Vector3 CaptureFootAnchor(bool left, BladeTrajectorySpace space)
            => fighter ? ToPath(TrajectoryCoordinates(space), fighter.TrajectoryFootPosition(left)) : Vector3.zero;

        internal bool TryCaptureArcBasis(out Vector3 grip, out Vector3 blade, out Quaternion basis)
        {
            grip = blade = default;
            basis = Quaternion.identity;
            var point = CaptureTrajectoryPoint(BladeTrajectorySpace.Fighter, 0f);
            if (point == null) return false;
            grip = ToPath(TrajectoryCoordinates(BladeTrajectorySpace.Fighter), fighter.ControlPosition(2));
            blade = point.Position - grip;
            basis = Quaternion.Euler(point.EdgeEuler);
            return blade.sqrMagnitude > .0001f;
        }

        private bool DrawTrajectoryOverlay(Rect view)
        {
            int control = GUIUtility.GetControlID(FocusType.Passive, view);
            Event e = Event.current;
            var points = trajectory?.Points;
            Pose frame = TrajectoryCoordinates(trajectory?.Space ?? BladeTrajectorySpace.Fighter);
            var markerModel = markerAttachment != null ? fighter.AttachmentTransform(markerAttachment) : fighter.CurrentWeaponMarkers.model;
            var markerProfile = markerEditProfile ?? fighter.CurrentWeaponMarkers.markers;
            bool editMarkers = trajectoryEditMode == 2 && markerModel && writeMarkers != null;
            bool editPoints = trajectoryEditMode == 1 && points != null && writeTrajectory != null;
            bool drawMode = trajectoryEditMode == 3 && trajectory != null && writeTrajectory != null;

            if (e.type == EventType.Repaint)
            {
                DrawHighlightedBone(view);
                if (trajectory?.Enabled == true && trajectory.TrySampleProgress(0f, out _, out _))
                {
                    for (int i = 0; i < pathScreen.Length; i++)
                    {
                        trajectory.TrySampleProgress((float)i / (pathScreen.Length - 1), out var point, out _);
                        pathScreen[i] = Project(view, ToWorld(frame, point));
                    }
                    DrawTrajectoryLine(trajectoryEditMode == 0 ? new Color(.34f, .91f, 1f, .55f) : PathColor, pathScreen);
                }
                var diagnostics = TrajectoryStatus;
                if (diagnostics.Active && diagnostics.HasTarget)
                {
                    Vector2 target = Project(view, diagnostics.TargetTip), actual = Project(view, diagnostics.ActualTip);
                    DrawTrajectoryLine(Color.yellow, target, actual);
                    DrawHandle(target, PathColor, false, "目标剑尖");
                    DrawHandle(actual, Color.yellow, false, "实际剑尖");
                }
                if (editPoints) PaintTrajectoryPoints(view, frame, points);
                if (editMarkers || ShowAssistantMarkers && markerModel && markerProfile != null) PaintWeaponMarkers(view, markerModel, markerProfile);
                if (drawMode)
                {
                    GUI.Label(new Rect(view.x + 8f, view.y + 4f, view.width - 16f, 20f), TrajectoryHint, EditorStyles.whiteMiniLabel);
                    for (int i = 1; i < drawnPath.Count; i++)
                        DrawTrajectoryLine(PathColor, Project(view, drawnPath[i - 1]), Project(view, drawnPath[i]));
                }
            }

            if (GUIUtility.hotControl == control && trajectoryDragHandle >= 0)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    Undo.RevertAllDownToGroup(trajectoryUndo);
                    EndTrajectoryDrag();
                    repaintTrajectory?.Invoke();
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && e.button == 0)
                {
                    if (trajectoryDragHandle == 9 && drawMode && drawnPath.Count > 1) RecordDrawnPath();
                    Undo.CollapseUndoOperations(trajectoryUndo);
                    EndTrajectoryDrag();
                    repaintTrajectory?.Invoke();
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && trajectoryPlane.Raycast(ScreenRay(view, e.mousePosition), out float depth))
                {
                    Vector3 cursor = ScreenRay(view, e.mousePosition).GetPoint(depth) + trajectoryDragOffset;
                    UpdateTrajectoryDrag(cursor, e.mousePosition, markerProfile);
                    repaintTrajectory?.Invoke();
                    e.Use();
                    GUI.changed = true;
                }
                return true;
            }

            if (!(editPoints || editMarkers || drawMode)) return false;
            if (e.type != EventType.MouseDown || e.button != 0 || !view.Contains(e.mousePosition) || !PointerVisible) return true;
            if (editMarkers)
            {
                for (int i = 0; i < MarkerLabels.Length; i++)
                {
                    Vector3 world = markerModel.TransformPoint(ReadMarker(markerProfile, i));
                    if (Vector2.Distance(Project(view, world), e.mousePosition) > 10f) continue;
                    BeginTrajectoryDrag(view, control, 3 + i, world);
                    markerWorldToLocal = markerModel.worldToLocalMatrix;
                    break;
                }
            }
            else if (editPoints)
            {
                int selected = trajectorySelectedPoint;
                if (selected >= 0 && selected < points.Length && points[selected] != null)
                {
                    var point = points[selected];
                    for (int handle = 1; handle <= 2; handle++)
                    {
                        Vector3 world = ToWorld(frame, point.Position + TangentHandle(point, handle));
                        if (Vector2.Distance(Project(view, world), e.mousePosition) > 8f) continue;
                        BeginTrajectoryDrag(view, control, handle, world);
                        trajectoryDragPoint = selected; trajectoryDragFrame = frame;
                        return true;
                    }
                }
                for (int i = 0; i < points.Length; i++)
                {
                    if (points[i] == null) continue;
                    Vector3 world = ToWorld(frame, points[i].Position);
                    if (Vector2.Distance(Project(view, world), e.mousePosition) > 10f) continue;
                    selectTrajectoryPoint?.Invoke(i);
                    BeginTrajectoryDrag(view, control, 0, world);
                    trajectoryDragPoint = i; trajectoryDragFrame = frame;
                    return true;
                }
            }
            else if (drawMode)
            {
                BladeTrajectoryPoint sample = CaptureTrajectoryPoint(trajectory.Space, 0f);
                Vector3 tip = ToWorld(frame, sample.Position);
                BeginTrajectoryDrag(view, control, 9, tip);
                drawingEdge = Quaternion.Euler(sample.EdgeEuler);
                trajectoryDragFrame = frame;
                trajectoryDragOffset = Vector3.zero;
                drawingPointer = e.mousePosition;
                if (trajectoryPlane.Raycast(ScreenRay(view, drawingPointer), out float depth))
                    drawnPath.Add(ScreenRay(view, drawingPointer).GetPoint(depth));
            }
            return true;
        }

        private void PaintTrajectoryPoints(Rect view, Pose frame, BladeTrajectoryPoint[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var point = points[i];
                if (point == null) continue;
                bool selected = i == trajectorySelectedPoint;
                Vector2 screen = Project(view, ToWorld(frame, point.Position));
                DrawHandle(screen, PathColor, selected, (i + 1).ToString());
                if (!selected) continue;
                for (int handle = 1; handle <= 2; handle++)
                {
                    Vector2 tangent = Project(view, ToWorld(frame, point.Position + TangentHandle(point, handle)));
                    DrawTrajectoryLine(Color.white, screen, tangent);
                    DrawHandle(tangent, Color.white, false, handle == 1 ? "入" : "出");
                }
            }
        }

        private void PaintWeaponMarkers(Rect view, Transform model, WeaponMarkers markers)
        {
            Vector2 guard = Project(view, model.TransformPoint(markers.Guard));
            DrawTrajectoryLine(PathColor, guard, Project(view, model.TransformPoint(markers.Tip)));
            DrawTrajectoryLine(Color.yellow, guard, Project(view, model.TransformPoint(ReadMarker(markers, 4))));
            DrawTrajectoryLine(Color.green, guard, Project(view, model.TransformPoint(ReadMarker(markers, 5))));
            for (int i = 0; i < MarkerLabels.Length; i++)
                DrawHandle(Project(view, model.TransformPoint(ReadMarker(markers, i))), i == 4 ? Color.yellow : i == 5 ? Color.green : PathColor,
                    trajectoryDragHandle == 3 + i, MarkerLabels[i]);
        }

        private static void DrawTrajectoryLine(Color color, params Vector3[] points)
        {
            Handles.BeginGUI();
            var before = Handles.color;
            Handles.color = color;
            Handles.DrawAAPolyLine(2f, points);
            Handles.color = before;
            Handles.EndGUI();
        }

        private void BeginTrajectoryDrag(Rect view, int control, int handle, Vector3 center)
        {
            Undo.IncrementCurrentGroup();
            trajectoryUndo = Undo.GetCurrentGroup();
            trajectoryDragHandle = handle;
            trajectoryPlane = new Plane(renderer.camera.transform.forward, center);
            Ray ray = ScreenRay(view, Event.current.mousePosition);
            trajectoryDragOffset = trajectoryPlane.Raycast(ray, out float depth) ? center - ray.GetPoint(depth) : Vector3.zero;
            GUIUtility.hotControl = control;
            Event.current.Use();
        }

        private void EndTrajectoryDrag()
        {
            trajectoryDragHandle = -1;
            drawnPath.Clear();
            GUIUtility.hotControl = 0;
        }

        private void UpdateTrajectoryDrag(Vector3 cursor, Vector2 pointer, WeaponMarkers profile)
        {
            if (trajectoryDragHandle < 3)
            {
                Vector3 value = ToPath(trajectoryDragFrame, cursor);
                writeTrajectory?.Invoke("拖动剑尖曲线", path =>
                {
                    var point = path.Points[trajectoryDragPoint];
                    if (trajectoryDragHandle == 0) point.Position = value;
                    if (trajectoryDragHandle == 1) point.InTangent = value - point.Position;
                    if (trajectoryDragHandle == 2) point.OutTangent = value - point.Position;
                });
            }
            else if (trajectoryDragHandle < 9)
            {
                Vector3 local = markerWorldToLocal.MultiplyPoint3x4(cursor);
                writeMarkers?.Invoke("拖动武器标记", markers =>
                {
                    markers.Enabled = true;
                    switch (trajectoryDragHandle - 3)
                    {
                        case 0: markers.PrimaryGrip = local; break;
                        case 1: markers.SupportGrip = local; break;
                        case 2: markers.Guard = local; break;
                        case 3: markers.Tip = local; break;
                        case 4: markers.EdgeDirection = (local - profile.Guard).normalized; break;
                        case 5: markers.UpDirection = (local - profile.Guard).normalized; break;
                    }
                });
            }
            else if (drawnPath.Count < 48 && Vector2.Distance(pointer, drawingPointer) >= 11f)
            {
                drawnPath.Add(cursor);
                drawingPointer = pointer;
            }
        }

        private void RecordDrawnPath()
        {
            float length = 0f;
            var points = new BladeTrajectoryPoint[drawnPath.Count];
            for (int i = 0; i < points.Length; i++)
            {
                if (i > 0) length += Vector3.Distance(drawnPath[i], drawnPath[i - 1]);
                points[i] = new BladeTrajectoryPoint
                {
                    Time = length, Position = ToPath(trajectoryDragFrame, drawnPath[i]), EdgeEuler = drawingEdge.eulerAngles
                };
            }
            if (length < .0001f) return;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 previous = points[Mathf.Max(0, i - 1)].Position;
                Vector3 next = points[Mathf.Min(points.Length - 1, i + 1)].Position;
                Vector3 direction = (next - previous).normalized;
                points[i].Time /= length;
                points[i].InTangent = -direction * (Vector3.Distance(points[i].Position, previous) / 3f);
                points[i].OutTangent = direction * (Vector3.Distance(points[i].Position, next) / 3f);
            }
            writeTrajectory?.Invoke("绘制剑尖曲线", path => { path.Enabled = true; path.Points = points; });
            selectTrajectoryPoint?.Invoke(0);
        }

        private static Vector3 TangentHandle(BladeTrajectoryPoint point, int handle)
        {
            Vector3 offset = handle == 1 ? point.InTangent : point.OutTangent;
            return offset.sqrMagnitude > .000001f ? offset : Vector3.right * (handle == 1 ? -.08f : .08f);
        }

        private static Vector3 ReadMarker(WeaponMarkers profile, int index) => index switch
        {
            0 => profile.PrimaryGrip, 1 => profile.SupportGrip, 2 => profile.Guard, 3 => profile.Tip,
            4 => profile.Guard + profile.EdgeDirection.normalized * .25f,
            _ => profile.Guard + profile.UpDirection.normalized * .25f
        };
    }
}
