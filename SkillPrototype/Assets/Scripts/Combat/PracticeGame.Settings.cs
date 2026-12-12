using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const string SettingsKey = "BladeLab.SlashSettings.v8";
        private const string BurstSettingsKey = "BladeLab.SlashSettings.v7";
        private const string HandlingSettingsKey = "BladeLab.SlashSettings.v6";
        private const string FirstGunSettingsKey = "BladeLab.SlashSettings.v5";
        private const string SpinSettingsKey = "BladeLab.SlashSettings.v4";
        private const string MoveMotorSettingsKey = "BladeLab.SlashSettings.v3";
        private const string PreviousSettingsKey = "BladeLab.SlashSettings.v2";
        private const string LegacySettingsKey = "BladeLab.SlashSettings.v1";
        private PracticeSettingsData moveSettings;
        private PracticeSettingsData defaultMoveSettings;
        private bool persistSettings;
        private string localTuningKey;

        public SlashSettings Settings
        {
            get => SettingsFor(SelectedMove);
            set => SetMoveSettings(SelectedMove, value);
        }

        public SlashSettings SettingsFor(SwordMove move)
        {
            return moveSettings.Get(move);
        }

        public void SetMoveSettings(SwordMove move, SlashSettings sample)
        {
            moveSettings.Set(move, sample);
            if (IsPosePreview && !IsRollPreview && move == SelectedMove)
                BeginPosePreview(PreviewTime);
        }

        public GunSettings GunSettingsFor(GunKind gun) => moveSettings.GetGun(gun);

        public void SetGunSettings(GunKind gun, GunSettings sample)
        {
            if (gun != GunKind.Pistol && gun != GunKind.MachineGun)
                return;

            moveSettings.SetGun(gun, sample);
            ClampGunAmmo(gun, GunSettingsFor(gun).MagazineSize);
            if (gun == SelectedGun)
            {
                if (IsPosePreview) RefreshGunPreview();
                else RefreshLiveGunPose();
            }
        }

        public void RestoreGunDefaults(GunKind gun)
        {
            SetGunSettings(gun, defaultMoveSettings.GetGun(gun));
        }

        internal void RestoreDashDefault() => DashRange = defaultMoveSettings.DashRange;

        private void InitializeSettings(SlashDefinition definition)
        {
            SlashSettings seed = definition != null ? definition.Settings : SlashSettings.Default;
            var library = Resources.Load<CombatLibrary>("CombatLibrary");
            defaultMoveSettings = library ? library.Read(seed) : PracticeSettingsData.FromShared(seed, false);
            persistSettings = Array.IndexOf(Environment.GetCommandLineArgs(), "-verifyBladeLab") < 0;
            string authored = JsonUtility.ToJson(defaultMoveSettings);
            localTuningKey = "BladeLab.Training." + Hash128.Compute(authored);
            moveSettings = persistSettings && PracticeSettingsData.TryRead(PlayerPrefs.GetString(localTuningKey), out var local)
                ? local : JsonUtility.FromJson<PracticeSettingsData>(authored);
        }

        internal static PracticeSettingsData ReadLocalTuning(SlashSettings seed, string authored, Func<string, string> read = null)
        {
            read ??= PlayerPrefs.GetString;
            string[] keys = { "BladeLab.Training." + Hash128.Compute(authored), SettingsKey, BurstSettingsKey,
                HandlingSettingsKey, FirstGunSettingsKey, SpinSettingsKey, MoveMotorSettingsKey, PreviousSettingsKey };
            foreach (string key in keys)
                if (PracticeSettingsData.TryRead(read(key), out var local)) return local;
            string legacy = read(LegacySettingsKey);
            if (string.IsNullOrEmpty(legacy)) return null;
            try
            {
                var old = JsonUtility.FromJson<SlashSettings>(legacy);
                return old.Damage > 0 || old.Windup > 0f || old.Radius > 0f ? DecodeSettings(null, legacy, seed) : null;
            }
            catch (ArgumentException) { return null; }
        }

        public string ExportSettingsJson()
        {
            return JsonUtility.ToJson(moveSettings);
        }

        public bool ImportSettingsJson(string json)
        {
            if (!PracticeSettingsData.TryRead(json, out PracticeSettingsData settings))
                return false;

            moveSettings = settings;
            ClampGunAmmo(GunKind.Pistol, settings.GetGun(GunKind.Pistol).MagazineSize);
            ClampGunAmmo(GunKind.MachineGun, settings.GetGun(GunKind.MachineGun).MagazineSize);
            if (SelectedGun != GunKind.None)
            {
                if (IsPosePreview) RefreshGunPreview();
                else RefreshLiveGunPose();
            }
            else if (IsPosePreview)
                RefreshPosePreview(PreviewTime);
            return true;
        }

        public void SaveSettings()
        {
            if (!persistSettings)
                return;

            PlayerPrefs.SetString(localTuningKey, ExportSettingsJson());
            PlayerPrefs.Save();
            AddEvent("已保存剑招、枪械与移动参数");
        }

        public void RestoreDefaults()
        {
            SetMoveSettings(SelectedMove, defaultMoveSettings.Get(SelectedMove));
            AddEvent($"已恢复{SwordMoves.Label(SelectedMove)}预设");
        }

        internal static PracticeSettingsData DecodeSettings(string currentJson, string legacyJson, SlashSettings defaults)
        {
            if (PracticeSettingsData.TryRead(currentJson, out PracticeSettingsData settings))
                return settings;

            if (!string.IsNullOrWhiteSpace(legacyJson))
            {
                try
                {
                    SlashSettings legacy = JsonUtility.FromJson<SlashSettings>(legacyJson);
                    if (legacy.Windup > 0f || legacy.Damage > 0 || legacy.Radius > 0f)
                    {
                        legacy.Windup = legacy.Windup > 0f ? Mathf.Clamp(legacy.Windup, .05f, 1.2f) : defaults.Windup;
                        legacy.Recovery = legacy.Recovery > 0f ? Mathf.Clamp(legacy.Recovery, .05f, 1.2f) : defaults.Recovery;
                        legacy.Radius = legacy.Radius > 0f ? Mathf.Clamp(legacy.Radius, .5f, 4f) : defaults.Radius;
                        legacy.Angle = legacy.Angle > 0f ? legacy.Angle : defaults.Angle;
                        legacy.Damage = legacy.Damage > 0 ? Mathf.Min(legacy.Damage, 100) : defaults.Damage;
                        return PracticeSettingsData.FromShared(legacy, true);
                    }
                }
                catch (ArgumentException)
                {
                    // Use the authored profiles if the old JSON cannot be read.
                }
            }
            return PracticeSettingsData.FromShared(defaults, false);
        }
    }

    [Serializable]
    internal sealed class PracticeSettingsData
    {
        internal const int FormatVersion = 9;
        private const int GunFormatVersion = 5;
        private const int SpinFormatVersion = 4;
        private static readonly SwordMove[] Moves =
            { SwordMove.Horizontal, SwordMove.Vertical, SwordMove.Thrust, SwordMove.Wave, SwordMove.Spin };

        public int Version;
        public float DashRange;
        public MovementSettings Motion;
        public SlashSettings Horizontal;
        public SlashSettings Vertical;
        public SlashSettings Thrust;
        public SlashSettings Wave;
        public SlashSettings Spin;
        public GunSettings Pistol;
        public GunSettings MachineGun;

        public SlashSettings Get(SwordMove move)
        {
            SlashSettings sample;
            switch (move)
            {
                case SwordMove.Vertical: sample = Vertical; break;
                case SwordMove.Thrust: sample = Thrust; break;
                case SwordMove.Wave: sample = Wave; break;
                case SwordMove.Spin: sample = Spin; break;
                default: sample = Horizontal; break;
            }
            sample.DashRange = DashRange;
            return sample;
        }

        public void Set(SwordMove move, SlashSettings sample)
        {
            sample = sample.Clamped();
            sample.StepDistance = 0f; // Only older JSON uses this field, before Set is called.
            // The old field is deserialized from v1, but v2 has one global dash range.
            sample.DashRange = 0f;
            if (move == SwordMove.Wave)
                sample.Radius = sample.WaveRange;
            if (move == SwordMove.Spin)
                sample.AllowMoveCancel = false;

            switch (move)
            {
                case SwordMove.Horizontal: Horizontal = sample; break;
                case SwordMove.Vertical: Vertical = sample; break;
                case SwordMove.Thrust: Thrust = sample; break;
                case SwordMove.Wave: Wave = sample; break;
                case SwordMove.Spin: Spin = sample; break;
            }
        }

        public GunSettings GetGun(GunKind gun)
        {
            return gun == GunKind.MachineGun ? MachineGun : Pistol;
        }

        public void SetGun(GunKind gun, GunSettings sample)
        {
            switch (gun)
            {
                case GunKind.Pistol: Pistol = sample.Clamped(gun); break;
                case GunKind.MachineGun: MachineGun = sample.Clamped(gun); break;
            }
        }

        public static PracticeSettingsData FromShared(SlashSettings basis, bool legacy)
        {
            basis = basis.Clamped();
            var result = new PracticeSettingsData { Version = FormatVersion, DashRange = basis.DashRange, Motion = MovementSettings.Default };
            bool restoreLegacyEnd = legacy || basis.CancelEnd == 0f || Mathf.Approximately(basis.CancelEnd, basis.Recovery);
            foreach (SwordMove move in Moves)
            {
                SlashSettings sample = SwordMoves.FromSharedSettings(move, basis);
                if (legacy) sample = SwordMoves.UpgradeLegacyStep(move, sample);
                if (restoreLegacyEnd)
                    sample.CancelEnd = sample.Recovery;
                result.Set(move, sample);
            }
            result.SetGun(GunKind.Pistol, GunSettings.Default(GunKind.Pistol));
            result.SetGun(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
            return result;
        }

        public static bool TryRead(string json, out PracticeSettingsData settings)
        {
            settings = null;
            if (string.IsNullOrWhiteSpace(json))
                return false;

            try
            {
                PracticeSettingsData data = JsonUtility.FromJson<PracticeSettingsData>(json);
                if (data == null || data.Version < 2 || data.Version > FormatVersion)
                    return false;

                foreach (SwordMove move in Moves)
                {
                    if (move == SwordMove.Spin && data.Version < SpinFormatVersion)
                    {
                        data.Set(move, SwordMoves.FromSharedSettings(move, SlashSettings.Default));
                        continue;
                    }
                    SlashSettings sample = data.Get(move);
                    if (!(sample.Windup > 0f && sample.Recovery > 0f && sample.Damage > 0))
                        return false;
                    if (data.Version == 2) sample = SwordMoves.WithDefaultMobility(move, sample);
                    if (data.Version < 8) sample = SwordMoves.UpgradeLegacyStep(move, sample);
                    data.Set(move, sample);
                }

                data.DashRange = SlashSettings.ClampFinite(data.DashRange, 1f, 6f, 3f);
                data.Motion = data.Version == 2 ? MovementSettings.Default : data.Motion.Clamped();
                foreach (GunKind kind in new[] { GunKind.Pistol, GunKind.MachineGun })
                {
                    GunSettings sample = data.Version < GunFormatVersion ? GunSettings.Default(kind) : data.GetGun(kind);
                    if (data.Version == 6)
                    {
                        bool machine = kind == GunKind.MachineGun;
                        GunSettings revised = GunSettings.Default(kind);
                        if (Mathf.Approximately(sample.HipRecoilYaw, machine ? 9f : 5f)) sample.HipRecoilYaw = revised.HipRecoilYaw;
                        if (Mathf.Approximately(sample.AimRecoilYaw, machine ? 5f : 2f)) sample.AimRecoilYaw = revised.AimRecoilYaw;
                        if (!machine && Mathf.Approximately(sample.HeatHalfLife, .150f)) sample.HeatHalfLife = revised.HeatHalfLife;
                    }
                    if (data.Version == GunFormatVersion) sample = sample.WithDefaultHandling(kind);
                    else if (data.Version == 6 || data.Version == 7) sample = sample.WithLegacyRecoilDistance(kind);
                    data.SetGun(kind, sample);
                }
                data.Version = FormatVersion;
                settings = data;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
