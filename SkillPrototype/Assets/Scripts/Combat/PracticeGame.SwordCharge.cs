using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const int NoSwordStepBody = -2;
        private const int DummySwordStepBody = -1;
        private const int WorkbenchSwordStepBody = -3;
        private bool swordStepBlocked;
        private int swordStepBody;
        private float swordStepBodyDepth;

        public float SwordPreviewCharge01 { get; private set; }
        public SwordFootprint ActiveFootprint => SwordMoves.Footprint(ActiveMove, ActiveSettings, ActiveCharge01);
        public SwordFootprint PreviewFootprint => SwordMoves.Footprint(PreviewMove, PreviewSettings, PreviewSwordCharge);

        private float PreviewSwordCharge => IsPosePreview
            ? SelectedMove == SwordMove.Spin ? Mathf.Clamp01(PreviewTime / Settings.ChargeSeconds) : SwordPreviewCharge01
            : IsCasting ? ActiveCharge01 : Charge01;

        public void SetSwordPreviewCharge(float fraction)
        {
            if (!float.IsFinite(fraction) || SelectedGun != GunKind.None || SelectedMove == SwordMove.Spin)
                return;

            SwordPreviewCharge01 = Mathf.Clamp01(fraction);
            if (IsPosePreview) BeginPosePreview(PreviewTime);
        }

        private void ResetSwordStep()
        {
            swordStepBlocked = false;
            swordStepBody = NoSwordStepBody;
            swordStepBodyDepth = 0f;
        }

        private bool ShowLiveSwordCast => !IsPosePreview && (IsCasting || contactFlash > 0f);

        private static bool IsAdvancingThrust(SwordMove move, SwordFootprint footprint)
            => move == SwordMove.Thrust && footprint.Step > 0f;

        internal Vector3 SwordGuideOrigin
        {
            get
            {
                Vector3 origin = Ground(fighter.position);
                bool showCast = ShowLiveSwordCast;
                SwordMove move = showCast ? ActiveMove : PreviewMove;
                SwordFootprint footprint = showCast ? ActiveFootprint : PreviewFootprint;
                Vector3 forward = showCast ? castForward : fighter.forward;
                if (move == SwordMove.Spin)
                    return IsPosePreview ? origin + forward * PreviewSwordStep(Settings, footprint) : origin;
                if (IsAdvancingThrust(move, footprint)) return showCast ? castOrigin : origin;
                if (showCast && checkedHit) return castOrigin;

                float distance = Mathf.Max(0f, showCast && IsCasting ? ActiveRemainingSwordStep(footprint) : footprint.Step);
                return origin + forward * LimitSwordStep(origin, forward, distance);
            }
        }

        private SwordFootprint SwordGuideFootprint
        {
            get
            {
                bool live = ShowLiveSwordCast;
                SwordFootprint footprint = live ? ActiveFootprint : PreviewFootprint;
                if (!IsAdvancingThrust(live ? ActiveMove : PreviewMove, footprint)) return footprint;

                Vector3 origin = Ground(fighter.position);
                Vector3 forward = live ? castForward : fighter.forward;
                float depth;
                if (live && swordStepBlocked)
                {
                    if (swordStepBody == NoSwordStepBody) return footprint;
                    depth = swordStepBodyDepth;
                }
                else
                {
                    LimitSwordStep(origin, forward, live ? ActiveRemainingSwordStep(footprint) : footprint.Step, out int obstacle);
                    if (obstacle == NoSwordStepBody) return footprint;
                    depth = SwordObstacleDepth(obstacle, live ? castOrigin : origin, forward);
                }

                float reach = Mathf.Clamp(depth, .001f, footprint.Reach);
                return new SwordFootprint(reach, footprint.Angle, Mathf.Min(footprint.HalfWidth, .5f * reach), footprint.Step);
            }
        }

        private float SwordObstacleDepth(int obstacle, Vector3 origin, Vector3 forward)
            => Vector3.Dot((obstacle == WorkbenchSwordStepBody ? workbenchObstacle.position :
                obstacle == DummySwordStepBody ? dummy.position : Encounter[obstacle].Position) - origin, forward);

        private float ActiveRemainingSwordStep(SwordFootprint footprint)
            => swordStepBlocked ? 0f : footprint.Step - ActiveSwordStepAt(footprint, Elapsed);

        private float ActiveSwordStepAt(SwordFootprint footprint, float time) => ActiveMove == SwordMove.Spin
            ? SpinStepAt(ActiveSettings, footprint.Step, time, SpinStartingStamina)
            : SwordStepAt(ActiveSettings, footprint.Step, time);

        private float PreviewSwordStep(SlashSettings settings, SwordFootprint footprint)
        {
            float distance = PreviewMove == SwordMove.Spin
                ? SpinStepAt(settings, footprint.Step, PreviewTime - settings.ChargeSeconds, SpinPreviewStamina)
                : SwordStepAt(settings, footprint.Step, PreviewTime);
            return LimitSwordStep(Ground(fighter.position), fighter.forward, distance);
        }

        private static float SpinStepAt(SlashSettings settings, float distance, float time, float stamina)
            => distance * Mathf.InverseLerp(0f, Mathf.Min(.22f, SpinRotationSeconds(settings, stamina)), time);

        private static float SwordStepAt(SlashSettings settings, float distance, float time)
        {
            if (distance >= 0f)
            {
                float start = StrikeBegin(settings);
                return distance * Mathf.InverseLerp(start, settings.Windup, time);
            }

            // A backward step reacts to the impact or launch, after both use the original position.
            float settle = settings.Windup + Mathf.Min(.11f, settings.Recovery * .55f);
            float progress = Mathf.InverseLerp(settings.Windup, settle, time);
            return distance * (1f - (1f - progress) * (1f - progress));
        }

        private float LimitSwordStep(Vector3 origin, Vector3 forward, float distance)
            => LimitSwordStep(origin, forward, distance, out _);

        private float LimitSwordStep(Vector3 origin, Vector3 forward, float distance, out int obstacle, string environmentAction = null)
        {
            if (distance == 0f)
            {
                obstacle = NoSwordStepBody;
                return 0f;
            }
            float sign = Mathf.Sign(distance);
            return sign * LimitTravel(origin, forward * sign, Mathf.Abs(distance), true, out obstacle, environmentAction);
        }
    }
}
