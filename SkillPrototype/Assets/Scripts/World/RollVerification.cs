using System;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class RollVerification
    {
        internal const float Step = 1f / 120f;

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string saved = game.ExportSettingsJson();
            bool monsters = game.MonstersEnabled;
            bool paused = game.Paused;
            try
            {
                game.Paused = false;
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Horizontal);
                game.MotionSettings = MovementSettings.Default;
                VerifyMotion(game, Object.FindObjectOfType<FighterArt>().transform, check);
                VerifyActionRules(game, check);
                VerifyTimeline(game, Object.FindObjectOfType<FighterArt>(), check);
                VerifyStorage(game, check);
                VerifyAttack(game, 0, 18, check);
                VerifyAttack(game, 1, 13, check);
            }
            finally
            {
                game.ImportSettingsJson(saved);
                game.SetMonstersEnabled(monsters);
                game.ResetTrial();
                game.Paused = paused;
            }
        }

        private static void VerifyMotion(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            Material trail = hero.Find("Ground roll dust").GetComponent<LineRenderer>().sharedMaterial;
            check(trail != null && trail.shader.isSupported && trail.shader.name == "BladeLab/MotionTrace",
                "Roll dust and the invulnerability tint use a supported player shader");
            game.ResetTrial();
            Vector3 start = hero.position;
            check(game.TryRoll(Vector3.back) && game.MotorState == LocomotionState.Roll &&
                game.Stamina == 84f && !game.RollInvulnerable && hero.position == start,
                "Ground roll starts at the existing position, spends stamina and begins vulnerable");
            check(!game.TryRoll(Vector3.forward) && !game.TryJump(Vector3.zero) && !game.CastForward() &&
                !game.TryDashTo(start + Vector3.left * 2f), "A committed roll cannot overlap another action");
            game.Simulate(.048f, Vector3.left);
            bool exposedEarly = !game.RollInvulnerable;
            game.Simulate(.003f, Vector3.left);
            check(exposedEarly && game.RollInvulnerable && hero.position.z < start.z
                && Mathf.Abs(hero.position.x - start.x) < .001f, "Roll direction is locked and the live window opens at 50 ms");

            MovementSettings edit = game.MotionSettings;
            edit.Roll.Duration = .62f;
            edit.Roll.Distance = 4f;
            game.MotionSettings = edit;
            game.Simulate(.14f, Vector3.left);
            check(hero.Find("Body").up.y < -.7f && !game.IsAirborne && game.JumpHeight == 0f,
                "The ground roll has a visible tucked inversion while its gameplay root remains on the floor");
            game.Simulate(.080f, Vector3.left);
            check(game.IsRolling && !game.RollInvulnerable, "Recovery is vulnerable after the roll's 270 ms marker");
            game.Simulate(.189f, Vector3.left);
            check(!game.IsRolling && Mathf.Abs(Vector3.Distance(hero.position, start) - 2.60f) < .003f
                && hero.Find("Body").up.y > .97f, "Roll finishes upright at its frozen duration and exact configured distance");
            game.ResetTrial();
            check(game.TryRoll(Vector3.back) && game.CurrentRoll.Distance == 4f && game.CurrentRoll.Duration == .62f,
                "Editing a running roll applies the new settings to the next roll");
            game.ResetTrial();
            check(game.TryJump(Vector3.zero) && !game.TryRoll(Vector3.right), "Airborne jumps cannot start a ground roll");

            game.ResetTrial();
            hero.position = new Vector3(PracticeGame.ArenaHalfWidth - .22f, hero.position.y, hero.position.z);
            game.TryRoll(Vector3.right);
            game.Simulate(.64f, Vector3.zero);
            check(Mathf.Abs(hero.position.x - PracticeGame.ArenaHalfWidth) < .001f,
                "A roll clips at the arena edge without carrying through residual momentum");

            game.ResetTrial();
            for (int i = 0; i < 6; i++)
            {
                game.TryRoll(i % 2 == 0 ? Vector3.back : Vector3.forward);
                game.Simulate(.63f, Vector3.zero);
            }
            check(game.Stamina < edit.Roll.StaminaCost && !game.TryRoll(Vector3.right),
                "Insufficient stamina rejects a roll");
        }

        private static void VerifyTimeline(PracticeGame game, FighterArt art, Action<bool, string> check)
        {
            game.SetMonstersEnabled(true);
            game.ResetTrial();
            game.Paused = true;
            game.Simulate(.46f, Vector3.zero);
            Transform hero = art.transform;
            Transform body = hero.Find("Body");
            Vector3 origin = hero.position;
            Vector3 enemy = game.Encounter[0].Position;
            float enemyProgress = game.Encounter[0].PhaseProgress;
            int health = game.PlayerHealth, eventCount = game.RecentEvents.Count;
            float stamina = game.Stamina;

            MovementSettings tuning = game.MotionSettings;
            tuning.Roll.Distance = 2.95f;
            tuning.Roll.Duration = .50f;
            tuning.Roll.InvulnerableFrom = .075f;
            tuning.Roll.InvulnerableUntil = .32f;
            game.MotionSettings = tuning;
            game.BeginRollPreview(.23f);
            Vector3 rolledPose = body.position;
            Quaternion rolledRotation = body.rotation;
            check(game.IsRollPreview && !game.IsRolling && Vector3.Distance(art.PreviewFeet, origin) > .9f
                && hero.position == origin && body.up.y < -.7f,
                "Roll preview samples translated and inverted visuals without moving the gameplay root");
            game.StepRollPreview(-1);
            check(Near(game.PreviewTime, .23f - 1f / 60f), "Rollback moves one 60 Hz frame backward");
            game.Step();
            check(Near(game.PreviewTime, .23f) && Vector3.Distance(body.position, rolledPose) < .002f
                && Quaternion.Angle(body.rotation, rolledRotation) < .1f, "One forward step reconstructs the same roll pose");
            game.Simulate(1f, Vector3.left);
            check(game.Encounter[0].Position == enemy && Near(game.Encounter[0].PhaseProgress, enemyProgress)
                && game.PlayerHealth == health && game.Stamina == stamina && game.RecentEvents.Count == eventCount,
                "Scrub and step leave the live slime position, attack clock, stamina, HP, and event log frozen");

            game.BeginRollPreview(tuning.Roll.InvulnerableFrom);
            check(tuning.Roll.ProtectsAt(game.PreviewTime), "The preview's exact open marker is invulnerable");
            game.BeginRollPreview(tuning.Roll.InvulnerableUntil);
            check(!tuning.Roll.ProtectsAt(game.PreviewTime), "The preview's exact close marker returns to vulnerability");
            game.BeginRollPreview(PracticeGame.RollStandTime(tuning.Roll));
            check(body.up.y > .90f && Near(game.PreviewTime, .405f), "The shared stand mark shows the grounded rise phase");
            tuning.Roll.Duration = .44f;
            game.BeginRollPreview(.50f);
            game.MotionSettings = tuning;
            game.Step();
            check(Near(game.PreviewTime, .44f), "Editing duration clamps the current roll cursor and forward step to the new end");
            tuning.Roll.Duration = .50f;
            game.MotionSettings = tuning;
            game.BeginRollPreview(.23f);
            check(game.TestRoll() && !game.IsPosePreview && !game.Paused && game.MonstersEnabled && game.IsRolling
                && hero.position == origin && game.Encounter[0].Position == enemy && Near(game.CurrentRoll.Distance, 2.95f),
                "Test Roll uses edited tuning and the existing slime encounter at the real starting point");
            game.Simulate(.23f, Vector3.zero);
            check(Vector3.Distance(body.position, rolledPose) < .01f && Quaternion.Angle(body.rotation, rolledRotation) < .3f,
                "The recorded roll frame matches the same action time in the live slime encounter");
            game.SetMonstersEnabled(false);
            game.ResetTrial();
            game.PositionDummy(10f, 0f);
            game.TryRoll(Vector3.back);
            game.Simulate(tuning.Roll.Duration - .003f, Vector3.zero);
            bool before = game.IsRolling && !game.CastForward();
            game.Simulate(.003f, Vector3.zero);
            check(before && !game.IsRolling && game.CastForward(), "The next-action time matches when a real sword input is first legal");
            game.ResetTrial();
        }

        private static bool Near(float left, float right) => Mathf.Abs(left - right) < .001f;

        private static void VerifyStorage(PracticeGame game, Action<bool, string> check)
        {
            MovementSettings edited = game.MotionSettings;
            edited.WalkSpeed = 5.1f;
            edited.Roll.InvulnerableFrom = .16f;
            edited.Roll.InvulnerableUntil = .16f;
            edited.Roll.StaminaCost = 0f;
            game.MotionSettings = edited;
            string json = game.ExportSettingsJson();
            game.MotionSettings = MovementSettings.Default;
            check(game.ImportSettingsJson(json) && game.MotionSettings.Roll.InvulnerableFrom == .16f
                && game.MotionSettings.Roll.InvulnerableUntil == .16f && game.MotionSettings.Roll.StaminaCost == 0f,
                "A disabled window and free roll survive settings export and import");
            string legacy = Regex.Replace(json, ",\"Roll\":\\{[^}]*\\}", "");
            check(legacy != json && game.ImportSettingsJson(legacy) && game.MotionSettings.WalkSpeed == 5.1f
                && game.MotionSettings.Roll.Duration == RollSettings.Default.Duration,
                "Older movement saves keep their tuning and receive the default roll");
        }

        private static void VerifyActionRules(PracticeGame game, Action<bool, string> check)
        {
            game.ResetTrial();
            check(game.BeginCharge() && game.TryRoll(Vector3.back) && !game.IsCharging,
                "A ground roll can cancel a sword charge");
            game.ResetTrial();
            game.CastForward();
            check(!game.TryRoll(Vector3.back), "The sword windup cannot be canceled by a ground roll");
            game.Simulate(game.ActiveSettings.Windup + .01f, Vector3.zero);
            check(game.IsCasting && game.TryRoll(Vector3.back) && !game.IsCasting,
                "Sword recovery can be canceled into a roll");
            game.ResetTrial();
            game.SelectGun(GunKind.Pistol);
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            Vector3 target = hero.position + hero.forward * 6f;
            check(game.TryRoll(Vector3.back) && !game.TryFireGun(target) && !game.TryReloadGun()
                && game.GunShotCount == 0, "A gun-equipped roll temporarily commits the hands and prevents firing or reload");
            game.Simulate(game.CurrentRoll.Duration, Vector3.zero);
            check(game.TryFireGun(target), "A gun can fire immediately once the ground roll ends");
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
        }

        internal static void SetupEnemy(PracticeGame game, int index)
        {
            game.SetMonstersEnabled(true);
            game.ResetTrial();
            int other = 1 - index;
            game.Encounter.Hurt(other, game.Encounter[other].MaxHealth);
        }

        internal static int FindContact(PracticeGame game, int index)
        {
            SetupEnemy(game, index);
            for (int i = 1; i <= 550; i++)
            {
                game.Simulate(Step, Vector3.zero);
                if (game.PlayerHealth < PracticeGame.MaxHealth) return i;
            }
            return 0;
        }

        private static void VerifyAttack(PracticeGame game, int index, int damage, Action<bool, string> check)
        {
            int at = FindContact(game, index);
            string name = game.Encounter[index].Kind.ToString();
            check(at > 19 && game.PlayerHealth == 100 - damage, $"A real {name} attack hits the stationary control at tick {at}");
            CheckAttackWindow(game, index, at, .05f, .27f, true, damage, name, check);
            CheckAttackWindow(game, index, at, .26f, .44f, false, damage, name, check);
            CheckAttackWindow(game, index, at, 0f, .045f, false, damage, name, check);
        }

        private static void CheckAttackWindow(PracticeGame game, int index, int hitTick, float open, float close,
            bool protectedHit, int damage, string name, Action<bool, string> check)
        {
            MovementSettings motion = MovementSettings.Default;
            motion.Roll.Distance = .25f; // Stay in the attack path so motion by itself cannot pass this test.
            motion.Roll.InvulnerableFrom = open;
            motion.Roll.InvulnerableUntil = close;
            game.MotionSettings = motion;
            SetupEnemy(game, index);
            for (int i = 0; i < hitTick - 18; i++) game.Simulate(Step, Vector3.zero);
            check(game.TryRoll(-game.Encounter[index].AttackForward), $"Roll starts before {name} contact with window {open:F3}–{close:F3}");
            game.Simulate(.40f, Vector3.zero);
            check(protectedHit
                    ? game.PlayerHealth == 100 && game.RollAvoidedHits == 1 && game.IsRolling && !game.IsStunned
                    : game.PlayerHealth == 100 - damage && game.RollAvoidedHits == 0 && !game.IsRolling,
                $"{name} contact during a roll applies the precise {open:F3}–{close:F3} immunity window");
        }
    }
}
