using UnityEngine;

namespace BladeLab
{
    public enum SwordMove
    {
        Horizontal,
        Vertical,
        Thrust,
        Wave,
        Spin
    }

    public readonly struct SwordFootprint
    {
        public readonly float Reach;
        public readonly float Angle;
        public readonly float HalfWidth;
        public readonly float Step;

        public SwordFootprint(float reach, float angle, float halfWidth, float step)
        {
            Reach = reach;
            Angle = angle;
            HalfWidth = halfWidth;
            Step = step;
        }
    }

    public static class SwordMoves
    {
        public static string Label(SwordMove move)
        {
            switch (move)
            {
                case SwordMove.Vertical: return "竖劈";
                case SwordMove.Thrust: return "快刺";
                case SwordMove.Wave: return "剑气";
                case SwordMove.Spin: return "旋风斩";
                default: return "横斩";
            }
        }

        public static float HalfWidth(SwordMove move, float length)
        {
            switch (move)
            {
                case SwordMove.Vertical: return Mathf.Min(0.42f, length * 0.5f);
                case SwordMove.Thrust: return Mathf.Min(0.27f, length * 0.5f);
                case SwordMove.Wave: return 0.60f;
                default: return 0f;
            }
        }

        public static SwordFootprint Footprint(SwordMove move, SlashSettings settings, float charge)
        {
            charge = Mathf.Clamp01(charge);
            float baseReach = move == SwordMove.Wave ? settings.WaveRange : settings.Radius;
            float reach = EffectiveReach(move, settings, charge);
            float width = HalfWidth(move, baseReach) * WidthMultiplier(charge);
            if ((move == SwordMove.Thrust || move == SwordMove.Vertical) && settings.BladeHalfWidth > 0f)
                width = Mathf.Min(.5f * reach, settings.BladeHalfWidth * WidthMultiplier(charge));
            float angle = move == SwordMove.Horizontal ? settings.Angle * (1f + charge * .20f) : settings.Angle;
            float step = StepAtCharge(move, settings, charge, reach);
            return new SwordFootprint(reach, angle, width, step);
        }

        private static float StepAtCharge(SwordMove move, SlashSettings settings, float charge, float reach)
        {
            if (!settings.UseDefaultFullChargeStep)
                return Mathf.Lerp(settings.LightStepDistance, settings.FullChargeStepDistance, charge);

            float linkedStep = DefaultChargedStep(move, reach);
            if (charge > 0f && (move == SwordMove.Thrust || move == SwordMove.Vertical))
                return linkedStep;

            return Mathf.Lerp(settings.LightStepDistance, linkedStep, charge);
        }

        public static float DefaultFullChargeStep(SwordMove move, SlashSettings settings)
            => DefaultChargedStep(move, EffectiveReach(move, settings, 1f));

        private static float DefaultChargedStep(SwordMove move, float reach) => move switch
        {
            SwordMove.Horizontal => .50f,
            SwordMove.Vertical => -.50f * reach,
            SwordMove.Thrust => reach,
            _ => 0f
        };

        private static float EffectiveReach(SwordMove move, SlashSettings settings, float charge) => move == SwordMove.Wave
            ? settings.WaveRange * (1f + .30f * charge) : settings.Radius * (1f + .35f * charge);

        internal static SlashSettings UpgradeLegacyStep(SwordMove move, SlashSettings settings)
        {
            settings.LightStepDistance = move == SwordMove.Thrust && !Mathf.Approximately(settings.StepDistance, .45f)
                ? settings.StepDistance : 0f;
            settings.FullChargeStepDistance = 0f;
            settings.UseDefaultFullChargeStep = true;
            settings.StepDistance = 0f;
            return settings;
        }

        internal static float WidthMultiplier(float charge) => 1f + Mathf.Clamp01(charge) * .30f;

        internal static SlashSettings FromSharedSettings(SwordMove move, SlashSettings sample)
        {
            switch (move)
            {
                case SwordMove.Vertical:
                    sample.Windup *= 1.45f;
                    sample.Recovery *= 1.28f;
                    sample.Radius *= 1.12f;
                    sample.Damage = Mathf.RoundToInt(sample.Damage * 1.4f);
                    break;
                case SwordMove.Thrust:
                    sample.Windup *= 0.55f;
                    sample.Recovery *= 0.68f;
                    sample.Radius *= 1.2f;
                    sample.Damage = Mathf.Max(1, Mathf.RoundToInt(sample.Damage * 0.83f));
                    break;
                case SwordMove.Wave:
                    sample.Windup *= 1.65f;
                    sample.Recovery *= 1.38f;
                    sample.Radius = sample.WaveRange;
                    sample.Damage = Mathf.RoundToInt(sample.Damage * 1.1f);
                    break;
                case SwordMove.Spin:
                    sample = SlashSettings.Default;
                    sample.Windup = .50f;
                    sample.Recovery = .32f;
                    sample.CancelEnd = sample.Recovery;
                    sample.Radius = 2.2f;
                    sample.Damage = 24;
                    sample.AllowMoveCancel = false;
                    break;
            }
            return WithDefaultMobility(move, sample);
        }

        internal static SlashSettings WithDefaultMobility(SwordMove move, SlashSettings sample)
        {
            sample.RecoveryMobility = 1f;
            switch (move)
            {
                case SwordMove.Vertical: sample.WindupMobility = .55f; sample.StrikeMobility = 0f; break;
                case SwordMove.Thrust: sample.WindupMobility = .75f; sample.StrikeMobility = .35f; break;
                case SwordMove.Wave: sample.WindupMobility = .8f; sample.StrikeMobility = .75f; break;
                case SwordMove.Spin: sample.WindupMobility = 0f; sample.StrikeMobility = .4f; sample.RecoveryMobility = 0f; break;
                default: sample.WindupMobility = .85f; sample.StrikeMobility = .85f; break;
            }
            return sample;
        }
    }
}
