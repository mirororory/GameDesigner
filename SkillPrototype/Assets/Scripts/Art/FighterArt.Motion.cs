using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private static readonly SwordPose Rest = new SwordPose(76f, 27f, 0.73f, 0.39f, 0f);
        private static readonly Vector3 LeftFootRest = new Vector3(-0.16f, 0f, 0f);
        private static readonly Vector3 RightFootRest = new Vector3(0.16f, 0f, 0f);
        private static Vector3 OffhandRest => new Vector3(-0.35f, 0.68f, 0.06f);

        // Hips and each foot have independent targets in the fighter's local ground plane.
        // Foot y is sole height. A zero height plants it while the torso continues to turn.
        private static readonly MotionFrame RestFrame = new MotionFrame(Rest, Vector3.zero, Vector2.zero, Vector3.zero,
            LeftFootRest, RightFootRest, new Vector2(-7f, 8f), OffhandRest, 0f);

        private static readonly Stroke Horizontal = new Stroke(
            new MotionFrame(new SwordPose(132f, -16f, 1.05f, 0.49f, 48f),
                hips: new Vector3(0.12f, -0.035f, -0.10f), lean: new Vector2(-9f, -15f), head: new Vector3(2f, -32f, 9f),
                leftFoot: new Vector3(-0.21f, 0.12f, -0.05f), rightFoot: new Vector3(0.29f, 0f, -0.21f),
                footYaw: new Vector2(-31f, 50f), offhand: new Vector3(-0.52f, 1.03f, 0.35f), grip: 0f),
            new MotionFrame(new SwordPose(0f, 0f, 0.99f, 0.64f, 5f),
                hips: new Vector3(-0.07f, -0.055f, 0.10f), lean: new Vector2(12f, 10f), head: new Vector3(5f, -4f, -9f),
                leftFoot: new Vector3(-0.42f, 0f, 0.25f), rightFoot: new Vector3(0.29f, 0f, -0.21f),
                footYaw: new Vector2(-22f, 42f), offhand: new Vector3(-0.43f, 0.95f, -0.28f), grip: 0f),
            new MotionFrame(new SwordPose(-104f, 12f, 0.80f, 0.56f, -55f),
                hips: new Vector3(-0.17f, -0.10f, 0.13f), lean: new Vector2(19f, 13f), head: new Vector3(-7f, 43f, -8f),
                leftFoot: new Vector3(-0.42f, 0f, 0.25f), rightFoot: new Vector3(0.24f, 0f, -0.15f),
                footYaw: new Vector2(-26f, -14f), offhand: new Vector3(-0.35f, 0.79f, -0.40f), grip: 0f),
            drawEnd: 0.54f, strikeStart: 0.60f, followEnd: 0.38f, recoverStart: 0.45f,
            trailColor: new Color(0.52f, 0.96f, 0.94f));

        private static readonly Stroke Vertical = new Stroke(
            new MotionFrame(new SwordPose(10f, -107f, 1.62f, 0.19f, 4f, 0.12f),
                hips: new Vector3(-0.03f, 0.075f, -0.17f), lean: new Vector2(-21f, -5f), head: new Vector3(13f, -3f, 4f),
                leftFoot: new Vector3(-0.25f, 0f, -0.21f), rightFoot: new Vector3(0.23f, 0.26f, 0.24f),
                footYaw: new Vector2(-18f, 11f), offhand: OffhandRest, grip: 1f),
            new MotionFrame(new SwordPose(0f, 14f, 1.19f, 0.59f, -1f, 0.06f),
                hips: new Vector3(0.01f, -0.13f, 0.10f), lean: new Vector2(29f, 3f), head: new Vector3(-10f, 2f, -3f),
                leftFoot: new Vector3(-0.25f, 0f, -0.21f), rightFoot: new Vector3(0.26f, 0f, 0.42f),
                footYaw: new Vector2(-17f, 4f), offhand: OffhandRest, grip: 1f),
            new MotionFrame(new SwordPose(2f, 28f, 0.83f, 0.53f, 2f, 0.07f),
                hips: new Vector3(0.02f, -0.23f, 0.13f), lean: new Vector2(40f, -4f), head: new Vector3(-24f, -2f, 5f),
                leftFoot: new Vector3(-0.25f, 0f, -0.21f), rightFoot: new Vector3(0.26f, 0f, 0.42f),
                footYaw: new Vector2(-17f, 4f), offhand: OffhandRest, grip: 1f),
            drawEnd: 0.46f, strikeStart: 0.77f, followEnd: 0.18f, recoverStart: 0.52f,
            trailColor: new Color(0.41f, 0.77f, 1f));

        private static readonly Stroke Thrust = new Stroke(
            new MotionFrame(new SwordPose(3f, -5f, 0.85f, -0.29f, 68f, 0.42f),
                hips: new Vector3(0.06f, -0.10f, -0.15f), lean: new Vector2(5f, -11f), head: new Vector3(2f, -59f, 5f),
                leftFoot: new Vector3(-0.16f, 0f, -0.34f), rightFoot: new Vector3(0.17f, 0f, 0.18f),
                footYaw: new Vector2(-62f, 3f), offhand: new Vector3(-0.30f, 0.98f, 0.34f), grip: 0f),
            new MotionFrame(new SwordPose(0f, 0f, 0.95f, 0.72f, -37f, 0.14f),
                hips: new Vector3(0.07f, -0.18f, 0.24f), lean: new Vector2(32f, -17f), head: new Vector3(-18f, 35f, 15f),
                leftFoot: new Vector3(-0.16f, 0f, -0.34f), rightFoot: new Vector3(0.20f, 0f, 0.56f),
                footYaw: new Vector2(-62f, 3f), offhand: new Vector3(-0.40f, 0.91f, -0.32f), grip: 0f),
            new MotionFrame(new SwordPose(0f, 6f, 0.91f, 0.51f, -20f, 0.16f),
                hips: new Vector3(0.06f, -0.12f, 0.16f), lean: new Vector2(20f, -12f), head: new Vector3(-12f, 18f, 10f),
                leftFoot: new Vector3(-0.16f, 0f, -0.34f), rightFoot: new Vector3(0.20f, 0f, 0.54f),
                footYaw: new Vector2(-54f, 3f), offhand: new Vector3(-0.33f, 0.86f, -0.23f), grip: 0f),
            drawEnd: 0.54f, strikeStart: 0.79f, followEnd: 0.23f, recoverStart: 0.25f,
            trailColor: new Color(1f, 0.94f, 0.68f));

        private static readonly Stroke Wave = new Stroke(
            new MotionFrame(new SwordPose(-106f, -6f, 1.04f, 0.58f, -56f, 0.03f),
                hips: new Vector3(-0.13f, -0.065f, -0.10f), lean: new Vector2(4f, 14f), head: new Vector3(-3f, 44f, -8f),
                leftFoot: new Vector3(-0.38f, 0f, 0.19f), rightFoot: new Vector3(0.25f, 0.08f, -0.24f),
                footYaw: new Vector2(-27f, 12f), offhand: OffhandRest, grip: 1f),
            new MotionFrame(new SwordPose(0f, 4f, 1.04f, 0.56f, 8f),
                hips: new Vector3(-0.02f, -0.115f, 0.13f), lean: new Vector2(16f, -4f), head: new Vector3(-9f, -7f, 4f),
                leftFoot: new Vector3(-0.38f, 0f, 0.19f), rightFoot: new Vector3(0.41f, 0f, 0.08f),
                footYaw: new Vector2(-13f, 21f), offhand: OffhandRest, grip: 1f),
            new MotionFrame(new SwordPose(108f, -6f, 0.92f, 0.52f, 58f, 0.08f),
                hips: new Vector3(0.17f, -0.13f, 0.12f), lean: new Vector2(13f, -17f), head: new Vector3(-8f, -43f, 13f),
                leftFoot: new Vector3(-0.30f, 0f, 0.11f), rightFoot: new Vector3(0.41f, 0f, 0.08f),
                footYaw: new Vector2(2f, 31f), offhand: new Vector3(-0.41f, .94f, -.27f), grip: .37f),
            drawEnd: 0.49f, strikeStart: 0.66f, followEnd: 0.29f, recoverStart: 0.49f,
            trailColor: new Color(0.67f, 0.95f, 1f));

        // The timing adjustment changes how long the fighter holds the left-side windup.
        // The edge crosses straight ahead at the logical release for every setting.
        internal static float WaveSweepStart(float windup, float poseOffset) =>
            windup * Mathf.Clamp(Wave.StrikeStart + poseOffset * (2f / 3f), .56f, .76f);

        private readonly struct MotionFrame
        {
            public readonly SwordPose Sword;
            public readonly Vector3 Hips, Head, LeftFoot, RightFoot, Offhand;
            public readonly Vector2 Lean, FootYaw;
            public readonly float Grip;

            public MotionFrame(SwordPose sword, Vector3 hips, Vector2 lean, Vector3 head,
                Vector3 leftFoot, Vector3 rightFoot, Vector2 footYaw, Vector3 offhand, float grip)
            {
                Sword = sword;
                Hips = hips;
                Lean = lean;
                Head = head;
                LeftFoot = leftFoot;
                RightFoot = rightFoot;
                FootYaw = footYaw;
                Offhand = offhand;
                Grip = grip;
            }

            public static MotionFrame Blend(MotionFrame from, MotionFrame to, float t) => new MotionFrame(
                SwordPose.Blend(from.Sword, to.Sword, t),
                Vector3.Lerp(from.Hips, to.Hips, t),
                Vector2.Lerp(from.Lean, to.Lean, t),
                Vector3.Lerp(from.Head, to.Head, t),
                Vector3.Lerp(from.LeftFoot, to.LeftFoot, t),
                Vector3.Lerp(from.RightFoot, to.RightFoot, t),
                Vector2.Lerp(from.FootYaw, to.FootYaw, t),
                Vector3.Lerp(from.Offhand, to.Offhand, t),
                Mathf.Lerp(from.Grip, to.Grip, t));

            public MotionFrame WithFootwork(MotionFrame gait, float amount) => new MotionFrame(Sword,
                Vector3.Lerp(Hips, gait.Hips, amount * 0.76f), Lean + gait.Lean * (amount * 0.27f), Head,
                Vector3.Lerp(LeftFoot, gait.LeftFoot, amount), Vector3.Lerp(RightFoot, gait.RightFoot, amount),
                Vector2.Lerp(FootYaw, gait.FootYaw, amount), Offhand, Grip);

            public MotionFrame Adjust(StrokeAdjustment delta) => new MotionFrame(
                new SwordPose(Sword.Yaw + delta.BladeYaw, Sword.Pitch + delta.BladePitch,
                    Sword.Height + delta.HandHeight, Sword.Reach + delta.HandReach, Sword.Torso + delta.TorsoYaw, Sword.Offset),
                Hips, Lean, Head, LeftFoot + Vector3.forward * delta.LeftFootForward,
                RightFoot + Vector3.forward * delta.RightFootForward, FootYaw, Offhand, Grip);
        }

        private readonly struct Stroke
        {
            public readonly MotionFrame Draw, Contact, Follow;
            public readonly float DrawEnd, StrikeStart, FollowEnd, RecoverStart;
            public readonly Color TrailColor;

            public Stroke(MotionFrame draw, MotionFrame contact, MotionFrame follow,
                float drawEnd, float strikeStart, float followEnd, float recoverStart, Color trailColor)
            {
                Draw = draw;
                Contact = contact;
                Follow = follow;
                DrawEnd = drawEnd;
                StrikeStart = strikeStart;
                FollowEnd = followEnd;
                RecoverStart = recoverStart;
                TrailColor = trailColor;
            }
        }
    }
}
