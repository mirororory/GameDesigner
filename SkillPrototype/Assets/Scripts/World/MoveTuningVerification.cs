using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class MoveTuningVerification
    {
        private static readonly SwordMove[] Moves =
        {
            SwordMove.Horizontal, SwordMove.Vertical, SwordMove.Thrust, SwordMove.Wave, SwordMove.Spin
        };

        internal static void UseDefaults(PracticeGame game)
        {
            var defaults = PracticeGame.DecodeSettings(null, null, SlashSettings.Default);
            foreach (SwordMove move in Moves)
                game.SetMoveSettings(move, defaults.Get(move));
            game.DashRange = defaults.DashRange;
            game.SelectMove(SwordMove.Horizontal);
        }

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            VerifyStorage(game, check);
            VerifyCancelWindow(game, check);
            VerifyPosePreview(game, check);
        }

        private static void VerifyStorage(PracticeGame game, Action<bool, string> check)
        {
            var defaults = PracticeGame.DecodeSettings(null, null, SlashSettings.Default);
            check(Mathf.Approximately(defaults.Get(SwordMove.Horizontal).Windup, .20f)
                && Mathf.Approximately(defaults.Get(SwordMove.Vertical).Windup, .29f)
                && Mathf.Approximately(defaults.Get(SwordMove.Thrust).Windup, .11f)
                && Mathf.Approximately(defaults.Get(SwordMove.Wave).Windup, .33f)
                && Mathf.Approximately(defaults.Get(SwordMove.Spin).Windup, .50f),
                "No saved settings opens all five independent profiles with their default startup or air duration");

            const string legacy = "{\"Damage\":24,\"Windup\":0.4,\"Recovery\":0.24,\"Radius\":2,"
                + "\"Angle\":100,\"DashRange\":4.25,\"WaveRange\":8,\"AllowMoveCancel\":true,\"CancelDelay\":0.09}";
            var migrated = PracticeGame.DecodeSettings(null, legacy, SlashSettings.Default);
            var horizontal = migrated.Get(SwordMove.Horizontal);
            var vertical = migrated.Get(SwordMove.Vertical);
            check(horizontal.Damage == 24 && Mathf.Approximately(horizontal.ChargeSeconds, 1f)
                && Mathf.Approximately(horizontal.FullChargeMultiplier, 2f), "Previous tuning files receive charge defaults");
            check(Mathf.Approximately(vertical.Windup, .58f) && vertical.Damage == 34
                && Mathf.Approximately(migrated.Get(SwordMove.Wave).WaveRange, 8f)
                && Mathf.Approximately(migrated.DashRange, 4.25f), "V1 migrates effective techniques and global dash range");
            foreach (SwordMove move in Moves)
            {
                var sample = migrated.Get(move);
                if (move == SwordMove.Spin)
                    CheckSettings(defaults.Get(move), sample, check, "V1 fills the missing fifth technique from its own defaults");
                else
                    check(sample.AllowMoveCancel && Mathf.Approximately(sample.CancelDelay, .09f)
                        && Mathf.Approximately(sample.CancelWindowEnd, sample.Recovery),
                        $"V1 retains {move} cancel start and uses recovery end when old data omits cancel end");
            }

            string backup = game.ExportSettingsJson();
            SwordMove lastMove = game.SelectedMove;
            try
            {
                var samples = new SlashSettings[Moves.Length];
                for (int i = 0; i < Moves.Length; i++)
                {
                    var sample = defaults.Get(Moves[i]);
                    sample.Windup = .25f + i * .05f;
                    sample.Recovery = .44f + i * .04f;
                    sample.Damage = 31 + i;
                    sample.Radius = 1.30f + i * .35f;
                    sample.Angle = 78f + 11f * i;
                    sample.PoseOffset = .015f * (i - 1);
                    sample.AllowMoveCancel = i % 2 != 0;
                    sample.CancelDelay = .06f + .02f * i;
                    sample.CancelEnd = .28f + .02f * i;
                    sample.ChargeSeconds = .60f + i * .18f;
                    sample.FullChargeMultiplier = 1.3f + i * .3f;
                    sample.WaveRange = 5f + i * .7f;
                    sample.WaveSpeed = 6f + i * 2f;
                    if (Moves[i] == SwordMove.Wave)
                        sample.Radius = sample.WaveRange;
                    if (Moves[i] == SwordMove.Spin)
                    {
                        sample.SpinStaminaPerSecond = 52f;
                        sample.SpinRevolutionSeconds = .83f;
                    }
                    samples[i] = sample;
                    game.SetMoveSettings(Moves[i], sample);
                }
                game.DashRange = 4.6f;

                string currentJson = game.ExportSettingsJson();
                var decoded = PracticeGame.DecodeSettings(currentJson, legacy, SlashSettings.Default);
                check(Mathf.Approximately(decoded.DashRange, 4.6f), "Current settings win over legacy global dash range");
                string versionThree = "{\"Version\":3,\"DashRange\":4.6,\"Motion\":" + JsonUtility.ToJson(game.MotionSettings)
                    + ",\"Horizontal\":" + JsonUtility.ToJson(samples[0])
                    + ",\"Vertical\":" + JsonUtility.ToJson(samples[1])
                    + ",\"Thrust\":" + JsonUtility.ToJson(samples[2])
                    + ",\"Wave\":" + JsonUtility.ToJson(samples[3]) + "}";
                var decodedV3 = PracticeGame.DecodeSettings(versionThree, legacy, SlashSettings.Default);
                for (int i = 0; i < Moves.Length - 1; i++)
                    CheckSettings(samples[i], decodedV3.Get(Moves[i]), check, $"V3 migration keeps customized {Moves[i]}");
                CheckSettings(defaults.Get(SwordMove.Spin), decodedV3.Get(SwordMove.Spin), check,
                    "V3 migration fills the missing fifth technique from its independent preset");
                UseDefaults(game);
                check(game.ImportSettingsJson(currentJson), "Current settings round-trip through the production JSON path");
                check(!game.ImportSettingsJson("{\"Version\":4}") && Mathf.Approximately(game.DashRange, 4.6f),
                    "Incomplete JSON does not replace the currently valid settings");
                for (int i = 0; i < Moves.Length; i++)
                {
                    SwordMove move = Moves[i];
                    game.SelectMove(move);
                    CheckSettings(samples[i], decoded.Get(move), check, $"Current storage retains independent {move} parameters");
                    CheckSettings(samples[i], game.Settings, check, $"Selecting {move} restores only its saved parameters");
                }
            }
            finally
            {
                game.ImportSettingsJson(backup);
                game.SelectMove(lastMove);
            }
        }

        private static void CheckSettings(SlashSettings expected, SlashSettings actual, Action<bool, string> check, string name)
        {
            check(Mathf.Approximately(expected.Windup, actual.Windup)
                && Mathf.Approximately(expected.Recovery, actual.Recovery)
                && Mathf.Approximately(expected.Radius, actual.Radius)
                && Mathf.Approximately(expected.Angle, actual.Angle)
                && Mathf.Approximately(expected.PoseOffset, actual.PoseOffset)
                && expected.AllowMoveCancel == actual.AllowMoveCancel
                && Mathf.Approximately(expected.CancelDelay, actual.CancelDelay)
                && Mathf.Approximately(expected.CancelEnd, actual.CancelEnd)
                && Mathf.Approximately(expected.ChargeSeconds, actual.ChargeSeconds)
                && Mathf.Approximately(expected.FullChargeMultiplier, actual.FullChargeMultiplier)
                && Mathf.Approximately(expected.WaveRange, actual.WaveRange)
                && Mathf.Approximately(expected.WaveSpeed, actual.WaveSpeed)
                && Mathf.Approximately(expected.SpinStaminaPerSecond, actual.SpinStaminaPerSecond)
                && Mathf.Approximately(expected.SpinRevolutionSeconds, actual.SpinRevolutionSeconds)
                && expected.Damage == actual.Damage, name);
        }

        private static void VerifyCancelWindow(PracticeGame game, Action<bool, string> check)
        {
            game.SetMonstersEnabled(false);
            game.Paused = true;
            UseDefaults(game);
            var sample = game.Settings;
            sample.Windup = .20f;
            sample.Recovery = .38f;
            sample.AllowMoveCancel = true;
            sample.CancelDelay = .10f;
            sample.CancelEnd = .22f;
            game.Settings = sample;
            game.ResetTrial();

            check(game.CastForward(), "Can start a tuned cancel-window cast");
            game.SelectMove(SwordMove.Thrust);
            var other = game.Settings;
            other.Windup = .67f;
            other.Recovery = .21f;
            game.Settings = other;
            check(game.ActiveMove == SwordMove.Horizontal && Mathf.Approximately(game.ActiveSettings.Windup, .20f)
                && Mathf.Approximately(game.ActiveSettings.Recovery, .38f), "Editing another move leaves the active cast snapshot intact");
            Vector3 forward = Object.FindObjectOfType<FighterArt>().transform.forward;
            game.Simulate(.299f, forward);
            check(game.IsCasting && game.Health == 70, "Movement before cancel start is rejected but damage is committed");
            game.Simulate(.001f, forward);
            check(!game.IsCasting && Mathf.Abs(game.Elapsed - .30f) < .0001f && game.Health == 70,
                "Movement at cancel start cancels recovery and preserves exactly one hit");

            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            game.CastForward();
            game.Simulate(.419f, Vector3.zero);
            game.Simulate(.025f, Vector3.right);
            check(!game.IsCasting && game.Elapsed < .42f, "Movement submitted inside the window is accepted across a long frame");

            game.ResetTrial();
            game.CastForward();
            game.Simulate(.42f, Vector3.zero);
            game.Simulate(.04f, Vector3.right);
            check(game.IsCasting && game.Health == 70, "Movement first pressed at cancel end cannot skip remaining recovery");
            game.Simulate(.20f, Vector3.zero);
            check(!game.IsCasting && game.Health == 70, "Recovery still finishes normally after the cancel window closes");
        }

        private static void VerifyPosePreview(PracticeGame game, Action<bool, string> check)
        {
            UseDefaults(game);
            game.SetMonstersEnabled(true);
            game.Paused = true;
            game.SelectMove(SwordMove.Wave);
            var sample = game.Settings;
            sample.Windup = .08f;
            sample.Recovery = .08f;
            sample.WaveRange = 10f;
            sample.WaveSpeed = 4f;
            game.Settings = sample;
            game.ResetTrial();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            var blade = hero.Find("Sword hand/Sword");
            game.TryCast(-hero.forward);
            game.Simulate(.205f, Vector3.zero);
            check(game.ActiveWaveCount == 1 && !game.IsCasting, "Preview test starts with an existing flying sword wave");
            var wave = Object.FindObjectOfType<WaveArt>().transform;
            game.SelectMove(SwordMove.Horizontal);
            game.CastForward();
            game.Simulate(.073f, Vector3.zero);
            Quaternion liveBlade = blade.rotation;
            float elapsed = game.Elapsed;
            Vector3 heroPosition = hero.position;
            Vector3 wavePosition = wave.position;
            int castCount = game.CastCount;
            int health = game.Health;
            int playerHealth = game.PlayerHealth;
            float stamina = game.Stamina;
            var hopper = game.Encounter[0];
            var spitter = game.Encounter[1];
            SlimePhase phase = hopper.Phase;
            float hopperProgress = hopper.PhaseProgress;
            float spitterProgress = spitter.PhaseProgress;
            Vector3 hopperPosition = hopper.Position;
            int orbs = game.Encounter.OrbCount;
            int hopperHealth = hopper.Health;
            int spitterHealth = spitter.Health;

            game.SelectMove(SwordMove.Wave);
            game.BeginPosePreview(-.25f);
            check(game.IsPosePreview && Mathf.Approximately(game.PreviewTime, 0f), "Scrub clamps before startup to zero");
            Quaternion start = blade.rotation;
            game.BeginPosePreview(sample.VisualContact);
            check(Mathf.Approximately(game.PreviewTime, sample.VisualContact)
                && Quaternion.Angle(start, blade.rotation) > 10f, "Scrub updates the selected skill pose");
            game.BeginPosePreview(0f);
            check(Quaternion.Angle(start, blade.rotation) < .05f, "Dragging backward reproduces the same start pose");
            float lastVisible = game.PosePreviewDuration(SwordMove.Wave, sample);
            game.BeginPosePreview(lastVisible - .003f);
            game.Step();
            check(Mathf.Approximately(game.PreviewTime, lastVisible), "Preview single-step clamps to the last visible wave frame");
            game.BeginPosePreview(lastVisible + 1f);
            game.Simulate(1.2f, Vector3.right, true);
            check(Mathf.Approximately(game.PreviewTime, lastVisible), "Scrub clamps after the wave flight and recovery finish");
            check(game.IsCasting && game.ActiveMove == SwordMove.Horizontal && game.CastCount == castCount
                && Mathf.Approximately(game.Elapsed, elapsed) && hero.position == heroPosition
                && Mathf.Approximately(game.Stamina, stamina), "Preview freezes the live cast and movement clock");
            check(game.Health == health && game.PlayerHealth == playerHealth && game.ActiveWaveCount == 1
                && wave.position == wavePosition && game.Encounter.OrbCount == orbs
                && hopper.Health == hopperHealth && spitter.Health == spitterHealth,
                "Scrubbing across contact neither deals damage nor launches or advances projectiles");
            check(hopper.Phase == phase && hopper.Position == hopperPosition
                && Mathf.Approximately(hopper.PhaseProgress, hopperProgress)
                && Mathf.Approximately(spitter.PhaseProgress, spitterProgress), "Enemy AI stays on the same simulated frame while scrubbing");

            game.EndPosePreview();
            check(!game.IsPosePreview && game.Paused && game.IsCasting && Mathf.Approximately(game.Elapsed, elapsed)
                && Quaternion.Angle(liveBlade, blade.rotation) < .05f, "Leaving preview restores the paused cast pose and elapsed time");
            game.Paused = false;
            game.BeginPosePreview(.04f);
            game.EndPosePreview();
            check(!game.Paused, "Leaving preview also restores live playback when it was running");

            game.SetMonstersEnabled(false);
            game.SelectMove(SwordMove.Thrust);
            sample = game.Settings;
            sample.Windup = .37f;
            sample.Recovery = .19f;
            sample.Radius = 3f;
            sample.Damage = 17;
            game.Settings = sample;
            game.ResetTrial();
            game.Paused = true;
            game.BeginPosePreview(sample.Duration);
            check(game.TestSelectedMove() && !game.IsPosePreview && !game.Paused && game.ActiveMove == SwordMove.Thrust
                && Mathf.Approximately(game.Elapsed, 0f) && Mathf.Approximately(game.ActiveSettings.Windup, .37f),
                "Test immediately exits preview and starts the selected tuned move from zero");
            game.Simulate(.369f, Vector3.zero);
            check(game.Health == 100, "The live test respects the edited startup without reapplying the old profile");
            game.Simulate(.002f, Vector3.zero);
            check(game.Health == 83 && game.IsCasting, "The real test applies edited damage at the new contact time");
            check(game.TestSelectedMove() && game.Health == 83 && game.CastCount == 2
                && Mathf.Approximately(game.Elapsed, 0f), "Test can restart during recovery without resetting target health");
            game.Paused = true;
            UseDefaults(game);
            game.ResetTrial();
        }

        internal static void PrepareScreenshot(PracticeGame game)
        {
            game.Paused = true;
            game.SetMonstersEnabled(false);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            var sample = game.Settings;
            sample.Windup = .29f;
            sample.Recovery = .45f;
            sample.PoseOffset = .09f;
            sample.AllowMoveCancel = true;
            sample.CancelDelay = .10f;
            sample.CancelEnd = .28f;
            game.Settings = sample;
            Object.FindObjectOfType<PracticeHud>().SetTuningOpen(true);
            game.BeginPosePreview(.24f);
        }

        internal static void FinishScreenshot(PracticeGame game)
        {
            Object.FindObjectOfType<PracticeHud>().SetTuningOpen(false);
            game.EndPosePreview();
            UseDefaults(game);
            game.ResetTrial();
        }
    }
}
