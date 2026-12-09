using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt : MonoBehaviour
    {
        private const int RibbonSamples = 16;
        private const float BladeTip = 1.34f;
        private static readonly Color SteelTint = new Color32(207, 234, 230, 255);
        private static readonly Color ChargeTint = new Color32(255, 188, 75, 255);

        private readonly struct SwordPose
        {
            public readonly float Yaw, Pitch, Height, Reach, Torso, Offset;

            public SwordPose(float yaw, float pitch, float height, float reach, float torso, float offset = 0f)
            {
                Yaw = yaw;
                Pitch = pitch;
                Height = height;
                Reach = reach;
                Torso = torso;
                Offset = offset;
            }

            public static SwordPose Blend(SwordPose from, SwordPose to, float t) => new SwordPose(
                Mathf.Lerp(from.Yaw, to.Yaw, t), Mathf.Lerp(from.Pitch, to.Pitch, t),
                Mathf.Lerp(from.Height, to.Height, t), Mathf.Lerp(from.Reach, to.Reach, t),
                Mathf.Lerp(from.Torso, to.Torso, t), Mathf.Lerp(from.Offset, to.Offset, t));

            public Vector3 Wrist(float stagger = 0f)
            {
                float angle = Mathf.Max(-56f, Yaw - stagger * 24f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(angle) * Reach + Offset, Height + stagger * 0.12f, Mathf.Cos(angle) * Reach);
            }

            public Quaternion BladeRotation(float stagger = 0f) => Quaternion.Euler(0f, Yaw, 0f)
                * Quaternion.Euler(Pitch - stagger * 21f, 0f, 0f);
        }

        private ArenaArtParts parts;
        private Transform body;
        private Transform head;
        private Transform scarfTail;
        private LegRig leftLeg;
        private LegRig rightLeg;
        private ArmRig leftArm;
        private ArmRig rightArm;
        private Material bladeSurface;
        private MeshRenderer ribbon;
        private Mesh ribbonMesh;
        private Vector3[] ribbonPoints;
        private Color[] ribbonColors;
        private float movementClock;
        private bool stunned;
        private bool charging;
        private bool airborne;
        private float chargeFraction;
        private float releasedCharge;
        private Vector3 posePreviewOffset;
        private float jumpHeight;
        private float jumpPreparation;
        private Color appliedBladeTint = SteelTint;
        private Vector3 hitDirection;
        private float hitRemaining;
        private float downed;

        public void SetDowned(float progress)
        {
            downed = Ease(progress);
        }
        private Material[] hurtSurfaces;
        private Color[] hurtBaseColors;
        private LineRenderer[] hitMarks;
        private float appliedHurtFlash;

        public void Build()
        {
            if (parts != null)
                return;

            parts = new ArenaArtParts();
            Material ink = parts.Surface("Graphite joints", new Color32(26, 42, 54, 255));
            Material cloth = parts.Surface("Petrol tunic", new Color32(31, 83, 94, 255));
            Material armor = parts.Surface("Blue enamel", new Color32(77, 150, 157, 255), 0.25f);
            Material armorLight = parts.Surface("Sea glass enamel", new Color32(145, 203, 196, 255), 0.24f);
            Material steel = parts.Surface("Bright steel", SteelTint, 0.3f);
            bladeSurface = parts.Surface("Charge blade", SteelTint, 0.3f);
            Material copper = parts.Surface("Brass fittings", new Color32(247, 187, 94, 255), 0.23f);
            Material scarf = parts.Surface("Vermilion scarf", new Color32(225, 99, 60, 255));
            Material scarfShade = parts.Surface("Scarf fold", new Color32(145, 50, 39, 255));

            body = ArenaArtParts.Pivot(transform, "Body", Vector3.up * 0.62f);
            parts.Block(body, "Tunic", new Vector3(0f, 0.27f, 0f), new Vector3(0.54f, 0.47f, 0.39f), cloth);
            parts.Block(body, "Chest plate", new Vector3(0f, 0.34f, 0.17f), new Vector3(0.49f, 0.30f, 0.18f), armor);
            parts.Block(body, "Back plate", new Vector3(0f, 0.31f, -0.16f), new Vector3(0.50f, 0.25f, 0.16f), armor);
            parts.Block(body, "Belt", new Vector3(0f, 0.04f, 0f), new Vector3(0.56f, 0.12f, 0.41f), ink);
            parts.Block(body, "Belt clasp", new Vector3(0f, 0.04f, 0.219f), new Vector3(0.13f, 0.105f, 0.047f), copper);
            parts.Cylinder(body, "Scarf collar", new Vector3(0f, 0.53f, 0f), new Vector3(0.54f, 0.13f, 0.46f), scarf);
            scarfTail = ArenaArtParts.Pivot(body, "Scarf tail", new Vector3(-0.09f, 0.50f, -0.23f));
            parts.Block(scarfTail, "Scarf underfold", new Vector3(0.05f, -0.165f, -0.03f), new Vector3(0.23f, 0.38f, 0.07f), scarfShade);
            parts.Block(scarfTail, "Scarf stripe", new Vector3(-0.01f, -0.11f, -0.069f), new Vector3(0.16f, 0.40f, 0.06f), scarf);
            parts.Block(scarfTail, "Scarf edge", new Vector3(-0.01f, -0.27f, -0.073f), new Vector3(0.155f, 0.031f, 0.062f), copper);

            // Helmet is 0.60 m high on a 1.80 m figure, measured in the neutral pose.
            head = ArenaArtParts.Pivot(body, "Helmet", new Vector3(0f, 0.88f, 0.01f));
            parts.Round(head, "Helmet shell", Vector3.zero, new Vector3(0.71f, 0.60f, 0.64f), armorLight);
            parts.Block(head, "Lower helmet", new Vector3(0f, -0.15f, 0.04f), new Vector3(0.56f, 0.19f, 0.49f), armor);
            parts.Block(head, "Visor", new Vector3(0f, -0.035f, 0.274f), new Vector3(0.53f, 0.205f, 0.13f), ink);
            parts.Block(head, "Brow", new Vector3(0f, 0.048f, 0.315f), new Vector3(0.50f, 0.065f, 0.102f), armor);
            parts.Block(head, "Left eye slit", new Vector3(-0.104f, -0.045f, 0.343f), new Vector3(0.129f, 0.027f, 0.026f), copper);
            parts.Block(head, "Right eye slit", new Vector3(0.104f, -0.045f, 0.343f), new Vector3(0.129f, 0.027f, 0.026f), copper);
            parts.Block(head, "Visor ridge", new Vector3(0f, -0.09f, 0.353f), new Vector3(0.07f, 0.17f, 0.080f), steel);
            parts.Block(head, "Helmet crown stripe", new Vector3(0f, 0.24f, -0.023f), new Vector3(0.105f, 0.11f, 0.41f), steel);
            parts.Block(head, "Helmet rear stripe", new Vector3(0f, 0.096f, -0.278f), new Vector3(0.10f, 0.23f, 0.089f), steel)
                .transform.localRotation = Quaternion.Euler(-21f, 0f, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Cylinder(head, "Visor hinge", new Vector3(side * 0.342f, -0.022f, 0.03f), new Vector3(0.153f, 0.062f, 0.153f), armor)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                parts.Cylinder(head, "Hinge pin", new Vector3(side * 0.376f, -0.022f, 0.03f), new Vector3(0.079f, 0.029f, 0.079f), copper)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            leftLeg = BuildLeg("Left", ink, armor, armorLight);
            rightLeg = BuildLeg("Right", ink, armor, armorLight);
            leftArm = BuildArm("Left", -1, ink, armor, armorLight);
            rightArm = BuildArm("Sword", 1, ink, armor, armorLight);

            Transform sword = ArenaArtParts.Pivot(rightArm.Hand, "Sword", Vector3.zero);
            swordVisual = sword;
            parts.Block(sword, "Leather grip", new Vector3(0f, 0f, -0.047f), new Vector3(0.09f, 0.09f, 0.24f), cloth);
            parts.Block(sword, "Pommel", new Vector3(0f, 0f, -0.181f), new Vector3(0.115f, 0.115f, 0.113f), copper);
            parts.Block(sword, "Crossguard", new Vector3(0f, 0f, 0.09f), new Vector3(0.32f, 0.078f, 0.107f), copper);
            parts.Block(sword, "Blade collar", new Vector3(0f, 0f, 0.165f), new Vector3(0.154f, 0.073f, 0.125f), armor);
            parts.Part(sword, "Blade", BuildBlade(), Vector3.zero, Vector3.one, bladeSurface);
            parts.Block(sword, "Blade fuller", new Vector3(0f, 0.038f, 0.61f), new Vector3(0.029f, 0.014f, 0.77f), armor);
            BuildChargeGlow(sword);
            BuildGuns();
            BuildRibbon();
            BuildSpinEffects();
            BuildFlipTrail();
            BuildRollStreaks();
            BuildHitReaction(ink, cloth, armor, armorLight, steel, copper, scarf, scarfShade);
            Pose(0f, 0.2f, 0.3f, false, 0f, 0f);
        }

        public void SetStunned(bool value)
        {
            stunned = value;
        }

        public void SetCharge(float fraction, bool isCharging, float releaseFraction)
        {
            chargeFraction = Mathf.Clamp01(fraction);
            charging = isCharging;
            releasedCharge = Mathf.Clamp01(releaseFraction);
        }

        internal void SetPosePreviewTravel(float distance, float verticalOffset = 0f)
            => posePreviewOffset = new Vector3(0f, verticalOffset, distance);
        internal Vector3 PosePreviewOffset => posePreviewOffset;
        internal Vector3 PreviewFeet => transform.TransformPoint(posePreviewOffset);

        public void SetAirborne(bool isAirborne, float height)
        {
            airborne = isAirborne;
            jumpHeight = height;
        }

        public void SetJumpPreparation(float fraction) => jumpPreparation = Mathf.Clamp01(fraction);

        public void SetHitReaction(Vector3 localFromAttacker, float remainingNormalized)
        {
            localFromAttacker.y = 0f;
            hitDirection = localFromAttacker.sqrMagnitude > 0.0001f ? localFromAttacker.normalized : -Vector3.forward;
            hitRemaining = Mathf.Clamp01(remainingNormalized);
        }

        public void Pose(float elapsed, float windup, float recovery, bool attacking, float move01, float dt)
        {
            Pose(elapsed, windup, recovery, attacking, move01, dt, SwordMove.Horizontal);
        }

        public void Pose(float elapsed, float windup, float recovery, bool attacking, float move01, float dt, SwordMove move,
            float waveSweepOffset = 0f)
        {
            movementClock += dt;
            if (gunEquipped) TrackGunStepDirection();
            GaitSample gait = SampleGait(attacking ? 0f : 1f);
            float power = charging ? chargeFraction : attacking ? releasedCharge : 0f;
            float anticipation = 0f;
            float swing = 0f;
            float followThrough = 0f;
            float afterContact = 0f;
            float stagger = stunned && !attacking ? 1f : 0f;
            bool spinning = !gunEquipped && attacking && move == SwordMove.Spin && spinPose.Stage != SpinStage.None;
            if (spinning) power = 1f;
            float spinYaw = spinning ? SpinVisualYaw() : 0f;
            Quaternion visualTurn = Quaternion.Euler(0f, spinYaw, 0f);
            Vector3 previewOffset = posePreviewOffset;
            Vector3 visualLift = Vector3.up * (spinning ? spinPose.Height : 0f) + previewOffset;
            MotionFrame frame = gait.Frame;
            Stroke stroke = GetStroke(move);
            if (gunEquipped)
                frame = GunBodyFrame(gait);
            else if (spinning)
                frame = SampleSpinFrame(gait);
            else if (attacking)
                frame = SampleAttack(gait, stroke, elapsed, windup, recovery, power,
                    out anticipation, out swing, out followThrough, out afterContact,
                    move == SwordMove.Wave ? WaveSweepStart(1f, waveSweepOffset) : -1f);
            else if (charging)
                frame = move == SwordMove.Spin ? MotionFrame.Blend(frame, SpinCycle(0f), Ease(power))
                    : MotionFrame.Blend(frame, stroke.Draw, Ease(power / 0.66f) * 0.92f);

            // Cast timing owns the upper body. A moving motor or jump owns the foot trajectory.
            float gaitLegs = gunEquipped ? 1f : spinning ? 0f : attacking || charging ? LegMotion(gait) : 1f;
            if (!gunEquipped && !spinning && (attacking || charging))
                frame = frame.WithFootwork(gait.Frame, gaitLegs);
            if (groundRollWeight > 0f) frame = MotionFrame.Blend(frame, SampleGroundRoll(frame), groundRollWeight);
            else if (airFlip.Active) frame = TuckForFlip(frame, !attacking && !charging && !gunEquipped);

            float hitAge = 1f - hitRemaining;
            float recoil = HurtPoseWeight(hitAge);
            Vector3 shove = hitDirection * (recoil * 0.24f);
            float recoilPitch = hitDirection.z * recoil * 29f;
            float recoilRoll = -hitDirection.x * recoil * 31f;
            float torsoYaw = frame.Sword.Torso;
            float preparation = airborne || spinning ? 0f : Ease(jumpPreparation) * (1f - stagger) * (1f - recoil) * (1f - downed);
            // Keep the feet on their gait targets. The lower hips bend the knees through the existing leg rig.
            Vector3 crouch = new Vector3(0f, -.085f, -.025f) * preparation;
            body.localPosition = visualTurn * frame.Hips + visualLift + shove + crouch + Vector3.up * (0.62f - stagger * 0.06f - recoil * 0.095f);
            body.localRotation = visualTurn * Quaternion.Euler(frame.Lean.x - stagger * 17f + recoilPitch + preparation * 8f,
                torsoYaw + hitDirection.x * recoil * 12f, frame.Lean.y + stagger * 10f + recoilRoll);
            body.localPosition += new Vector3(-.19f, -.29f, 0f) * downed;
            body.localRotation *= Quaternion.Euler(18f * downed, 0f, 54f * downed);
            head.localRotation = Quaternion.Euler(frame.Head + new Vector3(stagger * 12f + recoilPitch * 0.34f - preparation * 5f, 0f,
                -stagger * 5f + recoilRoll * 0.38f));
            scarfTail.localRotation = Quaternion.Euler(-12f - gait.Moving * 16f - swing * 18f - gait.Tuck * 38f - gait.Run * 39f + recoilPitch,
                torsoYaw * 0.44f + localMotionVelocity.x * 3.7f, -14f - gait.Stride * 12f + recoilRoll);
            if (spinning)
            {
                float flare = SpinCloth();
                scarfTail.localRotation *= Quaternion.Euler(-48f * flare, 34f * flare, 11f * flare);
            }

            float thrustStep = !gunEquipped && attacking && move == SwordMove.Thrust
                ? Mathf.Sin(swing * Mathf.PI) * 0.12f * (1f - gaitLegs) : 0f;
            Quaternion hipsYaw = visualTurn * Quaternion.Euler(0f, Mathf.Lerp(torsoYaw * 0.46f, gait.PelvisYaw, gaitLegs), 0f);
            Vector3 leftHip = body.localPosition + hipsYaw * new Vector3(-0.145f, -0.055f, 0f);
            Vector3 rightHip = body.localPosition + hipsYaw * new Vector3(0.145f, -0.055f, 0f);
            Vector3 leftSole = visualTurn * frame.LeftFoot + visualLift;
            Vector3 rightSole = visualTurn * frame.RightFoot + visualLift + Vector3.up * thrustStep;
            float leftYaw = frame.FootYaw.x + spinYaw, rightYaw = frame.FootYaw.y + spinYaw;
            float leftPitch = gait.ToePitch.x * gaitLegs, rightPitch = gait.ToePitch.y * gaitLegs;
            if (gunEquipped)
            {
                bool grounded = !airborne && downed <= 0f && dashWeight < .90f && gait.Moving > .004f;
                leftSole = KeepGunContact(ref gunLeftPlant, leftSole, leftHip, -1, ref leftYaw, leftPitch,
                    grounded && gait.LeftSupport, dt);
                rightSole = KeepGunContact(ref gunRightPlant, rightSole, rightHip, 1, ref rightYaw, rightPitch,
                    grounded && gait.RightSupport, dt);
            }
            leftLeg.Pose(leftHip, leftSole, leftYaw, leftPitch);
            rightLeg.Pose(rightHip, rightSole, rightYaw, rightPitch);

            Quaternion bladeRotation = visualTurn * frame.Sword.BladeRotation(stagger);
            Vector3 relaxedHands = attacking ? Vector3.zero : crouch * .72f;
            Vector3 wrist = visualTurn * frame.Sword.Wrist(stagger) + visualLift + SwordWristRecoil(recoil) + relaxedHands;
            wrist = Vector3.Lerp(wrist, new Vector3(.28f, .22f, .30f), downed);
            Vector3 grip = wrist + bladeRotation * new Vector3(0f, -0.006f, -0.15f);
            Vector3 guard = visualTurn * frame.Offhand + visualLift + shove * 0.56f + relaxedHands
                + Vector3.up * (0.37f * stagger + 0.30f * recoil);
            guard = Vector3.Lerp(guard, new Vector3(-.52f, .10f, .12f), downed);
            Vector3 offhand = Vector3.Lerp(guard, grip, frame.Grip);
            if (gunEquipped)
                PoseGun(gait, shove, stagger);
            else
            {
                rightArm.Pose(body.localPosition, body.localRotation, wrist, bladeRotation);
                leftArm.Pose(body.localPosition, body.localRotation, offhand,
                    Quaternion.Slerp(Quaternion.identity, bladeRotation, frame.Grip));
            }

            float waveGlow = attacking && move == SwordMove.Wave ? anticipation * (1f - swing * 0.72f) : 0f;
            Color tint = Color.Lerp(SteelTint, Wave.TrailColor, waveGlow * 0.87f);
            Color powerTint = move == SwordMove.Wave ? new Color(0.62f, 0.96f, 1f)
                : move == SwordMove.Spin ? SpinGold : ChargeTint;
            if (spinning && spinPose.Stage == SpinStage.Recovery)
                afterContact = spinPose.Progress01;
            tint = Color.Lerp(tint, powerTint, power * (1f - afterContact));
            if (tint != appliedBladeTint)
            {
                bladeSurface.color = tint;
                appliedBladeTint = tint;
            }
            ApplyChargeGlow(power, afterContact, powerTint);

            ApplyHitReaction(hitAge, shove);
            ribbon.transform.localPosition = previewOffset;
            ribbon.transform.localRotation = Quaternion.identity;
            ribbon.enabled = false;
            if (spinning)
                DrawSpinEffects();
            else
                spinRenderer.enabled = false;
            if (!gunEquipped && !spinning && attacking && swing > 0.02f && afterContact < stroke.FollowEnd && recoil < 0.25f)
                UpdateRibbon(stroke, move, swing + followThrough, afterContact, power);
            AirFlipPose rotation = groundRollWeight > 0f
                ? new AirFlipPose(Mathf.InverseLerp(.12f, .79f, groundRollPhase), Vector3.right, RollPivot + previewOffset)
                : airFlip;
            if (rotation.Active)
            {
                rotation.TransformRigPart(body);
                leftLeg.Flip(rotation);
                rightLeg.Flip(rotation);
                leftArm.Flip(rotation);
                rightArm.Flip(rotation);
                if (ribbon.enabled) rotation.TransformRigPart(ribbon.transform);
            }
            DrawFlipTrail();
            DrawRollStreaks();
        }

        private static Stroke GetStroke(SwordMove move)
        {
            switch (move)
            {
                case SwordMove.Vertical: return Vertical;
                case SwordMove.Thrust: return Thrust;
                case SwordMove.Wave: return Wave;
                default: return Horizontal;
            }
        }

        private Mesh BuildBlade()
        {
            var vertices = new Vector3[17];
            float[] depths = { 0.12f, 0.25f, 0.91f, 1.15f };
            float[] widths = { 0.058f, 0.103f, 0.092f, 0.071f };
            for (int ring = 0; ring < depths.Length; ring++)
            {
                int start = ring * 4;
                float z = depths[ring];
                float width = widths[ring];
                vertices[start] = new Vector3(-width, 0f, z);
                vertices[start + 1] = new Vector3(0f, 0.043f, z);
                vertices[start + 2] = new Vector3(width, 0f, z);
                vertices[start + 3] = new Vector3(0f, -0.028f, z);
            }
            vertices[16] = new Vector3(0f, 0f, BladeTip);
            var triangles = new System.Collections.Generic.List<int> { 0, 1, 2, 0, 2, 3 };
            for (int side = 0; side < 4; side++)
            {
                int next = (side + 1) % 4;
                for (int ring = 0; ring < 3; ring++)
                {
                    int here = ring * 4;
                    int beyond = here + 4;
                    triangles.AddRange(new[] { here + side, beyond + side, here + next,
                        here + next, beyond + side, beyond + next });
                }
                triangles.AddRange(new[] { 12 + side, 16, 12 + next });
            }
            Mesh mesh = parts.MakeMesh("Diamond edge");
            mesh.vertices = vertices;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private void BuildRibbon()
        {
            ribbonMesh = parts.MakeMesh("Sweep arc");
            ribbonMesh.MarkDynamic();
            ribbonPoints = new Vector3[RibbonSamples * 3];
            ribbonColors = new Color[ribbonPoints.Length];
            var triangles = new int[(RibbonSamples - 1) * 12];
            for (int sample = 0; sample < RibbonSamples - 1; sample++)
            {
                for (int strip = 0; strip < 2; strip++)
                {
                    int row = sample * 3 + strip;
                    int index = sample * 12 + strip * 6;
                    triangles[index] = row;
                    triangles[index + 1] = row + 3;
                    triangles[index + 2] = row + 1;
                    triangles[index + 3] = row + 1;
                    triangles[index + 4] = row + 3;
                    triangles[index + 5] = row + 4;
                }
            }
            ribbonMesh.SetVertices(ribbonPoints);
            ribbonMesh.SetIndices(triangles, MeshTopology.Triangles, 0);
            ribbonMesh.bounds = new Bounds(Vector3.up * 1.5f, new Vector3(4.4f, 3.2f, 4.4f));
            ribbon = parts.Part(transform, "Blade sweep", ribbonMesh, Vector3.zero, Vector3.one, parts.RibbonMaterial());
            ribbon.shadowCastingMode = ShadowCastingMode.Off;
            ribbon.receiveShadows = false;
        }

        private void UpdateRibbon(Stroke stroke, SwordMove move, float travel, float recoveryProgress, float charge)
        {
            bool thrust = move == SwordMove.Thrust;
            bool wave = move == SwordMove.Wave;
            float length = Mathf.Min(thrust ? .92f : wave ? .88f : .57f, travel);
            float opacity = 0.89f * (1f - Ease(recoveryProgress / stroke.FollowEnd));
            Color center = Color.Lerp(stroke.TrailColor, wave ? Color.white : ChargeTint, charge);
            for (int sample = 0; sample < RibbonSamples; sample++)
            {
                float progress = sample / (RibbonSamples - 1f);
                float phase = travel - length * progress;
                SwordPose pose = phase <= 1f
                    ? SwordPose.Blend(stroke.Draw.Sword, stroke.Contact.Sword, phase)
                    : SwordPose.Blend(stroke.Contact.Sword, stroke.Follow.Sword, phase - 1f);
                Vector3 direction = pose.BladeRotation() * Vector3.forward;
                Vector3 tip = pose.Wrist() + direction * BladeTip;
                float edge = BladeTip * (wave ? .055f : .35f) * charge * Ease(Mathf.Clamp01(phase)) * (1f - .55f * progress);
                float fade = opacity * (1f - progress) * Ease(length / 0.20f);
                int row = sample * 3;
                if (thrust)
                {
                    ribbonPoints[row] = tip + Vector3.left * (0.05f + 0.09f * progress);
                    ribbonPoints[row + 1] = tip + direction * edge + Vector3.up * 0.025f;
                    ribbonPoints[row + 2] = tip + Vector3.right * (0.05f + 0.09f * progress);
                }
                else
                {
                    ribbonPoints[row] = tip - direction * (wave ? .62f : .43f) + Vector3.up * .048f;
                    ribbonPoints[row + 1] = tip + direction * (edge * .65f - .064f) + Vector3.up * .024f;
                    ribbonPoints[row + 2] = tip + direction * (edge + .036f) + Vector3.up * .012f;
                }
                ribbonColors[row] = new Color(0.23f, 0.72f, 0.81f, 0f);
                center.a = fade;
                ribbonColors[row + 1] = center;
                ribbonColors[row + 2] = wave ? new Color(.91f, 1f, 1f, fade * .45f)
                    : new Color(1f, .98f, .85f, fade * (thrust ? 0f : .12f));
            }
            ribbonMesh.SetVertices(ribbonPoints);
            ribbonMesh.SetColors(ribbonColors);
            ribbon.enabled = true;
        }

        private static float HurtPoseWeight(float age) =>
            (.73f + .27f * Ease(age / .10f)) * (1f - Ease((age - .10f) / .90f));

        private Vector3 SwordWristRecoil(float recoil) => recoil * (hitDirection * (.24f * .72f) + Vector3.up * .08f);

        private static void FitSegment(Transform segment, Vector3 start, Vector3 end, float width, float depth)
        {
            Vector3 delta = end - start;
            segment.localPosition = (start + end) * 0.5f;
            segment.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            segment.localScale = new Vector3(width, delta.magnitude + 0.05f, depth);
        }

        private static float Ease(float progress)
        {
            return Mathf.SmoothStep(0f, 1f, progress);
        }

        private void OnDestroy()
        {
            parts?.Release();
        }
    }
}
