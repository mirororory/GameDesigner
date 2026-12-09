using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    // Run in the ordinary practice scene so a successful hit has to reach the real target and its HP bar.
    internal static class GunVerification
    {
        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string original = game.ExportSettingsJson();
            var art = Object.FindObjectOfType<FighterArt>();
            Transform target = Object.FindObjectOfType<DummyArt>().transform;
            game.Paused = true;
            try
            {
                VerifyTravel(game, art.transform, target, check);
                VerifyTriggerAndReload(game, target, check);
                VerifySpread(game, target, check);
                VerifyGear(game, art, target, check);
                VerifySlime(game, check);
            }
            finally
            {
                game.ImportSettingsJson(original);
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
            }
        }

        private static GunSettings Flat(PracticeGame game, GunKind kind)
        {
            var setup = game.GunSettingsFor(kind);
            setup.Range = 9f;
            setup.BulletSpeed = 10f;
            setup.ArcHeight = 0f;
            setup.Damage = 9;
            setup.BulletsPerShot = 1;
            setup.MagazineSize = 12;
            setup.FireInterval = .2f;
            return setup;
        }

        private static void VerifyTravel(PracticeGame game, Transform hero, Transform target, Action<bool, string> check)
        {
            game.SelectGun(GunKind.Pistol);
            var setup = Flat(game, GunKind.Pistol);
            game.SetGunSettings(GunKind.Pistol, setup);
            game.ResetTrial();
            game.PositionDummy(5f, 0f);
            check(game.TryFireGun(target.position) && game.GunAmmo == 11 && game.GunProjectileCount == 1
                && game.Health == 100, "Pistol spawns a visible projectile before dealing damage");
            bool atMuzzle = game.TryGetGunProjectilePosition(out Vector3 start);
            game.Simulate(.10f, Vector3.zero);
            bool inFlight = game.TryGetGunProjectilePosition(out Vector3 next);
            check(atMuzzle && inFlight && Mathf.Abs(Vector3.ProjectOnPlane(next - start, Vector3.up).magnitude - 1f) < .02f
                && game.Health == 100, "Bullet travels the configured horizontal speed on the simulation clock");
            var newShot = setup;
            newShot.Range = 2f;
            newShot.Damage = 1;
            game.SetGunSettings(GunKind.Pistol, newShot);
            game.Simulate(1f, Vector3.zero);
            check(game.Health == 91 && game.GunProjectileCount == 0, "In-flight bullet keeps its original damage and range");
            game.TryFireGun(target.position);
            game.Simulate(1f, Vector3.zero);
            check(game.Health == 91 && game.GunProjectileCount == 0, "Next bullet expires at its edited range before a distant target");

            game.ResetTrial();
            setup.ArcHeight = 2.2f;
            game.SetGunSettings(GunKind.Pistol, setup);
            game.PositionDummy(4.5f, 0f);
            game.TryFireGun(target.position);
            game.TryGetGunProjectilePosition(out start);
            game.Simulate(.38f, Vector3.zero);
            check(game.TryGetGunProjectilePosition(out next) && next.y > start.y + 1f && game.Health == 100,
                "High arcing bullet rises above the near dummy in the rendered flight path");
            // Move the same body to the descending section, preserving the actual launch direction.
            Vector3 forward = Vector3.ProjectOnPlane(next - start, Vector3.up).normalized;
            Vector3 farTarget = start + forward * (setup.Range - .15f);
            target.position = new Vector3(farTarget.x, hero.position.y, farTarget.z);
            game.Simulate(.7f, Vector3.zero);
            check(game.Health == 91, "Descending segment of the same arcing bullet strikes the far dummy");

            game.ResetTrial();
            Vector3 stand = hero.position;
            game.PositionDummy(22.5f, 0f);
            game.Simulate(.02f, Vector3.zero);
            check(Vector3.Distance(hero.position, stand) < .002f && Mathf.Abs(Vector3.Distance(target.position, stand) - 22.5f) < .01f,
                "Long-range gun target stays on the large training floor without teleporting the player");
        }

        private static void VerifyTriggerAndReload(PracticeGame game, Transform target, Action<bool, string> check)
        {
            var pistol = Flat(game, GunKind.Pistol);
            game.SetGunSettings(GunKind.Pistol, pistol);
            game.ResetTrial();
            game.SimulateGunInput(.65f, target.position, true, true);
            check(game.GunAmmo == 11, "Holding the pistol trigger fires a single shot");
            game.SimulateGunInput(.03f, target.position, false);
            game.SimulateGunInput(.02f, target.position, true, true);
            check(game.GunAmmo == 10, "Releasing and pressing the pistol trigger fires a second shot");

            game.SelectGun(GunKind.MachineGun);
            var machine = Flat(game, GunKind.MachineGun);
            machine.FireInterval = .10f;
            game.SetGunSettings(GunKind.MachineGun, machine);
            foreach (int fps in new[] { 30, 120 })
            {
                game.ResetTrial();
                int steps = Mathf.RoundToInt(.55f * fps);
                for (int i = 0; i < steps; i++) game.SimulateGunInput(1f / fps, target.position, true, i == 0);
                check(game.GunAmmo == 6, $"Held machine gun fires six shots over half a second at {fps} fps");
                game.SimulateGunInput(.4f, target.position, false);
                check(game.GunAmmo == 6, "Releasing the machine gun stops automatic fire");
            }

            machine.BulletsPerShot = 3;
            machine.MagazineSize = 5;
            machine.ReloadSeconds = .8f;
            game.SetGunSettings(GunKind.MachineGun, machine);
            game.ResetTrial();
            game.PositionDummy(6f, 90f);
            check(game.TryFireGun(target.position) && game.GunAmmo == 2 && game.GunProjectileCount == 3,
                "A three-projectile volley spends three rounds from the five-round magazine");
            game.Simulate(.12f, Vector3.zero);
            game.TryFireGun(target.position);
            check(game.GunAmmo == 0 && game.GunProjectileCount == 5 && game.IsReloading,
                "Last volley uses only the remaining rounds and starts automatic reload");
            game.Simulate(.72f, Vector3.zero);
            check(game.GunAmmo == 0 && !game.TryFireGun(target.position) && game.ReloadRemaining > 0f,
                "The empty magazine stays empty during its configured reload time");
            game.Simulate(.09f, Vector3.zero);
            check(!game.IsReloading && game.GunAmmo == 5, "Finishing the timed reload replenishes the configured capacity");
        }

        private static void VerifySpread(PracticeGame game, Transform target, Action<bool, string> check)
        {
            game.SelectGun(GunKind.Pistol);
            var profile = Flat(game, GunKind.Pistol);
            profile.BulletsPerShot = 3;
            foreach (float degrees in new[] { 0f, 24f })
            {
                profile.SpreadDegrees = degrees;
                game.SetGunSettings(GunKind.Pistol, profile);
                game.ResetTrial();
                game.PositionDummy(6f, 0f);
                game.TryFireGun(target.position);
                game.Simulate(.08f, Vector3.zero);
                var rounds = game.GetComponentsInChildren<GunShotArt>();
                float fan = 0f;
                foreach (var a in rounds)
                    foreach (var b in rounds)
                        fan = Mathf.Max(fan, Vector3.Angle(Vector3.ProjectOnPlane(a.transform.forward, Vector3.up),
                            Vector3.ProjectOnPlane(b.transform.forward, Vector3.up)));
                check(rounds.Length == 3 && Mathf.Abs(fan - degrees) < .1f,
                    $"Three rendered projectiles cover their configured {degrees} degree fan");
            }
        }

        private static void VerifyGear(PracticeGame game, FighterArt art, Transform target, Action<bool, string> check)
        {
            game.SelectGun(GunKind.Pistol);
            var pistol = Flat(game, GunKind.Pistol);
            game.SetGunSettings(GunKind.Pistol, pistol);
            game.ResetTrial();
            Transform sword = art.transform.Find("Sword hand/Sword");
            check(!sword.gameObject.activeInHierarchy, "Equipping a gun removes the sword from the gun hand");
            Vector3 pistolGrip = art.transform.Find("Left hand").localPosition;
            game.TryFireGun(target.position);
            check(game.TryReloadGun(), "Reload can also be started on a partly spent magazine");
            game.Simulate(.15f, Vector3.zero);
            game.SelectGun(GunKind.MachineGun);
            check(Vector3.Distance(pistolGrip, art.transform.Find("Left hand").localPosition) > .20f,
                "Machine gun brings the free hand forward to support the larger model");
            game.SelectGun(GunKind.Pistol);
            check(!game.IsReloading && game.GunAmmo == 11, "Switching away cancels reload and preserves the pistol magazine");
            game.TryReloadGun();
            game.Interrupt();
            check(!game.IsReloading && !game.TryFireGun(target.position), "Hit stun interrupts reload and blocks new shots");
            game.ResetTrial();
            check(game.GunProjectileCount == 0 && game.GunAmmo == 12, "Reset clears live bullets and refills the equipped gun");
            game.SelectMove(SwordMove.Horizontal);
            check(game.SelectedGun == GunKind.None && sword.gameObject.activeInHierarchy && game.CastForward(),
                "Key-one move selection restores the sword and its attack after shooting");
            game.SelectGun(GunKind.Pistol);
            game.PositionDummy(5f, 0f);
            game.TryFireGun(target.position);
            game.SelectMove(SwordMove.Vertical);
            game.Simulate(.7f, Vector3.zero);
            check(!game.IsCasting && game.Health == 91 && game.GunProjectileCount == 0,
                "Equipping a gun cancels an unreleased sword hit; switching back preserves the bullet already fired");
        }

        private static void VerifySlime(PracticeGame game, Action<bool, string> check)
        {
            game.SetMonstersEnabled(true);
            game.SelectGun(GunKind.Pistol);
            var shot = Flat(game, GunKind.Pistol);
            shot.BulletSpeed = 35f;
            game.SetGunSettings(GunKind.Pistol, shot);
            game.ResetTrial();
            var near = game.Encounter[0];
            var far = game.Encounter[1];
            game.TryFireGun(near.Position);
            game.Simulate(.22f, Vector3.zero);
            check(near.Health == near.MaxHealth - shot.Damage && far.Health == far.MaxHealth,
                "A player bullet hits the real hopper slime and only damages its target");
            game.ResetTrial();
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            // Put the encounter's second actor closer than its first. List order must not determine a hit.
            Vector3 forward = hero.forward;
            game.transform.Find("Slime encounter/Spitter slime").position = hero.position + forward * 3f;
            game.transform.Find("Slime encounter/Hopper slime").position = hero.position + forward * 4.4f;
            game.TryFireGun(near.Position);
            game.Simulate(.17f, Vector3.zero);
            check(far.Health == far.MaxHealth - shot.Damage && near.Health == near.MaxHealth,
                "First body along the flight path blocks the farther slime irrespective of iteration order");
        }

        internal static IEnumerator Record(PracticeGame game, Action<string> capture)
        {
            var scene = Object.FindObjectOfType<PracticeScene>();
            var hud = Object.FindObjectOfType<PracticeHud>();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            var target = Object.FindObjectOfType<DummyArt>().transform;
            var camera = game.PracticeCamera;
            string backup = game.ExportSettingsJson();
            Vector3 oldPosition = camera.transform.position;
            float oldSize = camera.orthographicSize;
            const float step = 1f / 36f;
            Vector3 direction = new Vector3(.94f, 0f, -.34f).normalized;
            try
            {
                game.SelectGun(GunKind.Pistol);
                game.ResetTrial();
                game.PositionDummy(3f, 0f);
                hud.SetTuningOpen(true);
                yield return new WaitForEndOfFrame();
                capture("GunTuning.png");
                hud.SetTuningOpen(false);
                hud.enabled = false;
                scene.enabled = false;
                game.ShowSector = false;
                foreach (string take in new[] { "Pistol", "Machine", "Arc" })
                {
                    GunKind kind = take == "Machine" ? GunKind.MachineGun : GunKind.Pistol;
                    game.SelectGun(kind);
                    var profile = game.GunSettingsFor(kind);
                    if (take == "Arc")
                    {
                        profile.BulletsPerShot = 3;
                        profile.BulletSpeed = 6f;
                        profile.Range = 4.8f;
                        profile.ArcHeight = 1.8f;
                        profile.SpreadDegrees = 18f;
                        game.SetGunSettings(kind, profile);
                    }
                    game.ResetTrial();
                    game.SimulateAimed(step, Vector3.zero, direction);
                    game.PositionDummy(take == "Arc" ? 5.45f : 3.6f, 0f);
                    Vector3 focus = (hero.position + target.position) * .5f + Vector3.up * 1.0f;
                    camera.transform.position = focus - camera.transform.forward * 12f;
                    camera.orthographicSize = take == "Arc" ? 2.45f : 1.95f;
                    int length = take == "Arc" ? 64 : 120;
                    for (int i = 0; i < length; i++)
                    {
                        bool pressed = i == 9 || (take == "Pistol" && i == 31);
                        bool held = pressed || (take == "Machine" && i > 9 && i < 44);
                        game.SimulateGunInput(step, target.position, held, pressed);
                        if (i == 48 && take != "Arc") game.TryReloadGun();
                        yield return new WaitForEndOfFrame();
                        capture($"Guns/{take}-{i:D3}.png");
                    }
                }
            }
            finally
            {
                game.ImportSettingsJson(backup);
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
                game.ShowSector = true;
                hud.enabled = true;
                camera.transform.position = oldPosition;
                camera.orthographicSize = oldSize;
                scene.enabled = true;
            }
        }
    }
}
