using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class SpinVerification
    {
        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            game.SetMonstersEnabled(false);
            game.SelectMove(SwordMove.Spin);
            game.RestoreDefaults();
            game.ResetTrial();
            var hero = Object.FindObjectOfType<FighterArt>().transform;
            VerifySideSteps(hero, check);
            VerifySupportFoot(game, hero, check);
            var dummy = Object.FindObjectOfType<DummyArt>().transform;
            dummy.position = hero.position + Vector3.right * 5f;
            var profile = game.Settings;
            profile.Damage = 4; // Keep the dummy alive so its refill cannot hide extra hits.
            game.Settings = profile;

            game.BeginCharge();
            game.Simulate(profile.ChargeSeconds * .5f, Vector3.zero);
            game.ReleaseCharge(Vector3.forward);
            check(!game.IsCharging && !game.IsCasting && game.CastCount == 0 &&
                Mathf.Approximately(game.Stamina, PracticeGame.MaxStamina) && game.Health == 100,
                "Early Spin release clears the charge without starting, draining or hitting");

            game.BeginCharge();
            game.Simulate(profile.ChargeSeconds + .15f, Vector3.zero);
            check(game.IsCharging && !game.IsSpinActive && game.Stamina == PracticeGame.MaxStamina,
                "Held full Spin charge waits for release without consuming stamina");
            check(game.ReleaseCharge(Vector3.forward), "Manual full charge starts Spin");
            var home = hero.position;
            game.SimulateAimed(.22f, Vector3.right, Vector3.forward);
            check(game.SpinPhase == SpinStage.Rotating && game.Stamina < PracticeGame.MaxStamina &&
                hero.position.x > home.x && Vector3.Dot(hero.forward, Vector3.forward) > .99f,
                "Spinning spends stamina, permits steering and leaves the aim root steady");
            game.Interrupt();
            game.Simulate(4f, Vector3.zero);
            check(!game.IsSpinActive && !game.IsCasting && game.Health == 100, "Interrupted Spin cannot land a delayed finisher");

            foreach (int rate in new[] { 30, 120 })
            {
                game.ResetTrial();
                dummy.position = hero.position + Vector3.back * 1.0f;
                game.BeginCharge();
                game.Simulate(profile.ChargeSeconds + .01f, Vector3.zero);
                game.ReleaseCharge(Vector3.forward);
                float tick = 1f / rate;
                // Stay within one full revolution, then allow enough for a single swept pass.
                for (int i = 0; i < Mathf.RoundToInt(profile.SpinRevolutionSeconds * rate); i++)
                    game.SimulateAimed(tick, Vector3.zero, Vector3.forward);
                check(game.Health == 100 - PracticeGame.SpinRevolutionDamage(profile),
                    $"One Spin revolution crosses a rear target once at {rate} FPS");
            }
            var art = hero.GetComponent<FighterArt>();
            game.ResetTrial();
            dummy.position = hero.position + Vector3.right * 1.25f;
            game.BeginCharge();
            game.Simulate(profile.ChargeSeconds + .01f, Vector3.zero);
            game.ReleaseCharge(Vector3.forward);
            for (int i = 0; i < 240 && game.Health == 100; i++)
                game.SimulateAimed(1f / 240f, Vector3.zero, Vector3.forward);
            Vector3 visibleTip = Vector3.ProjectOnPlane(art.BladeTipPosition - hero.position, Vector3.up);
            check(game.Health == 100 - PracticeGame.SpinRevolutionDamage(profile) &&
                Vector3.Angle(visibleTip, Vector3.right) < 4f,
                "The rendered sword tip reaches the side target on the same pass that causes its first damage");

            foreach (Vector3 offset in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left, Vector3.back * 1.4f })
            {
                game.ResetTrial();
                dummy.position = hero.position + Vector3.right * 5f;
                game.TryCast(Vector3.forward);
                game.Simulate(profile.ChargeSeconds + .025f, Vector3.zero);
                check(game.SpinPhase == SpinStage.Rotating, "Tap starts automatic charge and enters the same Spin");
                for (int i = 0; i < 720 && game.SpinPhase == SpinStage.Rotating; i++)
                    game.Simulate(1f / 120f, Vector3.zero);
                check(game.SpinPhase == SpinStage.Rising && game.Stamina < .01f && game.Health == 100,
                    "Exhaustion starts the leap before the area damage");
                dummy.position = hero.position + offset * (profile.Radius - .03f);
                float toImpact = PracticeGame.SpinRiseSeconds(profile) + PracticeGame.SpinSlamSeconds(profile);
                game.Simulate(toImpact - .025f, Vector3.zero);
                check(game.SpinPhase == SpinStage.Slamming && game.Health == 100, "Slam does not hit before floor contact");
                game.Simulate(.05f, Vector3.zero);
                int expected = offset.sqrMagnitude > 1.1f ? 100 : 100 - PracticeGame.SpinSlamDamage(profile);
                check(game.Health == expected && game.SpinPhase == SpinStage.Recovery, "Landing uses a full disk and its configured radius");
                game.Simulate(1f, Vector3.zero);
                check(game.Health == expected && !game.IsCasting, "Ground shock ends without repeating the landing hit");
            }
            game.ResetTrial();
            game.Paused = false;
            for (int i = 0; i < 3; i++) game.TryDashTo(hero.position + Vector3.right * .25f);
            game.Paused = true;
            game.BeginCharge();
            game.Simulate(profile.ChargeSeconds + .005f, Vector3.zero);
            float available = game.Stamina;
            game.ReleaseCharge(Vector3.forward);
            float shortSpin = PracticeGame.SpinRotationSeconds(profile, available);
            game.Simulate(shortSpin + .01f, Vector3.zero);
            check(available < 65f && game.Stamina < .01f && game.SpinPhase == SpinStage.Rising,
                "Partly spent stamina shortens Spin and still initiates the landing attack");
            game.BeginPosePreview(.21f);
            float savedStamina = game.Stamina;
            int savedHealth = game.Health;
            game.BeginPosePreview(.06f);
            game.EndPosePreview();
            check(game.IsSpinActive && game.SpinPhase == SpinStage.Rising &&
                game.Stamina == savedStamina && game.Health == savedHealth, "Scrubbing Spin preserves a live leap and all combat resources");
            game.Interrupt();
            game.Simulate(2f, Vector3.zero);
            check(game.Health == savedHealth && !game.IsSpinActive, "Interrupted leap suppresses its unreleased landing shock");
            VerifyTrialStamina(game, hero, profile, check);
            game.SetMonstersEnabled(true);
            game.Paused = false;
            for (int i = 0; i < 3; i++) game.TryDashTo(hero.position + Vector3.back * .25f);
            game.Paused = true;
            profile.ChargeSeconds = .20f;
            game.Settings = profile;
            game.TryCast(Vector3.forward);
            for (int i = 0; i < 480 && game.SpinPhase != SpinStage.Slamming; i++)
                game.Simulate(1f / 120f, Vector3.zero);
            check(game.SpinPhase == SpinStage.Slamming, "Spin finisher is reachable in the live slime encounter");
            // Place the two real enemies on opposite sides during the last airborne beat.
            game.Encounter.Reset(hero.position);
            var bodies = game.GetComponentsInChildren<SlimeArt>();
            check(bodies.Length == 2, "Both live opponent bodies are present for the circular slam");
            bodies[0].transform.position = hero.position + Vector3.forward * profile.Radius;
            bodies[1].transform.position = hero.position - Vector3.forward * profile.Radius;
            game.Simulate(PracticeGame.SpinSlamSeconds(profile) + .02f, Vector3.zero);
            for (int i = 0; i < 2; i++)
                check(game.Encounter[i].Health == game.Encounter[i].MaxHealth - PracticeGame.SpinSlamDamage(profile),
                    $"Circular landing hits real slime {i + 1} once in the same strike");
            game.SetMonstersEnabled(false);
            game.ResetTrial();
            game.RestoreDefaults();
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
        }

        private static void VerifyTrialStamina(PracticeGame game, Transform hero, SlashSettings profile, Action<bool, string> check)
        {
            game.ResetTrial();
            game.Paused = false;
            for (int i = 0; i < 2; i++)
                game.TryDashTo(hero.position + Vector3.right * .25f);
            game.TryCast(Vector3.forward);
            game.Simulate(profile.ChargeSeconds + .12f, Vector3.zero);
            float atEntry = game.SpinStartingStamina;
            check(game.IsSpinActive && Mathf.Approximately(atEntry, 50f) && game.Stamina < atEntry,
                "Ordinary Spin spends the real half-stamina reserve after starting");
            game.BeginPosePreview(profile.ChargeSeconds + .07f);
            check(game.TestSelectedMove() && game.IsCharging && !game.IsPosePreview &&
                Mathf.Approximately(game.SpinPreviewStamina, atEntry) && Mathf.Approximately(game.Stamina, atEntry),
                "Testing a previewed live Spin restores its original starting reserve before recharging");
            game.Simulate(profile.ChargeSeconds + .01f, Vector3.zero);
            check(game.IsSpinActive && Mathf.Approximately(game.SpinStartingStamina, atEntry),
                "Restarted Spin enters the rotation with the previewed starting stamina");

            game.ResetTrial();
            for (int i = 0; i < 4; i++)
                game.TryDashTo(hero.position + Vector3.right * .25f);
            check(game.Stamina <= .01f && !game.TryCast(Vector3.forward),
                "Ordinary Spin remains unavailable when stamina is exhausted");
            game.BeginPosePreview(0f);
            check(game.TestSelectedMove() && game.IsCharging && Mathf.Approximately(game.Stamina, PracticeGame.MaxStamina),
                "Testing an idle Spin starts from the full reserve shown on the axis");
            game.Simulate(profile.ChargeSeconds + .01f, Vector3.zero);
            check(game.IsSpinActive && Mathf.Approximately(game.SpinStartingStamina, PracticeGame.MaxStamina),
                "Full-reserve trial enters the live rotation shown in the idle preview");
            game.ResetTrial();
            game.Paused = true;
        }

        private static void VerifySideSteps(Transform hero, Action<bool, string> check)
        {
            var art = hero.GetComponent<FighterArt>();
            var left = hero.Find("Left foot");
            var right = hero.Find("Right foot");
            foreach (float direction in new[] { -1f, 1f })
            {
                var leader = direction > 0f ? right : left;
                var follower = direction > 0f ? left : right;
                int leadPeak = 0, followPeak = 0;
                float leadHeight = 0f, followHeight = 0f, maxSpread = 0f, minSpread = float.MaxValue;
                for (int frame = 0; frame < 96; frame++)
                {
                    art.SetLocomotion(Vector2.right * (direction * 4f), Vector2.zero, frame / 96f);
                    art.Pose(0f, .2f, .3f, false, 1f, 0f);
                    float spread = right.localPosition.x - left.localPosition.x;
                    maxSpread = Mathf.Max(maxSpread, spread);
                    minSpread = Mathf.Min(minSpread, spread);
                    if (leader.localPosition.y > leadHeight) { leadHeight = leader.localPosition.y; leadPeak = frame; }
                    if (follower.localPosition.y > followHeight) { followHeight = follower.localPosition.y; followPeak = frame; }
                }
                check(minSpread > .10f && maxSpread < .90f && leadHeight > .06f && followHeight > .05f &&
                    leadPeak < followPeak && followPeak - leadPeak > 18,
                    $"Side step {direction:+0;-0} leads with the travel-side foot, then gathers without crossed legs or a split");
            }
        }

        private static void VerifySupportFoot(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            foreach (bool run in new[] { false, true })
                foreach (int side in new[] { -1, 1 })
                {
                    game.ResetTrial();
                    var foot = hero.Find(side < 0 ? "Left foot" : "Right foot");
                    Vector3 input = Vector3.right * side;
                    game.SimulateAimed(.32f, input, Vector3.forward, run);
                    int contacts = 0;
                    float maxSlip = 0f;
                    Vector3 plant = Vector3.zero;
                    for (int i = 0; i < 72; i++)
                    {
                        game.SimulateAimed(1f / 120f, input, Vector3.forward, run);
                        if (game.GaitPhase < .39f || game.GaitPhase > .55f)
                        {
                            if (contacts > 1) break;
                            contacts = 0;
                            continue;
                        }
                        if (contacts++ == 0) plant = foot.position;
                        maxSlip = Mathf.Max(maxSlip, Mathf.Abs(foot.position.x - plant.x));
                    }
                    check(contacts >= 2 && maxSlip < .015f,
                        $"Side {(run ? "run" : "walk")} {side:+0;-0} keeps the planted foot within 1.5 cm in world space");
                }
            game.ResetTrial();
        }

        internal static IEnumerator Record(PracticeGame game, Action<int, string> capture)
        {
            const float dt = 1f / 48f;
            Vector3 aim = new Vector3(.20f, 0f, -.98f).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, aim);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            game.SimulateAimed(dt, Vector3.zero, aim);
            game.PositionDummy(3.7f, 115f);
            for (int frame = 0; frame < 120; frame++)
            {
                Vector3 move = frame < 28 || frame >= 87 ? right : -right;
                game.SimulateAimed(dt, move, aim);
                yield return new WaitForEndOfFrame();
                capture(frame, "Side");
            }

            game.SelectMove(SwordMove.Spin);
            game.ResetTrial();
            game.SimulateAimed(dt, Vector3.zero, aim);
            game.PositionDummy(game.Settings.Radius * .80f, 90f);
            game.BeginCharge();
            int release = Mathf.CeilToInt(game.Settings.ChargeSeconds / dt) + 8;
            int frames = release + Mathf.CeilToInt((PracticeGame.SpinDuration(game.Settings) + .30f) / dt);
            SpinStage previous = SpinStage.None;
            for (int frame = 0; frame < frames; frame++)
            {
                if (frame == release && !game.ReleaseCharge(aim))
                    throw new InvalidOperationException("Recorded Spin did not release at full charge");
                game.SimulateAimed(dt, Vector3.zero, aim);
                if (game.SpinPhase != previous)
                {
                    Debug.Log($"SPIN FILM {frame} {game.SpinPhase} stamina={game.Stamina:F2} target={game.Health}");
                    previous = game.SpinPhase;
                }
                yield return new WaitForEndOfFrame();
                capture(frame, "SpinTake");
            }
        }
    }
}
