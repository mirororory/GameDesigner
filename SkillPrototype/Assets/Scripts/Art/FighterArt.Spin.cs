using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private static readonly Color SpinGold = new Color(1f, .67f, .25f);
        private static readonly Color SpinWhite = new Color(1f, .97f, .75f);
        private static readonly MotionFrame SpinRaised = new MotionFrame(
            new SwordPose(12f, -107f, 1.62f, .23f, -13f, .10f),
            new Vector3(-.035f, -.025f, -.07f), new Vector2(-23f, 5f), new Vector3(14f, 10f, -4f),
            new Vector3(-.18f, .125f, .24f), new Vector3(.18f, .24f, -.14f), new Vector2(-8f, 14f),
            OffhandRest, 1f);
        private static readonly MotionFrame SpinLanded = new MotionFrame(
            new SwordPose(5f, 41f, .99f, .55f, 9f, .045f),
            new Vector3(.05f, -.23f, .14f), new Vector2(37f, -8f), new Vector3(-23f, -5f, 6f),
            new Vector3(-.24f, 0f, -.16f), new Vector3(.28f, 0f, .29f), new Vector2(-13f, 11f),
            OffhandRest, 1f);

        private SpinPoseSample spinPose;
        private float spinRadius;
        private float spinRecoverySeconds;
        private Mesh spinMesh;
        private MeshRenderer spinRenderer;
        private readonly List<Vector3> spinVertices = new List<Vector3>(660);
        private readonly List<Color> spinColors = new List<Color>(660);
        private readonly List<int> spinIndices = new List<int>(2020);

        public void SetSpin(SpinPoseSample sample, float radius = 2f, float recoverySeconds = .30f)
        {
            spinPose = sample;
            spinRadius = Mathf.Max(.15f, radius);
            spinRecoverySeconds = Mathf.Max(.01f, recoverySeconds);
        }

        private MotionFrame SampleSpinFrame(GaitSample gait)
        {
            float phase = Mathf.Clamp01(spinPose.Progress01);
            switch (spinPose.Stage)
            {
                case SpinStage.Rotating:
                    return SpinEntry(gait, spinPose.Angle);
                case SpinStage.Rising:
                    // Game rotates a further quarter turn during the rise. Retain the takeoff silhouette.
                    MotionFrame takeoff = SpinEntry(gait, spinPose.Angle - 90f * phase);
                    return MotionFrame.Blend(takeoff, SpinRaised, Ease(phase / .76f));
                case SpinStage.Slamming:
                    return MotionFrame.Blend(SpinRaised, SpinLanded, Ease(phase));
                default:
                    return MotionFrame.Blend(SpinLanded, gait.Frame, Ease((phase - .19f) / .81f));
            }
        }

        private MotionFrame SpinEntry(GaitSample gait, float angle)
        {
            MotionFrame ready = SpinCycle(0f).WithFootwork(gait.Frame, LegMotion(gait));
            return MotionFrame.Blend(ready, SpinCycle(angle), Ease(Mathf.Abs(angle) / 48f));
        }

        private static MotionFrame SpinCycle(float angle)
        {
            float turn = angle * Mathf.Deg2Rad;
            float step = Mathf.Sin(turn * 2f);
            float shoulder = Mathf.Sin(turn * 2f - .45f);
            float drop = Mathf.Abs(step);
            // The blade points along the same sampled ray as the combat sweep.
            var sword = new SwordPose(0f, 7f - shoulder * 9f, .90f + drop * .07f, .59f, -34f + shoulder * 10f);
            return new MotionFrame(sword, new Vector3(step * .071f, -.08f - drop * .055f, .10f),
                new Vector2(13f + drop * 6f, -16f + step * 8f), new Vector3(-7f, -12f + step * 11f, 11f),
                new Vector3(-.24f, Mathf.Max(0f, step) * .17f, .12f + step * .071f),
                new Vector3(.24f, Mathf.Max(0f, -step) * .135f, -.15f + step * .072f),
                new Vector2(-13f + step * 13f, 16f - step * 8f), new Vector3(-.51f, 1.02f, .19f - step * .12f), 0f);
        }

        private float SpinVisualYaw()
        {
            if (spinPose.Stage != SpinStage.Recovery)
                return spinPose.Angle;
            float nearestAngle = Mathf.DeltaAngle(0f, spinPose.Angle);
            return nearestAngle * (1f - Ease((spinPose.Progress01 - .19f) / .81f));
        }

        private float SpinCloth()
        {
            if (spinPose.Stage == SpinStage.Rotating)
                return Ease(Mathf.Abs(spinPose.Angle) / 58f);
            if (spinPose.Stage == SpinStage.Rising || spinPose.Stage == SpinStage.Slamming)
                return .78f;
            return .78f * (1f - Ease(spinPose.Progress01));
        }

        private void BuildSpinEffects()
        {
            spinMesh = parts.MakeMesh("Whirl trail and landing ring");
            spinMesh.MarkDynamic();
            spinRenderer = parts.Part(transform, "Whirl trail and landing ring", spinMesh, Vector3.zero, Vector3.one,
                parts.RibbonMaterial());
            spinRenderer.shadowCastingMode = ShadowCastingMode.Off;
            spinRenderer.receiveShadows = false;
            spinRenderer.enabled = false;
        }

        private void DrawSpinEffects()
        {
            spinVertices.Clear();
            spinColors.Clear();
            spinIndices.Clear();
            switch (spinPose.Stage)
            {
                case SpinStage.Rotating when VisualEffects.BladeTrail && !ReplacesEffect(BuiltinWorkbenchEffect.BladeTrail):
                    DrawOrbit(1f);
                    break;
                case SpinStage.Rising when VisualEffects.BladeTrail && !ReplacesEffect(BuiltinWorkbenchEffect.BladeTrail):
                    DrawOrbit(1f - Ease(spinPose.Progress01 / .42f));
                    break;
                case SpinStage.Slamming when VisualEffects.BladeTrail && !ReplacesEffect(BuiltinWorkbenchEffect.BladeTrail):
                    DrawFallingBlade();
                    break;
                case SpinStage.Recovery when VisualEffects.SlamRing && !ReplacesEffect(BuiltinWorkbenchEffect.SlamRing):
                    DrawSlamRing();
                    break;
            }
            spinRenderer.enabled = spinIndices.Count > 0;
            if (!spinRenderer.enabled) return;

            spinMesh.Clear(false);
            spinMesh.SetVertices(spinVertices);
            spinMesh.SetColors(spinColors);
            spinMesh.SetTriangles(spinIndices, 0);
        }

        private void DrawOrbit(float strength)
        {
            const int steps = 29;
            float span = Mathf.Min(Mathf.Abs(spinPose.Angle), 200f);
            if (span < 7f || strength < .01f) return;

            for (int i = 0; i <= steps; i++)
            {
                float tail = i / (float)steps;
                float angle = spinPose.Angle - Mathf.Sign(spinPose.Angle) * span * tail;
                Quaternion orbit = Quaternion.Euler(0f, angle, 0f);
                SwordPose frame = SpinCycle(angle).Sword;
                Vector3 blade = orbit * (frame.BladeRotation() * Vector3.forward);
                Vector3 point = orbit * frame.Wrist() + blade * BladeTip + Vector3.up * (spinPose.Height * .26f);
                float alpha = strength * (.88f - tail * .81f) * (1f - tail * tail);
                SpinTrailPoint(point, blade, .43f, alpha, i > 0);
            }
            DrawOrbitEdge(strength, Mathf.Min(span, 115f));
        }

        private void DrawOrbitEdge(float strength, float span)
        {
            const int steps = 20;
            float angle = spinPose.Angle;
            SwordPose first = SpinCycle(angle).Sword;
            float bladeReach = first.Reach + BladeTip * Mathf.Cos(first.Pitch * Mathf.Deg2Rad);
            float extension = spinRadius - bladeReach;
            if (extension <= .035f) return;

            for (int i = 0; i <= steps; i++)
            {
                float tail = i / (float)steps;
                float trailAngle = angle - Mathf.Sign(angle) * span * tail;
                Quaternion orbit = Quaternion.Euler(0f, trailAngle, 0f);
                SwordPose sword = SpinCycle(trailAngle).Sword;
                Vector3 blade = sword.BladeRotation() * Vector3.forward;
                Vector3 radial = orbit * Vector3.forward;
                float height = Mathf.Max(.10f, sword.Height + blade.y * BladeTip * .77f) + spinPose.Height * .26f;
                Vector3 point = radial * spinRadius + Vector3.up * height;
                float opacity = strength * Mathf.Clamp01(extension / .25f) * (1f - tail) * .71f;
                if (i == 0)
                {
                    Vector3 bladeTip = orbit * (sword.Wrist() + blade * BladeTip);
                    Vector3 tangent = orbit * Vector3.right * .076f;
                    int bridge = spinVertices.Count;
                    SpinVertex(bladeTip - tangent, SpinGold, opacity * .21f);
                    SpinVertex(bladeTip + tangent, SpinWhite, opacity * .74f);
                    SpinVertex(point, SpinWhite, opacity);
                    SpinTriangle(bridge, bridge + 1, bridge + 2);
                }
                SpinTrailPoint(point, radial, .19f, opacity, i > 0);
            }
        }

        private void DrawFallingBlade()
        {
            const int steps = 18;
            float phase = spinPose.Progress01;
            float span = Mathf.Min(phase, .47f);
            if (span < .03f) return;
            Quaternion facing = Quaternion.Euler(0f, spinPose.Angle, 0f);
            for (int i = 0; i <= steps; i++)
            {
                float tail = i / (float)steps;
                float t = phase - tail * span;
                SwordPose sword = SwordPose.Blend(SpinRaised.Sword, SpinLanded.Sword, Ease(t));
                Vector3 blade = facing * (sword.BladeRotation() * Vector3.forward);
                Vector3 wrist = facing * sword.Wrist() + Vector3.up * (spinPose.Height + (phase - t) * .36f);
                SpinTrailPoint(wrist + blade * BladeTip, blade, .31f, (1f - tail) * .89f, i > 0);
            }
        }

        private void SpinTrailPoint(Vector3 point, Vector3 along, float width, float alpha, bool join)
        {
            int row = spinVertices.Count;
            along *= VisualEffects.BladeTrailSize;
            SpinVertex(point - along * width, SpinGold, 0f);
            SpinVertex(point - along * .10f + Vector3.up * .036f, SpinWhite, alpha);
            SpinVertex(point + along * .065f + Vector3.up * .022f, SpinGold, 0f);
            if (!join) return;
            SpinQuad(row - 3, row - 2, row + 1, row);
            SpinQuad(row - 2, row - 1, row + 2, row + 1);
        }

        private void DrawSlamRing()
        {
            float age = spinPose.Progress01 * spinRecoverySeconds;
            float progress = Mathf.Clamp01(age / Mathf.Min(.36f, spinRecoverySeconds));
            float flash = 1f - Ease(progress);
            if (flash <= .002f) return;
            float expansion = Ease(progress / .58f);
            float radius = Mathf.Lerp(spinRadius * .36f, spinRadius, expansion);
            SpinRing(radius, .15f + expansion * .10f, .042f, flash * .82f);
            SpinRing(radius * (.72f + progress * .14f), .10f, .034f, flash * .46f);
            float edgeFlash = 1f - Ease(progress / .65f);
            SpinRing(spinRadius, .071f, .048f, edgeFlash * .45f);
            for (int i = 0; i < 12; i++)
            {
                float angle = (i / 12f * 360f + (i % 3) * 14f) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 cross = new Vector3(radial.z, 0f, -radial.x);
                DrawGroundScar(radial, cross, i, flash);
                Vector3 center = radial * (spinRadius * (.79f + i % 3 * .105f)) + Vector3.up * .055f;
                float rise = (.11f + i % 3 * .062f) * Mathf.Sin(progress * Mathf.PI) + .045f;
                Vector3 tip = center + radial * (.13f + progress * .24f) + Vector3.up * rise;
                int face = spinVertices.Count;
                SpinVertex(center - cross * .05f, SpinGold, flash * .7f);
                SpinVertex(center + cross * .05f, SpinWhite, flash * .8f);
                SpinVertex(tip, SpinGold, 0f);
                SpinTriangle(face, face + 1, face + 2);
            }
        }

        private void DrawGroundScar(Vector3 radial, Vector3 cross, int index, float flash)
        {
            Vector3 floor = Vector3.up * .051f;
            Vector3 entry = radial * (spinRadius * (.32f + index % 4 * .044f)) + floor;
            Vector3 kink = radial * (spinRadius * .76f) + cross * (.089f * (index % 2 == 0 ? 1f : -1f)) + floor;
            Vector3 edge = radial * (spinRadius * (index % 3 == 0 ? .89f : 1f)) + floor;
            Vector3 width = cross * (.047f + index % 3 * .017f);
            int row = spinVertices.Count;
            SpinVertex(entry, SpinGold, 0f);
            SpinVertex(kink + width, SpinWhite, flash * .66f);
            SpinVertex(edge + Vector3.up * .008f, SpinWhite, flash * .85f);
            SpinVertex(kink - width, SpinGold, flash * .45f);
            SpinQuad(row, row + 1, row + 2, row + 3);
        }

        private void SpinRing(float radius, float width, float height, float alpha)
        {
            const int steps = 48;
            for (int i = 0; i <= steps; i++)
            {
                float angle = i * Mathf.PI * 2f / steps;
                Vector3 outward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 center = outward * radius + Vector3.up * height;
                int row = spinVertices.Count;
                SpinVertex(center - outward * width, SpinGold, 0f);
                SpinVertex(center, SpinWhite, alpha);
                SpinVertex(center + outward * width * .43f, SpinGold, 0f);
                if (i == 0) continue;
                SpinQuad(row - 3, row - 2, row + 1, row);
                SpinQuad(row - 2, row - 1, row + 2, row + 1);
            }
        }

        private void SpinVertex(Vector3 vertex, Color color, float alpha)
        {
            if (spinPose.Stage == SpinStage.Recovery)
            {
                float size = VisualEffects.SlamRingSize;
                vertex.x *= size;
                vertex.z *= size;
            }
            color.a = alpha;
            spinVertices.Add(vertex);
            spinColors.Add(color);
        }

        private void SpinTriangle(int a, int b, int c)
        {
            spinIndices.Add(a);
            spinIndices.Add(b);
            spinIndices.Add(c);
        }

        private void SpinQuad(int a, int b, int c, int d)
        {
            SpinTriangle(a, b, c);
            SpinTriangle(a, c, d);
        }
    }
}
