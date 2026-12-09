using System;
using UnityEngine;

namespace BladeLab
{
    internal static class CombatAudioVerification
    {
        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string saved = game.ExportSettingsJson();
            bool paused = game.Paused, monsters = game.MonstersEnabled;
            GunKind gun = game.SelectedGun;
            SwordMove move = game.SelectedMove;
            try
            {
                bool complete = true;
                foreach (CombatCue cue in Enum.GetValues(typeof(CombatCue)))
                    complete &= CombatAudio.Variants(cue) >= 2;
                check(complete, "Each combat cue contains at least two credited audio variations");
                check(CombatAudio.GainAt(1f) > CombatAudio.GainAt(8f) &&
                    CombatAudio.GainAt(8f) > CombatAudio.GainAt(15f) && CombatAudio.GainAt(19f) == 0f,
                    "Combat audio rolls off over planar distance rather than camera height");
                game.SetMonstersEnabled(false);
                game.Paused = true;
                CheckSword(game, SwordMove.Horizontal, CombatCue.Horizontal, CombatCue.WoodLight, check);
                CheckSword(game, SwordMove.Vertical, CombatCue.Vertical, CombatCue.WoodHeavy, check);
                CheckGun(game, GunKind.Pistol, CombatCue.PistolShot, CombatCue.PistolRemove,
                    CombatCue.PistolSeat, CombatCue.PistolReady, check);
                CheckGun(game, GunKind.MachineGun, CombatCue.MachineShot, CombatCue.MachineRemove,
                    CombatCue.MachineSeat, CombatCue.MachineReady, check);
                CheckSlimes(game, check);
                CheckPreview(game, check);
            }
            finally
            {
                game.EndPosePreview();
                game.ImportSettingsJson(saved);
                game.SetMonstersEnabled(monsters);
                game.SelectMove(move);
                game.SelectGun(gun);
                game.ResetTrial();
                game.Paused = paused;
            }
        }

        private static void CheckSword(PracticeGame game, SwordMove move, CombatCue motion, CombatCue impact,
            Action<bool, string> check)
        {
            game.SelectMove(move);
            game.RestoreDefaults();
            game.ResetTrial();
            game.PositionDummy(1.5f, 0f);
            int motions = game.Sound.Requests(motion), impacts = game.Sound.Requests(impact);
            game.CastForward();
            game.Simulate(game.Settings.Duration, Vector3.zero);
            check(game.Sound.Requests(motion) == motions + 1 && game.Sound.Requests(impact) == impacts + 1,
                $"{move} separates blade motion and the matching real wooden contact");
        }

        private static void CheckGun(PracticeGame game, GunKind gun, CombatCue fire, CombatCue remove, CombatCue seat,
            CombatCue ready, Action<bool, string> check)
        {
            game.SelectGun(gun);
            game.SetGunSettings(gun, GunSettings.Default(gun));
            game.ResetTrial();
            Vector3 aim = game.DummyHealthAnchor;
            int fired = game.Sound.Requests(fire), played = game.Sound.Played(fire);
            int withdrawn = game.Sound.Requests(remove), seated = game.Sound.Requests(seat), settled = game.Sound.Requests(ready);
            bool first = game.TryFireGun(aim);
            int variant = game.Sound.LastVariant(fire);
            game.SimulateGunInput(game.SelectedGunSettings.FireInterval + .005f, aim, false);
            bool second = game.TryFireGun(aim);
            check(first && second && game.Sound.Requests(fire) == fired + 2 && game.Sound.Played(fire) == played + 2 &&
                variant != game.Sound.LastVariant(fire), $"{gun} reports each volley once and avoids consecutive sample repeats");

            bool began = game.TryReloadGun();
            float duration = game.SelectedGunSettings.ReloadSeconds;
            game.SimulateGunInput(duration * .30f, aim, false);
            bool order = game.Sound.Requests(remove) == withdrawn + 1 && game.Sound.Requests(seat) == seated &&
                game.Sound.Requests(ready) == settled;
            game.SimulateGunInput(duration * .54f, aim, false);
            order &= game.Sound.Requests(seat) == seated + 1 && game.Sound.Requests(ready) == settled;
            game.SimulateGunInput(duration * .20f, aim, false);
            check(began && order && game.Sound.Requests(ready) == settled + 1 && !game.IsReloading,
                $"{gun} aligns magazine release, seating and ready clicks with the reload animation");
        }

        private static void CheckSlimes(PracticeGame game, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Horizontal);
            game.SetMonstersEnabled(true);
            int hops = game.Sound.Requests(CombatCue.SlimeHop), starts = game.Sound.Requests(CombatCue.SlimeWarn);
            int lunges = game.Sound.Requests(CombatCue.SlimeRush), spits = game.Sound.Requests(CombatCue.SlimeSpit);
            int splashes = game.Sound.Requests(CombatCue.GooImpact);
            game.Simulate(3.25f, Vector3.zero);
            check(game.Sound.Requests(CombatCue.SlimeHop) > hops && game.Sound.Requests(CombatCue.SlimeWarn) > starts &&
                game.Sound.Requests(CombatCue.SlimeRush) > lunges && game.Sound.Requests(CombatCue.SlimeSpit) > spits &&
                game.Sound.Requests(CombatCue.GooImpact) > splashes,
                "Slime approaching, warnings, lunge, spit and final splashes trigger at live encounter events");
        }

        private static void CheckPreview(PracticeGame game, Action<bool, string> check)
        {
            game.SetMonstersEnabled(false);
            game.SelectGun(GunKind.MachineGun);
            int before = game.Sound.Requests(CombatCue.MachineShot);
            game.ConfigureGunPreview(new GunPreviewOptions { Mode = GunPreviewMode.Burst, StartAmmo = 6, Side = 1 });
            game.BeginPosePreview(game.GunPreviewDuration);
            bool shotInsidePreview = game.GunPreviewShotCount == 6;
            game.BeginPosePreview(0f);
            check(shotInsidePreview && game.Sound.Requests(CombatCue.MachineShot) == before &&
                game.PreviewFighterTransform.parent.GetComponentsInChildren<AudioSource>().Length == 0,
                "Gun scrubbing plays the isolated visual events in both directions without a live audio event or source");
            game.EndPosePreview();
        }
    }
}
