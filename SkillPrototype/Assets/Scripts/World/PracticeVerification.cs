using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BladeLab
{
    // Optional player acceptance test. Run BladeLab.exe -verifyBladeLab <output directory>.
    internal sealed class PracticeVerification : MonoBehaviour
    {
        private string output;
        private bool offscreenCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-verifyBladeLab");
            if (index < 0 || index + 1 >= args.Length) return;
            var review = new GameObject("Player verification").AddComponent<PracticeVerification>();
            review.output = Path.GetFullPath(args[index + 1]);
            review.offscreenCamera = Array.IndexOf(args, "-verifyOffscreenCamera") >= 0;
            // Test devices are queued by this verifier and must work on an inactive test desktop.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.runInBackground = true;
        }

        private IEnumerator Start()
        {
            // Player scripts can be running while the splash still covers the framebuffer.
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            yield return null;
            yield return null;
            var game = FindObjectOfType<PracticeGame>();
            string failure = null;
            try
            {
                if (game == null) throw new InvalidOperationException("Training scene did not initialize");
                game.Paused = true;
                game.SetMonstersEnabled(false);
                MoveTuningVerification.UseDefaults(game);
                game.ResetTrial();
                Directory.CreateDirectory(output);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            var frameCadence = MotorVerification.MeasureFrameCadence(game, Check);
            while (true)
            {
                bool more = false;
                try { more = frameCadence.MoveNext(); }
                catch (Exception exception) { failure = exception.ToString(); }
                if (failure != null) { Fail(failure); yield break; }
                if (!more) break;
                yield return frameCadence.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-walkFrames") >= 0)
            {
                var walkFrames = MotorVerification.RecordWalkCadence(game, frame => Capture($"Walk-{frame:D3}.png"));
                while (true)
                {
                    bool more = false;
                    try { more = walkFrames.MoveNext(); }
                    catch (Exception exception) { failure = exception.ToString(); }
                    if (failure != null) { Fail(failure); yield break; }
                    if (!more) break;
                    yield return walkFrames.Current;
                }
            }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Ready.png");
                Check(game.CastForward(), "Initial facing can cast");
                game.Simulate(.199f, Vector3.zero);
                Check(game.Health == 100 && game.IsCasting, "No damage before 200 ms");
                Check(!game.CastForward(), "No second cast during windup");
                game.Simulate(.002f, Vector3.zero);
                Check(game.Health == 70 && game.IsCasting, "Exactly 30 damage on contact");
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Contact.png");
                game.Simulate(.6f, Vector3.zero);
                Check(game.Health == 70 && !game.IsCasting, "Recovery ends without duplicate damage");
                game.ResetTrial();
                game.PositionDummy(2.4f, 0);
                game.CastForward();
                game.Simulate(.75f, Vector3.zero);
                Check(game.Health == 100 && !game.IsCasting, "Out-of-range target misses in long frame");
                game.ResetTrial();
                game.PositionDummy(1.5f, 65);
                game.CastForward();
                game.Simulate(.75f, Vector3.zero);
                Check(game.Health == 100, "Outside half angle misses");
                game.ResetTrial();
                game.PositionDummy(2f, 50f);
                game.CastForward();
                game.Simulate(.75f, Vector3.zero);
                Check(game.Health == 70 && !game.IsCasting, "Inclusive range/angle boundary hits in one long frame");
                game.ResetTrial();
                var sample = game.Settings;
                sample.Windup = .30f;
                sample.PoseOffset = .08f;
                game.Settings = sample;
                game.CastForward();
                game.Simulate(.21f, Vector3.zero);
                Check(game.Health == 100, "Changed windup delays contact");
                sample.Damage = 10;
                game.Settings = sample;
                var hero = FindObjectOfType<FighterArt>().transform;
                var blade = hero.Find("Sword hand/Sword");
                game.Simulate(.09f, Vector3.zero);
                Check(game.Health == 70 && Vector3.Dot(hero.forward, blade.forward) < .9f,
                    "Delayed blade is still winding up when damage lands");
                game.Simulate(.08f, Vector3.zero);
                Check(Vector3.Dot(hero.forward, blade.forward) > .99f,
                    "Blade crosses cast direction at independent visual contact");
                game.Simulate(.24f, Vector3.zero);
                Check(game.Health == 70 && !game.IsCasting, "Cast uses its start-time settings");
                game.ResetTrial();
                game.CastForward();
                game.Interrupt();
                game.Simulate(.8f, Vector3.zero);
                Check(!game.IsCasting && game.Health == 100, "Pre-contact interruption prevents damage");
                game.ResetTrial();
                sample.AllowMoveCancel = true;
                sample.CancelDelay = .03f;
                sample.CancelEnd = .23f;
                game.Settings = sample;
                game.CastForward();
                game.Simulate(.35f, Vector3.zero);
                game.Simulate(.02f, Vector3.right);
                Check(!game.IsCasting && game.Health == 90, "Recovery cancel preserves committed hit");
                game.ResetTrial();
                game.Paused = true;
                game.CastForward();
                game.Step();
                Check(Mathf.Abs(game.Elapsed - 1f / 60f) < .0001f, "Paused single-step advances 1/60 s");
                game.ResetTrial();
                game.Simulate(4f, Vector3.right);
                game.PositionDummy(4.6f, 0f);
                var target = FindObjectOfType<DummyArt>().transform;
                Check(target.position.x <= PracticeGame.ArenaHalfWidth + .01f && Mathf.Abs(Vector3.Distance(hero.position, target.position) - 4.6f) < .001f,
                    "Edge preset stays on the practice plane and keeps exact distance");
                game.ResetTrial();
                game.Settings = SlashSettings.Default;
                Check(game.TryJump() && game.IsAirborne, "Jump starts from the ground");
                game.Simulate(.12f, Vector3.right);
                Check(game.JumpHeight > .1f && game.CanDoubleJump, "The initial jump rises and opens the double-jump window");
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Jump.png");
                game.Simulate(2f, Vector3.zero);
                Check(!game.IsAirborne && Mathf.Abs(game.JumpHeight) < .0001f && game.TryJump(),
                    "Character lands exactly and can jump again");
                game.ResetTrial();
                Check(!game.IsAirborne && game.BeginCharge(), "Reset clears jump and weapon can start charging");
                game.Simulate(.5f, Vector3.zero);
                Check(game.IsCharging && Mathf.Abs(game.Charge01 - .5f) < .001f && !game.IsCasting && game.Health == 100,
                    "Half charge does no damage while held");
                var direction = FindObjectOfType<FighterArt>().transform.forward;
                Check(game.ReleaseCharge(direction), "Release starts a charged slash");
                game.Simulate(.19f, Vector3.zero);
                Check(game.Health == 100, "Charged release still respects windup");
                game.Simulate(.32f, Vector3.zero);
                Check(game.Health == 55, "Half charge deals 45 HP once");
                game.ResetTrial();
                game.BeginCharge();
                game.Simulate(2f, Vector3.zero);
                Check(game.IsCharging && Mathf.Abs(game.Charge01 - 1f) < .001f && game.Health == 100,
                    "Full charge caps and waits for release");
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Charged.png");
                var direction = FindObjectOfType<FighterArt>().transform.forward;
                game.ReleaseCharge(direction);
                game.Simulate(.51f, Vector3.zero);
                Check(game.Health == 40, "Full charge deals twice the base damage");
                game.BeginCharge();
                game.Simulate(.35f, Vector3.zero);
                game.Interrupt();
                Check(!game.IsCharging && !game.ReleaseCharge(direction), "Interrupted charge cannot fire on release");
                game.ResetTrial();
                var sample = game.Settings;
                sample.Damage = 100;
                game.Settings = sample;
                game.CastForward();
                game.Simulate(.20f, Vector3.zero);
                Check(game.Health == 0, "Lethal hit empties the dummy health bar");
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Empty.png");
                game.Simulate(.33f, Vector3.zero);
                Check(game.Health == 0, "Empty bar stays visible briefly");
                var dummy = FindObjectOfType<DummyArt>().transform;
                var position = dummy.position;
                var count = game.CastCount;
                game.Simulate(.03f, Vector3.zero);
                Check(game.Health == PracticeGame.MaxHealth && dummy.position == position && game.CastCount == count,
                    "Dummy refills in place without resetting the trial");
                game.CastForward();
                game.Simulate(.8f, Vector3.zero);
                Check(game.Health == PracticeGame.MaxHealth && game.CastCount == count + 1,
                    "A long frame resolves lethal hit and subsequent refill in chronological order");
                game.ResetTrial();
                var sample = game.Settings;
                sample.Windup = .05f;
                sample.Recovery = .05f;
                game.Settings = sample;
                game.CastForward();
                game.Simulate(.36f, Vector3.zero);
                sample.Damage = 30;
                game.Settings = sample;
                game.CastForward();
                game.Simulate(.12f, Vector3.zero);
                Check(game.Health == 70, "First contact after refill immediately damages the new health bar");
                game.ResetTrial();
                sample.Damage = 24;
                sample.ChargeSeconds = .5f;
                sample.FullChargeMultiplier = 3f;
                game.Settings = sample;
                game.BeginCharge();
                game.Simulate(.25f, Vector3.zero);
                Check(Mathf.Approximately(game.Charge01, .5f), "Charge time follows the tuning setting");
                game.ReleaseCharge(FindObjectOfType<FighterArt>().transform.forward);
                game.Simulate(.51f, Vector3.zero);
                Check(game.Health == 52, "Charged damage follows the custom multiplier");
                VerifyMobility(game);
                VerifyMelee(game);
                PrepareWave(game);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Wave.png");
                VerifyWave(game);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("LongRange.png");
                var marker = game.PracticeCamera.WorldToViewportPoint(game.DummyHealthAnchor);
                Check(marker.z > 0f && marker.x > .25f && marker.x < .72f && marker.y > .05f && marker.y < .95f,
                    "Distant target and overhead HP bar remain inside the playable camera area");
                VerifyEncounterIntegration(game);
                SlimeVerification.Run(game, Check);
                RollVerification.Run(game, Check);
                ControlsVerification.Run(game, FindObjectOfType<FighterArt>().transform, Check);
                MoveTuningVerification.Run(game, Check);
                MotorVerification.Run(game, Check);
                SpinVerification.Run(game, Check);
                GunVerification.Run(game, Check);
                MovingGunVerification.Run(game, Check);
                GunFootworkVerification.Run(game, Check);
                SlimeImpactVerification.Run(game, Check);
                ChargeImpactVerification.Run(game, Check);
                WaveSweepVerification.Run(game, Check);
                CombatAudioVerification.Run(game, Check);
                MoveTuningVerification.PrepareScreenshot(game);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Tuning.png");
                game.SelectMove(SwordMove.Spin);
                game.BeginPosePreview(game.Settings.ChargeSeconds + PracticeGame.SpinRotationSeconds(game.Settings)
                    + PracticeGame.SpinRiseSeconds(game.Settings) * .8f);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("SpinTuning.png");
                MoveTuningVerification.FinishScreenshot(game);
                var hud = FindObjectOfType<PracticeHud>();
                hud.OpenMovementTuning();
                game.SimulateAimed(.34f, Vector3.right, Vector3.forward, true);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            yield return new WaitForEndOfFrame();
            try
            {
                Capture("Movement.png");
                FindObjectOfType<PracticeHud>().SetTuningOpen(false);
            }
            catch (Exception exception) { failure = exception.ToString(); }
            if (failure != null) { Fail(failure); yield break; }
            var frames = ReviewMotion(game);
            while (true)
            {
                bool more = false;
                try { more = frames.MoveNext(); }
                catch (Exception exception) { failure = exception.ToString(); }
                if (failure != null) { Fail(failure); yield break; }
                if (!more) break;
                yield return frames.Current;
            }
            Debug.Log("BLADE LAB PLAYER CHECKS PASSED");
            Application.Quit(0);
        }

        private static void VerifyEncounterIntegration(PracticeGame game)
        {
            MoveTuningVerification.UseDefaults(game);
            game.SetMonstersEnabled(true);
            game.ResetTrial();
            var hero = FindObjectOfType<FighterArt>().transform;
            var hopper = game.Encounter[0];
            var spitter = game.Encounter[1];
            var sample = game.Settings;
            sample.Radius = 4f;
            game.Settings = sample;
            Check(game.TryCast(hopper.Position - hero.position), "Can aim a normal sword attack at a live slime");
            game.Simulate(game.ActiveSettings.Windup + .01f, Vector3.zero);
            Check(hopper.Health == hopper.MaxHealth - game.ActiveDamage && spitter.Health == spitter.MaxHealth,
                "Melee hits the intended live slime and spares the other");
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            game.TryCast(spitter.Position - hero.position);
            game.Simulate(game.ActiveSettings.Windup, Vector3.zero);
            Check(game.ActiveWaveCount == 1 && spitter.Health == spitter.MaxHealth, "Slime takes no damage on distant wave launch");
            game.Simulate(.8f, Vector3.zero);
            Check(spitter.Health == spitter.MaxHealth - game.ActiveDamage, "One passing sword wave hits the moving spitter once");
            game.ResetTrial();
            game.BeginCharge();
            int steps = 0;
            while (game.PlayerHealth == PracticeGame.MaxHealth && steps++ < 400) game.Step();
            Check(game.PlayerHealth == 82 && game.HurtFraction > .9f && game.IsStunned && !game.IsCharging,
                "The first real ram deals 18 HP, interrupts charge and begins a directional hurt pose");
            game.Simulate(.30f, Vector3.zero);
            Check(game.HurtFraction < .001f && !game.IsStunned, "Hurt pose and player hitstun release on the simulation clock");
            steps = 0;
            while (game.PlayerHealth > 0 && steps++ < 2400) game.Step();
            Check(game.PlayerHealth == 0 && !game.CastForward() && !game.TryJump(), "At zero HP attacks and jumps stop");
            game.Simulate(1.30f, Vector3.zero);
            Check(game.PlayerHealth == 100 && hopper.Health == hopper.MaxHealth && game.Encounter.OrbCount == 0,
                "Defeat restarts the encounter with fresh HP and clears hostile shots");
            game.SetMonstersEnabled(false);
            game.Simulate(4f, Vector3.zero);
            Check(game.PlayerHealth == 100 && !game.Encounter.Enabled, "Dummy-only practice is safe");
        }

        private IEnumerator ReviewMotion(PracticeGame game)
        {
            bool record = Array.IndexOf(Environment.GetCommandLineArgs(), "-motionFrames") >= 0;
            var hero = FindObjectOfType<FighterArt>().transform;
            var hud = FindObjectOfType<PracticeHud>();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tuningRefresh") >= 0)
            {
                var refresh = ReviewTuningRefresh(game, hud, hero);
                while (refresh.MoveNext()) yield return refresh.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-controlGuide") >= 0)
            {
                game.SetMonstersEnabled(true);
                game.SetControlsOpen(true);
                yield return new WaitForEndOfFrame();
                Capture("Controls.png");
                game.SetControlsOpen(false);
                game.SetMonstersEnabled(false);
            }
            MoveTuningVerification.UseDefaults(game);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rollTimelinePanel") >= 0)
            {
                game.SetMonstersEnabled(true);
                game.MotionSettings = MovementSettings.Default;
                game.Simulate(.55f, Vector3.zero);
                hud.OpenRollTuning();
                game.BeginRollPreview(.20f);
                yield return new WaitForEndOfFrame();
                Check(game.IsRollPreview && game.MonstersEnabled, "The roll timeline is visible in the live slime range");
                Capture("RollTimeline.png");
                hud.SetTuningOpen(false);
                game.SetMonstersEnabled(false);
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-rollFrames") >= 0)
            {
                var take = RecordGroundRolls(game, hero, hud);
                while (take.MoveNext()) yield return take.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-airFlipFrames") >= 0)
            {
                var take = RecordAirFlip(game, hero, hud);
                while (take.MoveNext()) yield return take.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-jumpPanel") >= 0)
            {
                game.MotionSettings = MovementSettings.Default;
                game.ResetTrial();
                hud.OpenMovementTuning(true);
                game.Paused = false;
                game.PressJump(Vector3.zero);
                game.Simulate(game.MotionSettings.JumpChargeSeconds, Vector3.zero);
                yield return new WaitForEndOfFrame();
                Check(game.JumpHoldActive && !game.IsAirborne && game.JumpCharge01 >= .999f,
                    "The ground charge can be held at full height while the live jump panel is open");
                Capture("JumpControls.png");
                hud.SetTuningOpen(false);
                game.ResetTrial();
                game.Paused = true;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-travelPanels") >= 0)
            {
                string settings = game.ExportSettingsJson();
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Thrust);
                game.ResetTrial();
                hud.OpenTravelTuning();
                game.SetSwordPreviewCharge(1f);
                game.BeginPosePreview(game.Settings.Windup);
                yield return new WaitForEndOfFrame();
                var fighterArt = hero.GetComponent<FighterArt>();
                Vector3 previewCenter = game.PracticeCamera.WorldToViewportPoint(
                    fighterArt.PreviewFeet + hero.forward * .38f + Vector3.up * .95f);
                Check(Mathf.Abs(previewCenter.x - .5f) < .01f && Mathf.Abs(previewCenter.y - .5f) < .01f,
                    "Camera frames the visible thrust pose after forward travel on the timeline");
                Capture("SwordTravel.png");
                game.EndPosePreview();
                game.SetSwordPreviewCharge(0f);
                game.SelectGun(GunKind.MachineGun);
                game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
                hud.OpenTravelTuning();
                yield return new WaitForEndOfFrame();
                Capture("GunStability.png");
                hud.SetTuningOpen(false);
                game.ImportSettingsJson(settings);
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-waveSweepFrames") >= 0)
            {
                var sequence = WaveSweepVerification.Record(game, Capture, Path.Combine(output, "WaveSweep"));
                while (sequence.MoveNext()) yield return sequence.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-impactFrames") >= 0)
            {
                var impactFrames = ImpactReview.Record(game, Capture, Path.Combine(output, "Impact"));
                while (impactFrames.MoveNext()) yield return impactFrames.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-movingGunFrames") >= 0)
            {
                Directory.CreateDirectory(Path.Combine(output, "MovingGuns"));
                var frames = MovingGunVerification.Record(game, Capture, Path.Combine(output, "MovingGuns", "takes.csv"));
                while (frames.MoveNext()) yield return frames.Current;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gunFrames") >= 0)
            {
                Directory.CreateDirectory(Path.Combine(output, "Guns"));
                var gunFrames = GunVerification.Record(game, Capture);
                while (gunFrames.MoveNext()) yield return gunFrames.Current;
            }
            if (record)
            {
                Directory.CreateDirectory(Path.Combine(output, "Motion"));
                game.SetMonstersEnabled(false);
                game.ShowSector = false;
                hud.enabled = false;
                var target = FindObjectOfType<DummyArt>().transform;
                using (var samples = new StreamWriter(Path.Combine(output, "Motion", "SpinTake.csv")))
                {
                    samples.WriteLine("frame,phase,chargePercent,stamina,targetHP");
                    var spin = SpinVerification.Record(game, (frame, label) =>
                    {
                        Capture($"Motion/{label}-{frame:D3}.png");
                        if (label == "SpinTake")
                            samples.WriteLine($"{frame},{game.SpinPhase},{Mathf.RoundToInt(game.Charge01 * 100f)},{Mathf.RoundToInt(game.Stamina)},{game.Health}");
                    });
                    while (spin.MoveNext())
                        yield return spin.Current;
                }
                MoveTuningVerification.UseDefaults(game);
                IEnumerator motor = MotorVerification.Record(game, hero, target, f => Capture($"Motion/Motor-{f:D3}.png"));
                while (motor.MoveNext())
                    yield return motor.Current;
                game.ShowSector = false;
                foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
                {
                    if (move == SwordMove.Spin) continue; // The channel and landing have their own full-length take.
                    game.SelectMove(move);
                    game.ResetTrial();
                    game.PracticeCamera.orthographicSize = 4.65f;
                    // Leave empty space around the sword so the full silhouette can be compared.
                    game.PositionDummy(4.5f, 65f);
                    game.TryCast(new Vector3(.91f, 0f, -.42f));
                    for (int f = 0; f < 32; f++)
                    {
                        yield return new WaitForEndOfFrame();
                        CaptureHeroFrame(game.PracticeCamera, hero, $"{move}-{f:D2}.png");
                        game.Simulate(1f / 32f, Vector3.zero);
                    }
                }
                hud.enabled = true;
            }
            game.SetMonstersEnabled(true);
            game.ShowSector = true;
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            bool showedOrb = false;
            for (int f = 0; f < 65; f++)
            {
                yield return new WaitForEndOfFrame();
                if (record) Capture($"Motion/Fight-{f:D2}.png");
                if (f == 17) Capture("Encounter.png");
                if (!showedOrb && game.Encounter.OrbCount > 0 && game.Encounter[1].PhaseProgress > .19f)
                {
                    Capture("Spit.png");
                    showedOrb = true;
                }
                if (f == 34) game.TryCast(game.Encounter[0].Position - hero.position);
                game.Simulate(1f / 15f, Vector3.zero);
            }
            Check(showedOrb, "Rendered a live projectile between the spitter and the player");
            if (record)
            {
                game.ResetTrial();
                bool jumped = false;
                bool countered = false;
                bool fired = false;
                bool dashed = false;
                bool clearedRam = false;
                for (int f = 0; f < 65; f++)
                {
                    var ram = game.Encounter[0];
                    var ranged = game.Encounter[1];
                    if (!jumped && ram.Phase == SlimePhase.Telegraph && ram.PhaseProgress >= .85f)
                        jumped = game.TryJump();
                    if (!countered && ram.Phase == SlimePhase.Recover)
                    {
                        clearedRam = game.PlayerHealth == PracticeGame.MaxHealth;
                        game.SelectMove(SwordMove.Vertical);
                        countered = game.TryCast(ram.Position - hero.position);
                    }
                    if (!fired && game.Encounter.OrbCount > 0 && !game.IsCasting)
                    {
                        game.Paused = false;
                        dashed = game.TryDashTo(hero.position + Vector3.right * 2.5f);
                        game.Paused = true;
                        game.SelectMove(SwordMove.Wave);
                        fired = game.TryCast(ranged.Position - hero.position);
                    }
                    yield return new WaitForEndOfFrame();
                    Capture($"Motion/Dodge-{f:D2}.png");
                    game.Simulate(1f / 15f, f >= 29 && f <= 38 ? Vector3.right : Vector3.zero);
                }
                Check(jumped && clearedRam && countered && dashed && fired && game.Encounter[1].Health < game.Encounter[1].MaxHealth,
                    "Recorded an unharmed jump over the ram, recovery counter, lateral blink and landed sword wave");
            }
        }

        private IEnumerator ReviewTuningRefresh(PracticeGame game, PracticeHud hud, Transform hero)
        {
            MoveTuningVerification.UseDefaults(game);
            game.SetMonstersEnabled(true);
            game.SelectMove(SwordMove.Horizontal);
            hud.SetTuningOpen(false);
            game.SetMouseSwordControls(false, false);
            yield return new WaitForEndOfFrame();
            Capture("CombatKeyboard.png");
            game.SetMouseSwordControls(true, false);
            yield return new WaitForEndOfFrame();
            Capture("CombatMouse.png");
            game.SetMouseSwordControls(false, false);
            hud.OpenSwordTuning();
            yield return new WaitForEndOfFrame();
            Capture("SwordRefresh.png");
            game.SelectGun(GunKind.Pistol);
            hud.OpenGunParameters();
            yield return new WaitForEndOfFrame();
            Capture("GunParametersRefresh.png");
            game.SelectGun(GunKind.MachineGun);
            hud.OpenTravelTuning();
            yield return new WaitForEndOfFrame();
            Capture("GunRefresh.png");
            hud.OpenGunTimeline();
            var options = game.GunPreviewOptions;
            options.Gait = GunPreviewGait.SideWalk;
            options.Mode = GunPreviewMode.Burst;
            options.Aim = true;
            options.StartAmmo = 6;
            game.ConfigureGunPreview(options);
            game.BeginPosePreview(game.GunPreviewShotTimes[game.GunPreviewShotTimes.Count - 1]);
            yield return new WaitForEndOfFrame();
            Capture("GunTimelineRefresh.png");

            hud.OpenMovementTuning();
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                game.Paused = false;
                Vector3 origin = hero.position;
                var sequence = new[]
                {
                    GamepadButton.RightStick, GamepadButton.DpadDown, GamepadButton.South,
                    GamepadButton.DpadDown, GamepadButton.South, GamepadButton.DpadRight
                };
                foreach (var control in sequence)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.right }.WithButton(control));
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                Check(game.IsRollPreview && Mathf.Abs(game.PreviewTime - PracticeGame.StepSeconds) < .0001f
                    && hero.position == origin && !game.IsAirborne && !game.IsRolling && game.SelectedGun == GunKind.MachineGun,
                    "In the actual Windows HUD R3, D-pad and confirm reach the roll timeline, step a frame and gate gameplay while keeping the gun");
                Capture("RollPadFocus.png");
                InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.DpadRight));
                yield return new WaitForSecondsRealtime(.58f);
                Check(game.IsRollPreview && game.PreviewTime >= 4f * PracticeGame.StepSeconds - .0001f,
                    "Holding a gamepad direction repeats timeline steps without leaking weapon or movement input");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                for (int i = 0; i < 2; i++)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.East));
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                Check(!game.IsPosePreview && !game.IsRolling && game.SelectedGun == GunKind.MachineGun,
                    "Gamepad Back leaves editing and preview without starting a live roll");
                hud.SetTuningOpen(false);
                yield return new WaitForEndOfFrame();
                Capture("CombatGamepad.png");
            }
            finally
            {
                if (pad.added) InputSystem.RemoveDevice(pad);
                hud.SetTuningOpen(false);
                game.SelectMove(SwordMove.Horizontal);
                game.SetMonstersEnabled(false);
                game.Paused = true;
            }
        }

        private void CaptureHeroFrame(Camera camera, Transform hero, string name)
        {
            Vector3 center = camera.WorldToScreenPoint(hero.position + Vector3.up * .95f + hero.forward * .35f);
            int w = Mathf.Min(Screen.width, Mathf.RoundToInt(Screen.height * .47f));
            int h = Mathf.Min(Screen.height, Mathf.RoundToInt(Screen.height * .36f));
            int x = Mathf.Clamp(Mathf.RoundToInt(center.x) - w / 2, 0, Screen.width - w);
            int y = Mathf.Clamp(Mathf.RoundToInt(center.y) - h / 2, 0, Screen.height - h);
            var image = new Texture2D(w, h, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(x, y, w, h), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, "Motion", name), image.EncodeToPNG());
            Destroy(image);
        }

        private IEnumerator RecordAirFlip(PracticeGame game, Transform hero, PracticeHud hud)
        {
            var scene = FindObjectOfType<PracticeScene>();
            Camera camera = game.PracticeCamera;
            Vector3 cameraPosition = camera.transform.position;
            float size = camera.orthographicSize;
            bool sectors = game.ShowSector;
            game.SetMonstersEnabled(false);
            game.SelectMove(SwordMove.Horizontal);
            game.MotionSettings = MovementSettings.Default;
            game.ResetTrial();
            game.PositionDummy(10f, 0f);
            game.ShowSector = false;
            game.SendMessage("UpdateSector");
            game.enabled = scene.enabled = hud.enabled = false;
            Directory.CreateDirectory(Path.Combine(output, "AirFlip"));
            try
            {
                Vector3 heading = new Vector3(.90f, 0f, .44f).normalized;
                Vector3 focus = hero.position + heading * .85f + Vector3.up * .98f;
                camera.transform.position = focus - camera.transform.forward * 13f;
                camera.orthographicSize = 2.25f;
                for (int frame = 0; frame < 81; frame++)
                {
                    Vector3 movement = frame < 43 ? heading * .57f : Vector3.zero;
                    if (frame == 5) game.PressJump(movement);
                    if (frame == 8) game.ReleaseJump(movement);
                    if (frame == 28) game.PressJump(movement);
                    if (frame == 31) game.ReleaseJump(movement);
                    game.SimulateAimed(1f / 60f, movement, heading);
                    if (frame == 28)
                        Check(game.IsAirborne && !game.CanDoubleJump && game.VerticalVelocity > 0f,
                            "The recorded keyboard sequence starts the second aerial launch");
                    yield return new WaitForEndOfFrame();
                    Capture($"AirFlip/{frame:D3}.png");
                }
            }
            finally
            {
                game.enabled = scene.enabled = hud.enabled = true;
                camera.transform.position = cameraPosition;
                camera.orthographicSize = size;
                game.ShowSector = sectors;
                game.ResetTrial();
            }
        }

        private IEnumerator RecordGroundRolls(PracticeGame game, Transform hero, PracticeHud hud)
        {
            var scene = FindObjectOfType<PracticeScene>();
            Camera camera = game.PracticeCamera;
            Vector3 cameraPosition = camera.transform.position;
            float size = camera.orthographicSize;
            bool sectors = game.ShowSector;
            string settings = game.ExportSettingsJson();
            Directory.CreateDirectory(Path.Combine(output, "Roll"));
            game.enabled = scene.enabled = false;
            game.MotionSettings = MovementSettings.Default;
            try
            {
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Horizontal);
                game.Paused = false;
                game.ResetTrial();
                game.PositionDummy(10f, 0f);
                game.ShowSector = false;
                game.SendMessage("UpdateSector");
                hud.OpenRollTuning();
                game.TryRoll(Vector3.left);
                game.Simulate(.20f, Vector3.zero);
                yield return new WaitForEndOfFrame();
                Capture("RollPanel.png");
                hud.SetTuningOpen(false);
                hud.enabled = false;

                using var log = new StreamWriter(Path.Combine(output, "Roll", "frames.csv"));
                log.WriteLine("enemy,frame,rolling,protected,avoided,health");
                for (int enemy = 0; enemy < 2; enemy++)
                {
                    int contact = RollVerification.FindContact(game, enemy);
                    RollVerification.SetupEnemy(game, enemy);
                    for (int i = 0; i < contact - 66; i++) game.Simulate(RollVerification.Step, Vector3.zero);
                    Vector3 direction = -game.Encounter[enemy].AttackForward;
                    Vector3 focus = hero.position + direction * 1.65f + Vector3.up * .54f;
                    camera.transform.position = focus - camera.transform.forward * 13f;
                    camera.orthographicSize = 2.6f;
                    for (int frame = 0; frame < 62; frame++)
                    {
                        if (frame == 18) Check(game.TryRoll(direction), "The recorded defender rolls into the locked attack path");
                        game.Simulate(1f / 60f, Vector3.zero);
                        log.WriteLine($"{enemy},{frame},{(game.IsRolling ? 1 : 0)},{(game.RollInvulnerable ? 1 : 0)},{game.RollAvoidedHits},{game.PlayerHealth}");
                        yield return new WaitForEndOfFrame();
                        Capture($"Roll/{enemy}-{frame:D3}.png");
                    }
                    Check(game.PlayerHealth == 100 && game.RollAvoidedHits == 1,
                        $"The recorded full-distance roll dodges a real {game.Encounter[enemy].Kind} attack on the moving path");
                }
            }
            finally
            {
                game.enabled = scene.enabled = hud.enabled = true;
                camera.transform.position = cameraPosition;
                camera.orthographicSize = size;
                game.ShowSector = sectors;
                game.ImportSettingsJson(settings);
                game.SetMonstersEnabled(false);
                game.ResetTrial();
                game.Paused = true;
            }
        }

        private static void VerifyMobility(PracticeGame game)
        {
            MoveTuningVerification.UseDefaults(game);
            game.ResetTrial();
            game.Paused = false;
            var hero = FindObjectOfType<FighterArt>().transform;
            Vector3 home = hero.position;
            game.Simulate(.4f, Vector3.left);
            float walk = Vector3.Distance(home, hero.position);
            game.ResetTrial();
            game.Simulate(.4f, Vector3.left, true);
            Check(game.IsSprinting && Vector3.Distance(home, hero.position) > 1.55f * walk &&
                Mathf.Abs(game.WorldVelocity.magnitude - game.MotionSettings.SprintSpeed) < .06f &&
                Mathf.Abs(game.Stamina - 90.4f) < .12f, "Accelerating sprint travels farther and spends stamina while running");
            float remainingStamina = game.Stamina;
            game.Simulate(.4f, Vector3.zero, true);
            Check(!game.IsSprinting && Mathf.Abs(game.Stamina - remainingStamina) < .05f, "Standing still does not consume stamina");
            game.Simulate(1.5f, Vector3.zero);
            Check(Mathf.Approximately(game.Stamina, 100f), "Rest regenerates stamina up to its cap");
            game.ResetTrial();
            game.DashRange = 2.5f;
            Check(game.TryDashTo(home + Vector3.left * 20f) && Mathf.Abs(game.LastDashDistance - 2.5f) < .001f
                && Mathf.Abs(game.Stamina - 75f) < .001f, "Dash clips to edited max range and costs 25 stamina");
            Vector3 close = hero.position + Vector3.right * .4f;
            Check(game.TryDashTo(close) && Vector3.Distance(hero.position, close) < .001f
                && Mathf.Abs(game.BestDashDistance - 2.5f) < .001f, "Near cursor stops precisely and preserves best distance");
            game.TryDashTo(hero.position + Vector3.right * .5f);
            game.TryDashTo(hero.position + Vector3.left * .5f);
            Check(!game.TryDashTo(home) && Mathf.Approximately(game.Stamina, 0f), "Dash is rejected when stamina is empty");
            game.Simulate(1.1f, Vector3.left, true);
            Check(!game.IsSprinting && game.Stamina > 9.75f && game.Stamina < 10.25f,
                "Exhausted sprint falls back to walking while stamina regenerates");
            game.Simulate(.1f, Vector3.zero);
            game.Simulate(.10f, Vector3.right, true);
            Check(game.IsSprinting, "Releasing Shift allows running again after exhaustion");
            game.ResetTrial();
            var dummy = FindObjectOfType<DummyArt>().transform;
            Vector3 toward = (dummy.position - home).normalized;
            game.TryDashTo(home + toward * 8f);
            Check(Mathf.Abs(Vector3.Distance(hero.position, dummy.position) - .65f) < .001f,
                "Dash stops at dummy clearance even when aimed behind it");
            game.ResetTrial();
            game.Simulate(10f, Vector3.left);
            Check(!game.TryDashTo(hero.position + Vector3.left * 3f) && Mathf.Approximately(game.Stamina, 100f),
                "Dash against arena edge does not consume stamina");
            game.ResetTrial();
            game.Paused = true;
            Check(!game.TryDashTo(home + Vector3.right) && hero.position == home, "Pausing prevents an instant displacement");
        }

        private static void VerifyMelee(PracticeGame game)
        {
            MoveTuningVerification.UseDefaults(game);
            game.SelectMove(SwordMove.Vertical);
            game.ResetTrial();
            game.PositionDummy(1.5f, 35f);
            game.CastForward();
            game.Simulate(1f, Vector3.zero);
            Check(game.Health == 100, "Vertical cleave misses a side target inside the wider horizontal arc");
            game.ResetTrial();
            game.CastForward();
            int heavy = game.ActiveDamage;
            game.Simulate(game.ActiveSettings.Windup + .001f, Vector3.zero);
            Check(heavy > game.SettingsFor(SwordMove.Horizontal).Damage && game.Health == 100 - heavy,
                "Vertical cleave hits hard on its centerline");
            game.SelectMove(SwordMove.Thrust);
            game.ResetTrial();
            game.CastForward();
            float fast = game.ActiveSettings.Windup;
            game.Simulate(fast - .002f, Vector3.zero);
            Check(fast < game.SettingsFor(SwordMove.Horizontal).Windup * .65f && game.Health == 100,
                "Thrust uses a shorter startup");
            game.Simulate(.004f, Vector3.zero);
            Check(game.Health == 100 - game.ActiveDamage, "Fast thrust hits on its own contact frame");
            game.ResetTrial();
        }

        private static void PrepareWave(PracticeGame game)
        {
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            var sample = game.Settings;
            sample.WaveRange = 6f;
            sample.WaveSpeed = 4f;
            game.Settings = sample;
            game.PositionDummy(5f, 0f);
            game.CastForward();
            game.Simulate(game.ActiveSettings.Windup + .55f, Vector3.zero);
            Check(!game.IsCasting && game.ActiveWaveCount == 1 && game.Health == 100,
                "Visible wave continues travelling after recovery without early damage");
        }

        private static void VerifyWave(PracticeGame game)
        {
            int damage = game.ActiveDamage;
            var sample = game.Settings;
            sample.WaveRange = 2f;
            game.Settings = sample;
            game.SelectMove(SwordMove.Horizontal);
            game.Simulate(.71f, Vector3.zero);
            Check(game.Health == 100 - damage, "Travelling wave sweeps target and retains launch range after tuning change");
            game.Simulate(2f, Vector3.zero);
            Check(game.ActiveWaveCount == 0 && game.Health == 100 - damage, "Wave expires at range and cannot hit twice");
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            game.PositionDummy(2.1f, 0f);
            game.CastForward();
            game.Simulate(2f, Vector3.zero);
            Check(game.Health == 100 && game.ActiveWaveCount == 0, "Edited shorter range stops wave before target");
            game.PositionDummy(2f, 0f);
            game.CastForward();
            game.Simulate(2f, Vector3.zero);
            Check(game.Health < 100, "Exact wave range boundary is inclusive even in one long frame");
            game.ResetTrial();
            game.CastForward();
            game.Simulate(game.ActiveSettings.Windup, Vector3.zero);
            game.ResetTrial();
            game.Simulate(2f, Vector3.zero);
            Check(game.ActiveWaveCount == 0 && game.Health == 100, "Trial reset removes in-flight waves");
            sample.WaveRange = 12f;
            sample.WaveSpeed = 4f;
            game.Settings = sample;
            game.PositionDummy(10f, 0f);
            var hero = FindObjectOfType<FighterArt>().transform;
            var dummy = FindObjectOfType<DummyArt>().transform;
            Check(Mathf.Abs(Vector3.Distance(hero.position, dummy.position) - 10f) < .002f,
                "Long-range preset preserves requested separation inside extended arena");
            game.CastForward();
            game.Simulate(.85f, Vector3.zero);
            game.CastForward();
            game.Simulate(.4f, Vector3.zero);
            Check(game.ActiveWaveCount == 2 && game.Health == 100, "Two projectiles coexist at their own travel distances");
            game.Simulate(4f, Vector3.zero);
            Check(game.ActiveWaveCount == 0 && game.Health == 100 - 2 * game.ActiveDamage,
                "Each overlapping wave deals exactly one hit to the far target");
        }

        private void Capture(string name)
        {
            // A hidden Windows player can have no swap-chain image. Render the actual practice camera
            // to a texture for unattended world checks. The ordinary screenshot path still covers the HUD.
            Texture2D image = offscreenCamera ? CapturePracticeCamera() : ScreenCapture.CaptureScreenshotAsTexture();
            if (!image) throw new InvalidOperationException("Framebuffer read failed");
            int litSamples = 0;
            for (int y = 17; y < image.height; y += 49)
                for (int x = 17; x < image.width; x += 49)
                    if (image.GetPixel(x, y).maxColorComponent > .1f) litSamples++;
            if (litSamples < 10) throw new InvalidOperationException("Player captured an empty frame");
            File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
            Destroy(image);
        }

        private static Texture2D CapturePracticeCamera()
        {
            Camera camera = FindObjectOfType<PracticeScene>().Game.PracticeCamera;
            var active = RenderTexture.active;
            var previous = camera.targetTexture;
            var surface = RenderTexture.GetTemporary(Mathf.Max(320, Screen.width), Mathf.Max(200, Screen.height), 24);
            try
            {
                camera.targetTexture = surface;
                camera.Render();
                RenderTexture.active = surface;
                var image = new Texture2D(surface.width, surface.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, surface.width, surface.height), 0, 0);
                image.Apply();
                return image;
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(surface);
            }
        }

        private static void Check(bool passed, string test)
        {
            if (!passed) throw new InvalidOperationException(test);
            Debug.Log("Verified: " + test);
        }

        private static void Fail(string detail)
        {
            Debug.LogError("BLADE LAB PLAYER CHECK FAILED: " + detail);
            Application.Quit(1);
        }
    }
}
