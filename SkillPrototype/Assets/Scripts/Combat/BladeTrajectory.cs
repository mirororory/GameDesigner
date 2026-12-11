using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public sealed class WeaponMarkers
    {
        public bool Enabled;
        public Vector3 PrimaryGrip;
        public Vector3 SupportGrip = new Vector3(0f, -.006f, -.15f);
        public Vector3 Guard = Vector3.forward * .09f;
        public Vector3 Tip = Vector3.forward * 1.34f;
        public Vector3 EdgeDirection = Vector3.right;
        public Vector3 UpDirection = Vector3.up;

        public static WeaponMarkers Default() => new WeaponMarkers { Enabled = true };

        internal static bool TryBasis(Vector3 axis, Vector3 edge, Vector3 up, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (axis.sqrMagnitude < .000001f) return false;
            Vector3 across = Vector3.ProjectOnPlane(edge, axis);
            Vector3 normal = across.sqrMagnitude > .000001f
                ? Vector3.Cross(axis, across) : Vector3.ProjectOnPlane(up, axis);
            if (normal.sqrMagnitude < .000001f) return false;
            rotation = Quaternion.LookRotation(axis, normal);
            return true;
        }
    }

    public enum BladeTrajectorySpace { Fighter, World, Target }
    public enum BladeOrientationMode { Keyframed, PathTangent }

    [Serializable]
    public sealed class BladeTrajectoryPoint
    {
        [Range(0f, 1f)] public float Time;
        public Vector3 Position, InTangent, OutTangent, EdgeEuler;
        public float Roll;
    }

    [Serializable]
    public sealed class BladeTrajectory
    {
        public bool Enabled;
        public BladeTrajectorySpace Space;
        public BladeOrientationMode Orientation;
        public Vector3 TangentUp = Vector3.up;
        public float Start, End = .5f;
        public AnimationCurve Progress = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        public BladeTrajectoryPoint[] Points = Array.Empty<BladeTrajectoryPoint>();
        [Range(0f, 1f)] public float ChestFollow = .25f, SupportHand;
        public Vector3 RightElbow, LeftElbow;
        public bool LockLeftFoot, LockRightFoot;
        public Vector3 LeftFootAnchor, RightFootAnchor;
        public BladeTrajectorySpace FootSpace;

        public bool IsActive(float time) => Enabled && End > Start && time >= Start && time <= End;

        public float ProgressAt(float time)
        {
            float t = Mathf.InverseLerp(Start, End, time);
            return Mathf.Clamp01(Progress == null || Progress.length == 0 ? t : Progress.Evaluate(t));
        }

        public bool TrySample(float time, out Vector3 position, out Quaternion rotation)
            => TrySampleProgress(ProgressAt(time), out position, out rotation);

        public bool TrySampleProgress(float progress, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (Points == null) return false;
            BladeTrajectoryPoint previous = null, next = null;
            foreach (var point in Points)
            {
                if (point == null) continue;
                if (point.Time <= progress && (previous == null || point.Time >= previous.Time)) previous = point;
                if (point.Time > progress && (next == null || point.Time < next.Time)) next = point;
            }
            if (previous == null || next == null)
            {
                var point = previous ?? next;
                if (point == null) return false;
                position = point.Position;
                rotation = Quaternion.Euler(point.EdgeEuler);
                if (Orientation == BladeOrientationMode.PathTangent)
                {
                    BladeTrajectoryPoint neighbor = null;
                    foreach (var other in Points)
                    {
                        if (other == null || (previous == null ? other.Time <= point.Time : other.Time >= point.Time)) continue;
                        if (neighbor == null || Mathf.Abs(other.Time - point.Time) < Mathf.Abs(neighbor.Time - point.Time)) neighbor = other;
                    }
                    if (neighbor != null)
                    {
                        Vector3 tangent = previous == null
                            ? EndpointTangent(point.OutTangent, neighbor.Position - point.Position)
                            : EndpointTangent(-point.InTangent, point.Position - neighbor.Position);
                        rotation = TangentRotation(tangent, point.Roll, rotation);
                    }
                }
                return true;
            }
            float t = Mathf.InverseLerp(previous.Time, next.Time, progress);
            float u = 1f - t;
            position = u * u * u * previous.Position
                + 3f * u * u * t * (previous.Position + previous.OutTangent)
                + 3f * u * t * t * (next.Position + next.InTangent)
                + t * t * t * next.Position;
            rotation = Quaternion.Slerp(Quaternion.Euler(previous.EdgeEuler), Quaternion.Euler(next.EdgeEuler), t);
            if (Orientation == BladeOrientationMode.PathTangent)
            {
                Vector3 a = previous.Position, b = a + previous.OutTangent;
                Vector3 d = next.Position, c = d + next.InTangent;
                Vector3 derivative = u * u * (b - a) + 2f * u * t * (c - b) + t * t * (d - c);
                rotation = TangentRotation(EndpointTangent(derivative, d - a), Mathf.Lerp(previous.Roll, next.Roll, t), rotation);
            }
            return true;
        }

        private static Vector3 EndpointTangent(Vector3 tangent, Vector3 chord) => tangent.sqrMagnitude > .00000001f ? tangent : chord;

        private Quaternion TangentRotation(Vector3 direction, float roll, Quaternion fallback)
        {
            if (direction.sqrMagnitude < .00000001f) return fallback;
            Vector3 up = Vector3.ProjectOnPlane(TangentUp, direction);
            if (up.sqrMagnitude < .000001f) up = Vector3.ProjectOnPlane(fallback * Vector3.up, direction);
            if (up.sqrMagnitude < .000001f)
                up = Vector3.ProjectOnPlane(Mathf.Abs(direction.normalized.z) < .9f ? Vector3.forward : Vector3.right, direction);
            var basis = Quaternion.LookRotation(direction, up);
            return basis * Quaternion.AngleAxis(roll, Vector3.forward);
        }
    }

    public struct BladeTrajectoryDiagnostics
    {
        public bool Active, HasTarget, MarkersValid, RightArmAvailable, SupportArmAvailable, LeftFootAvailable, RightFootAvailable;
        public Vector3 TargetTip, ActualTip, TargetEdge, ActualEdge;
        public float TipError => Vector3.Distance(TargetTip, ActualTip);
        public float EdgeError => Vector3.Angle(TargetEdge, ActualEdge);
        public float SupportError, LeftFootError, RightFootError;
    }
}
