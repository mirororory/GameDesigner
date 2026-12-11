using System;
using UnityEngine;

namespace BladeLab
{
    public enum GunKind { None, Pistol, MachineGun }

    [Serializable]
    public struct GunSettings
    {
        public const float MaxRecoilDistance = 1.5f;
        [Range(3f, 60f)] public float BulletSpeed;
        [Range(1, 8)] public int BulletsPerShot;
        [Range(1, 60)] public int MagazineSize;
        [Range(.2f, 4f)] public float ReloadSeconds;
        [Range(2f, 20f)] public float Range;
        [Range(0f, 2.2f)] public float ArcHeight;
        [Range(0f, 45f)] public float SpreadDegrees;
        [Range(.04f, .8f)] public float FireInterval;
        [Range(1, 100)] public int Damage;
        [Range(.005f, .30f)] public float AimHalfLife;
        [Range(60f, 1800f)] public float AimTurnSpeed;
        [Range(0f, 12f)] public float IdleSway;
        [Range(0f, 12f)] public float WalkSway;
        [Range(0f, 12f)] public float RunSway;
        [Range(0f, 1f)] public float AimSwayScale;
        [Range(0f, 1f)] public float HeatPerShot;
        [Range(.05f, 2f)] public float HeatHalfLife;
        [Range(0f, 30f)] public float HipRecoilYaw;
        [Range(0f, 30f)] public float AimRecoilYaw;
        [Range(0f, 1f)] public float HipBurstStability;
        [Range(0f, 1f)] public float AimBurstStability;
        [Range(0f, 1f)] public float PushThreshold;
        [Range(-MaxRecoilDistance, MaxRecoilDistance)] public float RecoilDistance;
        [HideInInspector] public float MaxPushSpeed;
        public CombatShape ProjectileCollision;

        public static GunSettings Default(GunKind kind)
        {
            GunSettings basic = kind == GunKind.MachineGun
                ? new GunSettings
                {
                    BulletSpeed = 34f, BulletsPerShot = 1, MagazineSize = 24, ReloadSeconds = 1.55f,
                    Range = 13f, ArcHeight = .03f, SpreadDegrees = 12f, FireInterval = .09f, Damage = 9
                }
                : new GunSettings
                {
                    BulletSpeed = 27f, BulletsPerShot = 1, MagazineSize = 8, ReloadSeconds = 1.05f,
                    Range = 11f, ArcHeight = .10f, SpreadDegrees = 8f, FireInterval = .24f, Damage = 24
                };
            return basic.WithDefaultHandling(kind);
        }

        public GunSettings WithDefaultHandling(GunKind kind)
        {
            bool machine = kind == GunKind.MachineGun;
            GunSettings sample = this;
            sample.AimHalfLife = machine ? .055f : .032f;
            sample.AimTurnSpeed = machine ? 500f : 760f;
            sample.IdleSway = machine ? .6f : .4f;
            sample.WalkSway = machine ? 2.2f : 1.6f;
            sample.RunSway = machine ? 4.5f : 3.4f;
            sample.AimSwayScale = machine ? .30f : .25f;
            sample.HeatPerShot = machine ? .15f : .26f;
            sample.HeatHalfLife = machine ? .480f : .240f;
            sample.HipRecoilYaw = machine ? 30f : 19f;
            sample.AimRecoilYaw = machine ? 23f : 12f;
            sample.HipBurstStability = sample.AimBurstStability = 0f;
            sample.PushThreshold = 0f;
            sample.RecoilDistance = machine ? -.06f : -.07f;
            sample.MaxPushSpeed = machine ? .75f : .40f;
            return sample;
        }

        public GunSettings WithLegacyRecoilDistance(GunKind kind)
        {
            GunSettings sample = this;
            bool machine = kind == GunKind.MachineGun;
            sample.HipBurstStability = sample.AimBurstStability = 0f;
            sample.RecoilDistance = -Clamp(MaxPushSpeed, 0f, 3f, machine ? .75f : .40f) * (machine ? .08f : .175f);
            if (Mathf.Approximately(sample.PushThreshold, .60f)) sample.PushThreshold = 0f;
            return sample;
        }

        public GunSettings Clamped(GunKind kind)
        {
            GunSettings preset = Default(kind);
            return new GunSettings
            {
                BulletSpeed = SlashSettings.ClampFinite(BulletSpeed, 3f, 60f, preset.BulletSpeed),
                BulletsPerShot = Mathf.Clamp(BulletsPerShot, 1, 8),
                MagazineSize = Mathf.Clamp(MagazineSize, 1, 60),
                ReloadSeconds = SlashSettings.ClampFinite(ReloadSeconds, .2f, 4f, preset.ReloadSeconds),
                Range = SlashSettings.ClampFinite(Range, 2f, 20f, preset.Range),
                ArcHeight = SlashSettings.ClampFinite(ArcHeight, 0f, 2.2f, preset.ArcHeight),
                SpreadDegrees = SlashSettings.ClampFinite(SpreadDegrees, 0f, 45f, preset.SpreadDegrees),
                FireInterval = SlashSettings.ClampFinite(FireInterval, .04f, .8f, preset.FireInterval),
                Damage = Mathf.Clamp(Damage, 1, 100),
                AimHalfLife = Clamp(AimHalfLife, .005f, .30f, preset.AimHalfLife),
                AimTurnSpeed = Clamp(AimTurnSpeed, 60f, 1800f, preset.AimTurnSpeed),
                IdleSway = Clamp(IdleSway, 0f, 12f, preset.IdleSway),
                WalkSway = Clamp(WalkSway, 0f, 12f, preset.WalkSway),
                RunSway = Clamp(RunSway, 0f, 12f, preset.RunSway),
                AimSwayScale = Clamp(AimSwayScale, 0f, 1f, preset.AimSwayScale),
                HeatPerShot = Clamp(HeatPerShot, 0f, 1f, preset.HeatPerShot),
                HeatHalfLife = Clamp(HeatHalfLife, .05f, 2f, preset.HeatHalfLife),
                HipRecoilYaw = Clamp(HipRecoilYaw, 0f, 30f, preset.HipRecoilYaw),
                AimRecoilYaw = Clamp(AimRecoilYaw, 0f, 30f, preset.AimRecoilYaw),
                HipBurstStability = Clamp(HipBurstStability, 0f, 1f, 0f),
                AimBurstStability = Clamp(AimBurstStability, 0f, 1f, 0f),
                PushThreshold = Clamp(PushThreshold, 0f, 1f, preset.PushThreshold),
                RecoilDistance = Clamp(RecoilDistance, -MaxRecoilDistance, MaxRecoilDistance, preset.RecoilDistance),
                ProjectileCollision = ProjectileCollision,
                MaxPushSpeed = Clamp(MaxPushSpeed, 0f, 3f, preset.MaxPushSpeed)
            };
        }

        private static float Clamp(float value, float min, float max, float fallback)
            => SlashSettings.ClampFinite(value, min, max, fallback);
    }

    public static class GunKinds
    {
        public static string Label(GunKind kind)
        {
            return kind == GunKind.MachineGun ? "机枪" : kind == GunKind.Pistol ? "手枪" : "剑";
        }
    }

    public readonly struct GunPoseSample
    {
        public readonly GunKind Kind;
        public readonly float Recoil01;
        public readonly float Reload01;
        public readonly bool Reloading;
        public readonly float AimWeight;
        public readonly float Heat;
        public readonly float Kick;
        public readonly Vector3 MuzzlePosition;
        public readonly Vector3 Axis;
        public readonly bool HasAimSample;

        public GunPoseSample(GunKind kind, float recoil01, float reload01, bool reloading,
            float aimWeight = 0f, float heat = 0f, float kick = 0f, Vector3 muzzlePosition = default,
            Vector3 axis = default, bool hasAimSample = false)
        {
            Kind = kind;
            Recoil01 = recoil01;
            Reload01 = reload01;
            Reloading = reloading;
            AimWeight = aimWeight;
            Heat = heat;
            Kick = kick;
            MuzzlePosition = muzzlePosition;
            Axis = axis;
            HasAimSample = hasAimSample;
        }
    }
}
