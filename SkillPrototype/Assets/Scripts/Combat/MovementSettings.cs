using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public struct MovementSettings
    {
        public const float JumpChargeTapSeconds = .14f;
        public const float MinDoubleJumpApex = .20f;
        public const float MaxDoubleJumpApex = 2f;
        public const float MinDoubleJumpWindow = .15f;
        public const float MaxDoubleJumpWindow = 1.2f;
        public const float MinJumpChargeSeconds = .20f;
        public const float MaxJumpChargeSeconds = 2.5f;
        public const float MinChargedJumpApex = .40f;
        public const float MaxChargedJumpApex = 3.5f;

        [Range(1f, 9f)] public float WalkSpeed;
        [Range(1f, 13f)] public float SprintSpeed;
        [Range(5f, 100f)] public float WalkAcceleration;
        [Range(5f, 100f)] public float SprintAcceleration;
        [Range(5f, 120f)] public float WalkBraking;
        [Range(5f, 120f)] public float SprintBraking;
        [Range(0f, 20f)] public float GroundFriction;
        [Range(0.5f, 1f)] public float SideSpeed;
        [Range(0.5f, 1f)] public float BackSpeed;
        [Range(0f, 1f)] public float AirControl;
        [Range(0.25f, 1.6f)] public float JumpApex;
        [Range(6f, 38f)] public float RiseGravity;
        [Range(6f, 38f)] public float FallGravity;
        [Range(MinDoubleJumpApex, MaxDoubleJumpApex)] public float DoubleJumpApex;
        [Range(MinDoubleJumpWindow, MaxDoubleJumpWindow)] public float DoubleJumpWindow;
        [Range(MinJumpChargeSeconds, MaxJumpChargeSeconds)] public float JumpChargeSeconds;
        [Range(MinChargedJumpApex, MaxChargedJumpApex)] public float ChargedJumpApex;
        public RollSettings Roll;
        public CharacterTuning Character;

        public float RiseSeconds => Mathf.Sqrt(2f * JumpApex / RiseGravity);
        public float FallSeconds => Mathf.Sqrt(2f * JumpApex / FallGravity);
        public float JumpDuration => RiseSeconds + FallSeconds;

        internal float DirectionalScale(Vector2 normalizedLocalDirection)
        {
            float lateral = normalizedLocalDirection.x;
            float longitudinal = normalizedLocalDirection.y;
            float frontOrBack = longitudinal >= 0f ? 1f : BackSpeed;
            return lateral * lateral * SideSpeed + longitudinal * longitudinal * frontOrBack;
        }

        internal float RunBlend(Vector2 localVelocity)
        {
            float speed = localVelocity.magnitude;
            if (speed <= .0001f || SprintSpeed <= WalkSpeed)
                return 0f;

            float directionScale = DirectionalScale(localVelocity / speed);
            float walkPace = WalkSpeed * directionScale;
            float transitionSpeed = Mathf.Max(.60f, (SprintSpeed - WalkSpeed) * directionScale);
            return Mathf.SmoothStep(0f, 1f, (speed - walkPace) / transitionSpeed);
        }

        internal static float StrideLength(float runBlend) => Mathf.Lerp(1.05f, 1.55f, runBlend);

        internal float GaitCyclesPerSecond(Vector2 localVelocity) =>
            localVelocity.magnitude / StrideLength(RunBlend(localVelocity));

        public static MovementSettings Default => new MovementSettings
        {
            WalkSpeed = 4.2f,
            SprintSpeed = 7.4f,
            WalkAcceleration = 34f,
            SprintAcceleration = 42f,
            WalkBraking = 52f,
            SprintBraking = 52f,
            GroundFriction = 1f,
            SideSpeed = 0.96f,
            BackSpeed = 0.88f,
            AirControl = 0.45f,
            JumpApex = 0.85f,
            RiseGravity = 14.5f,
            FallGravity = 16.8f,
            DoubleJumpApex = .75f,
            DoubleJumpWindow = .50f,
            JumpChargeSeconds = .80f,
            ChargedJumpApex = 1.90f,
            Character = CharacterTuning.Default,
            Roll = RollSettings.Default
        };

        public MovementSettings Clamped()
        {
            MovementSettings defaults = Default;
            if (WalkSpeed == 0f && SprintSpeed == 0f && RiseGravity == 0f && FallGravity == 0f)
                return defaults; // Existing saves have no movement bank.

            return new MovementSettings
            {
                WalkSpeed = Finite(WalkSpeed, 1f, 9f, defaults.WalkSpeed),
                SprintSpeed = Finite(SprintSpeed, 1f, 13f, defaults.SprintSpeed),
                WalkAcceleration = Finite(WalkAcceleration, 5f, 100f, defaults.WalkAcceleration),
                SprintAcceleration = Finite(SprintAcceleration, 5f, 100f, defaults.SprintAcceleration),
                WalkBraking = Finite(WalkBraking, 5f, 120f, defaults.WalkBraking),
                SprintBraking = Finite(SprintBraking, 5f, 120f, defaults.SprintBraking),
                GroundFriction = Finite(GroundFriction, 0f, 20f, defaults.GroundFriction),
                SideSpeed = Finite(SideSpeed, .5f, 1f, defaults.SideSpeed),
                BackSpeed = Finite(BackSpeed, .5f, 1f, defaults.BackSpeed),
                AirControl = Finite(AirControl, 0f, 1f, defaults.AirControl),
                JumpApex = Finite(JumpApex, .25f, 1.6f, defaults.JumpApex),
                RiseGravity = Finite(RiseGravity, 6f, 38f, defaults.RiseGravity),
                FallGravity = Finite(FallGravity, 6f, 38f, defaults.FallGravity),
                DoubleJumpApex = NewJumpField(DoubleJumpApex, MinDoubleJumpApex, MaxDoubleJumpApex, defaults.DoubleJumpApex),
                DoubleJumpWindow = NewJumpField(DoubleJumpWindow, MinDoubleJumpWindow, MaxDoubleJumpWindow, defaults.DoubleJumpWindow),
                JumpChargeSeconds = NewJumpField(JumpChargeSeconds, MinJumpChargeSeconds, MaxJumpChargeSeconds, defaults.JumpChargeSeconds),
                ChargedJumpApex = NewJumpField(ChargedJumpApex, MinChargedJumpApex, MaxChargedJumpApex, defaults.ChargedJumpApex),
                Character = Character.Validated(),
                Roll = Roll.Clamped()
            };
        }

        // Older movement banks deserialize these positive-only fields as zero.
        private static float NewJumpField(float value, float min, float max, float fallback)
            => value == 0f ? fallback : Finite(value, min, max, fallback);

        private static float Finite(float value, float minimum, float maximum, float fallback)
        {
            return SlashSettings.ClampFinite(value, minimum, maximum, fallback);
        }
    }

    public enum LocomotionState
    {
        Idle,
        Walk,
        Sprint,
        Rise,
        Fall,
        Landing,
        Dash,
        Roll
    }

    [Serializable]
    public struct RollSettings
    {
        public float Distance, Duration, InvulnerableFrom, InvulnerableUntil, StaminaCost;
        public bool CustomRecovery;
        public float StandAt, ChainAt;
        public float StandTime => CustomRecovery ? Mathf.Clamp(StandAt, .01f, Duration - .01f) : Duration * FighterArt.RollStandPhase;
        public float ChainTime => CustomRecovery ? Mathf.Clamp(ChainAt, 0f, Duration) : Duration;
        internal float PosePhase(float elapsed) => elapsed < StandTime
            ? FighterArt.RollStandPhase * Mathf.Clamp01(elapsed / StandTime)
            : Mathf.Lerp(FighterArt.RollStandPhase, 1f, Mathf.InverseLerp(StandTime, Duration, elapsed));
        public bool HasInvulnerability => InvulnerableUntil > InvulnerableFrom;
        public bool ProtectsAt(float seconds) => seconds >= InvulnerableFrom && seconds < InvulnerableUntil;
        public static RollSettings Default => new RollSettings
        {
            Distance = 2.60f, Duration = .46f, InvulnerableFrom = .05f, InvulnerableUntil = .27f, StaminaCost = 16f
        };

        internal RollSettings Clamped()
        {
            if (Duration == 0f) return Default; // Older movement presets do not contain roll settings.
            RollSettings preset = Default;
            float duration = SlashSettings.ClampFinite(Duration, .24f, 1f, preset.Duration);
            float end = SlashSettings.ClampFinite(InvulnerableUntil, 0f, duration, Mathf.Min(duration, preset.InvulnerableUntil));
            return new RollSettings
            {
                Distance = SlashSettings.ClampFinite(Distance, .25f, 5f, preset.Distance),
                Duration = duration,
                CustomRecovery = CustomRecovery,
                StandAt = Mathf.Clamp(StandAt, 0f, duration),
                ChainAt = Mathf.Clamp(ChainAt, 0f, duration),
                InvulnerableFrom = SlashSettings.ClampFinite(InvulnerableFrom, 0f, end, Mathf.Min(end, preset.InvulnerableFrom)),
                InvulnerableUntil = end,
                StaminaCost = SlashSettings.ClampFinite(StaminaCost, 0f, 50f, preset.StaminaCost)
            };
        }
    }
}
