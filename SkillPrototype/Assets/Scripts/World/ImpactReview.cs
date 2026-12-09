using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    // Optional Windows verification take. The samples come from Unity's master output on the same frames.
    internal static class ImpactReview
    {
        private const int Fps = 40;

        internal static IEnumerator Record(PracticeGame game, Action<string> capture, string directory)
        {
            var scene = Object.FindObjectOfType<PracticeScene>();
            var hud = Object.FindObjectOfType<PracticeHud>();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            var camera = game.PracticeCamera;
            var dummy = Object.FindObjectOfType<DummyArt>();
            string saved = game.ExportSettingsJson();
            int oldRate = Time.captureFramerate;
            float oldSize = camera.orthographicSize;
            Vector3 oldCamera = camera.transform.position;
            bool oldSectors = game.ShowSector;
            const float dt = 1f / Fps;
            Directory.CreateDirectory(directory);
            game.enabled = hud.enabled = scene.enabled = false;
            game.Paused = false;
            game.ShowSector = false;
            Time.captureFramerate = Fps;
            bool recording = AudioRenderer.Start();
            try
            {
                if (!recording) throw new InvalidOperationException("Could not start Unity master-output capture");
                int channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
                if (AudioSettings.speakerMode != AudioSpeakerMode.Stereo && channels != 1)
                    throw new InvalidOperationException("This review expects a mono or stereo output device");
                File.WriteAllText(Path.Combine(directory, "format.txt"), $"{AudioSettings.outputSampleRate} {channels} {Fps}");
                using (var sound = new BinaryWriter(File.Create(Path.Combine(directory, "master.f32"))))
                using (var log = new StreamWriter(Path.Combine(directory, "frames.csv")))
                {
                    log.WriteLine("take,frame,hp,shots,yaw,travel");
                    int frame = 0;
                    foreach (string take in new[] { "Light", "Full", "Thrust", "Vertical", "Burst", "Creatures" })
                    {
                        bool gun = take == "Burst";
                        bool encounter = take == "Light" || take == "Full" || take == "Creatures";
                        bool charged = take == "Full" || take == "Thrust" || take == "Vertical";
                        game.SetMonstersEnabled(encounter);
                        if (gun)
                        {
                            game.SelectGun(GunKind.MachineGun);
                            game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
                        }
                        else game.SelectMove(take == "Thrust" ? SwordMove.Thrust :
                            take == "Vertical" ? SwordMove.Vertical : SwordMove.Horizontal);
                        game.ResetTrial();
                        Vector3 heading = new Vector3(.92f, 0f, .35f).normalized;
                        Vector3 focus;
                        if (encounter && take != "Creatures")
                        {
                            // Pre-roll the charge; both comparison shots then begin with the same live target and spacing.
                            if (charged)
                            {
                                game.BeginCharge();
                                game.SimulateAimed(game.Settings.ChargeSeconds, Vector3.zero, heading);
                            }
                            game.Encounter.Reset(hero.position);
                            hero.position = game.Encounter[0].Position - heading * 1.45f;
                            focus = hero.position + heading * 1.38f;
                        }
                        else if (take == "Creatures")
                            focus = hero.position + Vector3.forward * 1.4f;
                        else
                        {
                            dummy.transform.position = hero.position + heading * (gun ? 6f : 2.4f);
                            if (charged) game.BeginCharge();
                            if (gun) game.SimulateGunInput(.5f, dummy.transform.position, false, false, Vector3.zero, false, true);
                            focus = Vector3.Lerp(hero.position, dummy.transform.position, .48f);
                        }
                        Vector3 start = hero.position;
                        camera.transform.position = focus + Vector3.up * .84f - camera.transform.forward * 12f;
                        camera.orthographicSize = gun ? 3.05f : take == "Creatures" ? 4.2f : 2.35f;
                        int count = gun ? 110 : take == "Creatures" ? 140 : charged && !encounter ? 84 : 54;
                        for (int i = 0; i < count; i++, frame++)
                        {
                            if (gun)
                            {
                                game.SimulateGunInput(dt, dummy.transform.position, i >= 8 && i < 95,
                                    i == 8, Vector3.zero, false, true);
                                game.SendMessage("UpdateGunPreview");
                            }
                            else
                            {
                                Vector3 aim = encounter ? game.Encounter[0].Position - hero.position : heading;
                                if (take == "Light" && i == 6) game.TryCast(aim);
                                if (charged && i == (encounter ? 6 : 44)) game.ReleaseCharge(aim);
                                game.SimulateAimed(dt, Vector3.zero, aim);
                            }
                            yield return new WaitForEndOfFrame();
                            capture($"Impact/{frame:D4}.png");
                            int samples = AudioRenderer.GetSampleCountForCaptureFrame() * channels;
                            using (var buffer = new NativeArray<float>(samples, Allocator.Temp))
                            {
                                if (!AudioRenderer.Render(buffer)) throw new InvalidOperationException("Unity audio render failed");
                                for (int s = 0; s < samples; s++) sound.Write(buffer[s]);
                            }
                            log.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:F2},{5:F3}",
                                take, frame, encounter ? game.Encounter[0].Health : game.Health, game.GunShotCount,
                                gun ? game.CurrentGunAim.YawError : 0f, Vector3.Dot(hero.position - start, heading)));
                        }
                    }
                }
            }
            finally
            {
                if (recording) AudioRenderer.Stop();
                Time.captureFramerate = oldRate;
                game.enabled = hud.enabled = scene.enabled = true;
                game.ShowSector = oldSectors;
                game.SetMonstersEnabled(false);
                game.ImportSettingsJson(saved);
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
                game.Paused = true;
                camera.orthographicSize = oldSize;
                camera.transform.position = oldCamera;
            }
        }
    }
}
