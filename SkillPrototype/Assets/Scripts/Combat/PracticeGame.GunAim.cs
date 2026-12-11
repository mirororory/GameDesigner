using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const float GunAimMoveScale = .75f;
        private const float AimDeadZone = .14f;

        public void SetGunAimInput(Vector3 worldAimPoint, bool aiming)
        {
            if (SelectedGun == GunKind.None)
                return;

            if (float.IsFinite(worldAimPoint.x) && float.IsFinite(worldAimPoint.z))
            {
                gunAimPoint = environment ? worldAimPoint : Ground(worldAimPoint);
                gunHasAimPoint = true;
            }
            gunAimHeld = aiming;
        }

        private void RefreshLiveGunPose()
        {
            if (fighter == null || IsPosePreview || SelectedGun == GunKind.None)
                return;

            Pose(lastMoveAmount, 0f);
            UpdateGunPreview();
        }

        private void ClearGunInput()
        {
            gunPointerCapture = gunTriggerHeld = gunAimCapture = gunAimHeld = false;
        }

        internal void RestoreGunSequenceState(GunHandlingState handling, int ammo)
        {
            if (SelectedGun == GunKind.None) return;
            CancelGunUse();
            int index = (int)SelectedGun;
            gunCycles[index].Reset(Mathf.Clamp(ammo, 0, SelectedGunSettings.MagazineSize));
            gunHandling[(int)GunKind.Pistol].PushVelocity = Vector3.zero;
            gunHandling[(int)GunKind.MachineGun].PushVelocity = Vector3.zero;
            handling.Kind = SelectedGun;
            gunHandling[index] = handling;
            gunActiveAcceleration = Vector3.zero;
            gunHasAimPoint = false;
            GunRecoilTravel = 0f;
            HasLastGunShotAim = false;
            LastGunShotAim = default;
            Face(YawDirection(handling.BaseYaw));
            Pose(lastMoveAmount, 0f);
        }

        public static GunAimSample SampleGunAim(GunKind gun, GunSettings settings, GunHandlingState state,
            Vector3 rootPosition, Vector3 worldAimPoint, Vector2 localVelocity, Vector2 localAcceleration, float gaitPhase,float endHeight=.10f)
        {
            Vector3 localMuzzle = SampleLocalMuzzle(gun, state);
            Vector3 muzzle = rootPosition + Quaternion.Euler(0f, state.BaseYaw, 0f) * localMuzzle;
            float yaw = state.SampleYaw(settings, localVelocity, localAcceleration, gaitPhase);
            Vector3 direction = YawDirection(yaw);
            Vector3 toCursor = Ground(worldAimPoint - muzzle);
            float error = 0f;
            if (toCursor.sqrMagnitude > AimDeadZone * AimDeadZone)
                error = Vector3.SignedAngle(toCursor, direction, Vector3.up);

            return new GunAimSample(state.Time, error, state.Heat,
                new GunTrajectory(muzzle, direction, settings.Range, settings.ArcHeight,endHeight));
        }

        public static float ResolveGunAimYaw(GunKind gun, GunHandlingState handling, Vector3 rootPosition,
            Vector3 worldAimPoint)
        {
            Vector3 toCursor = Ground(worldAimPoint - rootPosition);
            Vector3 localMuzzle = SampleLocalMuzzle(gun, handling);
            float distance = toCursor.magnitude;
            // Preserve the previous heading inside the muzzle radius instead of flipping around the feet.
            if (distance <= Ground(localMuzzle).magnitude + AimDeadZone)
                return handling.BaseYaw;

            float reticleYaw = Mathf.Atan2(toCursor.x, toCursor.z) * Mathf.Rad2Deg;
            float correction = Mathf.Asin(Mathf.Clamp(localMuzzle.x / distance, -.999f, .999f)) * Mathf.Rad2Deg;
            return reticleYaw - correction;
        }

        private static Vector3 SampleLocalMuzzle(GunKind gun, GunHandlingState state) =>
            FighterArt.SampleGunMuzzleLocal(new GunPoseSample(gun, state.Flash, 0f, false,
                state.AimWeight, state.Heat, state.VisualKick));

        private static Vector3 YawDirection(float yaw)
        {
            float radians = yaw * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        }

        private Vector2 GunLocalVelocity(Vector3 velocity)
        {
            Vector3 local = fighter.InverseTransformDirection(velocity);
            return new Vector2(local.x, local.z);
        }

        private void AdvanceGunAim(float dt)
        {
            for (int index = (int)GunKind.Pistol; index <= (int)GunKind.MachineGun; index++)
            {
                var kind = (GunKind)index;
                GunSettings settings = GunSettingsFor(kind);
                if (kind != SelectedGun || PlayerHealth <= 0 || IsStunned)
                {
                    gunHandling[index].AdvanceInactive(dt, settings);
                    continue;
                }

                // The aim stance itself moves the muzzle. Solve the parallax with the new stance.
                GunHandlingState handling = gunHandling[index];
                float aimWeight = handling.AimWeight;
                bool aiming = IsGunAiming && !IsReloading;
                handling.AimWeight = Mathf.LerpUnclamped(aiming ? 1f : 0f, aimWeight, Mathf.Pow(.5f, dt / .036f));
                float targetYaw = gunHasAimPoint ? ResolveGunAimYaw(kind, handling, fighter.position, gunAimPoint)
                    : handling.BaseYaw;
                handling.AimWeight = aimWeight;
                handling.Advance(dt, settings, targetYaw, aiming,
                    GunLocalVelocity(motorVelocity), GunLocalVelocity(gunActiveAcceleration), GaitPhase);
                gunHandling[index] = handling;
                if (!IsRolling) Face(YawDirection(handling.BaseYaw));
            }
        }

        private Vector3 ApplyGunPush(float dt, bool canMove)
        {
            if (SelectedGun == GunKind.None || IsStunned) return Vector3.zero;
            int index = (int)SelectedGun;
            Vector3 requested = gunHandling[index].AdvancePush(dt);
            if (!canMove || IsAirborne || requested.sqrMagnitude < .0000000001f) return Vector3.zero;

            Vector3 actual = Move(requested);
            Vector3 stored = gunHandling[index].PushVelocity;
            if (actual.x != requested.x) stored.x = 0f;
            if (actual.z != requested.z) stored.z = 0f;
            gunHandling[index].PushVelocity = stored;
            GunRecoilTravel += actual.magnitude;
            return actual;
        }

        private void StopGunPush()
        {
            gunHandling[(int)SelectedGun].PushVelocity = Vector3.zero;
        }
    }
}
