using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private const float FootReleaseSeconds = .085f;
        private GunFootPlant gunLeftPlant;
        private GunFootPlant gunRightPlant;
        private float gunLeadSide;

        private struct GunFootPlant
        {
            public Vector3 Point;
            public float WorldYaw, Release;
            public bool Locked, WaitForSwing;
        }

        public void ResetGunFootwork()
        {
            gunLeftPlant = gunRightPlant = default;
            gunLeadSide = 0f;
        }

        internal void TranslateGunFootContacts(Vector3 delta)
        {
            gunLeftPlant.Point += delta;
            gunRightPlant.Point += delta;
        }

        public bool GetFootSupport(bool left, out Vector3 worldSole)
        {
            worldSole = left ? leftLeg.SolePosition : rightLeg.SolePosition;
            return left ? gunLeftPlant.Locked : gunRightPlant.Locked;
        }

        private void TrackGunStepDirection()
        {
            if (airborne || dashWeight > .90f)
            {
                ResetGunFootwork();
                return;
            }

            if (Mathf.Abs(localMotionVelocity.x) < .20f)
                return;

            float desiredSide = Mathf.Sign(localMotionVelocity.x);
            // Finish the current support before exchanging the jobs of the two feet.
            if (gunLeadSide == 0f || !gunLeftPlant.Locked && !gunRightPlant.Locked)
                gunLeadSide = desiredSide;
        }

        private Vector3 KeepGunContact(ref GunFootPlant plant, Vector3 target, Vector3 hip, int side,
            ref float yaw, float pitch, bool supporting, float dt)
        {
            if (!supporting)
                plant.WaitForSwing = false;

            if (supporting && !plant.Locked && !plant.WaitForSwing && plant.Release <= 0f)
            {
                plant.Locked = true;
                plant.Point = transform.TransformPoint(target);
                plant.WorldYaw = transform.eulerAngles.y + yaw;
            }

            if (plant.Locked)
            {
                Vector3 planted = transform.InverseTransformPoint(plant.Point);
                planted.y = target.y;
                float plantedYaw = Mathf.DeltaAngle(transform.eulerAngles.y, plant.WorldYaw);
                Vector3 ankle = planted + Quaternion.Euler(pitch, plantedYaw, 0f) * new Vector3(0f, .12f, -.012f);
                bool nearReachLimit = (ankle - hip).sqrMagnitude > .548f * .548f;
                bool crossed = planted.x * side < -.065f;
                if (supporting && !nearReachLimit && !crossed)
                {
                    yaw = plantedYaw;
                    return planted;
                }

                plant.Locked = false;
                plant.WaitForSwing = supporting;
                plant.Release = FootReleaseSeconds;
            }

            if (plant.Release <= 0f)
                return target;

            plant.Release = Mathf.Max(0f, plant.Release - dt);
            float lift = 1f - plant.Release / FootReleaseSeconds;
            Vector3 previous = transform.InverseTransformPoint(plant.Point);
            previous.y = Mathf.Min(previous.y, target.y);
            yaw = Mathf.LerpAngle(Mathf.DeltaAngle(transform.eulerAngles.y, plant.WorldYaw), yaw, Ease(lift));
            return Vector3.Lerp(previous, target, Ease(lift)) + Vector3.up * (Mathf.Sin(Mathf.PI * lift) * .035f);
        }

        private static Vector3 GunBackStep(float cycle, float support, float cycleDistance, Vector3 travel,
            float moving, float run, out float pitch, out bool supported)
        {
            float phase = Mathf.Repeat(cycle, 1f);
            float reach = .197f + .044f * run;
            if (phase < support)
            {
                supported = true;
                pitch = (1f - Ease(phase / .19f)) * 7f * moving;
                return travel * ((reach - phase * cycleDistance) * moving) + Vector3.up * SoleClearance(pitch);
            }

            supported = false;
            float t = Mathf.InverseLerp(support, 1f, phase);
            float tangent = -cycleDistance * (1f - support);
            float step = SmoothFootTravel(t, reach - support * cycleDistance, reach, tangent, tangent);
            pitch = Mathf.Lerp(0f, 7f, Ease(t)) * moving;
            float lift = Mathf.Sin(t * Mathf.PI) * (.075f + run * .055f) * moving;
            return travel * (step * moving) + Vector3.up * (SoleClearance(pitch) + lift);
        }
    }
}
