using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private Vector2 localMotionVelocity;
        private Vector2 localMotionAcceleration;
        private float groundCycle;
        private float sampledRunBlend;
        private float jumpProgress;
        private float landingWeight;
        private float dashWeight;

        public void SetLocomotion(Vector2 localVelocity, Vector2 localAcceleration, float gaitPhase,
            float jump01 = 0f, float land01 = 0f, float dash01 = 0f, float runBlend = -1f)
        {
            localMotionVelocity = localVelocity;
            localMotionAcceleration = localAcceleration;
            groundCycle = Mathf.Repeat(gaitPhase, 1f);
            sampledRunBlend = runBlend >= 0f ? Mathf.Clamp01(runBlend) : MovementSettings.Default.RunBlend(localVelocity);
            jumpProgress = Mathf.Clamp01(jump01);
            landingWeight = Mathf.Clamp01(land01);
            dashWeight = Mathf.Clamp01(dash01);
        }

        private readonly struct GaitSample
        {
            public readonly MotionFrame Frame;
            public readonly Vector2 ToePitch;
            public readonly float Moving, Run, Tuck, Stride, PelvisYaw;
            public readonly bool LeftSupport, RightSupport;

            public GaitSample(MotionFrame frame, Vector2 toePitch, float moving, float run, float tuck, float stride, float pelvisYaw,
                bool leftSupport, bool rightSupport)
            {
                Frame = frame;
                ToePitch = toePitch;
                Moving = moving;
                Run = run;
                Tuck = tuck;
                Stride = stride;
                PelvisYaw = pelvisYaw;
                LeftSupport = leftSupport;
                RightSupport = rightSupport;
            }
        }

        private GaitSample SampleGait(float idleWeight)
        {
            float speed = localMotionVelocity.magnitude;
            float moving = Ease(speed / 2.1f);
            float run = sampledRunBlend;
            Vector2 travel = localMotionVelocity.normalized;
            Vector2 acceleration = Vector2.ClampMagnitude(localMotionAcceleration / 18f, 1f);
            Vector3 direction = new Vector3(travel.x, 0f, travel.y);
            float strafe = Mathf.Abs(travel.x) * moving;
            float backward = Mathf.Max(0f, -travel.y) * moving;
            float stride = Mathf.Sin(groundCycle * 2f * Mathf.PI) * moving;
            float breath = gunEquipped ? 0f : Mathf.Sin(movementClock * 1.45f) * 0.018f * (1f - moving) * idleWeight;
            float bounce = (0.5f - 0.5f * Mathf.Cos(groundCycle * 4f * Mathf.PI)) * moving * (0.035f + run * 0.04f);
            float landing = Ease(landingWeight);
            float blink = Ease(dashWeight);
            float pelvisYaw = 15f * travel.x * moving + stride * (10f - strafe * 4f);
            float shoulderYaw = -stride * (5f - strafe * 2f) + travel.x * moving * 6f;

            float leanPitch = travel.y * moving * (7f + 16f * run) + acceleration.y * 11f - landing * 12f;
            float leanRoll = -travel.x * moving * (8f + 10f * run) - acceleration.x * 12f + stride * 3.5f;
            Vector3 hips = new Vector3(acceleration.x * 0.078f,
                breath + bounce - run * 0.04f - backward * 0.035f - landing * 0.145f,
                acceleration.y * 0.075f) + direction * (moving * (0.045f + 0.07f * run));
            hips += (direction * 0.09f - Vector3.up * 0.055f) * blink;

            float cycleDistance = MovementSettings.StrideLength(run);
            float support = Mathf.Lerp(0.62f, 0.43f, run);
            float footWidth = 0.16f + strafe * 0.16f + landing * 0.045f;
            float lift = (0.12f + run * 0.12f + strafe * 0.05f) * moving;
            Vector3 leftBase = Vector3.left * footWidth;
            Vector3 rightBase = Vector3.right * footWidth;
            Vector3 leftFoot = leftBase + GaitFoot(groundCycle, support, cycleDistance, direction, moving, lift, out float leftToe);
            Vector3 rightFoot = rightBase + GaitFoot(groundCycle + 0.5f, support, cycleDistance, direction, moving, lift, out float rightToe);
            bool leftContact = groundCycle < support;
            bool rightContact = Mathf.Repeat(groundCycle + .5f, 1f) < support;
            Vector2 footYaw = RestFrame.FootYaw + Vector2.one * (travel.x * moving * 17f);
            float tuck = 0f;
            Vector3 offhand = OffhandRest + direction * (-stride * (0.18f + run * 0.12f));
            float sideMix = Ease((Mathf.Abs(travel.x) - 0.38f) / 0.55f) * moving;
            float rearMix = Ease((-travel.y - .13f) / .78f) * moving;
            if (gunEquipped && !airborne && rearMix > 0f)
            {
                float rearSupport = Mathf.Lerp(.51f, .42f, run);
                Vector3 rearLeft = GunBackStep(groundCycle, rearSupport, cycleDistance, direction, moving, run,
                    out float rearLeftToe, out bool rearLeftContact);
                Vector3 rearRight = GunBackStep(groundCycle + .5f, rearSupport, cycleDistance, direction, moving, run,
                    out float rearRightToe, out bool rearRightContact);
                leftFoot = Vector3.Lerp(leftFoot, Vector3.left * footWidth + rearLeft, rearMix);
                rightFoot = Vector3.Lerp(rightFoot, Vector3.right * footWidth + rearRight, rearMix);
                leftToe = Mathf.Lerp(leftToe, rearLeftToe, rearMix);
                rightToe = Mathf.Lerp(rightToe, rearRightToe, rearMix);
                hips.y -= rearMix * (.038f + .028f * Mathf.Abs(stride));
                footYaw = Vector2.Lerp(footYaw, RestFrame.FootYaw * .75f + Vector2.one * (travel.x * 9f), rearMix);
                if (rearMix > .50f)
                {
                    leftContact = rearLeftContact;
                    rightContact = rearRightContact;
                }
            }
            if (!airborne && sideMix > 0f)
            {
                float side = gunEquipped && gunLeadSide != 0f ? gunLeadSide : Mathf.Sign(travel.x);
                SideStep(side, run, groundCycle, cycleDistance, out Vector3 sideLeft, out Vector3 sideRight,
                    out Vector2 sideYaw, out Vector2 sideToe, out float weight, out float load,
                    out bool sideLeftContact, out bool sideRightContact);
                leftFoot = Vector3.Lerp(leftFoot, sideLeft, sideMix);
                rightFoot = Vector3.Lerp(rightFoot, sideRight, sideMix);
                footYaw = Vector2.Lerp(footYaw, sideYaw, sideMix);
                leftToe = Mathf.Lerp(leftToe, sideToe.x, sideMix);
                rightToe = Mathf.Lerp(rightToe, sideToe.y, sideMix);
                hips.x = Mathf.Lerp(hips.x, acceleration.x * .061f + side * weight * .11f, sideMix);
                hips.y -= load * .062f * sideMix;
                pelvisYaw = Mathf.Lerp(pelvisYaw, side * (7f + weight * 15f), sideMix);
                shoulderYaw = Mathf.Lerp(shoulderYaw, side * (3f - weight * 14f), sideMix);
                leanRoll = Mathf.Lerp(leanRoll, -side * (6f + weight * 7f) - acceleration.x * 9f, sideMix);
                offhand = Vector3.Lerp(offhand,
                    new Vector3(OffhandRest.x - side * weight * .10f, OffhandRest.y + load * .075f, OffhandRest.z + weight * .16f),
                    sideMix);
                if (sideMix > .50f)
                {
                    leftContact = sideLeftContact;
                    rightContact = sideRightContact;
                }
            }
            if (airborne)
            {
                float posePhase = secondJumpPose
                    ? Mathf.Lerp(flipTakeoffPhase, Mathf.Max(.19f, jumpProgress), Ease(airFlip.Progress / .26f)) : jumpProgress;
                float launch = 1f - Ease(posePhase / 0.19f);
                tuck = Ease(jumpHeight / 0.64f);
                float reach = Ease((posePhase - 0.55f) / 0.36f);
                // The straight jump keeps both feet near the hips. Travel widens the split.
                Vector3 lead = direction * moving * (0.22f + reach * 0.1f);
                leftFoot = leftBase + lead + Vector3.up * (tuck * 0.23f);
                rightFoot = rightBase - lead * (0.71f - reach * 0.2f) + Vector3.up * (tuck * (0.19f - moving * 0.09f));
                leftToe = -tuck * (10f + moving * 12f);
                rightToe = tuck * (3f + moving * 14f);
                hips = direction * (moving * tuck * 0.11f) + Vector3.up * (-launch * 0.09f + tuck * 0.043f);
                leanPitch = travel.y * moving * (9f + tuck * 17f) - launch * 7f;
                leanRoll = -travel.x * moving * (10f + tuck * 16f);
                offhand = OffhandRest + Vector3.up * (0.28f * tuck) - direction * (0.12f * moving);
                if (secondJumpPose)
                {
                    float reachGround = Ease((jumpProgress - .77f) / .23f);
                    leftFoot = Vector3.Lerp(leftFoot, leftBase - Vector3.right * .045f, reachGround);
                    rightFoot = Vector3.Lerp(rightFoot, rightBase + Vector3.right * .045f, reachGround);
                    leftToe *= 1f - reachGround;
                    rightToe *= 1f - reachGround;
                    hips = Vector3.Lerp(hips, Vector3.down * .135f, reachGround);
                    leanPitch = Mathf.Lerp(leanPitch, -12f, reachGround);
                }
            }

            var sword = new SwordPose(Rest.Yaw + stride * 12f + run * 40f + travel.x * moving * 9f,
                Rest.Pitch + stride * 4f - run * 15f - tuck * 12f - blink * 13f,
                Rest.Height + stride * 0.027f + tuck * 0.1f - landing * 0.07f,
                Rest.Reach, shoulderYaw);
            var frame = new MotionFrame(sword, hips, new Vector2(leanPitch, leanRoll),
                new Vector3(stride * 3.6f - leanPitch * .53f, -shoulderYaw * 0.65f, -leanRoll * .33f),
                leftFoot, rightFoot, footYaw, offhand, 0f);
            return new GaitSample(frame, new Vector2(leftToe, rightToe), moving, run, tuck, stride, pelvisYaw,
                leftContact, rightContact);
        }

        private static void SideStep(float rightward, float run, float phase, float cycleDistance, out Vector3 left, out Vector3 right,
            out Vector2 yaw, out Vector2 toe, out float weight, out float load, out bool leftContact, out bool rightContact)
        {
            float side = Mathf.Sign(rightward);
            const float leadPlant = .36f;
            const float leadRelease = .56f;
            const float closePlant = .92f;
            const float closeRelease = .11f;
            const float closeXAtPlant = -.090f;
            float leadXAtPlant = .329f + run * .040f;
            float leadXAtRelease = leadXAtPlant - cycleDistance * (leadRelease - leadPlant);
            float followerXAtRelease = closeXAtPlant - cycleDistance * (1f + closeRelease - closePlant);
            float leadX, closeX, leadLift, closeLift, leadToe, closeToe;

            if (phase < leadPlant)
            {
                float t = phase / leadPlant;
                leadX = SmoothFootTravel(t, .132f, leadXAtPlant, 0f, -cycleDistance * leadPlant);
                leadLift = Mathf.Lerp(.017f, 0f, t) + Mathf.Sin(t * Mathf.PI) * (.10f + run * .057f);
                leadToe = Mathf.Sin(t * Mathf.PI * 2f) * -9f;
            }
            else if (phase <= leadRelease)
            {
                leadX = leadXAtPlant - cycleDistance * (phase - leadPlant);
                leadLift = leadToe = 0f;
            }
            else
            {
                const float finishHeelRoll = .75f;
                float rolled = Mathf.InverseLerp(leadRelease, finishHeelRoll, phase);
                float t = (phase - leadRelease) / (1f - leadRelease);
                leadX = SmoothFootTravel(rolled, leadXAtRelease, .132f, -cycleDistance * (finishHeelRoll - leadRelease), 0f);
                leadLift = Mathf.Lerp(0f, .017f, t) + Mathf.Sin(t * Mathf.PI) * .034f;
                leadToe = Mathf.Sin(t * Mathf.PI) * 13f;
            }

            if (phase <= closeRelease || phase >= closePlant)
            {
                float plantedPhase = phase >= closePlant ? phase : phase + 1f;
                closeX = closeXAtPlant - (plantedPhase - closePlant) * cycleDistance;
                closeLift = closeToe = 0f;
            }
            else
            {
                const float startClose = .45f;
                if (phase < startClose)
                {
                    float t = Mathf.InverseLerp(closeRelease, startClose, phase);
                    closeX = SmoothFootTravel(t, followerXAtRelease, -.252f, -cycleDistance * (startClose - closeRelease), 0f);
                    closeLift = .027f * Ease(t);
                    closeToe = 14f * Ease(t);
                }
                else
                {
                    float t = Mathf.InverseLerp(startClose, closePlant, phase);
                    // Limit the airborne crossing before the close step plants. The planted foot is never clamped.
                    closeX = Mathf.Min(leadX - .214f,
                        SmoothFootTravel(t, -.252f, closeXAtPlant, 0f, -cycleDistance * (closePlant - startClose)));
                    closeLift = Mathf.Lerp(.027f, 0f, t) + Mathf.Sin(t * Mathf.PI) * (.105f + run * .029f);
                    closeToe = Mathf.Lerp(14f, 0f, t) - Mathf.Sin(2f * t * Mathf.PI) * 7f;
                }
            }

            Vector3 leader = new Vector3(side * leadX, Mathf.Max(leadLift, SoleClearance(leadToe)), .046f + leadLift * .36f);
            Vector3 follower = new Vector3(side * closeX, Mathf.Max(closeLift, SoleClearance(closeToe)), -.035f - closeLift * .23f);
            float leadYaw = side * (7f + 40f * leadLift);
            float closeYaw = side * (-5f + 45f * closeLift);
            bool leadContact = phase >= leadPlant && phase <= leadRelease;
            bool closeContact = phase <= closeRelease || phase >= closePlant;
            if (side < 0f)
            {
                left = leader;
                right = follower;
                yaw = new Vector2(leadYaw, closeYaw);
                toe = new Vector2(leadToe, closeToe);
                leftContact = leadContact;
                rightContact = closeContact;
            }
            else
            {
                left = follower;
                right = leader;
                yaw = new Vector2(closeYaw, leadYaw);
                toe = new Vector2(closeToe, leadToe);
                leftContact = closeContact;
                rightContact = leadContact;
            }

            // Shift onto the planted lead foot while the trailing foot draws back under the hips.
            weight = Ease((phase - .30f) / .22f) - Ease((phase - .69f) / .29f);
            load = (Ease((phase - .30f) / .11f) - Ease((phase - .42f) / .27f))
                + (Ease((phase - .83f) / .10f) - Ease((phase - .93f) / .07f)) * .45f;
        }

        private static float SmoothFootTravel(float t, float start, float end, float startTangent, float endTangent)
        {
            float eased = Ease(t);
            return Mathf.Lerp(start, end, eased) + startTangent * t * (1f - t) * (1f - t)
                - endTangent * t * t * (1f - t);
        }

        private static float SoleClearance(float pitch)
        {
            float lever = pitch >= 0f ? .213f : .095f;
            return Mathf.Sin(Mathf.Abs(pitch) * Mathf.Deg2Rad) * lever;
        }

        private static Vector3 GaitFoot(float cycle, float support, float cycleDistance, Vector3 travel,
            float moving, float lift, out float toe)
        {
            float phase = Mathf.Repeat(cycle, 1f);
            float halfStroke = support * cycleDistance * 0.5f;
            if (phase < support)
            {
                // Offset retreats at the motor's speed while the sole is on the floor.
                toe = 0f;
                return travel * ((halfStroke - phase * cycleDistance) * moving);
            }

            float swing = (phase - support) / (1f - support);
            float height = Mathf.Sin(swing * Mathf.PI) * lift;
            // Let toe roll travel through a sideways stride without flipping at z = 0.
            float toeDirection = Mathf.Clamp(travel.z + .28f * Mathf.Abs(travel.x), -1f, 1f);
            toe = Mathf.Sin(swing * 2f * Mathf.PI) * 23f * moving * toeDirection;
            return travel * (Mathf.Lerp(-halfStroke, halfStroke, Ease(swing)) * moving) + Vector3.up * height;
        }

        private static MotionFrame SampleAttack(GaitSample gait, Stroke stroke, float elapsed, float windup, float recovery,
            float charge, out float anticipation, out float swing, out float follow, out float afterContact, float strikeStart = -1f)
        {
            float beforeContact = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, windup));
            afterContact = Mathf.Clamp01((elapsed - windup) / Mathf.Max(0.001f, recovery));
            anticipation = Ease(beforeContact / stroke.DrawEnd);
            if (strikeStart < 0f) strikeStart = stroke.StrikeStart;
            swing = Ease((beforeContact - strikeStart) / (1f - strikeStart));
            follow = Ease(afterContact / stroke.FollowEnd);
            float settle = Ease((afterContact - stroke.RecoverStart) / (1f - stroke.RecoverStart));

            MotionFrame frame = MotionFrame.Blend(gait.Frame, stroke.Draw, Ease(charge / 0.66f) * 0.92f);
            frame = MotionFrame.Blend(frame, stroke.Draw, anticipation);
            frame = MotionFrame.Blend(frame, stroke.Contact, swing);
            frame = MotionFrame.Blend(frame, stroke.Follow, follow);
            return MotionFrame.Blend(frame, gait.Frame, settle);
        }

        private float LegMotion(GaitSample gait)
        {
            return airborne ? 1f : gait.Moving;
        }

        public Vector3 BladeTipPosition => trajectoryWeapon && (calibratedWeapon || TrajectoryDiagnostics.Active)
            ? trajectoryWeapon.TransformPoint(trajectoryMarkers.Tip)
            : swordVisual.TransformPoint(Vector3.forward * BladeTip);

        internal static Vector3 WaveReleaseTip(StrokeAdjustment adjustment,RigAdjustment rig=default)
        {
            SwordPose pose = Wave.Contact.Adjust(adjustment).Sword;
            return pose.Wrist() + rig.RightHand + pose.BladeRotation()*Quaternion.Euler(rig.WeaponEuler)*(Vector3.forward*BladeTip);
        }

        internal static float WaveReleaseReach => WaveReleaseTip(default).z;

        internal Vector3 SampleWaveRelease(Vector3 worldShift = default, StrokeAdjustment adjustment = default,RigAdjustment rig=default)
        {
            float recoil = HurtPoseWeight(1f - hitRemaining);
            return transform.TransformPoint(airFlip.Point(WaveReleaseTip(adjustment,rig) + SwordWristRecoil(recoil))) + worldShift;
        }
    }
}
