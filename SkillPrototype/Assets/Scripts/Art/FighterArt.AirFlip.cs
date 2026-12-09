using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    internal readonly struct AirFlipPose
    {
        public static readonly Vector3 Pivot = Vector3.up * .86f;
        public readonly float Progress;
        public readonly Vector3 Axis;
        public readonly Quaternion Rotation;
        private readonly Vector3 pivot;
        public bool Active => Progress > 0f && Progress < 1f;

        public AirFlipPose(float progress, Vector3 axis) : this(progress, axis, Pivot)
        {
        }

        public AirFlipPose(float progress, Vector3 axis, Vector3 pivot)
        {
            Progress = progress;
            Axis = axis;
            this.pivot = pivot;
            Rotation = progress > 0f && progress < 1f
                ? Quaternion.AngleAxis(Angle(progress), axis) : Quaternion.identity;
        }

        // Give the launch a little rotation immediately, then let the tucked part carry most of the turn.
        public static float Angle(float progress) => 360f * Mathf.Lerp(progress, Mathf.SmoothStep(0f, 1f, progress), .78f);
        public Vector3 Point(Vector3 point) => Active ? pivot + Rotation * (point - pivot) : point;
        public Vector3 InversePoint(Vector3 point) => Active ? pivot + Quaternion.Inverse(Rotation) * (point - pivot) : point;

        public void TransformRigPart(Transform part)
        {
            part.localPosition = Point(part.localPosition);
            part.localRotation = Rotation * part.localRotation;
        }
    }

    public sealed partial class FighterArt
    {
        private AirFlipPose airFlip;
        private bool secondJumpPose;
        private float flipTakeoffPhase;
        private LineRenderer flipTrail;

        internal void SetAirFlip(AirFlipPose pose, bool secondJump, float takeoffPhase = 0f)
        {
            airFlip = pose;
            secondJumpPose = secondJump;
            flipTakeoffPhase = takeoffPhase;
        }

        private MotionFrame TuckForFlip(MotionFrame pose, bool carrySword)
        {
            float t = airFlip.Progress;
            float tuck = Ease(t / .23f) * (1f - Ease((t - .60f) / .35f));
            var compact = new MotionFrame(
                carrySword ? new SwordPose(61f, -74f, .98f, .35f, 3f, .10f) : pose.Sword,
                new Vector3(0f, .005f, .02f), pose.Lean * .18f, new Vector3(14f, 0f, -5f),
                new Vector3(-.17f, .33f, .30f), new Vector3(.17f, .41f, .19f),
                new Vector2(-6f, 11f), carrySword ? new Vector3(-.32f, .94f, .27f) : pose.Offhand, pose.Grip);
            return MotionFrame.Blend(pose, compact, tuck);
        }

        private void BuildFlipTrail()
        {
            flipTrail = new GameObject("Double jump air trail").AddComponent<LineRenderer>();
            flipTrail.transform.SetParent(transform, false);
            flipTrail.useWorldSpace = false;
            flipTrail.positionCount = 13;
            flipTrail.numCapVertices = 3;
            flipTrail.sharedMaterial = parts.MotionTraceMaterial();
            flipTrail.shadowCastingMode = ShadowCastingMode.Off;
            flipTrail.receiveShadows = false;
            flipTrail.startWidth = .006f;
            flipTrail.endWidth = .065f;
            flipTrail.enabled = false;
        }

        private void DrawFlipTrail()
        {
            float t = airFlip.Progress;
            float opacity = Ease((t - .12f) / .19f) * (1f - Ease((t - .66f) / .30f));
            flipTrail.enabled = opacity > .001f;
            if (!flipTrail.enabled) return;

            float head = AirFlipPose.Angle(t);
            float tail = AirFlipPose.Angle(Mathf.Max(0f, t - .23f));
            Vector3 origin = AirFlipPose.Pivot + airFlip.Axis * .46f;
            Vector3 spoke = Vector3.down * .65f;
            for (int i = 0; i < flipTrail.positionCount; i++)
            {
                float angle = Mathf.Lerp(tail, head, i / (flipTrail.positionCount - 1f));
                flipTrail.SetPosition(i, origin + Quaternion.AngleAxis(angle, airFlip.Axis) * spoke);
            }
            flipTrail.startColor = new Color(.30f, .86f, 1f, 0f);
            flipTrail.endColor = new Color(.56f, .95f, 1f, opacity * .77f);
        }
    }
}
