using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal const float RollStandPhase = .81f;
        private static readonly Vector3 RollPivot = new Vector3(0f, .77f, .025f);
        private static readonly MotionFrame RollBrace = new MotionFrame(
            new SwordPose(62f, -13f, .78f, .39f, 8f, .08f),
            new Vector3(0f, -.20f, .11f), new Vector2(31f, -9f), new Vector3(-14f, -7f, 5f),
            new Vector3(-.20f, 0f, .24f), new Vector3(.18f, 0f, -.25f), new Vector2(-10f, 11f),
            new Vector3(-.25f, .55f, .48f), 0f);
        private static readonly MotionFrame RollTuck = new MotionFrame(
            new SwordPose(86f, -4f, .76f, .28f, 13f, .055f),
            new Vector3(0f, -.23f, .025f), new Vector2(25f, -8f), new Vector3(22f, -8f, 7f),
            new Vector3(-.14f, .19f, .34f), new Vector3(.17f, .26f, .22f), new Vector2(-5f, 11f),
            new Vector3(-.27f, .72f, .28f), 0f);
        private static readonly MotionFrame RollPlant = new MotionFrame(
            new SwordPose(60f, -11f, .78f, .37f, -4f, .07f),
            new Vector3(0f, -.22f, .095f), new Vector2(20f, 7f), new Vector3(-11f, 3f, -4f),
            new Vector3(-.18f, 0f, -.18f), new Vector3(.20f, 0f, .23f), new Vector2(-10f, 12f),
            new Vector3(-.42f, .73f, .30f), 0f);

        private bool groundRolling, rollProtected;
        private float groundRollPhase, groundRollWeight;
        private readonly LineRenderer[] rollStreaks = new LineRenderer[2];

        internal void SetGroundRoll(bool rolling, float phase, bool protectedByRoll, float interruptedWeight = 0f)
        {
            groundRolling = rolling;
            groundRollPhase = phase;
            rollProtected = protectedByRoll;
            groundRollWeight = rolling ? 1f : interruptedWeight;
        }

        private MotionFrame SampleGroundRoll(MotionFrame rest)
        {
            float t = groundRollPhase;
            if (t < .14f) return MotionFrame.Blend(rest, RollBrace, Ease(t / .14f));
            if (t < .28f) return MotionFrame.Blend(RollBrace, RollTuck, Ease((t - .14f) / .14f));
            if (t < .55f) return RollTuck;
            if (t < RollStandPhase) return MotionFrame.Blend(RollTuck, RollPlant, Ease(Mathf.InverseLerp(.55f, RollStandPhase, t)));
            return MotionFrame.Blend(RollPlant, rest, Ease(Mathf.InverseLerp(RollStandPhase, 1f, t)));
        }

        private void BuildRollStreaks()
        {
            Material material = parts.MotionTraceMaterial();
            for (int i = 0; i < rollStreaks.Length; i++)
            {
                var streak = new GameObject("Ground roll dust").AddComponent<LineRenderer>();
                streak.transform.SetParent(transform, false);
                streak.useWorldSpace = false;
                streak.positionCount = 6;
                streak.sharedMaterial = material;
                streak.shadowCastingMode = ShadowCastingMode.Off;
                streak.receiveShadows = false;
                streak.startWidth = .015f;
                streak.endWidth = .09f;
                streak.enabled = false;
                rollStreaks[i] = streak;
            }
        }

        private void DrawRollStreaks()
        {
            float t = groundRollPhase;
            float fade = Ease(t / .15f) * (1f - Ease((t - .46f) / .54f));
            Color tip = rollProtected ? new Color(.37f, .96f, .88f, fade * .86f) : new Color(.86f, .76f, .61f, fade * .49f);
            foreach (LineRenderer streak in rollStreaks)
            {
                streak.enabled = groundRolling && fade > .001f;
                if (!streak.enabled) continue;
                streak.transform.localPosition = PosePreviewOffset;
                float side = streak == rollStreaks[0] ? -1f : 1f;
                for (int i = 0; i < streak.positionCount; i++)
                {
                    float f = i / (streak.positionCount - 1f);
                    streak.SetPosition(i, new Vector3(side * (.37f + (1f - f) * (.39f + t * .33f)),
                        .027f + f * .056f, Mathf.Lerp(-.91f - t * .40f, .27f, f)));
                }
                streak.startColor = new Color(tip.r, tip.g, tip.b, 0f);
                streak.endColor = tip;
            }
        }
    }
}
