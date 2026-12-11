using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private static readonly CombatBody PreviewTargetBody = CombatBody.Create(.52f, 1.72f);
        private static readonly CombatBody PreviewFighterBody = CombatBody.Create(.28f, 1.7f);
        private readonly List<CollisionGuide> collisionGuides = new List<CollisionGuide>();
        private readonly List<CombatShapePose> collisionTargets = new List<CombatShapePose>();
        private CollisionGuide? collisionEditGuide;
        private int collisionControl;
        private int collisionAxis;
        private Plane collisionDragPlane;
        private Vector3 collisionDragOrigin;
        private CollisionGuide collisionDragGuide;
        private bool collisionDragRecorded;
        private bool collisionOverlap;

        internal bool ShowMovementShape, ShowHurtShapes, ShowAttackShapes, ShowProjectileShape;
        internal CombatBody ConfiguredFighterBody;
        internal string SelectedAttackWindow, SelectedCollisionShape;
        internal Action BeginCollisionEdit;
        internal Action<CombatShape> ChangeCollisionShape;

        private readonly struct CollisionGuide
        {
            internal readonly CombatShape Shape;
            internal readonly CombatShapePose Pose;
            internal readonly Quaternion AnchorRotation;
            internal readonly Color Color;

            internal CollisionGuide(CombatShape shape, Vector3 position, Quaternion rotation, Color color)
            {
                Shape = shape;
                Pose = new CombatShapePose(shape, position, rotation);
                AnchorRotation = rotation;
                Color = color;
            }
        }

        private void SampleCollisionGuides(bool sword, SwordMove move, PracticeSettingsData data, float time)
        {
            collisionGuides.Clear();
            collisionTargets.Clear();
            collisionEditGuide = null;
            collisionOverlap = false;
            var fighterBody = ConfiguredFighterBody.Enabled ? ConfiguredFighterBody : PreviewFighterBody;
            var feet = game.IsPosePreview ? fighter.PreviewFeet : fighter.transform.position;
            if (ShowMovementShape)
            {
                var mover = CombatShapeAuthoring.MovementShape(fighterBody);
                collisionGuides.Add(new CollisionGuide(mover, feet, fighter.transform.rotation, CombatShapeAuthoring.MovementColor));
                var target = CombatShapeAuthoring.MovementShape(PreviewTargetBody);
                collisionGuides.Add(new CollisionGuide(target, dummy.transform.position, dummy.transform.rotation, CombatShapeAuthoring.MovementColor));
            }
            if (ShowHurtShapes)
            {
                var windows = sword ? data.Get(move).Score?.HurtboxWindows : null;
                foreach (var hurt in fighterBody.Hurtboxes ?? Array.Empty<CombatShape>())
                {
                    if (hurt.Disabled || !hurt.Validate(out _) || IsHurtboxClosed(windows, hurt.Id, time)) continue;
                    var anchor = fighter.CollisionAnchor(string.IsNullOrEmpty(hurt.Anchor) ? "Root" : hurt.Anchor);
                    if (!anchor) continue;
                    collisionGuides.Add(new CollisionGuide(hurt, feet + anchor.position - fighter.transform.position,
                        anchor.rotation, CombatShapeAuthoring.HurtColor));
                }
            }
            foreach (var targetShape in PreviewTargetBody.Hurtboxes)
            {
                var target = new CollisionGuide(targetShape, dummy.transform.position, dummy.transform.rotation, CombatShapeAuthoring.HurtColor);
                collisionTargets.Add(target.Pose);
                if (ShowHurtShapes) collisionGuides.Add(target);
            }
            if (!sword) return;
            if (game.WorkbenchPreviewArrow)
            {
                if (!ShowProjectileShape) return;
                var shape = presentation.SwordEquipment.ProjectileCollision;
                bool configured = !string.IsNullOrEmpty(shape.Id);
                if (!configured)
                {
                    shape = new CombatShape
                    {
                        Id = "legacy-arrow", Kind = CombatShapeKind.Sphere,
                        Radius = presentation.SwordEquipment.ArrowHalfWidth
                    };
                }
                if (shape.Disabled || !shape.Validate(out _)) return;
                if (game.TryWorkbenchArrowPose(out Vector3 position, out Quaternion rotation))
                    AddAttackGuide(shape, position, rotation, true, configured && SelectedCollisionShape == shape.Id);
                return;
            }
            var score = data.Get(move).Score;
            if (!ShowAttackShapes || score?.UseAttackShapes != true || score.Hits == null) return;
            var settings = data.Get(move);
            foreach (var window in score.Hits)
            {
                bool active = window.Enabled && score.RowEnabled(2) && time >= window.From(settings) && time < window.Until(settings);
                bool selected = window.Id == SelectedAttackWindow;
                if (!active && !selected) continue;
                foreach (var shape in window.AttackShapes ?? Array.Empty<CombatShape>())
                {
                    if (shape.Disabled || !shape.Validate(out _)) continue;
                    var anchor = fighter.CollisionAnchor(shape.Anchor);
                    if (!anchor) continue;
                    AddAttackGuide(shape, anchor.position, anchor.rotation, active, selected && shape.Id == SelectedCollisionShape);
                }
            }
        }

        private static bool IsHurtboxClosed(ActionHurtboxWindow[] windows, string id, float time)
        {
            if (windows == null) return false;
            foreach (var window in windows)
                if (window.Enabled && window.HurtboxId == id && time >= window.Start && time < window.End) return true;
            return false;
        }

        private void AddAttackGuide(CombatShape shape, Vector3 position, Quaternion rotation, bool active, bool selected)
        {
            var color = CombatShapeAuthoring.AttackColor;
            color.a = active ? 1f : .38f;
            var guide = new CollisionGuide(shape, position, rotation, color);
            collisionGuides.Add(guide);
            if (selected) collisionEditGuide = guide;
            if (active && !collisionOverlap)
                foreach (var target in collisionTargets)
                    if (CombatShapeQuery.Sweep(guide.Pose, guide.Pose, target, target, out _))
                    {
                        collisionOverlap = true;
                        break;
                    }
        }

        private void DrawCollisionGuides(Rect view)
        {
            if (collisionGuides.Count == 0) return;
            Handles.BeginGUI();
            try
            {
                foreach (var guide in collisionGuides)
                    CombatShapeAuthoring.DrawWire(guide.Pose, guide.Color, (from, to, color) =>
                    {
                        Vector2 a = Project(view, from), b = Project(view, to);
                        if (!view.Contains(a) || !view.Contains(b)) return;
                        using (new Handles.DrawingScope(color)) Handles.DrawLine(a, b, 1.4f);
                    });
            }
            finally { Handles.EndGUI(); }
            if (collisionOverlap)
                GUI.Label(new Rect(view.x + 8f, view.y + 41f, view.width - 16f, 18f),
                    "此帧 · 攻击形状与靶体重叠", EditorStyles.whiteMiniLabel);
        }

        private bool HandleCollisionGuide(Rect view)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID("BladeLab.CollisionGuide".GetHashCode(), FocusType.Passive, view);
            if (collisionEditGuide.HasValue && ChangeCollisionShape != null)
            {
                var guide = collisionEditGuide.Value;
                int axes = guide.Shape.Kind == CombatShapeKind.Box ? 3 : guide.Shape.Kind == CombatShapeKind.Capsule ? 2 : 1;
                int pick = -2;
                float closest = 11f;
                for (int i = -1; i < axes; i++)
                {
                    Vector3 world = HandlePosition(guide, i);
                    Vector2 point = Project(view, world);
                    if (!view.Contains(point)) continue;
                    float distance = Vector2.Distance(point, e.mousePosition);
                    if (distance < closest) { pick = i; closest = distance; }
                    if (e.type == EventType.Repaint)
                        DrawHandle(point, guide.Color, distance < 11f, i < 0 ? "中心" : "");
                }
                if (e.type == EventType.MouseDown && e.button == 0 && pick != -2 && PointerVisible)
                {
                    Vector3 point = HandlePosition(guide, pick);
                    collisionDragPlane = new Plane(renderer.camera.transform.forward, point);
                    var ray = ScreenRay(view, e.mousePosition);
                    if (collisionDragPlane.Raycast(ray, out float distance))
                    {
                        collisionDragOrigin = ray.GetPoint(distance);
                        collisionDragGuide = guide;
                        collisionAxis = pick;
                        collisionDragRecorded = false;
                        GUIUtility.hotControl = collisionControl = id;
                        e.Use();
                        return true;
                    }
                }
            }
            if (collisionControl != id || GUIUtility.hotControl != id) return false;
            if (e.type == EventType.MouseDrag)
            {
                var ray = ScreenRay(view, e.mousePosition);
                if (ChangeCollisionShape != null && collisionDragPlane.Raycast(ray, out float distance))
                {
                    if (!collisionDragRecorded) BeginCollisionEdit?.Invoke();
                    collisionDragRecorded = true;
                    Vector3 delta = ray.GetPoint(distance) - collisionDragOrigin;
                    ChangeCollisionShape(DragShape(collisionDragGuide, collisionAxis, delta));
                    GUI.changed = true;
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp || e.type == EventType.Ignore)
            {
                GUIUtility.hotControl = collisionControl = 0;
                e.Use();
            }
            return true;
        }

        private static Vector3 HandlePosition(CollisionGuide guide, int axis)
        {
            if (axis < 0) return guide.Pose.Center;
            Vector3 offset = Vector3.zero;
            offset[axis] = guide.Shape.Kind == CombatShapeKind.Box ? guide.Shape.Size[axis] * .5f
                : axis == 0 ? guide.Shape.Radius : guide.Shape.Height * .5f;
            return guide.Pose.Center + guide.Pose.Rotation * offset;
        }

        private static CombatShape DragShape(CollisionGuide guide, int axis, Vector3 delta)
        {
            var shape = guide.Shape;
            if (axis < 0) shape.Center += Quaternion.Inverse(guide.AnchorRotation) * delta;
            else
            {
                float sizeDelta = (Quaternion.Inverse(guide.Pose.Rotation) * delta)[axis];
                if (shape.Kind == CombatShapeKind.Box) shape.Size[axis] = Mathf.Max(.01f, shape.Size[axis] + sizeDelta * 2f);
                else if (axis == 0)
                {
                    shape.Radius = Mathf.Max(.01f, shape.Radius + sizeDelta);
                    if (shape.Kind == CombatShapeKind.Capsule) shape.Height = Mathf.Max(shape.Height, shape.Radius * 2f);
                }
                else shape.Height = Mathf.Max(shape.Radius * 2f, shape.Height + sizeDelta * 2f);
            }
            return shape;
        }
    }
}
