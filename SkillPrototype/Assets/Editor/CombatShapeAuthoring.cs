using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class CombatShapeAuthoring
    {
        internal static readonly Color MovementColor = new Color(.48f, .78f, 1f);
        internal static readonly Color HurtColor = new Color(.48f, .88f, .60f);
        internal static readonly Color AttackColor = new Color(1f, .61f, .28f);
        private const string MovementId = "movement";
        private static readonly string[] Kinds = { "球体", "胶囊", "盒体" };

        internal static bool DrawShape(ref CombatShape shape, string[] anchors = null)
        {
            EditorGUI.BeginChangeCheck();
            shape.Label = EditorGUILayout.DelayedTextField("名称", shape.Label ?? "");
            shape.Disabled = !EditorGUILayout.Toggle("启用", !shape.Disabled);
            shape.Kind = (CombatShapeKind)WorkbenchChrome.Popup("形状", (int)shape.Kind, Kinds);
            if (anchors != null)
            {
                string current = shape.Anchor ?? "";
                int index = Array.IndexOf(anchors, current);
                bool missing = index < 0;
                if (index < 0)
                {
                    index = anchors.Length;
                    anchors = anchors.Append(current).ToArray();
                }
                string[] labels = anchors.Select(anchor => string.IsNullOrEmpty(anchor) ? "默认挂点" : anchor).ToArray();
                if (missing) labels[index] += "（当前骨架中缺失）";
                shape.Anchor = anchors[WorkbenchChrome.Popup("绑定", index, labels)];
            }
            shape.Center = EditorGUILayout.Vector3Field("局部偏移 / 米", shape.Center);
            if (shape.Kind != CombatShapeKind.Sphere)
                shape.Euler = EditorGUILayout.Vector3Field("局部旋转 / 度", shape.Euler);
            if (shape.Kind == CombatShapeKind.Box)
                shape.Size = EditorGUILayout.Vector3Field("长宽高 / 米", shape.Size);
            else
            {
                shape.Radius = EditorGUILayout.DelayedFloatField("半径 / 米", shape.Radius);
                if (shape.Kind == CombatShapeKind.Capsule)
                    shape.Height = EditorGUILayout.DelayedFloatField("总高度 / 米", shape.Height);
            }
            if (!shape.Disabled && !shape.Validate(out string error))
                EditorGUILayout.HelpBox(error, MessageType.Warning);
            return EditorGUI.EndChangeCheck();
        }

        internal static bool DrawShapeList(ref CombatShape[] shapes, ref string selectedId, string label,
            Func<CombatShape> create, string[] anchors = null)
        {
            var items = shapes ?? Array.Empty<CombatShape>();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
                if (GUILayout.Button("添加", EditorStyles.miniButton, GUILayout.Width(54)))
                {
                    var shape = create();
                    shapes = items.Append(shape).ToArray();
                    selectedId = shape.Id;
                    GUI.changed = true;
                    return true;
                }
            }
            if (items.Length == 0) return false;
            string previousId = selectedId;
            int index = Mathf.Max(0, Array.FindIndex(items, item => item.Id == previousId));
            index = WorkbenchChrome.Popup(index, items.Select((shape, i) => string.IsNullOrWhiteSpace(shape.Label)
                ? $"形状 {i + 1}" : shape.Label).ToArray());
            var selected = items[index];
            selectedId = selected.Id;
            if (DrawShape(ref selected, anchors))
            {
                shapes = (CombatShape[])items.Clone();
                shapes[index] = selected;
                return true;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool copy = GUILayout.Button("复制", EditorStyles.miniButton);
                bool mirror = GUILayout.Button("镜像局部 X", EditorStyles.miniButton);
                if (copy || mirror)
                {
                    selected = Duplicate(selected, mirror);
                    shapes = items.Append(selected).ToArray();
                    selectedId = selected.Id;
                    GUI.changed = true;
                    return true;
                }
                if (!GUILayout.Button("删除", EditorStyles.miniButton)) return false;
                shapes = items.Where((_, i) => i != index).ToArray();
                selectedId = null;
                GUI.changed = true;
                return true;
            }
        }

        internal static CombatShape Duplicate(CombatShape shape, bool mirror = false)
        {
            shape.Label = shape.DisplayName + (mirror ? " · 镜像" : " · 副本");
            shape.Id = Guid.NewGuid().ToString("N");
            if (mirror)
            {
                shape.Center.x = -shape.Center.x;
                shape.Euler.y = -shape.Euler.y;
                shape.Euler.z = -shape.Euler.z;
            }
            return shape;
        }

        internal static bool DrawProjectile(ref CombatShape shape, float radius, string label)
        {
            bool enabled = !string.IsNullOrEmpty(shape.Id);
            bool next = EditorGUILayout.Toggle("使用弹体形状", enabled);
            if (!next)
            {
                if (!enabled) return false;
                shape = default;
                return true;
            }
            if (!enabled)
            {
                shape = CombatShape.Create(CombatShapeKind.Capsule, label);
                shape.Radius = Mathf.Max(.01f, radius);
                shape.Height = Mathf.Max(shape.Radius * 2f, .5f);
                shape.Euler = Vector3.right * 90f;
            }
            return DrawShape(ref shape) || !enabled;
        }

        internal static string[] EnemyAnchors(EnemyArchetype archetype)
        {
            if (!archetype || !archetype.ModelPrefab) return new[] { "", "Root", "Body" };
            Transform model = archetype.ModelPrefab.transform;
            return new[] { "", "Root", "Body", "Model" }
                .Concat(model.GetComponentsInChildren<Transform>(true).Where(bone => bone != model)
                    .Select(bone => "Model/" + AnimationUtility.CalculateTransformPath(bone, model)))
                .Distinct().ToArray();
        }

        internal static bool DrawBody(ref CombatBody body, ref string selectedId, string[] anchors = null)
        {
            EditorGUI.BeginChangeCheck();
            body.Radius = EditorGUILayout.DelayedFloatField("移动胶囊半径 / 米", body.Radius);
            body.Height = EditorGUILayout.DelayedFloatField("移动胶囊总高 / 米", body.Height);
            bool changed = EditorGUI.EndChangeCheck();
            if (!CombatShape.ValidCapsule(body.Radius, body.Height))
                EditorGUILayout.HelpBox("移动胶囊需要正半径，高度至少为直径。", MessageType.Warning);
            float bodyRadius = body.Radius, bodyHeight = body.Height;
            bool movementSelected = selectedId == MovementId;
            string shapeSelection = movementSelected ? null : selectedId;
            EditorGUI.BeginChangeCheck();
            bool editedShape = DrawShapeList(ref body.Hurtboxes, ref shapeSelection, "受击形状", () =>
            {
                var shape = CombatShape.Create(CombatShapeKind.Capsule, "受击体");
                shape.Radius = bodyRadius;
                shape.Height = bodyHeight;
                shape.Center = Vector3.up * bodyHeight * .5f;
                return shape;
            }, anchors);
            bool changedSelection = EditorGUI.EndChangeCheck();
            if (!movementSelected || editedShape || changedSelection) selectedId = shapeSelection;
            return editedShape || changed;
        }

        internal static void DrawWire(CombatShapePose pose, Color color, Action<Vector3, Vector3, Color> line)
        {
            Vector3 World(Vector3 local) => pose.Center + pose.Rotation * local;
            if (pose.Kind == CombatShapeKind.Box)
            {
                var extent = pose.Size * .5f;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -extent.x : extent.x,
                        (i & 2) == 0 ? -extent.y : extent.y, (i & 4) == 0 ? -extent.z : extent.z);
                    if ((i & 1) == 0) line(World(corner), World(corner + Vector3.right * pose.Size.x), color);
                    if ((i & 2) == 0) line(World(corner), World(corner + Vector3.up * pose.Size.y), color);
                    if ((i & 4) == 0) line(World(corner), World(corner + Vector3.forward * pose.Size.z), color);
                }
                return;
            }
            float waist = pose.Kind == CombatShapeKind.Capsule ? Mathf.Max(0f, pose.Height * .5f - pose.Radius) : 0f;
            void Arc(Vector3 a, Vector3 b, float offset, float start, float sweep)
            {
                Vector3 At(float angle) => World(pose.Radius * (a * Mathf.Cos(angle) + b * Mathf.Sin(angle))
                    + Vector3.up * offset);
                const int segments = 16;
                for (int i = 0; i < segments; i++)
                    line(At(start + i * sweep / segments), At(start + (i + 1) * sweep / segments), color);
            }
            foreach (Vector3 radial in new[] { Vector3.right, Vector3.forward })
            {
                Arc(radial, Vector3.up, waist, 0f, Mathf.PI);
                Arc(radial, Vector3.up, -waist, Mathf.PI, Mathf.PI);
                if (waist <= 0f) continue;
                foreach (float sign in new[] { -1f, 1f })
                {
                    Vector3 side = radial * (sign * pose.Radius);
                    line(World(side - Vector3.up * waist), World(side + Vector3.up * waist), color);
                }
            }
            Arc(Vector3.right, Vector3.forward, waist, 0f, 2f * Mathf.PI);
            if (waist > 0f) Arc(Vector3.right, Vector3.forward, -waist, 0f, 2f * Mathf.PI);
        }

        internal static CombatShape MovementShape(CombatBody body) => new CombatShape
        {
            Id = MovementId, Label = "移动胶囊", Kind = CombatShapeKind.Capsule,
            Center = Vector3.up * body.Height * .5f, Height = body.Height, Radius = body.Radius
        };

        internal static bool DrawScene(ref CombatBody body, Matrix4x4 anchor, bool edit, ref string selectedId,
            Func<string, Matrix4x4> localBone = null)
        {
            Vector3 position = anchor.MultiplyPoint3x4(Vector3.zero);
            Quaternion rotation = anchor.rotation;
            var movement = MovementShape(body);
            var movementPose = new CombatShapePose(movement, position, rotation);
            DrawWire(movementPose, MovementColor, DrawLine);
            if (edit && Pick(movementPose.Center + rotation * Vector3.up * body.Height * .5f, MovementColor))
                selectedId = MovementId;
            var hurtboxes = body.Hurtboxes ?? Array.Empty<CombatShape>();
            for (int i = 0; i < hurtboxes.Length; i++)
            {
                var shape = hurtboxes[i];
                if (shape.Disabled || !shape.Validate(out _)) continue;
                Matrix4x4 shapeAnchor = localBone == null ? anchor : anchor * localBone(shape.Anchor);
                Vector3 shapePosition = shapeAnchor.MultiplyPoint3x4(Vector3.zero);
                Quaternion shapeRotation = shapeAnchor.rotation;
                var pose = new CombatShapePose(shape, shapePosition, shapeRotation);
                DrawWire(pose, HurtColor, DrawLine);
                if (edit && Pick(pose.Center, HurtColor)) selectedId = shape.Id;
                if (!edit || selectedId != shape.Id) continue;
                EditorGUI.BeginChangeCheck();
                if (Tools.current == Tool.Rotate && shape.Kind != CombatShapeKind.Sphere)
                {
                    var rotated = Handles.RotationHandle(pose.Rotation, pose.Center);
                    shape.Euler = (Quaternion.Inverse(shapeRotation) * rotated).eulerAngles;
                }
                else if (Tools.current == Tool.Scale)
                {
                    float handles = HandleUtility.GetHandleSize(pose.Center) * .6f;
                    if (shape.Kind == CombatShapeKind.Box)
                    {
                        Vector3 size = Handles.ScaleHandle(shape.Size, pose.Center, pose.Rotation, handles);
                        shape.Size = Vector3.Max(Vector3.one * .01f, size);
                    }
                    else
                    {
                        float shapeRadius = Handles.ScaleSlider(shape.Radius, pose.Center, pose.Rotation * Vector3.right, pose.Rotation, handles, .01f);
                        shape.Radius = Mathf.Max(.01f, shapeRadius);
                        if (shape.Kind == CombatShapeKind.Capsule)
                        {
                            float shapeHalfHeight = Handles.ScaleSlider(shape.Height * .5f, pose.Center, pose.Rotation * Vector3.up, pose.Rotation, handles, .01f);
                            shape.Height = Mathf.Max(2f * shape.Radius, shapeHalfHeight * 2f);
                        }
                    }
                }
                else
                {
                    Vector3 center = Handles.PositionHandle(pose.Center, shapeRotation);
                    shape.Center = Quaternion.Inverse(shapeRotation) * (center - shapePosition);
                }
                if (!EditorGUI.EndChangeCheck()) continue;
                body.Hurtboxes = (CombatShape[])hurtboxes.Clone();
                body.Hurtboxes[i] = shape;
                return true;
            }
            if (!edit || selectedId != MovementId) return false;
            EditorGUI.BeginChangeCheck();
            float radius = Handles.ScaleSlider(body.Radius, movementPose.Center, rotation * Vector3.right,
                rotation, HandleUtility.GetHandleSize(movementPose.Center) * .6f, .01f);
            float halfHeight = Handles.ScaleSlider(body.Height * .5f, movementPose.Center, rotation * Vector3.up,
                rotation, HandleUtility.GetHandleSize(movementPose.Center) * .6f, .01f);
            if (!EditorGUI.EndChangeCheck()) return false;
            body.Radius = Mathf.Max(.01f, radius);
            body.Height = Mathf.Max(2f * body.Radius, halfHeight * 2f);
            return true;
        }

        private static void DrawLine(Vector3 from, Vector3 to, Color color)
        {
            using (new Handles.DrawingScope(color)) Handles.DrawLine(from, to);
        }

        private static bool Pick(Vector3 center, Color color)
        {
            using var tint = new Handles.DrawingScope(color);
            float size = HandleUtility.GetHandleSize(center) * .06f;
            return Handles.Button(center, Quaternion.identity, size, size, Handles.DotHandleCap);
        }
    }
}
