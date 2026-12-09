using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class WaveSweepVerification
    {
        private const float Tolerance = .012f;
        private const int FrameRate = 60;

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string saved = game.ExportSettingsJson();
            bool monsters = game.MonstersEnabled, paused = game.Paused;
            game.EndPosePreview();
            game.SetMonstersEnabled(false);
            game.Paused = true;
            var hero = Object.FindObjectOfType<FighterArt>();
            var target = Object.FindObjectOfType<DummyArt>().transform;
            try
            {
                SlashSettings wave = Setup(game, Vector3.forward);
                SwordFootprint shape = SwordMoves.Footprint(SwordMove.Wave, wave, 1f);
                float side = shape.HalfWidth - .01f;
                target.position = hero.transform.position + Vector3.forward * 4.1f + Vector3.right * side;
                game.SetSwordPreviewCharge(1f);
                game.BeginPosePreview(wave.Windup * .51f);
                Vector3 draw = hero.transform.InverseTransformPoint(hero.BladeTipPosition);
                bool noPreviewWave = game.GetComponentInChildren<WaveArt>() == null;
                game.BeginPosePreview(wave.Windup);
                WaveArt preview = game.GetComponentInChildren<WaveArt>();
                Vector3 blade = hero.BladeTipPosition;
                Vector3 release = hero.transform.InverseTransformPoint(blade);
                Vector3 raisedSource = ReleaseSource(preview);
                float launchDepth = Vector3.Dot(preview.transform.position - hero.transform.position, hero.transform.forward);
                game.BeginPosePreview(wave.Windup + wave.Recovery * .28f);
                Vector3 follow = hero.transform.InverseTransformPoint(hero.BladeTipPosition);
                check(noPreviewWave && draw.x < -1.27f && Mathf.Abs(release.x) < Tolerance && follow.x > 1.27f &&
                    Mathf.Max(draw.y, Mathf.Max(release.y, follow.y)) - Mathf.Min(draw.y, Mathf.Min(release.y, follow.y)) < .44f,
                    "Wave sweeps the visible blade at near-level height from left through its release in the middle to right");
                check(Vector3.Distance(blade, raisedSource) < Tolerance && FrontMatches(preview, shape.HalfWidth),
                    "Timeline wave begins on the actual blade tip and has the same edge width as the hit corridor");

                float flight = .138f;
                game.BeginPosePreview(wave.Windup + flight);
                Vector3 previewHead = preview.transform.position;
                Vector3[] mesh = preview.GetComponent<MeshFilter>().sharedMesh.vertices;
                game.BeginPosePreview(wave.Windup * .55f);
                bool hidOnRewind = !preview.gameObject.activeInHierarchy && game.ActiveWaveCount == 0 && game.Health == 100;
                game.BeginPosePreview(wave.Windup + flight);
                check(hidOnRewind && Vector3.Distance(preview.transform.position, previewHead) < Tolerance && SameMesh(preview, mesh),
                    "Rewinding a Wave before release hides it and seeking forward reconstructs the same geometry");

                float hitAge = (4.1f - launchDepth) / wave.WaveSpeed;
                check(game.TestSelectedMove(), "Wave timeline starts a real charged test cast");
                game.Simulate(wave.Windup - .001f, Vector3.zero);
                check(game.ActiveWaveCount == 0 && game.Health == 100, "Live Wave is absent before the marked release");
                game.Simulate(.001f, Vector3.zero);
                WaveArt live = game.GetComponentInChildren<WaveArt>();
                check(game.ActiveWaveCount == 1 && live != null && Vector3.Distance(hero.BladeTipPosition, blade) < Tolerance &&
                    Vector3.Distance(ReleaseSource(live), hero.BladeTipPosition) < Tolerance && FrontMatches(live, shape.HalfWidth),
                    "Live launch welds the same effect to the same blade frame as the preview");
                game.Simulate(flight, Vector3.zero);
                check(Vector3.Distance(live.transform.position, previewHead) < Tolerance && SameMesh(live, mesh),
                    "Live wave and timeline have the same advancing crest and trail at an equal age");
                game.Simulate(hitAge - flight - .001f, Vector3.zero);
                bool notEarly = game.Health == 100;
                game.Simulate(.002f, Vector3.zero);
                check(notEarly && game.Health == 100 - game.ActiveDamage,
                    "An edge target only takes damage when the shown front arrives at its depth");

                wave = Setup(game, Vector3.forward);
                wave.PoseOffset = -.13f;
                game.Settings = wave;
                game.BeginPosePreview(wave.Windup * .73f);
                Vector3 early = hero.transform.InverseTransformPoint(hero.BladeTipPosition);
                wave.PoseOffset = .13f;
                game.Settings = wave;
                game.BeginPosePreview(wave.Windup * .73f);
                Vector3 late = hero.transform.InverseTransformPoint(hero.BladeTipPosition);
                game.BeginPosePreview(wave.Windup);
                float launchSide = hero.transform.InverseTransformPoint(hero.BladeTipPosition).x;
                // Near the leftmost part of a circular sweep, forward travel reveals motion before lateral travel does.
                check(early.z > late.z + .45f && Mathf.Abs(launchSide) < Tolerance,
                    $"Wave timing adjustment changes takeoff while release stays centered ({early.z - late.z:F2} m of sweep, {launchSide:F3} m launch offset)");
            }
            finally
            {
                game.EndPosePreview();
                game.SetSwordPreviewCharge(0f);
                game.ImportSettingsJson(saved);
                game.SelectMove(SwordMove.Horizontal);
                game.SetMonstersEnabled(monsters);
                game.ResetTrial();
                game.Paused = paused;
            }
        }

        private static SlashSettings Setup(PracticeGame game, Vector3 heading)
        {
            game.EndPosePreview();
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            game.SimulateAimed(.02f, Vector3.zero, heading);
            var wave = game.Settings;
            wave.Windup = .36f;
            wave.Recovery = .44f;
            wave.Damage = 24;
            wave.ChargeSeconds = .48f;
            wave.FullChargeMultiplier = 2f;
            wave.PoseOffset = .12f;
            wave.WaveRange = 5.4f;
            wave.WaveSpeed = 9f;
            game.Settings = wave;
            game.SetPreviewGait(PreviewGait.Standing);
            game.EndPosePreview();
            return wave;
        }

        private static Vector3 ReleaseSource(WaveArt wave)
        {
            // First quad is the ground edge, second is the release strip ending at the blade tip.
            Vector3[] vertices = wave.GetComponent<MeshFilter>().sharedMesh.vertices;
            return wave.transform.TransformPoint((vertices[6] + vertices[7]) * .5f);
        }

        private static bool FrontMatches(WaveArt wave, float halfWidth)
        {
            Vector3[] vertices = wave.GetComponent<MeshFilter>().sharedMesh.vertices;
            return Mathf.Abs(vertices[0].x + halfWidth) < Tolerance && Mathf.Abs(vertices[1].x - halfWidth) < Tolerance
                && Mathf.Abs(vertices[0].z) < Tolerance && Mathf.Abs(vertices[1].z) < Tolerance;
        }

        private static bool SameMesh(WaveArt wave, Vector3[] expected)
        {
            Vector3[] current = wave.GetComponent<MeshFilter>().sharedMesh.vertices;
            if (current.Length != expected.Length) return false;
            for (int i = 0; i < current.Length; i++)
                if ((current[i] - expected[i]).sqrMagnitude > Tolerance * Tolerance) return false;
            return true;
        }

        internal static IEnumerator Record(PracticeGame game, Action<string> capture, string directory)
        {
            var scene = Object.FindObjectOfType<PracticeScene>();
            var hud = Object.FindObjectOfType<PracticeHud>();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            Camera camera = game.PracticeCamera;
            string saved = game.ExportSettingsJson();
            int oldRate = Time.captureFramerate;
            float oldSize = camera.orthographicSize;
            Vector3 oldPosition = camera.transform.position;
            bool oldScene = scene.enabled, oldHud = hud.enabled, oldGame = game.enabled, sectors = game.ShowSector;
            bool monsters = game.MonstersEnabled, paused = game.Paused;
            Directory.CreateDirectory(directory);
            game.enabled = hud.enabled = scene.enabled = false;
            game.Paused = true;
            game.ShowSector = false;
            game.SetMonstersEnabled(false);
            Time.captureFramerate = FrameRate;
            try
            {
                Vector3 heading = new Vector3(.36f, 0f, .93f).normalized;
                var target = Object.FindObjectOfType<DummyArt>().transform;
                using (var log = new StreamWriter(Path.Combine(directory, "frames.csv")))
                {
                    log.WriteLine("take,frame,seconds,phase,health");
                    foreach (string take in new[] { "Live", "Timeline" })
                    {
                        SlashSettings wave = Setup(game, heading);
                        wave.Windup = .42f;
                        wave.WaveSpeed = 10f;
                        wave.PoseOffset = 0f;
                        game.Settings = wave;
                        target.position = hero.position + heading * 4.15f + hero.right * .46f;
                        camera.transform.position = hero.position + heading * 2.45f + Vector3.up * .61f - camera.transform.forward * 13f;
                        camera.orthographicSize = 3.25f;
                        bool timeline = take == "Timeline";
                        game.SetSwordPreviewCharge(1f);
                        game.BeginPosePreview(0f);
                        if (!timeline && !game.TestSelectedMove()) throw new InvalidOperationException("Wave review failed to cast");
                        for (int frame = 0; frame <= 78; frame++)
                        {
                            float time = frame / (float)FrameRate;
                            if (timeline) game.BeginPosePreview(time);
                            else if (frame > 0) game.Simulate(time - (frame - 1) / (float)FrameRate, Vector3.zero);
                            string phase = time < FighterArt.WaveSweepStart(wave.Windup, wave.PoseOffset) ? "draw"
                                : time < wave.Windup ? "sweep" : time < wave.Duration ? "release" : "travel";
                            log.WriteLine($"{take},{frame},{time.ToString("F4", CultureInfo.InvariantCulture)},{phase},{game.Health}");
                            yield return new WaitForEndOfFrame();
                            capture($"WaveSweep/{take}-{frame:D3}.png");
                        }
                    }
                }

                SlashSettings inspection = game.Settings;
                hud.enabled = true;
                hud.SetTuningOpen(true);
                game.BeginPosePreview(inspection.Windup + .025f);
                yield return new WaitForEndOfFrame();
                capture("WaveSweep/Controls.png");
                hud.SetTuningOpen(false);
            }
            finally
            {
                game.EndPosePreview();
                game.SetSwordPreviewCharge(0f);
                game.ImportSettingsJson(saved);
                game.SelectMove(SwordMove.Horizontal);
                game.SetMonstersEnabled(monsters);
                game.ResetTrial();
                game.ShowSector = sectors;
                game.Paused = paused;
                camera.transform.position = oldPosition;
                camera.orthographicSize = oldSize;
                Time.captureFramerate = oldRate;
                scene.enabled = oldScene;
                hud.enabled = oldHud;
                game.enabled = oldGame;
            }
        }
    }
}
