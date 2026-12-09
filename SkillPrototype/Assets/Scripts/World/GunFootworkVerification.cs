using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class GunFootworkVerification
    {
        private const float Tick = 1f / 120f;

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string settings = game.ExportSettingsJson();
            bool hadMonsters = game.MonstersEnabled;
            bool wasPaused = game.Paused;
            game.EndPosePreview();
            game.SetMonstersEnabled(false);
            game.Paused = true;
            var hero = Object.FindObjectOfType<FighterArt>();
            try
            {
                game.MotionSettings = MovementSettings.Default;
                game.SelectGun(GunKind.MachineGun);
                game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
                CheckGait(game, hero, Vector3.right, false, "right side walk", check);
                CheckGait(game, hero, Vector3.left, false, "left side walk", check);
                CheckGait(game, hero, Vector3.right, true, "right side run", check);
                CheckGait(game, hero, Vector3.left, true, "left side run", check);
                CheckGait(game, hero, Vector3.back, false, "backpedal", check);
                CheckGait(game, hero, new Vector3(-1f, 0f, -1f).normalized, false, "diagonal backpedal", check);
                CheckReversal(game, hero, check);
                CheckMovingReload(game, hero, check);
                CheckScrubFootwork(game, hero, check);
            }
            finally
            {
                game.SelectMove(SwordMove.Horizontal);
                game.ImportSettingsJson(settings);
                game.SetMonstersEnabled(hadMonsters);
                game.ResetTrial();
                game.Paused = wasPaused;
            }
        }

        private static void CheckGait(PracticeGame game, FighterArt hero, Vector3 localMove, bool sprint,
            string name, Action<bool, string> check)
        {
            game.ResetTrial();
            Vector3 start = hero.transform.position;
            Vector3 heading = hero.transform.forward;
            Vector3 travel = hero.transform.TransformDirection(localMove);
            var feet = new FootMeasurements();
            float muzzleError = 0f, barrelError = 0f, gripError = 0f;
            for (int i = 0; i < 148; i++)
            {
                // Keep the aim rail facing downrange even as the player translates.
                Vector3 aim = hero.transform.position + heading * 15f;
                game.SimulateGunInput(Tick, aim, sprint && i >= 26, sprint && i == 26, travel, sprint, false);
                if (i < 26) continue;
                feet.Sample(hero);
                muzzleError = Mathf.Max(muzzleError, Vector3.Distance(game.CurrentGunAim.MuzzlePosition, hero.GunMuzzlePosition));
                barrelError = Mathf.Max(barrelError, Vector3.Angle(game.CurrentGunAim.Axis, hero.GunBarrelAxis));
                gripError = Mathf.Max(gripError, hero.GunSupportGripError);
            }

            check(Vector3.Dot(hero.transform.position - start, travel) > .65f && feet.LeftPairs > 5 && feet.RightPairs > 5 &&
                feet.MaxPlantDrift < .015f,
                $"Gun {name} keeps both support soles on the floor ({feet.LeftPairs}/{feet.RightPairs} frame pairs, {feet.MaxPlantDrift * 100f:F2} cm total drift)");
            check(muzzleError < .01f && barrelError < 1f && gripError < .01f && (!sprint || game.GunShotCount > 2),
                $"Gun {name} keeps both hands on the aimed rail ({muzzleError * 100f:F2} cm, {barrelError:F2} degrees, {gripError * 100f:F2} cm support-hand drift)");
        }

        private static void CheckReversal(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.ResetTrial();
            Vector3 heading = hero.transform.forward;
            Vector3 travel = hero.transform.right;
            Vector3 target = hero.transform.position + heading * 16f;
            game.SimulateGunInput(.36f, target, false, false, travel, false, false);
            for (int i = 0; i < 60; i++)
            {
                if (hero.GetFootSupport(true, out _) || hero.GetFootSupport(false, out _)) break;
                game.SimulateGunInput(Tick, target, false, false, travel, false, false);
            }
            var feet = new FootMeasurements();
            feet.Sample(hero);
            for (int i = 0; i < 68; i++)
            {
                game.SimulateGunInput(Tick, target, false, false, -travel, false, false);
                feet.Sample(hero);
            }
            check(feet.LeftPairs + feet.RightPairs >= 7 && feet.MaxPlantDrift < .02f &&
                feet.MaxSoleStep < .14f && Vector3.Dot(game.WorldVelocity, travel) < -.5f,
                $"Gun reversal finishes a planted step before changing sides ({feet.MaxPlantDrift * 100f:F2} cm drift, {feet.MaxSoleStep * 100f:F2} cm largest sole step)");
        }

        private static void CheckMovingReload(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.ResetTrial();
            Vector3 heading = hero.transform.forward;
            Vector3 travel = hero.transform.right;
            Vector3 target = hero.transform.position + heading * 14f;
            game.SimulateGunInput(.30f, target, true, true, travel, false, false);
            bool started = game.IsReloading || game.TryReloadGun();
            Vector3 start = hero.transform.position;
            var feet = new FootMeasurements();
            float gripRelease = 0f;
            float duration = game.ReloadRemaining;
            for (int i = 0; i < Mathf.CeilToInt(duration / Tick) + 6; i++)
            {
                target = hero.transform.position + heading * 14f;
                game.SimulateGunInput(Tick, target, false, false, travel, false, false);
                feet.Sample(hero);
                gripRelease = Mathf.Max(gripRelease, hero.GunSupportGripError);
            }
            check(started && !game.IsReloading && Vector3.Dot(hero.transform.position - start, travel) > .65f &&
                gripRelease > .06f && hero.GunSupportGripError < .01f && feet.LeftPairs > 5 && feet.RightPairs > 5 && feet.MaxPlantDrift < .015f,
                $"Gun walking reload lets the support hand change magazines and regrip while both feet keep stepping ({feet.MaxPlantDrift * 100f:F2} cm drift)");
        }

        private static void CheckScrubFootwork(PracticeGame game, FighterArt hero, Action<bool, string> check)
        {
            game.ResetTrial();
            game.PositionDummy(4f, 0f);
            Vector3 aim = hero.transform.position + hero.transform.forward * 4f;
            game.SimulateGunInput(.48f, aim, false, false, hero.transform.right, false, true);
            hero.GetFootSupport(true, out Vector3 liveLeft);
            hero.GetFootSupport(false, out Vector3 liveRight);
            game.ConfigureGunPreview(new GunPreviewOptions
            {
                Gait = GunPreviewGait.SideRun, Mode = GunPreviewMode.Burst, Aim = true, Side = -1, StartAmmo = 6
            });
            game.BeginPosePreview(.875f);
            var ghost = game.PreviewFighterTransform.GetComponent<FighterArt>();
            bool firstLeft = ghost.GetFootSupport(true, out Vector3 left);
            bool firstRight = ghost.GetFootSupport(false, out Vector3 right);
            game.BeginPosePreview(1.301f);
            game.BeginPosePreview(.210f);
            game.BeginPosePreview(.875f);
            bool sampledLeft = ghost.GetFootSupport(true, out Vector3 resampledLeft);
            bool sampledRight = ghost.GetFootSupport(false, out Vector3 resampledRight);
            game.EndPosePreview();
            hero.GetFootSupport(true, out Vector3 restoredLeft);
            hero.GetFootSupport(false, out Vector3 restoredRight);
            float replayError = Mathf.Max(Vector3.Distance(left, resampledLeft), Vector3.Distance(right, resampledRight));
            float liveError = Mathf.Max(Vector3.Distance(liveLeft, restoredLeft), Vector3.Distance(liveRight, restoredRight));
            check(firstLeft == sampledLeft && firstRight == sampledRight && replayError < .01f && liveError < .003f,
                $"Gun timeline rewind reconstructs both feet and leaves the real pose intact ({replayError * 100f:F2}/{liveError * 100f:F2} cm)");
        }

        private struct FootMeasurements
        {
            private Vector3 lastLeft, lastRight, anchorLeft, anchorRight;
            private bool sampled, wasLeft, wasRight;
            public int LeftPairs, RightPairs;
            public float MaxPlantDrift, MaxSoleStep;

            public void Sample(FighterArt hero)
            {
                bool left = hero.GetFootSupport(true, out Vector3 leftSole);
                bool right = hero.GetFootSupport(false, out Vector3 rightSole);
                if (sampled)
                {
                    MaxSoleStep = Mathf.Max(MaxSoleStep, Mathf.Max(Vector3.Distance(lastLeft, leftSole), Vector3.Distance(lastRight, rightSole)));
                    if (left && wasLeft)
                    {
                        LeftPairs++;
                        MaxPlantDrift = Mathf.Max(MaxPlantDrift, PlanarDistance(anchorLeft, leftSole));
                    }
                    if (right && wasRight)
                    {
                        RightPairs++;
                        MaxPlantDrift = Mathf.Max(MaxPlantDrift, PlanarDistance(anchorRight, rightSole));
                    }
                }
                if (left && !wasLeft) anchorLeft = leftSole;
                if (right && !wasRight) anchorRight = rightSole;
                wasLeft = left;
                wasRight = right;
                lastLeft = leftSole;
                lastRight = rightSole;
                sampled = true;
            }

            private static float PlanarDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        }
    }
}
