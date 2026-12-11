using UnityEngine;

namespace BladeLab
{
    public struct GunHandlingState
    {
        public const float FlashHalfLife = .018f;
        private const float PushHalfLife = .095f;
        private const float KickAttackSeconds = .012f;
        private const float LogTwo = .69314718f;
        private const float PushTimeConstant = PushHalfLife / LogTwo;
        private float recoilSignal;
        private float nextRecoilSignal;
        private float kickBeforeShot;
        private float kickAttackRemaining;
        private int shots;

        public float BaseYaw;
        public GunKind Kind;
        public float AimWeight;
        public float Heat;
        public float Kick;
        public float Flash;
        public float Time;
        public Vector3 PushVelocity;
        public float RecoilPhase => recoilSignal;
        public float VisualKick => Mathf.Lerp(Kick, kickBeforeShot, kickAttackRemaining / KickAttackSeconds);

        public void Reset(float yaw, GunKind kind = GunKind.Pistol)
        {
            this = default;
            BaseYaw = yaw;
            Kind = kind;
        }

        public void Advance(float dt, GunSettings settings, float targetYaw, bool aiming,
            Vector2 localVelocity, Vector2 localAcceleration, float gaitPhase)
        {
            float delta = Mathf.DeltaAngle(BaseYaw, targetYaw);
            float rotation = delta * (1f - Decay(dt, settings.AimHalfLife));
            float cap = settings.AimTurnSpeed * dt;
            BaseYaw = Mathf.Repeat(BaseYaw + Mathf.Clamp(rotation, -cap, cap), 360f);
            AimWeight = Mathf.LerpUnclamped(aiming ? 1f : 0f, AimWeight, Decay(dt, .036f));
            DecayRecoil(dt, settings);
        }

        public void AdvanceInactive(float dt, GunSettings settings)
        {
            AimWeight *= Decay(dt, .036f);
            DecayRecoil(dt, settings);
            AdvancePush(dt);
        }

        public void AddShot(GunSettings settings, Vector3 groundDirection, bool grounded)
        {
            kickBeforeShot = VisualKick;
            kickAttackRemaining = KickAttackSeconds;
            Heat = Mathf.Clamp01(Heat + settings.HeatPerShot);
            Kick = Mathf.Clamp01(Kick + (Kind == GunKind.MachineGun ? .56f : .78f));
            Flash = 1f;
            shots++;
            float phase = shots * (Kind == GunKind.MachineGun ? 1.27f : 1.89f);
            // Several rounds can pull to the same side before the barrel crosses the reticle.
            nextRecoilSignal = Mathf.Sin(phase + .60f * Mathf.Sin(shots * 2.13f));
            if (!grounded || (settings.PushThreshold > 0f && Heat <= settings.PushThreshold))
                return;

            // Integrating this damped velocity to rest gives exactly the configured signed distance.
            PushVelocity += groundDirection * (settings.RecoilDistance / PushTimeConstant);
        }

        public Vector3 AdvancePush(float dt)
        {
            if (PushVelocity == Vector3.zero) return Vector3.zero;
            float retain = Decay(dt, PushHalfLife);
            Vector3 remaining = PushVelocity * retain;
            if (remaining.sqrMagnitude < .000001f) remaining = Vector3.zero;
            Vector3 step = (PushVelocity - remaining) * PushTimeConstant;
            PushVelocity = remaining;
            return step;
        }

        public float SampleYaw(GunSettings settings, Vector2 localVelocity, Vector2 localAcceleration, float gaitPhase)
        {
            float speed = localVelocity.magnitude;
            float amplitude = speed < 4.2f
                ? Mathf.Lerp(settings.IdleSway, settings.WalkSway, speed / 4.2f)
                : Mathf.Lerp(settings.WalkSway, settings.RunSway, (speed - 4.2f) / 3.2f);
            float turnPenalty = Mathf.Min(1f, Mathf.Abs(localAcceleration.x) / 45f);
            amplitude *= 1f + .65f * turnPenalty;
            amplitude *= Mathf.Lerp(1f, settings.AimSwayScale, AimWeight);
            float phase = gaitPhase * (2f * Mathf.PI);
            float sway = .72f * Mathf.Sin(Time * 5.2f + phase) + .28f * Mathf.Sin(Time * 9.7f - phase + .4f);
            bool automatic = Kind == GunKind.MachineGun;
            float hot = Mathf.InverseLerp(automatic ? .14f : .08f, automatic ? .72f : .30f, Heat);
            float envelope = Heat * Mathf.Lerp(.35f, 1f, Mathf.SmoothStep(0f, 1f, hot));
            float tremor = Mathf.Sin(Time * 27f + shots * .13f);
            float deflection = Mathf.Lerp(recoilSignal, tremor, .10f * hot);
            float lead = envelope * Mathf.Lerp(settings.HipRecoilYaw, settings.AimRecoilYaw, AimWeight) * deflection;
            if (automatic) lead *= 1f - Mathf.Lerp(settings.HipBurstStability, settings.AimBurstStability, AimWeight);
            return BaseYaw + sway * amplitude + lead;
        }

        private void DecayRecoil(float dt, GunSettings settings)
        {
            Time += dt;
            Heat *= Decay(dt, settings.HeatHalfLife);
            Kick *= Decay(dt, Kind == GunKind.MachineGun ? .072f : .055f);
            kickAttackRemaining = Mathf.Max(0f, kickAttackRemaining - dt);
            Flash *= Decay(dt, FlashHalfLife);
            recoilSignal = Mathf.LerpUnclamped(nextRecoilSignal, recoilSignal, Decay(dt, .030f));
        }

        private static float Decay(float dt, float halfLife) => Mathf.Exp(-LogTwo * dt / halfLife);
    }

    public struct GunCycleState
    {
        public int Ammo;
        public float FireCooldown;
        public float ReloadRemaining;
        public float ReloadTotal;
        public bool IsReloading => ReloadRemaining > .000001f;
        public float ReloadProgress01 => IsReloading ? Mathf.Clamp01(1f - ReloadRemaining / ReloadTotal) : 0f;

        public int TakeVolley(GunSettings settings)
        {
            if (IsReloading || FireCooldown > .000001f) return 0;
            if (Ammo <= 0)
            {
                BeginReload(settings);
                return 0;
            }

            int count = Mathf.Min(settings.BulletsPerShot, Ammo);
            Ammo -= count;
            FireCooldown = settings.FireInterval;
            if (Ammo == 0) BeginReload(settings);
            return count;
        }

        public bool BeginReload(GunSettings settings)
        {
            if (IsReloading || Ammo >= settings.MagazineSize) return false;
            ReloadRemaining = ReloadTotal = settings.ReloadSeconds;
            return true;
        }

        public bool Advance(float dt, int capacity)
        {
            FireCooldown = Mathf.Max(0f, FireCooldown - dt);
            if (!IsReloading) return false;
            ReloadRemaining = Mathf.Max(0f, ReloadRemaining - dt);
            if (IsReloading) return false;

            ReloadRemaining = 0f;
            Ammo = capacity;
            return true;
        }

        public void CancelReload()
        {
            ReloadRemaining = ReloadTotal = 0f;
        }

        public void Reset(int capacity)
        {
            this = default;
            Ammo = capacity;
        }
    }

    public readonly struct GunAimSample
    {
        public readonly float Time;
        public readonly float YawError;
        public readonly float Heat;
        public readonly GunTrajectory Trajectory;
        public Vector3 MuzzlePosition => Trajectory.Origin;
        public Vector3 Axis => Trajectory.Tangent(0f);
        public Vector3 GroundDirection => Trajectory.Direction;

        public GunAimSample(float time, float yawError, float heat, GunTrajectory trajectory)
        {
            Time = time;
            YawError = yawError;
            Heat = heat;
            Trajectory = trajectory;
        }

        public GunTrajectory Pellet(int index, int count, GunSettings settings)
        {
            if (count <= 1) return Trajectory;
            float yaw = (index / (float)(count - 1) - .5f) * settings.SpreadDegrees;
            Vector3 heading = Quaternion.AngleAxis(yaw, Vector3.up) * GroundDirection;
            return new GunTrajectory(MuzzlePosition, heading, settings.Range, settings.ArcHeight,Trajectory.EndHeight);
        }
    }
}
