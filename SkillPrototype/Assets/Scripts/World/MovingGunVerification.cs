using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class MovingGunVerification
    {
        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string settings = game.ExportSettingsJson();
            var hero = Object.FindObjectOfType<FighterArt>();
            game.SetMonstersEnabled(false);
            game.Paused = true;
            try
            {
                foreach (var gun in new[] { GunKind.Pistol, GunKind.MachineGun })
                {
                    game.SelectGun(gun);
                    game.SetGunSettings(gun, GunSettings.Default(gun));
                    CheckMuzzleAndLag(game, hero, gun, check);
                    CheckSway(game, hero, gun, check);
                }
                CheckRecoil(game, hero, check);
                CheckBurstAccuracy(game, check);
                CheckBurstStability(game, hero, check);
                CheckGroundPush(game, hero, check);
                CheckSignedRecoil(game, hero, check);
                game.SelectGun(GunKind.MachineGun);
                CheckTimeline(game, hero, check);
            }
            finally
            {
                game.EndPosePreview();
                game.ImportSettingsJson(settings);
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
                game.Paused = true;
            }
        }

        private static LineRenderer Guide(PracticeGame game)
        {
            game.SendMessage("UpdateGunPreview", SendMessageOptions.RequireReceiver);
            Transform holder = game.transform.Find("Gun trajectory preview");
            return holder == null ? null : holder.GetComponent<LineRenderer>();
        }

        private static void CheckMuzzleAndLag(PracticeGame game, FighterArt hero, GunKind gun, Action<bool, string> check)
        {
            foreach (float arc in new[] { 0f, 2.2f })
            {
                var settings = GunSettings.Default(gun);
                settings.ArcHeight = arc;
                game.SetGunSettings(gun, settings);
                game.ResetTrial();
                game.PositionDummy(5f, 0f);
                Vector3 target = Object.FindObjectOfType<DummyArt>().transform.position;
                game.SimulateGunInput(.45f, target, false, false, Vector3.zero, false, false);
                var line = Guide(game);
                check(line == null || !line.enabled, $"{gun} hip fire hides the guide even with the diagnostic overlay enabled");
                game.SetGunAimInput(target, true);
                line = Guide(game);
                check(line != null && line.enabled, $"{gun} aiming illuminates the guide immediately");
                game.SimulateGunInput(.3f, target, false, false, Vector3.zero, false, true);
                line = Guide(game);
                Vector3 muzzle = hero.GunMuzzlePosition;
                Vector3 axis = hero.GunBarrelAxis;
                float error = Vector3.Angle(line.GetPosition(1) - line.GetPosition(0), axis);
                check(Vector3.Distance(muzzle, line.GetPosition(0)) < .01f && error < 1f,
                    $"{gun} physical barrel and first rendered guide segment agree at arc {arc:F1} ({error:F2} degrees)");
                Vector3 newTarget = hero.transform.position + hero.transform.right * 6f;
                check(game.TryFireGun(newTarget), $"{gun} fires immediately on a 90-degree mouse flick");
                GunShotArt projectile = game.GetComponentInChildren<GunShotArt>();
                check(game.HasLastGunShotAim && Vector3.Distance(projectile.transform.position, muzzle) < .01f
                    && Vector3.Angle(axis, projectile.transform.forward) < 1f
                    && Vector3.Angle(axis, game.LastGunShotAim.Axis) < 1f,
                    $"{gun} uses the pre-kick physical barrel for the actual projectile (arc {arc:F1})");
                game.SimulateGunInput(.04f, newTarget, false, false, Vector3.zero, false, true);
                float after = Vector3.Angle(game.LastGunShotAim.GroundDirection, game.CurrentGunAim.GroundDirection);
                check(after > 2f && after < 60f, $"{gun} traverses intermediate directions instead of snapping ({after:F1} degrees)");
                game.TryReloadGun();
                check(!Guide(game).enabled, $"{gun} hides the line while the hands change the magazine");
                game.SetGunAimInput(newTarget, false);
                game.SimulateGunInput(settings.ReloadSeconds + .1f, newTarget, false, false, Vector3.zero, false, false);
                check(!Guide(game).enabled, $"{gun} remains in hip fire after release during reload");
            }
            game.SetGunSettings(gun, GunSettings.Default(gun));
        }

        private static float MeasureSway(PracticeGame game, FighterArt hero, float movement, bool sprint, bool aim)
        {
            game.ResetTrial();
            game.PositionDummy(8f, -80f);
            Vector3 heading = hero.transform.forward;
            Vector3 travel = hero.transform.right * movement;
            double sum = 0;
            for (int i = 0; i < 132; i++)
            {
                Vector3 target = hero.GunMuzzlePosition + heading * 6f;
                game.SimulateGunInput(1f / 120f, target, false, false, travel, sprint, aim);
                if (i < 32) continue;
                float error = Mathf.DeltaAngle(hero.transform.eulerAngles.y,
                    Quaternion.LookRotation(game.CurrentGunAim.GroundDirection).eulerAngles.y);
                sum += error * error;
            }
            return (float)Math.Sqrt(sum / 100);
        }

        private static void CheckSway(PracticeGame game, FighterArt hero, GunKind kind, Action<bool, string> check)
        {
            float idle = MeasureSway(game, hero, 0f, false, false);
            float walk = MeasureSway(game, hero, .60f, false, false);
            float run = MeasureSway(game, hero, .70f, true, false);
            float aimed = MeasureSway(game, hero, .70f / .75f, true, true);
            check(walk > idle && run > walk && aimed < .45f * run,
                $"{kind} moving aim RMS (degrees) idle {idle:F2}, walk {walk:F2}, run {run:F2}, matched-speed aimed run {aimed:F2}");
        }

        private static void CheckRecoil(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.SelectGun(GunKind.MachineGun);
            float referenceHeat = 0f, referenceDistance = 0f;
            int referenceShots = 0;
            foreach (int fps in new[] { 30, 60, 120 })
            {
                game.ResetTrial();
                game.PositionDummy(5f, 0f);
                Vector3 target = Object.FindObjectOfType<DummyArt>().transform.position;
                game.SimulateGunInput(.35f, target, false, false, Vector3.zero, false, true);
                Vector3 origin = hero.transform.position;
                for (int i = 0; i < fps; i++)
                    game.SimulateGunInput(1f / fps, target, true, i == 0, Vector3.zero, false, true);
                float distance = Vector3.Distance(origin, hero.transform.position);
                float heat = game.GunAimHeat;
                check(game.GunShotCount == 12 && heat > .70f && distance > .04f
                    && Vector3.Dot(hero.transform.position - origin, target - origin) < 0f,
                    $"Aimed sustained fire pushes the player backwards at {fps} fps ({distance:F3} m, H {heat:F3})");
                if (fps == 30) { referenceHeat = heat; referenceDistance = distance; referenceShots = game.GunShotCount; }
                else check(Mathf.Abs(distance - referenceDistance) < .02f && Mathf.Abs(heat - referenceHeat) < .01f &&
                    referenceShots == game.GunShotCount, $"Heat, displacement and shot count agree at {fps} fps");
                game.SetGunAimInput(target, false);
                game.SetGunAimInput(target, true);
                game.SelectGun(GunKind.Pistol);
                game.Simulate(.12f, Vector3.zero);
                game.SelectGun(GunKind.MachineGun);
                check(game.GunAimHeat > .45f && game.GunAimHeat < heat, "Holstering cools the weapon on simulation time");
                game.Simulate(2f, Vector3.zero);
                check(game.GunAimHeat < .05f && game.GunPushVelocity.magnitude < .01f, "After releasing the trigger both heat and ground push settle");
            }
        }

        private static void CheckBurstAccuracy(PracticeGame game, Action<bool, string> check)
        {
            var settings = GunSettings.Default(GunKind.MachineGun);
            settings.Damage = 1; // Measure actual impacts without the training dummy's automatic refill.
            game.SetGunSettings(GunKind.MachineGun, settings);
            game.ResetTrial();
            game.PositionDummy(6f, 0f);
            Vector3 target = Object.FindObjectOfType<DummyArt>().transform.position;
            game.SimulateGunInput(.5f, target, false, false, Vector3.zero, false, true);
            int shots = 0, left = 0, right = 0;
            float firstError = 0f, minError = 0f, maxError = 0f;
            for (int i = 0; i < 280 && shots < settings.MagazineSize; i++)
            {
                game.SimulateGunInput(1f / 120f, target, true, i == 0, Vector3.zero, false, true);
                if (game.GunShotCount == shots) continue;
                shots = game.GunShotCount;
                var shot = game.LastGunShotAim;
                if (shots == 1) firstError = shot.YawError;
                if (shot.Trajectory.Contact(target, .52f, 1.72f, 0f, settings.Range, out _)) continue;
                if (shot.YawError < 0f) left++;
                else right++;
                minError = Mathf.Min(minError, shot.YawError);
                maxError = Mathf.Max(maxError, shot.YawError);
            }
            game.SimulateGunInput(.6f, target, false, false, Vector3.zero, false, true);
            int hits = PracticeGame.MaxHealth - game.Health;
            check(shots == 24 && Mathf.Abs(firstError) < 1f && left >= 3 && right >= 3 &&
                minError < -10f && maxError > 10f && hits == shots - left - right && hits >= 1,
                $"Fixed target at 6 m, sustained ADS: {hits}/{shots} actual hits, {left} left and {right} right misses " +
                $"({minError:F1} to {maxError:F1} degrees, first {firstError:F2})");
            game.SimulateGunInput(2.4f, target, false, false, Vector3.zero, false, true);
            check(game.TryFireGun(target) && Mathf.Abs(game.LastGunShotAim.YawError) < 1f,
                "Releasing a hot trigger restores accurate aimed single shots");
            game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
        }

        private static void CheckGroundPush(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.SelectGun(GunKind.Pistol);
            foreach (bool rapid in new[] { false, true })
            {
                game.ResetTrial();
                var settings = GunSettings.Default(GunKind.Pistol);
                settings.PushThreshold = .60f;
                if (rapid) settings.FireInterval = .04f;
                game.SetGunSettings(GunKind.Pistol, settings);
                Vector3 target = hero.transform.position + hero.transform.forward * 5f;
                for (int i = 0; i < 8; i++)
                    game.SimulateGunInput(settings.FireInterval, target, true, true, Vector3.zero, false, true);
                check(game.GunShotCount == 8 && (rapid ? game.GunRecoilTravel > .005f : game.GunRecoilTravel < .001f),
                    $"Pistol with a 60% heat gate and {settings.FireInterval:F2} s interval travels {game.GunRecoilTravel:F3} m");
            }
            game.SetGunSettings(GunKind.Pistol, GunSettings.Default(GunKind.Pistol));
            game.SelectGun(GunKind.MachineGun);
            game.ResetTrial();
            hero.transform.position = new Vector3(0f, 0f, -PracticeGame.ArenaHalfDepth);
            Vector3 inward = hero.transform.position + Vector3.forward * 6f;
            game.SimulateGunInput(.45f, inward, false, false, Vector3.zero, false, true);
            game.SimulateGunInput(1.2f, inward, true, true, Vector3.zero, false, true);
            check(game.GunAimHeat > .8f && Mathf.Abs(hero.transform.position.z + PracticeGame.ArenaHalfDepth) < .001f &&
                Mathf.Abs(game.GunPushVelocity.z) < .005f, "Sustained fire against the arena edge cancels blocked push");
        }

        private static void CheckBurstStability(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            GunKind gun = GunKind.MachineGun;
            game.SelectGun(gun);
            GunSettings settings = GunSettings.Default(gun);
            settings.RecoilDistance = 0f;
            settings.IdleSway = settings.WalkSway = settings.RunSway = 0f;
            settings.HipBurstStability = 1f;
            game.SetGunSettings(gun, settings);
            float steadyHip = PeakBurstError(game, hero, false, false);
            float unsteadyAim = PeakBurstError(game, hero, true, false);
            settings.HipBurstStability = 0f;
            settings.AimBurstStability = 1f;
            game.SetGunSettings(gun, settings);
            float unsteadyHip = PeakBurstError(game, hero, false, false);
            float steadyAim = PeakBurstError(game, hero, true, false);
            check(steadyHip < 1.2f && steadyAim < 1.2f && unsteadyHip > 6f && unsteadyAim > 6f,
                $"Hip and aimed machine-gun stability control real rounds independently ({steadyHip:F2}°/{unsteadyHip:F2}° hip, " +
                $"{steadyAim:F2}°/{unsteadyAim:F2}° aimed)");

            settings.HipBurstStability = 1f;
            settings.RunSway = 7f;
            settings.WalkSway = 3f;
            game.SetGunSettings(gun, settings);
            float movingHip = PeakBurstError(game, hero, false, true);
            float movingAim = PeakBurstError(game, hero, true, true);
            check(movingHip > 2f && movingAim > .45f && movingAim < movingHip,
                $"100% burst stability retains the sway of actual moving fire ({movingHip:F2}° hip, {movingAim:F2}° aimed)");
            game.SetGunSettings(gun, GunSettings.Default(gun));
        }

        private static float PeakBurstError(PracticeGame game, FighterArt hero, bool aimed, bool moving)
        {
            game.ResetTrial();
            game.PositionDummy(8f, -65f);
            Vector3 forward = hero.transform.forward;
            Vector3 movement = moving ? hero.transform.right * .65f : Vector3.zero;
            Vector3 target = hero.GunMuzzlePosition + forward * 6f;
            game.SimulateGunInput(.62f, target, false, false, Vector3.zero, false, aimed);
            float peak = 0f;
            int previous = 0;
            for (int frame = 0; frame < 240 && game.GunShotCount < 18; frame++)
            {
                if (moving) target = hero.GunMuzzlePosition + forward * 6f;
                game.SimulateGunInput(1f / 120f, target, true, frame == 0, movement, moving, aimed);
                if (game.GunShotCount == previous) continue;
                previous = game.GunShotCount;
                peak = Mathf.Max(peak, Mathf.Abs(game.LastGunShotAim.YawError));
            }
            return game.GunShotCount == 18 ? peak : float.PositiveInfinity;
        }

        private static void CheckSignedRecoil(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            foreach (GunKind gun in new[] { GunKind.Pistol, GunKind.MachineGun })
            {
                game.SelectGun(gun);
                GunSettings preset = GunSettings.Default(gun);
                foreach (float distance in new[] { preset.RecoilDistance, -.43f, 0f, .36f })
                {
                    GunSettings settings = preset;
                    settings.RecoilDistance = distance;
                    if (distance > 0f) settings.HeatPerShot = 0f;
                    game.SetGunSettings(gun, settings);
                    game.ResetTrial();
                    game.PositionDummy(5f, 0f);
                    Vector3 target = Object.FindObjectOfType<DummyArt>().transform.position;
                    game.SimulateGunInput(.45f, target, false);
                    Vector3 origin = hero.transform.position;
                    bool fired = game.TryFireGun(target);
                    Vector3 shotAxis = game.LastGunShotAim.GroundDirection;
                    for (int frame = 0; frame < 100; frame++)
                        game.SimulateGunInput((frame % 2 == 0 ? .015f : .019f), target, false);
                    Vector3 actual = hero.transform.position - origin;
                    check(fired && game.GunShotCount == 1 && Vector3.Distance(actual, shotAxis * distance) < .002f &&
                        Mathf.Abs(game.GunRecoilTravel - Mathf.Abs(distance)) < .002f && game.GunPushVelocity.sqrMagnitude < .000001f,
                        $"{gun} on one round delivers its signed {distance:+0.00;-0.00;0.00} m of physical recoil " +
                        $"({Vector3.Dot(actual, shotAxis):+0.000;-0.000;0.000} m measured)");
                }
                game.SetGunSettings(gun, preset);
            }
        }

        private static GunPreviewOptions Six(bool aimed) => new GunPreviewOptions {
            Gait = GunPreviewGait.SideRun, Side = 1, Mode = GunPreviewMode.Burst, Aim = aimed, StartAmmo = 6
        };

        private static void CheckTimeline(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.ResetTrial();
            game.PositionDummy(4f, 0f);
            var target = Object.FindObjectOfType<DummyArt>().transform.position;
            game.SimulateGunInput(.4f, target, false, false, Vector3.zero, false, true);
            game.TryFireGun(target);
            game.SimulateGunInput(.8f, target, false, false, Vector3.zero, false, true);
            check(game.Health < PracticeGame.MaxHealth, "Live trial starts with a previously damaged target");
            int ammo = game.GunAmmo, hp = game.Health, events = game.RecentEvents.Count;
            float heat = game.GunAimHeat;
            Vector3 home = hero.transform.position;
            game.ConfigureGunPreview(Six(true));
            check(Vector3.Distance(game.PreviewFighterTransform.position, home) < .001f,
                "An in-stride preview fires its first round at the captured player location");
            check(Mathf.Abs(game.GunPreviewDuration - 2f) < .001f && game.GunPreviewShotTimes.Count == 6,
                "The six-round machine gun take includes six trigger edges and the full automatic reload");
            float originTime = game.GunPreviewAim.Time;
            game.BeginPosePreview(.1234f);
            check(Mathf.Abs(game.GunPreviewAim.Time - originTime - .1234f) < .00005f,
                "A fractional timeline cursor samples its exact simulation time between fixed ticks");
            game.BeginPosePreview(.45f);
            check(game.GunPreviewShotCount == 6 && game.GunPreviewAmmo == 0 && game.GunPreviewHeat > .64f,
                "Six-round sample uses real recoil and empties its magazine at 450 ms");
            Vector3 muzzle = game.GunPreviewLastShotAim.MuzzlePosition;
            Vector3 axis = game.GunPreviewLastShotAim.Axis;
            float recordedHeat = game.GunPreviewHeat;
            game.BeginPosePreview(1.72f);
            game.BeginPosePreview(.09f);
            game.BeginPosePreview(.45f);
            check(Vector3.Distance(game.GunPreviewLastShotAim.MuzzlePosition, muzzle) < .01f &&
                Vector3.Angle(axis, game.GunPreviewLastShotAim.Axis) < .2f,
                "Reverse scrubbing reproduces the sixth shot within one centimetre and 0.2 degrees");
            game.BeginPosePreview(1.999f);
            check(game.GunPreviewAmmo == 0, "Timeline magazine stays empty until the actual reload boundary");
            game.BeginPosePreview(2f);
            check(game.GunPreviewAmmo == game.SelectedGunSettings.MagazineSize &&
                game.Health == hp && game.GunAmmo == ammo && game.RecentEvents.Count == events &&
                home == hero.transform.position && game.GunAimHeat == heat,
                "Preview reloads only its simulated magazine and preserves live state and event log");
            check(game.TestGunPreviewSegment(), "Live trial launches the inspected shot sequence");
            check(Vector3.Distance(hero.transform.position, home) < .001f && hp == game.Health,
                "Live first shot retains the captured origin and the target's existing health");
            game.AdvanceGunTrial(.45f);
            check(game.GunShotCount == 6 && game.GunAmmo == 0 && game.IsReloading &&
                Mathf.Abs(game.GunAimHeat - recordedHeat) < .01f &&
                Vector3.Distance(game.LastGunShotAim.MuzzlePosition, muzzle) < .01f &&
                Vector3.Angle(axis, game.LastGunShotAim.Axis) < .2f,
                "Live side-running trial agrees with the inspected sixth shot's position, direction, heat and magazine");
            game.AdvanceGunTrial(1.56f);
            check(!game.IsGunTrialActive && !game.IsReloading && game.GunAmmo == game.SelectedGunSettings.MagazineSize,
                "Live trial finishes and restores ordinary controls with the new magazine");
            game.Paused = true;
            var options = Six(false);
            options.StartAmmo = 1;
            var profile = game.SelectedGunSettings;
            profile.MagazineSize = 2;
            game.SetGunSettings(GunKind.MachineGun, profile);
            game.ConfigureGunPreview(options);
            game.BeginPosePreview(game.GunPreviewDuration);
            check(game.GunPreviewShotCount == 6 && game.GunPreviewShotTimes[1] >= profile.ReloadSeconds,
                "Small magazines schedule the intervening reloads before the next real shot");
            game.EndPosePreview();
        }

        internal static IEnumerator Record(PracticeGame game, Action<string> capture, string csvPath)
        {
            var scene = Object.FindObjectOfType<PracticeScene>();
            var hud = Object.FindObjectOfType<PracticeHud>();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            var camera = game.PracticeCamera;
            Vector3 cameraPosition = camera.transform.position;
            float cameraSize = camera.orthographicSize;
            const int fps = 48;
            const float dt = 1f / fps;
            string backup = game.ExportSettingsJson();
            game.SetMonstersEnabled(false);
            game.Paused = true;
            game.enabled = false; // The take supplies input, including RMB release, with explicit timestamps.
            try
            {
                hud.enabled = false;
                scene.enabled = false;
                using (var csv = new StreamWriter(csvPath))
                {
                    csv.WriteLine("take,frame,ammo,shots,heat,retreat,error");
                    foreach (string take in new[] { "Hip", "Aim", "Recoil", "Timeline" })
                    {
                        var kind = take == "Hip" || take == "Aim" ? GunKind.Pistol : GunKind.MachineGun;
                        game.SelectGun(kind);
                        game.SetGunSettings(kind, GunSettings.Default(kind));
                        game.ResetTrial();
                        Vector3 heading = new Vector3(.88f, 0f, -.46f).normalized;
                        Vector3 target = hero.position + heading * 3.9f;
                        Object.FindObjectOfType<DummyArt>().transform.position = target;
                        bool aim = take != "Hip";
                        game.SimulateGunInput(.55f, target, false, false, Vector3.zero, false, aim);
                        Vector3 home = hero.position;
                        Vector3 side = Vector3.Cross(Vector3.up, heading);
                        bool timeline = take == "Timeline";
                        hud.enabled = scene.enabled = timeline;
                        if (timeline)
                        {
                            game.ShowSector = true;
                            game.BeginPosePreview(0f);
                            game.ConfigureGunPreview(Six(true));
                        }
                        else
                        {
                            Vector3 focus = Vector3.Lerp(home, target, .48f) + Vector3.up * .93f;
                            camera.transform.position = focus - camera.transform.forward * 12f;
                            camera.orthographicSize = 2.4f;
                        }
                        int count = timeline || take == "Recoil" ? 108 : 82;
                        for (int i = 0; i < count; i++)
                        {
                            if (timeline)
                            {
                                // First inspect the reload forward, then scrub back to the last muzzle flash.
                                float time = i < 72 ? i / 71f * 2f : Mathf.Lerp(2f, .45f, (i - 72) / 35f);
                                game.BeginPosePreview(time);
                            }
                            else
                            {
                                bool pressed = i == 12 || (kind == GunKind.Pistol && (i == 35 || i == 60));
                                bool held = take == "Recoil" ? i >= 12 && i < 82 : pressed;
                                Vector3 movement = take == "Hip" ? side * (i < 36 ? .62f : -.62f)
                                    : take == "Aim" ? -heading * (i < 39 ? .61f : 0f) : Vector3.zero;
                                game.SimulateGunInput(dt, target, held, pressed, movement, take == "Hip", aim);
                                Guide(game);
                            }
                            yield return new WaitForEndOfFrame();
                            capture($"MovingGuns/{take}-{i:D3}.png");
                            if (timeline && i == count - 1) capture("GunTimeline.png");
                            csv.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:F3},{5:F3},{6:F2}", take, i,
                                timeline ? game.GunPreviewAmmo : game.GunAmmo, timeline ? game.GunPreviewShotCount : game.GunShotCount,
                                timeline ? game.GunPreviewHeat : game.GunAimHeat, timeline ? game.GunPreviewRecoilTravel : game.GunRecoilTravel,
                                timeline ? game.GunPreviewAim.YawError : game.CurrentGunAim.YawError));
                        }
                        game.EndPosePreview();
                    }
                }
            }
            finally
            {
                game.EndPosePreview();
                game.ImportSettingsJson(backup);
                hud.enabled = scene.enabled = game.enabled = true;
                game.EndPosePreview();
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
                camera.transform.position = cameraPosition;
                camera.orthographicSize = cameraSize;
                game.Paused = true;
            }
        }
    }
}
