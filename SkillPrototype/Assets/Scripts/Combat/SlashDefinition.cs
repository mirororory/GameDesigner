using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public struct SlashSettings
    {
        public const float MaxStepDistance = 16f;
        private const float DefaultChargeSeconds = 1f;
        private const float DefaultChargeMultiplier = 2f;
        private const float DefaultWaveRange = 7f;
        private const float DefaultWaveSpeed = 12f;
        private const float DefaultDashRange = 3f;

        [Range(0.025f, 2f)] public float Windup;
        [Range(0.03f, 1.7f)] public float Recovery;
        [Range(0.5f, 4.8f)] public float Radius;
        [Range(20f, 200f)] public float Angle;
        [Range(1, 140)] public int Damage;
        public bool AllowMoveCancel;
        [Range(0f, 1.70f)] public float CancelDelay;
        [Range(0f, 1.70f)] public float CancelEnd;
        [Range(-0.15f, 0.15f)] public float PoseOffset;
        [Range(0.20f, 3f)] public float ChargeSeconds;
        [Range(1f, 4f)] public float FullChargeMultiplier;
        [Range(2f, 12f)] public float WaveRange;
        [Range(4f, 24f)] public float WaveSpeed;
        [Range(1f, 6f)] public float DashRange;
        [Range(0f, 1f)] public float WindupMobility;
        [Range(0f, 1f)] public float StrikeMobility;
        [Range(0f, 1f)] public float RecoveryMobility;
        [HideInInspector] public float StepDistance;
        [Range(-MaxStepDistance, MaxStepDistance)] public float LightStepDistance;
        [Range(-MaxStepDistance, MaxStepDistance)] public float FullChargeStepDistance;
        public bool UseDefaultFullChargeStep;
        [Range(20f, 100f)] public float SpinStaminaPerSecond;
        [Range(.35f, 1.35f)] public float SpinRevolutionSeconds;

        public float Duration => Windup + Recovery;
        public float CancelWindowEnd => Mathf.Min(CancelEnd, Recovery);
        public float VisualContact => Mathf.Clamp(Windup + PoseOffset, 1f / 60f, Duration - 1f / 60f);

        public static SlashSettings Default => new SlashSettings
        {
            Windup = 0.20f,
            Recovery = 0.30f,
            Radius = 2f,
            Angle = 100f,
            Damage = 30,
            AllowMoveCancel = false,
            CancelDelay = 0.13f,
            CancelEnd = 0.30f,
            ChargeSeconds = DefaultChargeSeconds,
            FullChargeMultiplier = DefaultChargeMultiplier,
            WaveRange = DefaultWaveRange,
            WaveSpeed = DefaultWaveSpeed,
            DashRange = DefaultDashRange,
            WindupMobility = .85f, StrikeMobility = .85f, RecoveryMobility = 1f,
            UseDefaultFullChargeStep = true,
            SpinStaminaPerSecond = 36f, SpinRevolutionSeconds = .72f
        };

        public SlashSettings Clamped()
        {
            return new SlashSettings
            {
                Windup = ClampFinite(Windup, 0.025f, 2f, 0.20f),
                Recovery = ClampFinite(Recovery, 0.03f, 1.7f, 0.30f),
                Radius = ClampFinite(Radius, 0.5f, 4.8f, 2f),
                Angle = ClampFinite(Angle, 20f, 200f, 100f),
                Damage = Mathf.Clamp(Damage, 1, 140),
                AllowMoveCancel = AllowMoveCancel,
                CancelDelay = ClampFinite(CancelDelay, 0f, 1.70f, 0.13f),
                CancelEnd = ClampFinite(CancelEnd, 0f, 1.70f, 0.30f),
                PoseOffset = ClampFinite(PoseOffset, -0.15f, 0.15f, 0f),
                // Missing fields in older preferences and assets deserialize as zero.
                ChargeSeconds = ClampFinite(PositiveOr(ChargeSeconds, DefaultChargeSeconds), 0.20f, 3f, DefaultChargeSeconds),
                FullChargeMultiplier = ClampFinite(PositiveOr(FullChargeMultiplier, DefaultChargeMultiplier),
                    1f, 4f, DefaultChargeMultiplier),
                WaveRange = ClampFinite(PositiveOr(WaveRange, DefaultWaveRange), 2f, 12f, DefaultWaveRange),
                WaveSpeed = ClampFinite(PositiveOr(WaveSpeed, DefaultWaveSpeed), 4f, 24f, DefaultWaveSpeed),
                DashRange = ClampFinite(PositiveOr(DashRange, DefaultDashRange), 1f, 6f, DefaultDashRange),
                WindupMobility = ClampFinite(WindupMobility, 0f, 1f, .85f),
                StrikeMobility = ClampFinite(StrikeMobility, 0f, 1f, .85f),
                RecoveryMobility = ClampFinite(RecoveryMobility, 0f, 1f, 1f),
                StepDistance = ClampFinite(StepDistance, 0f, 1.5f, 0f),
                LightStepDistance = ClampFinite(LightStepDistance, -MaxStepDistance, MaxStepDistance, 0f),
                FullChargeStepDistance = ClampFinite(FullChargeStepDistance, -MaxStepDistance, MaxStepDistance, 0f),
                UseDefaultFullChargeStep = UseDefaultFullChargeStep,
                SpinStaminaPerSecond = ClampFinite(PositiveOr(SpinStaminaPerSecond, 36f), 20f, 100f, 36f),
                SpinRevolutionSeconds = ClampFinite(PositiveOr(SpinRevolutionSeconds, .72f), .35f, 1.35f, .72f)
            };
        }

        internal static float ClampFinite(float value, float min, float max, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
        }

        private static float PositiveOr(float value, float fallback)
        {
            return value > 0f ? value : fallback;
        }
    }

    [CreateAssetMenu(fileName = "SlashDefinition", menuName = "Blade Lab/Slash Definition")]
    public sealed class SlashDefinition : ScriptableObject
    {
        [SerializeField] private SlashSettings settings = SlashSettings.Default;

        public SlashSettings Settings => settings.Clamped();
    }
}
