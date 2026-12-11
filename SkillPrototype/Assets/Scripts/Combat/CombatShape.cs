using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum CombatShapeKind { Sphere, Capsule, Box }

    [Serializable]
    public struct CombatShape
    {
        public string Id, Label, Anchor;
        public CombatShapeKind Kind;
        public Vector3 Center, Euler, Size;
        public float Radius, Height;
        public bool Disabled;

        public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Id : Label;

        public static CombatShape Create(CombatShapeKind kind, string label, string anchor = "") =>
            new CombatShape
            {
                Id = Guid.NewGuid().ToString("N"), Label = label, Anchor = anchor, Kind = kind,
                Radius = .18f, Height = .55f, Size = new Vector3(.3f, .55f, .3f)
            };

        public bool Validate(out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(Id)) error = "碰撞体缺少标识。";
            else if (!Finite(Center) || !Finite(Euler)) error = "碰撞体位置和旋转必须为有限数值。";
            else switch (Kind)
            {
                case CombatShapeKind.Sphere:
                    if (!Positive(Radius)) error = "球体半径必须大于零。";
                    break;
                case CombatShapeKind.Capsule:
                    if (!ValidCapsule(Radius, Height)) error = "胶囊高度至少为直径。";
                    break;
                case CombatShapeKind.Box:
                    if (!Positive(Size.x) || !Positive(Size.y) || !Positive(Size.z))
                        error = "盒体三个尺寸均须大于零。";
                    break;
                default:
                    error = "未知碰撞体形状。";
                    break;
            }
            return error == null;
        }

        internal static bool ValidCapsule(float radius, float height) =>
            Positive(radius) && Positive(height) && height >= 2f * radius;
        private static bool Positive(float value) => float.IsFinite(value) && value > 0f;
        private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }

    [Serializable]
    public struct CombatBody
    {
        public bool Enabled;
        public float Radius, Height;
        public CombatShape[] Hurtboxes;

        public static CombatBody Create(float radius, float height)
        {
            height = Mathf.Max(height, 2f * radius);
            var torso = CombatShape.Create(CombatShapeKind.Capsule, "躯干");
            torso.Radius = radius;
            torso.Height = height;
            torso.Center = Vector3.up * (height * .5f);
            return new CombatBody { Enabled = true, Radius = radius, Height = height, Hurtboxes = new[] { torso } };
        }

        public CombatBody Copy()
        {
            var copy = this;
            copy.Hurtboxes = Hurtboxes == null ? null : (CombatShape[])Hurtboxes.Clone();
            return copy;
        }

        public bool Validate(out string error)
        {
            error = null;
            if (!Enabled) return true;
            if (!CombatShape.ValidCapsule(Radius, Height))
            {
                error = "移动胶囊需要正半径，高度至少为直径。";
                return false;
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var shape in Hurtboxes ?? Array.Empty<CombatShape>())
            {
                if (!shape.Validate(out error)) return false;
                if (ids.Add(shape.Id)) continue;
                error = "两个受击体使用了同一标识。";
                return false;
            }
            return true;
        }
    }
}
