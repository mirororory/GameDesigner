using UnityEngine;

namespace BladeLab
{
    public enum FighterAction { Free, Charging, FullyCharged, Windup, Recovery, HitStun, Down, Spinning, Rolling }
    public enum PreviewGait { Standing, SideWalk, SideRun, Backward }

    public sealed partial class PracticeGame
    {
        private const float BufferDuration = .10f;
        private Vector3 currentMovementInput;
        private Vector3 movementAtCastStart;
        private Vector3 bufferedAim;
        private SwordMove bufferedMove;
        private float attackBuffer, jumpBuffer;

        private static float StrikeBegin(SlashSettings settings) => settings.Windup - Mathf.Min(.045f, settings.Windup * .45f);
        private static float StrikeFinish(SlashSettings settings) => settings.Windup + Mathf.Min(.045f, settings.Recovery * .45f);
        private float StrikeStart => StrikeBegin(ActiveSettings);
        private float StrikeEnd => StrikeFinish(ActiveSettings);

        private static float MobilityAt(SlashSettings settings, float time)
        {
            if (time < StrikeBegin(settings)) return settings.WindupMobility;
            if (time < StrikeFinish(settings)) return settings.StrikeMobility;
            return settings.RecoveryMobility;
        }

        private bool WantsMoveCancel(Vector3 movement)
        {
            if (!IsCasting || IsSpinActive) return false;
            if (movement.sqrMagnitude < .001f)
            {
                movementAtCastStart = Vector3.zero;
                return false;
            }
            return movementAtCastStart.sqrMagnitude == 0f ||
                Vector3.Dot(movement.normalized, movementAtCastStart) <= .707107f;
        }

        private bool InsideCancelWindow()
        {
            return ActionScore.Enabled(ActiveSettings.Score,3) && ActiveSettings.AllowMoveCancel && Reached(Elapsed, ActiveSettings.Windup + ActiveSettings.CancelDelay)
                && !Reached(Elapsed, ActiveSettings.Windup + ActiveSettings.CancelWindowEnd);
        }

        private void AimDuringAction(Vector3 aim)
        {
            if (SelectedGun != GunKind.None)
            {
                if (aim.sqrMagnitude > .0001f)
                    SetGunAimInput(Ground(fighter.position) + aim.normalized * SelectedGunSettings.Range, gunAimHeld);
                return;
            }
            // Commit the blade direction during its short contact beat; movement input remains independent.
            if (PlayerHealth > 0 && !IsStunned && !IsSpinActive && !IsRolling
                && (!IsCasting || Elapsed < StrikeStart || Elapsed >= StrikeEnd))
                Face(aim);
        }

        public void SimulateAimed(float dt, Vector3 movement, Vector3 aim, bool sprint = false)
        {
            if (fighter == null || IsPosePreview) return;
            AimDuringAction(aim);
            Advance(dt, movement, false, sprint);
        }

        public bool RequestAttack(Vector3 direction) => RequestAttack(direction, SelectedMove);

        private bool RequestAttack(Vector3 direction, SwordMove move)
        {
            if (TryStartMove(direction, move))
            {
                attackBuffer = 0f;
                return true;
            }
            if (IsCasting && !CapturesSkillInput(move) && !IsPosePreview && PlayerHealth > 0)
            {
                bufferedAim = direction;
                bufferedMove = move;
                attackBuffer = BufferDuration;
            }
            return false;
        }

        public bool RequestJump(Vector3 movement)
        {
            if (TryJump(movement))
            {
                jumpBuffer = 0f;
                return true;
            }
            if (IsAirborne && CanRunWithCharge && !IsStunned && PlayerHealth > 0 && !IsPosePreview)
                jumpBuffer = Exploring ? Tuning.ExploreBuffer : Tuning.CombatBuffer;
            return false;
        }

        private void ConsumeBufferedInput()
        {
            if (jumpBuffer > 0f && !IsAirborne && TryJump(currentMovementInput))
            {
                jumpBuffer = 0f;
                canCutJump = true;
                if (releasedBuffer) ReleaseJump(currentMovementInput);
            }
            if (attackBuffer > 0f && CanStartAttack())
            {
                attackBuffer = 0f;
                TryStartMove(bufferedAim, bufferedMove, signalInput: false);
            }
        }

        private void TickBufferedInput(float dt)
        {
            if (dt > attackBuffer + .00001f) attackBuffer = 0f;
            if (dt > jumpBuffer + .00001f) jumpBuffer = 0f;
            ConsumeBufferedInput();
            attackBuffer = Mathf.Max(0f, attackBuffer - dt);
            jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);
        }

        private void ClearBufferedInput()
        {
            ForgetSwordInput();
            CancelJumpHold();
            attackBuffer = jumpBuffer = 0f;
            releasedBuffer = canCutJump = false;
        }
    }
}
