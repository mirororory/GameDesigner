using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class ChargeImpactVerification
    {
        private const float Tolerance = .003f;

        public static void Run(PracticeGame game, Action<bool, string> check)
        {
            var hero = Object.FindObjectOfType<FighterArt>();
            SwordMove selected = game.SelectedMove;
            bool paused = game.Paused;
            bool monsters = game.MonstersEnabled;
            float previewCharge = game.SwordPreviewCharge01;
            var saved = new SlashSettings[5];
            for (int i = 0; i < saved.Length; i++) saved[i] = game.SettingsFor((SwordMove)i);
            game.EndPosePreview();
            game.SetMonstersEnabled(false);
            game.Paused = true;

            try
            {
                CheckHorizontal(game, hero.transform, check);
                CheckVertical(game, hero, check);
                CheckThrust(game, hero, check);
                CheckRangeLinkedStep(game, hero.transform, SwordMove.Thrust, check);
                CheckRangeLinkedStep(game, hero.transform, SwordMove.Vertical, check);
                CheckWave(game, check);
                CheckSpin(game, check);
                CheckSignedOverrides(game, hero.transform, check);
            }
            finally
            {
                game.EndPosePreview();
                game.SelectMove(SwordMove.Horizontal);
                game.SetSwordPreviewCharge(previewCharge);
                for (int i = 0; i < saved.Length; i++) game.SetMoveSettings((SwordMove)i, saved[i]);
                game.SelectMove(selected);
                game.SetMonstersEnabled(monsters);
                game.ResetTrial();
                game.Paused = paused;
            }
        }

        private static void CheckHorizontal(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            SlashSettings settings = SetDefaults(game, SwordMove.Horizontal);
            Prepare(game, 3f);
            game.CastForward();
            game.Simulate(settings.Windup, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth, "Uncharged horizontal slash misses outside its base sector");

            Prepare(game, 3f);
            Vector3 origin = hero.position;
            game.BeginCharge();
            game.Simulate(settings.ChargeSeconds * .25f, Vector3.zero);
            SwordFootprint quarter = game.PreviewFootprint;
            game.Simulate(settings.ChargeSeconds * .25f, Vector3.zero);
            SwordFootprint half = game.PreviewFootprint;
            SlashSettings edited = settings;
            edited.Radius = .5f;
            game.Settings = edited;
            game.Simulate(settings.ChargeSeconds * .50f, Vector3.zero);
            SwordFootprint full = game.PreviewFootprint;
            check(quarter.Reach > settings.Radius && half.Reach > quarter.Reach && full.Reach > half.Reach
                && quarter.Angle < half.Angle && half.Angle < full.Angle && Near(full.Reach, 2.7f),
                "Horizontal sector grows continuously while holding charge and keeps its start settings");
            game.ReleaseCharge(hero.forward);
            game.Simulate(settings.Windup - .001f, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth, "Charged horizontal slash preserves the hit boundary");
            game.Simulate(.001f, Vector3.zero);
            check(game.Health == 60 && Near(ForwardTravel(hero, origin), .5f) && Near(game.ActiveFootprint.Reach, full.Reach),
                "Fully charged horizontal slash steps forward and reaches beyond the uncharged sector");
            game.Settings = settings;
        }

        private static void CheckVertical(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            SlashSettings settings = SetDefaults(game, SwordMove.Vertical);
            Prepare(game, 2.62f);
            Vector3 origin = hero.transform.position;
            game.SetSwordPreviewCharge(1f);
            game.BeginPosePreview(settings.Windup);
            Vector3 impact = game.SwordGuideOrigin;
            game.BeginPosePreview(settings.Windup + .12f);
            check(hero.transform.position == origin && game.Health == PracticeGame.MaxHealth
                && Vector3.Distance(impact, game.SwordGuideOrigin) < Tolerance && Near(game.PreviewFootprint.Step, -1.35f),
                "Vertical preview models reverse travel but leaves the real actor, target and contact origin untouched");
            game.EndPosePreview();

            ChargeAndRelease(game, settings, hero.transform.forward);
            game.Simulate(settings.Windup, Vector3.zero);
            check(game.Health == 60 && Near(ForwardTravel(hero.transform, origin), 0f),
                "Charged vertical slash reaches the far target before any backward motion");
            game.Simulate(.12f, Vector3.zero);
            check(Near(ForwardTravel(hero.transform, origin), -1.35f)
                && Vector3.Distance(game.SwordGuideOrigin, impact) < Tolerance,
                "Vertical recoil moves backward but preserves the hit-time outline at the original position");
        }

        private static void CheckThrust(PracticeGame game, FighterArt art, Action<bool, string> check)
        {
            Transform hero = art.transform;
            SlashSettings settings = SetDefaults(game, SwordMove.Thrust);
            Prepare(game, 2.5f);
            Vector3 origin = hero.position;
            game.CastForward();
            game.Simulate(settings.Windup, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth && Near(ForwardTravel(hero, origin), 0f),
                "Uncharged thrust rests at its starting position and misses beyond the base range");

            Prepare(game, 2.5f);
            origin = hero.position;
            game.SetSwordPreviewCharge(1f);
            game.BeginPosePreview(settings.Windup);
            Vector3 previewTip = art.BladeTipPosition;
            check(Vector3.Distance(game.SwordGuideOrigin, origin) < Tolerance && Near(game.PreviewFootprint.Step, 2.7f),
                "Thrust preview anchors one capsule at startup while the authored step equals full-charge reach");
            check(game.TestSelectedMove() && Near(game.ActiveCharge01, 1f) && game.Health == PracticeGame.MaxHealth,
                "The sword timeline's live test starts with its independently selected charge fraction");
            game.Simulate(settings.Windup, Vector3.zero);
            check(game.Health == 60 && Near(ForwardTravel(hero, origin), 1.85f) && Vector3.Distance(previewTip, art.BladeTipPosition) < .025f,
                "Charged thrust lands and stops at the same body clearance shown in its preview");

            Prepare(game, 3.6f);
            origin = hero.position;
            ChargeAndRelease(game, settings, hero.forward);
            game.Simulate(settings.Windup, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth && Near(ForwardTravel(hero, origin), 2.7f),
                "A clear charged step travels the full effective reach without striking a second blade length from its endpoint");

            SlashSettings manual = settings;
            manual.UseDefaultFullChargeStep = false;
            manual.FullChargeStepDistance = 3.55f;
            game.Settings = manual;
            Prepare(game, 5.3f);
            origin = hero.position;
            ChargeAndRelease(game, manual, hero.forward);
            game.Simulate(manual.Windup, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth && Near(ForwardTravel(hero, origin), 3.55f)
                && Near(game.ActiveFootprint.Reach, 2.7f),
                "An independent thrust override lengthens only body travel, leaving its original blade range intact");
            game.Settings = settings;

            game.SetMonstersEnabled(true);
            try
            {
                game.ResetTrial();
                game.BeginCharge();
                game.Simulate(settings.ChargeSeconds, Vector3.zero);
                origin = hero.position;
                game.Encounter.Reset(origin);
                foreach (SlimeArt slime in Object.FindObjectsOfType<SlimeArt>())
                    slime.transform.position = origin + Vector3.forward * (slime.name == "Hopper slime" ? 1.30f : 2.65f);
                game.ReleaseCharge(Vector3.forward);
                game.Simulate(settings.Windup, Vector3.zero);
                SlimeAgent front = game.Encounter[0];
                SlimeAgent back = game.Encounter[1];
                float clearance = 1.30f - ForwardTravel(hero, origin);
                check(front.Health == front.MaxHealth - game.ActiveDamage && back.Health == back.MaxHealth
                    && Near(clearance, front.BodyRadius + SlimeMotion.FighterRadius),
                    "Charged thrust stops at the first live slime and cannot damage a second aligned slime behind it");
            }
            finally { game.SetMonstersEnabled(false); }
        }

        private static void CheckWave(PracticeGame game, Action<bool, string> check)
        {
            SlashSettings settings = SetDefaults(game, SwordMove.Wave);
            float distance = new Vector2(4.8f, .70f).magnitude;
            float angle = Mathf.Atan2(.70f, 4.8f) * Mathf.Rad2Deg;
            Prepare(game, distance, angle);
            game.CastForward();
            game.Simulate(1.8f, Vector3.zero);
            check(game.Health == PracticeGame.MaxHealth, "Uncharged wave expires before the farther off-axis target");

            Prepare(game, distance, angle);
            game.SetSwordPreviewCharge(1f);
            game.BeginPosePreview(settings.Windup + .55f);
            Vector3 previewPosition = Object.FindObjectOfType<WaveArt>().transform.position;
            SwordFootprint preview = game.PreviewFootprint;
            check(Near(preview.Reach, 5.2f) && Near(preview.HalfWidth, .78f) && game.Health == PracticeGame.MaxHealth,
                "Charged wave preview shows a wider, longer path without damaging the target");
            check(game.TestSelectedMove(), "Charged wave preview can launch its live test");
            game.Simulate(settings.Windup + .55f, Vector3.zero);
            Vector3 livePosition = Object.FindObjectOfType<WaveArt>().transform.position;
            check(game.Health == PracticeGame.MaxHealth && Vector3.Distance(previewPosition, livePosition) < Tolerance,
                "Preview and live charged waves sample the same projectile position before contact");
            game.Simulate(1.3f, Vector3.zero);
            check(game.Health == 60 && game.ActiveWaveCount == 0, "Charged wave crosses the expanded width and range exactly once");
        }

        private static void CheckSpin(PracticeGame game, Action<bool, string> check)
        {
            SlashSettings settings = SetDefaults(game, SwordMove.Spin);
            settings.SpinStaminaPerSecond = 100f;
            game.Settings = settings;
            Prepare(game, 2.5f, 90f);
            game.BeginCharge();
            game.Simulate(settings.ChargeSeconds * .4f, Vector3.zero);
            SwordFootprint partial = game.PreviewFootprint;
            game.Simulate(settings.ChargeSeconds * .6f, Vector3.zero);
            game.ReleaseCharge(Vector3.forward);
            game.Simulate(.23f, Vector3.zero);
            check(Near(partial.Reach, 2.28f) && Near(game.ActiveFootprint.Reach, 2.7f)
                && game.Health == PracticeGame.MaxHealth - PracticeGame.SpinRevolutionDamage(settings),
                "Charged spin grows while held and reaches beyond the base radius per blade pass");
            float landing = PracticeGame.SpinLandingSeconds(settings, game.SpinStartingStamina);
            game.Simulate(landing - game.Elapsed - .001f, Vector3.zero);
            int beforeLanding = game.Health;
            game.Simulate(.002f, Vector3.zero);
            check(game.Health == beforeLanding - PracticeGame.SpinSlamDamage(settings),
                "The final spin impact uses the same expanded radius at its landing boundary");
        }

        private static void CheckRangeLinkedStep(PracticeGame game, Transform hero, SwordMove move, Action<bool, string> check)
        {
            SlashSettings settings = SetDefaults(game, move);
            settings.LightStepDistance = .15f;
            game.Settings = settings;
            float signedFactor = move == SwordMove.Thrust ? 1f : -.5f;
            check(Near(SwordMoves.Footprint(move, settings, 0f).Step, .15f),
                $"{move} uses the separate light distance at zero charge in range-linked mode");

            foreach (float fraction in new[] { .04f, .5f })
            {
                Prepare(game, 6f);
                Vector3 start = hero.position;
                game.SetSwordPreviewCharge(fraction);
                game.BeginPosePreview(settings.Windup + .12f);
                float planned = game.PreviewFootprint.Step;
                float expected = settings.Radius * (1f + .35f * fraction) * signedFactor;
                bool matchesPreview = Near(planned, expected) && Vector3.Distance(start, hero.position) < Tolerance;
                bool started = game.TestSelectedMove();
                game.Simulate(settings.Windup + .12f, Vector3.zero);
                check(matchesPreview && started && Near(game.ActiveCharge01, fraction)
                    && Near(game.ActiveFootprint.Step, expected) && Near(ForwardTravel(hero, start), expected),
                    $"{move} at {fraction:P0} uses its current effective range in both preview and live travel");
            }

            Prepare(game, 6f);
            game.SetSwordPreviewCharge(.50f);
            game.BeginPosePreview(settings.Windup);
            settings.Radius = 3.2f;
            game.Settings = settings;
            SwordFootprint resampled = game.PreviewFootprint;
            check(Near(resampled.Reach, 3.76f) && Near(resampled.Step, 3.76f * signedFactor),
                $"{move} re-evaluates half-charge travel immediately after the blade range is edited");

            settings.UseDefaultFullChargeStep = false;
            settings.LightStepDistance = -.40f;
            settings.FullChargeStepDistance = 1.20f;
            game.Settings = settings;
            check(Near(SwordMoves.Footprint(move, settings, 0f).Step, -.40f)
                && Near(SwordMoves.Footprint(move, settings, .04f).Step, -.336f)
                && Near(game.PreviewFootprint.Step, .40f)
                && Near(SwordMoves.Footprint(move, settings, 1f).Step, 1.20f),
                $"{move} custom light and full endpoints still interpolate independently of reach");
            game.EndPosePreview();
        }

        private static void CheckSignedOverrides(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            SlashSettings follow = SlashSettings.Default;
            follow.Radius = 3f;
            check(Near(SwordMoves.Footprint(SwordMove.Thrust, follow, 1f).Step, 4.05f)
                && Near(SwordMoves.Footprint(SwordMove.Vertical, follow, 1f).Step, -2.025f),
                "Automatic full-charge displacement updates with the edited effective blade range");
            follow.UseDefaultFullChargeStep = false;
            check(SwordMoves.Footprint(SwordMove.Thrust, follow, 1f).Step == 0f,
                "An explicit zero override disables movement independently of the configured range");

            SlashSettings settings = SetDefaults(game, SwordMove.Horizontal);
            settings.LightStepDistance = -.80f;
            settings.FullChargeStepDistance = 1.6f;
            settings.UseDefaultFullChargeStep = false;
            game.Settings = settings;
            Prepare(game, 4f);
            Vector3 start = hero.position;
            game.CastForward();
            game.Simulate(settings.Windup, Vector3.zero);
            bool stillAtContact = Near(ForwardTravel(hero, start), 0f);
            game.Simulate(.12f, Vector3.zero);
            check(stillAtContact && Near(ForwardTravel(hero, start), -.8f),
                "A negative light override recoils only after contact, even on a horizontal slash");

            Prepare(game, 4f);
            start = hero.position;
            game.BeginCharge();
            game.Simulate(settings.ChargeSeconds * .5f, Vector3.zero);
            game.ReleaseCharge(hero.forward);
            game.Simulate(settings.Windup, Vector3.zero);
            check(Near(game.ActiveFootprint.Step, .40f) && Near(ForwardTravel(hero, start), .40f),
                "Half charge interpolates between independent signed light and full distances");

            Prepare(game, 4f);
            hero.position = new Vector3(PracticeGame.ArenaHalfWidth - .22f, 0f, 0f);
            CheckArenaWall(game, settings, hero, check);

            settings = SetDefaults(game, SwordMove.Wave);
            settings.LightStepDistance = .65f;
            settings.FullChargeStepDistance = -.75f;
            settings.UseDefaultFullChargeStep = false;
            game.Settings = settings;
            Prepare(game, 5f);
            start = hero.position;
            game.CastForward();
            game.Simulate(settings.Windup, Vector3.zero);
            check(Near(ForwardTravel(hero, start), .65f) && game.ActiveWaveCount == 1,
                "A positive wave override advances before the projectile launches");
            Prepare(game, 5f);
            start = hero.position;
            ChargeAndRelease(game, settings, hero.forward);
            game.Simulate(settings.Windup, Vector3.zero);
            bool releasedAtStart = game.ActiveWaveCount == 1 && Near(ForwardTravel(hero, start), 0f);
            game.Simulate(.12f, Vector3.zero);
            check(releasedAtStart && Near(ForwardTravel(hero, start), -.75f),
                "A negative wave override moves only after its projectile has launched");

            settings = SetDefaults(game, SwordMove.Spin);
            settings.UseDefaultFullChargeStep = false;
            settings.FullChargeStepDistance = -.80f;
            game.Settings = settings;
            Prepare(game, 5f);
            start = hero.position;
            game.BeginPosePreview(settings.ChargeSeconds + .22f);
            Vector3 preview = game.SwordGuideOrigin;
            game.EndPosePreview();
            ChargeAndRelease(game, settings, hero.forward);
            game.Simulate(.22f, Vector3.zero);
            check(game.SpinPhase == SpinStage.Rotating && Near(ForwardTravel(hero, start), -.8f)
                && Vector3.Distance(hero.position, preview) < Tolerance,
                "A signed spin override moves along its locked facing in the first rotation and matches the preview center");
        }

        private static void CheckArenaWall(PracticeGame game, SlashSettings settings, Transform hero, Action<bool, string> check)
        {
            ChargeAndRelease(game, settings, Vector3.right);
            game.Simulate(settings.Windup + .12f, Vector3.zero);
            check(Near(hero.position.x, PracticeGame.ArenaHalfWidth) && Near(hero.position.z, 0f),
                "A long forward override is swept into the arena boundary without crossing or sliding sideways");
        }

        private static SlashSettings SetDefaults(PracticeGame game, SwordMove move)
        {
            game.SelectMove(move);
            SlashSettings settings = SwordMoves.FromSharedSettings(move, SlashSettings.Default);
            settings.Radius = 2f;
            settings.WaveRange = 4f;
            settings.WaveSpeed = 4f;
            settings.Damage = 20;
            game.Settings = settings;
            return game.Settings;
        }

        private static void Prepare(PracticeGame game, float distance, float angle = 0f)
        {
            game.ResetTrial();
            game.SimulateAimed(.02f, Vector3.zero, Vector3.forward);
            game.PositionDummy(distance, angle);
        }

        private static void ChargeAndRelease(PracticeGame game, SlashSettings settings, Vector3 direction)
        {
            game.BeginCharge();
            game.Simulate(settings.ChargeSeconds, Vector3.zero);
            game.ReleaseCharge(direction);
        }

        private static float ForwardTravel(Transform hero, Vector3 start) => Vector3.Dot(hero.position - start, hero.forward);
        private static bool Near(float actual, float expected) => Mathf.Abs(actual - expected) < Tolerance;
    }
}
