using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private static readonly Color HurtTint = new Color(1f, 0.61f, 0.47f);

        private sealed class ArmRig
        {
            private readonly int side;
            private readonly Vector3 shoulderOffset;
            private readonly Transform upper, lower;
            public Transform Hand { get; }
            public Transform Upper => upper;
            public Transform Lower => lower;
            public Vector3 ShoulderPosition { get; private set; }
            public Vector3 ElbowPosition { get; private set; }

            public ArmRig(int side, Vector3 shoulderOffset, Transform upper, Transform lower, Transform hand)
            {
                this.side = side;
                this.shoulderOffset = shoulderOffset;
                this.upper = upper;
                this.lower = lower;
                Hand = hand;
            }

            public void Flip(AirFlipPose pose)
            {
                pose.TransformRigPart(upper);
                pose.TransformRigPart(lower);
                pose.TransformRigPart(Hand);
            }

            public void Pose(Vector3 body, Quaternion rotation, Vector3 wrist, Quaternion grip, Vector3 elbowOffset = default, Vector3 shoulderShift = default, Vector3 upperEuler = default, Vector3 lowerEuler = default)
            {
                Vector3 shoulder = body + rotation * shoulderOffset + shoulderShift;
                Vector3 elbow = Vector3.Lerp(shoulder, wrist, 0.47f) + new Vector3(side * 0.11f, -0.105f, -0.045f) + elbowOffset;
                Vector3 originalWrist = wrist;
                elbow = shoulder + Quaternion.Euler(upperEuler) * (elbow - shoulder);
                wrist = elbow + Quaternion.Euler(upperEuler) * Quaternion.Euler(lowerEuler) * (originalWrist - (Vector3.Lerp(shoulder, originalWrist, .47f) + new Vector3(side * .11f, -.105f, -.045f) + elbowOffset));
                ShoulderPosition = upper.parent.TransformPoint(shoulder);
                ElbowPosition = upper.parent.TransformPoint(elbow);
                FitSegment(upper, shoulder, elbow, 0.15f, 0.16f);
                FitSegment(lower, elbow, wrist, 0.17f, 0.17f);
                Hand.localPosition = wrist;
                Hand.localRotation = Quaternion.Euler(upperEuler) * Quaternion.Euler(lowerEuler) * grip;
            }

            public void Follow(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Quaternion rotation)
            {
                Transform root = Hand.parent;
                ShoulderPosition = shoulder;
                ElbowPosition = elbow;
                FitSegment(upper, root.InverseTransformPoint(shoulder), root.InverseTransformPoint(elbow), .15f, .16f);
                FitSegment(lower, root.InverseTransformPoint(elbow), root.InverseTransformPoint(wrist), .17f, .17f);
                Hand.SetPositionAndRotation(wrist, rotation);
            }
        }

        private sealed class LegRig
        {
            private const float LegSegmentLength = 0.284f;
            private readonly Transform thigh, shin, knee, boot;
            public Transform Thigh => thigh;
            public Transform Shin => shin;
            public Transform Foot => boot;
            public Vector3 SolePosition => boot.position;
            public Vector3 HipPosition { get; private set; }
            public Vector3 KneePosition { get; private set; }

            public LegRig(Transform thigh, Transform shin, Transform knee, Transform boot)
            {
                this.thigh = thigh;
                this.shin = shin;
                this.knee = knee;
                this.boot = boot;
            }

            public void Flip(AirFlipPose pose)
            {
                pose.TransformRigPart(thigh);
                pose.TransformRigPart(shin);
                pose.TransformRigPart(knee);
                pose.TransformRigPart(boot);
            }

            public void Pose(Vector3 hip, Vector3 sole, float yaw, float pitch, float roll = 0f, Vector3 kneeOffset = default, Vector3 thighEuler = default, Vector3 shinEuler = default)
            {
                Quaternion rotation = Quaternion.Euler(pitch, yaw, roll);
                Vector3 ankle = sole + rotation * new Vector3(0f, 0.12f, -0.012f);
                Vector3 axis = ankle - hip;
                float bend = Mathf.Sqrt(Mathf.Max(0.002f, LegSegmentLength * LegSegmentLength - axis.sqrMagnitude * 0.25f));
                Vector3 forward = Quaternion.Euler(0f, yaw * 0.58f, 0f) * Vector3.forward;
                Vector3 kneePosition = (hip + ankle) * 0.5f + Vector3.ProjectOnPlane(forward, axis).normalized * bend;
                kneePosition += kneeOffset;
                Vector3 originalKnee = kneePosition;
                kneePosition = hip + Quaternion.Euler(thighEuler) * (kneePosition - hip);
                Vector3 nextAnkle = kneePosition + Quaternion.Euler(thighEuler) * Quaternion.Euler(shinEuler) * (ankle - originalKnee);
                sole += nextAnkle - ankle; ankle = nextAnkle;
                HipPosition = thigh.parent.TransformPoint(hip);
                KneePosition = thigh.parent.TransformPoint(kneePosition);
                FitSegment(thigh, hip, kneePosition, 0.198f, 0.206f);
                FitSegment(shin, kneePosition, ankle, 0.201f, 0.21f);
                knee.localPosition = kneePosition + forward * 0.064f;
                knee.localRotation = rotation;
                boot.localPosition = sole;
                boot.localRotation = rotation;
            }

            public void Follow(Vector3 hip, Vector3 bend, Vector3 ankle, Quaternion rotation, float depth)
            {
                HipPosition=hip; KneePosition=bend;
                Transform frame=boot.parent;
                FitSegment(thigh,frame.InverseTransformPoint(hip),frame.InverseTransformPoint(bend),.198f,.206f);
                FitSegment(shin,frame.InverseTransformPoint(bend),frame.InverseTransformPoint(ankle),.201f,.21f);
                knee.SetPositionAndRotation(bend+rotation*Vector3.forward*.064f,rotation);
                boot.SetPositionAndRotation(ankle-rotation*Vector3.up*depth,rotation);
            }

            public void LockSole(Vector3 sole)
            {
                var rotation = boot.localEulerAngles;
                var hip = boot.parent.InverseTransformPoint(HipPosition);
                Vector3 ankleOffset = boot.localRotation * new Vector3(0f, .12f, -.012f);
                Vector3 targetAnkle = sole + ankleOffset;
                Vector3 reachableAnkle = hip + Vector3.ClampMagnitude(targetAnkle - hip, LegSegmentLength * 2f - .00001f);
                Pose(hip, reachableAnkle - ankleOffset, rotation.y, rotation.x, rotation.z);
            }
        }

        private ArmRig BuildArm(string name, int side, Material ink, Material armor, Material armorLight)
        {
            Vector3 shoulder = new Vector3(side * 0.275f, 0.38f, 0f);
            parts.Round(body, name + " pauldron", shoulder + new Vector3(side * 0.025f, 0.02f, 0f),
                new Vector3(0.26f, 0.22f, 0.30f), armor);
            Transform upper = parts.Block(transform, name + " sleeve", Vector3.zero, Vector3.one, ink).transform;
            Transform lower = parts.Block(transform, name + " vambrace", Vector3.zero, Vector3.one, armorLight).transform;
            Transform glove = ArenaArtParts.Pivot(transform, name + " hand", Vector3.zero);
            parts.Round(glove, "Glove", Vector3.zero, new Vector3(0.166f, 0.167f, 0.166f), ink);
            return new ArmRig(side, shoulder, upper, lower, glove);
        }

        private LegRig BuildLeg(string name, Material ink, Material armor, Material armorLight)
        {
            Transform thigh = parts.Block(transform, name + " trouser leg", Vector3.zero, Vector3.one, ink).transform;
            Transform shin = parts.Block(transform, name + " greave", Vector3.zero, Vector3.one, armor).transform;
            Transform knee = parts.Block(transform, name + " knee", Vector3.zero, new Vector3(0.185f, 0.15f, 0.13f), armorLight).transform;
            Transform boot = ArenaArtParts.Pivot(transform, name + " foot", Vector3.zero);
            parts.Block(boot, "Boot", new Vector3(0f, 0.079f, 0.058f), new Vector3(0.213f, 0.157f, 0.306f), ink);
            parts.Block(boot, "Toe cap", new Vector3(0f, 0.076f, 0.153f), new Vector3(0.20f, 0.124f, 0.143f), armorLight);
            return new LegRig(thigh, shin, knee, boot);
        }

        private void BuildHitReaction(params Material[] surfaces)
        {
            hurtSurfaces = surfaces;
            hurtBaseColors = new Color[surfaces.Length];
            for (int i = 0; i < surfaces.Length; i++)
                hurtBaseColors[i] = surfaces[i].color;

            Material spark = parts.RibbonMaterial();
            hitMarks = new LineRenderer[3];
            for (int i = 0; i < hitMarks.Length; i++)
            {
                var mark = ArenaArtParts.Child(transform, "Impact streak").AddComponent<LineRenderer>();
                mark.positionCount = 2;
                mark.useWorldSpace = false;
                mark.sharedMaterial = spark;
                mark.shadowCastingMode = ShadowCastingMode.Off;
                mark.receiveShadows = false;
                mark.startWidth = 0.055f;
                mark.endWidth = 0.012f;
                mark.enabled = false;
                hitMarks[i] = mark;
            }
        }

        private void ApplyHitReaction(float hitAge, Vector3 shove)
        {
            float flash = hurtFlashStrength * .78f * (1f - Ease(hitAge / .44f));
            if (!Mathf.Approximately(flash, appliedHurtFlash))
            {
                for (int i = 0; i < hurtSurfaces.Length; i++)
                    hurtSurfaces[i].color = Color.Lerp(hurtBaseColors[i], HurtTint, flash);
                appliedHurtFlash = flash;
            }

            bool show = hitAge < 0.52f;
            float spread = Ease(hitAge / 0.52f);
            Vector3 incomingSide = -hitDirection;
            Vector3 across = Vector3.Cross(Vector3.up, incomingSide);
            for (int i = 0; i < hitMarks.Length; i++)
            {
                LineRenderer mark = hitMarks[i];
                mark.enabled = show;
                if (!show)
                    continue;

                float side = i - 1;
                Vector3 direction = (incomingSide + across * (side * 0.53f) + Vector3.up * (0.52f + i * 0.19f)).normalized;
                Vector3 center = shove * 0.5f + incomingSide * 0.24f + across * (side * 0.20f) + Vector3.up * 1.13f;
                Vector3 start = center + direction * (0.20f + 0.36f * spread);
                mark.SetPosition(0, start);
                mark.SetPosition(1, start + direction * (0.27f - spread * 0.13f));
                mark.startColor = new Color(1f, 0.95f, 0.75f, 1f - spread);
                mark.endColor = new Color(1f, 0.36f, 0.18f, 0.60f * (1f - spread));
            }
        }
    }
}
