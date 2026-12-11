using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private static readonly WeaponMarkers DefaultBladeMarkers = WeaponMarkers.Default();
        private Transform trajectoryWeapon;
        private WeaponMarkers trajectoryMarkers = DefaultBladeMarkers;
        private ActionScore trajectoryScore;
        private bool calibratedWeapon;
        internal Transform TrajectoryTarget;
        internal string TrajectoryWeaponAttachmentId { get; private set; }
        public BladeTrajectoryDiagnostics TrajectoryDiagnostics { get; private set; }

        internal Pose TrajectoryFrame(BladeTrajectorySpace space)
        {
            if (space == BladeTrajectorySpace.World) return new Pose(Vector3.zero, Quaternion.identity);
            if (space == BladeTrajectorySpace.Target && TrajectoryTarget)
                return new Pose(TrajectoryTarget.position, TrajectoryTarget.rotation);
            return new Pose(PreviewFeet, transform.rotation);
        }

        internal (Transform model, WeaponMarkers markers) CurrentWeaponMarkers => (trajectoryWeapon, trajectoryMarkers);
        internal Vector3 TrajectoryFootPosition(bool left) => ControlPosition(left ? 4 : 5);

        private void PrepareTrajectoryWeapon(ActionScore score)
        {
            trajectoryScore = score;
            trajectoryWeapon = null;
            TrajectoryWeaponAttachmentId = null;
            trajectoryMarkers = DefaultBladeMarkers;
            calibratedWeapon = false;
            var parent = score?.WeaponTrajectory?.Enabled == true || score?.WeaponMarkers?.Enabled == true
                ? SocketTransform(VisualSocket.RightHand) : rightArm.Hand;
            if (swordVisual.parent != parent) swordVisual.SetParent(parent, false);
        }

        private void UseTrajectoryWeapon(Transform model, WeaponMarkers markers, string attachmentId = null)
        {
            bool enabled = markers != null && markers.Enabled;
            if (!enabled && attachmentId != null && TrajectoryWeaponAttachmentId != null && calibratedWeapon) return;
            trajectoryWeapon = model;
            TrajectoryWeaponAttachmentId = attachmentId;
            trajectoryMarkers = enabled ? markers : DefaultBladeMarkers;
            calibratedWeapon = enabled || model == swordVisual;
        }

        private void ApplyBladeTrajectory(BladeTrajectory path, float time)
        {
            TrajectoryDiagnostics = default;
            if (path == null || !path.IsActive(time) || !path.TrySample(time, out var point, out var edge)) return;
            Pose frame = TrajectoryFrame(path.Space);
            var markers = trajectoryMarkers;
            var diagnostics = new BladeTrajectoryDiagnostics
            {
                Active = true,
                HasTarget = path.Space != BladeTrajectorySpace.Target || TrajectoryTarget,
                TargetTip = frame.position + frame.rotation * point,
                TargetEdge = frame.rotation * edge * Vector3.right
            };
            if (!trajectoryWeapon)
            {
                TrajectoryDiagnostics = diagnostics;
                return;
            }
            Vector3 actualTip = trajectoryWeapon.TransformPoint(markers.Tip);
            Vector3 axis = actualTip - trajectoryWeapon.TransformPoint(markers.Guard);
            Vector3 across = trajectoryWeapon.TransformVector(markers.EdgeDirection);
            Vector3 up = trajectoryWeapon.TransformVector(markers.UpDirection);
            bool hasBasis = WeaponMarkers.TryBasis(axis, across, up, out var currentBasis);
            diagnostics.MarkersValid = hasBasis && calibratedWeapon;
            diagnostics.ActualTip = actualTip;
            diagnostics.ActualEdge = hasBasis ? currentBasis * Vector3.right : Vector3.zero;
            TrajectoryDiagnostics = diagnostics;
            if (!hasBasis || !diagnostics.HasTarget) return;

            var hand = SocketTransform(VisualSocket.RightHand);
            Quaternion correction = frame.rotation * edge * Quaternion.Inverse(currentBasis);
            Vector3 wristTarget = diagnostics.TargetTip - correction * (actualTip - hand.position);
            Quaternion wristRotation = correction * hand.rotation;
            Transform chest = human ? human.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? human.GetBoneTransform(HumanBodyBones.Chest) ?? human.GetBoneTransform(HumanBodyBones.Spine) : body;
            Quaternion chestDelta = Quaternion.identity;
            if (chest && path.ChestFollow > 0f)
            {
                Vector3 from = Vector3.ProjectOnPlane(hand.position - chest.position, transform.up);
                Vector3 to = Vector3.ProjectOnPlane(wristTarget - chest.position, transform.up);
                if (from.sqrMagnitude > .0001f && to.sqrMagnitude > .0001f)
                {
                    float angle = Mathf.Clamp(Vector3.SignedAngle(from, to, transform.up), -45f, 45f);
                    chestDelta = Quaternion.AngleAxis(angle * Mathf.Clamp01(path.ChestFollow), transform.up);
                    RememberBoneLocals(chest);
                    chest.rotation = chestDelta * chest.rotation;
                }
            }

            diagnostics.RightArmAvailable = FollowTrajectoryArm(false, wristTarget, wristRotation, path.RightElbow, chestDelta);
            diagnostics.ActualTip = trajectoryWeapon.TransformPoint(markers.Tip);
            if (WeaponMarkers.TryBasis(diagnostics.ActualTip - trajectoryWeapon.TransformPoint(markers.Guard),
                trajectoryWeapon.TransformVector(markers.EdgeDirection), trajectoryWeapon.TransformVector(markers.UpDirection), out var actualBasis))
                diagnostics.ActualEdge = actualBasis * Vector3.right;
            if (path.SupportHand > 0f)
            {
                var left = SocketTransform(VisualSocket.LeftHand);
                Vector3 support = trajectoryWeapon.TransformPoint(markers.SupportGrip);
                diagnostics.SupportArmAvailable = FollowTrajectoryArm(true, Vector3.Lerp(left.position, support, path.SupportHand),
                    Quaternion.Slerp(left.rotation, wristRotation, path.SupportHand), path.LeftElbow, chestDelta);
                diagnostics.SupportError = Vector3.Distance(left.position, support);
            }

            Pose footFrame = TrajectoryFrame(path.FootSpace);
            if (path.LockLeftFoot)
            {
                Vector3 anchor = footFrame.position + footFrame.rotation * path.LeftFootAnchor;
                diagnostics.LeftFootAvailable = FollowTrajectoryFoot(true, anchor);
                diagnostics.LeftFootError = Vector3.Distance(anchor, TrajectoryFootPosition(true));
            }
            if (path.LockRightFoot)
            {
                Vector3 anchor = footFrame.position + footFrame.rotation * path.RightFootAnchor;
                diagnostics.RightFootAvailable = FollowTrajectoryFoot(false, anchor);
                diagnostics.RightFootError = Vector3.Distance(anchor, TrajectoryFootPosition(false));
            }
            TrajectoryDiagnostics = diagnostics;
        }

        private bool FollowTrajectoryArm(bool left, Vector3 target, Quaternion rotation, Vector3 elbow, Quaternion chestDelta)
        {
            Vector3 hint = transform.TransformVector(elbow);
            if (human)
                return FollowHumanLimb(left ? 9 : 7, left ? 10 : 8, left ? 3 : 2, target, rotation, hint);
            var arm = left ? leftArm : rightArm;
            Vector3 shoulder = body.position + chestDelta * (arm.ShoulderPosition - body.position);
            Vector3 pole = arm.ElbowPosition + hint;
            SolveLimb(shoulder, pole, target, .34f, .34f, transform.up, out var solvedElbow, out var solvedWrist);
            arm.Follow(shoulder, solvedElbow, solvedWrist, rotation);
            return true;
        }

        private bool FollowTrajectoryFoot(bool left, Vector3 target)
        {
            if (human)
            {
                var foot = HumanJoint(left ? 4 : 5);
                return foot && FollowHumanLimb(left ? 11 : 13, left ? 12 : 14, left ? 4 : 5, target, foot.rotation, Vector3.zero);
            }
            var leg = left ? leftLeg : rightLeg;
            leg.LockSole(transform.InverseTransformPoint(target));
            return true;
        }

        private bool FollowHumanLimb(int first, int second, int last, Vector3 target, Quaternion rotation, Vector3 hint)
        {
            Transform upper = HumanJoint(first), lower = HumanJoint(second), end = HumanJoint(last);
            if (!upper || !lower || !end) return false;
            Vector3 shoulder = upper.position;
            float a = Vector3.Distance(lower.position, shoulder), b = Vector3.Distance(end.position, lower.position);
            if (a < .0001f || b < .0001f) return false;
            SolveLimb(shoulder, lower.position + hint, target, a, b, transform.forward, out var elbow, out var wrist);
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, wrist - lower.position) * lower.rotation;
            end.rotation = rotation;
            return true;
        }

        internal static void SolveLimb(Vector3 start, Vector3 pole, Vector3 target, float upper, float lower, Vector3 bendFallback,
            out Vector3 joint, out Vector3 end)
        {
            Vector3 offset = target - start;
            Vector3 direction = offset.sqrMagnitude > .00000001f ? offset.normalized : Vector3.forward;
            float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(upper - lower) + .00001f, upper + lower - .00001f);
            Vector3 bend = Vector3.ProjectOnPlane(pole - start, direction);
            if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(bendFallback, direction);
            if (bend.sqrMagnitude < .000001f)
                bend = Vector3.Cross(direction, Mathf.Abs(direction.y) < .9f ? Vector3.up : Vector3.right);
            float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            joint = start + direction * along + bend.normalized * height;
            end = start + direction * distance;
        }
    }
}
