using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class SlimeImpactVerification
    {
        private const float Tick = 1f / 120f;

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            string settings = game.ExportSettingsJson();
            bool monsters = game.MonstersEnabled;
            bool paused = game.Paused;
            game.EndPosePreview();
            game.SetMonstersEnabled(true);
            game.Paused = true;
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            SlimeArt[] gel = game.GetComponentsInChildren<SlimeArt>();
            try
            {
                float tap = CheckBlade(game, hero, gel, SwordMove.Horizontal, false, check);
                float charged = CheckBlade(game, hero, gel, SwordMove.Horizontal, true, check);
                check(tap > .40f && charged > 1.20f && charged > tap * 2.4f,
                    $"Full charge knocks a live slime much farther than a tap ({tap:F2} m → {charged:F2} m)");
                CheckBlade(game, hero, gel, SwordMove.Vertical, false, check);
                CheckBlade(game, hero, gel, SwordMove.Thrust, false, check);
                CheckBlade(game, hero, gel, SwordMove.Wave, false, check);
                CheckBlade(game, hero, gel, SwordMove.Wave, true, check);
                CheckSpin(game, hero, gel, check);
                CheckWallAndInterruption(game, gel, check);
            }
            finally
            {
                game.ImportSettingsJson(settings);
                game.SelectMove(SwordMove.Horizontal);
                game.SetMonstersEnabled(monsters);
                game.ResetTrial();
                game.Paused = paused;
            }
        }

        private static float CheckBlade(PracticeGame game, Transform hero, SlimeArt[] gel,
            SwordMove move, bool charge, Action<bool, string> check)
        {
            game.SelectMove(move);
            game.ResetTrial();
            var sample = game.Settings;
            sample.Windup = .12f;
            sample.ChargeSeconds = .20f;
            sample.Damage = 12;
            sample.FullChargeMultiplier = 2f;
            sample.Radius = 2.2f;
            game.Settings = sample;
            var slime = game.Encounter[0];
            Vector3 direction = new Vector3(.38f, 0f, .92f).normalized;
            hero.position = Vector3.zero;
            gel[0].transform.position = direction * (move == SwordMove.Wave ? 2.40f : 1.55f);
            gel[1].transform.position = new Vector3(-6f, 0f, 4.9f);
            Vector3 start = slime.Position;
            bool cast;
            if (charge)
            {
                cast = game.BeginCharge();
                game.Simulate(sample.ChargeSeconds + .005f, Vector3.zero);
                cast &= game.ReleaseCharge(direction);
            }
            else
                cast = game.TryCast(direction);

            for (int i = 0; i < 115 && slime.Health == slime.MaxHealth; i++)
                game.Simulate(Tick, Vector3.zero);
            bool singleHit = slime.Health == slime.MaxHealth - game.ActiveDamage && slime.Phase == SlimePhase.Stagger;
            game.Simulate(.065f, Vector3.zero);
            Vector3 lean = Vector3.ProjectOnPlane(gel[0].transform.Find("Squash and stretch").up, Vector3.up);
            for (int i = 0; i < 60 && slime.Phase == SlimePhase.Stagger; i++)
                game.Simulate(Tick, Vector3.zero);
            Vector3 displacement = slime.Position - start;
            float distance = displacement.magnitude;
            bool correctDirection = move == SwordMove.Horizontal
                ? Vector3.Dot(displacement.normalized, direction) > .65f &&
                  Vector3.Dot(displacement.normalized, Vector3.Cross(direction, Vector3.up)) > .48f
                : Vector3.Angle(displacement, direction) < 6f;
            check(cast && singleHit && slime.Health == slime.MaxHealth - game.ActiveDamage && distance > (charge ? 1.12f : .36f)
                && correctDirection && Vector3.Dot(lean, displacement.normalized) > .10f,
                $"{move} {(charge ? "charged" : "tap")} makes one hit, directional gel recoil and {distance:F2} m of push");
            return distance;
        }

        private static void CheckSpin(PracticeGame game, Transform hero, SlimeArt[] gel, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Spin);
            game.ResetTrial();
            var sample = game.Settings;
            sample.ChargeSeconds = .20f;
            sample.SpinStaminaPerSecond = 100f;
            sample.Damage = 18;
            sample.FullChargeMultiplier = 2f;
            game.Settings = sample;
            hero.position = Vector3.zero;
            gel[0].transform.position = Vector3.forward * 1.5f;
            gel[1].transform.position = new Vector3(6f, 0f, -4.9f);
            var hopper = game.Encounter[0];
            Vector3 start = hopper.Position;
            bool cast = game.TryCast(Vector3.forward);
            for (int i = 0; i < 114 && hopper.Health == hopper.MaxHealth; i++) game.Simulate(Tick, Vector3.zero);
            bool stagger = game.SpinPhase == SpinStage.Rotating && hopper.Phase == SlimePhase.Stagger;
            game.Simulate(.12f, Vector3.zero);
            float sweepPush = Vector3.Dot(hopper.Position - start, Vector3.forward);
            check(cast && stagger && sweepPush > .19f,
                $"The turning sword knocks a live slime outward during its actual hit ({sweepPush:F2} m)");

            game.Encounter.Reset(hero.position);
            gel[0].transform.position = new Vector3(-6f, 0f, 4.9f);
            gel[1].transform.position = new Vector3(6f, 0f, 4.9f);
            for (int i = 0; i < 168 && game.SpinPhase != SpinStage.Slamming; i++) game.Simulate(Tick, Vector3.zero);
            bool reachedSlam = game.SpinPhase == SpinStage.Slamming;
            game.Encounter.Reset(hero.position);
            gel[0].transform.position = hero.position + Vector3.forward * 1.45f;
            gel[1].transform.position = hero.position + Vector3.back * 1.45f;
            Vector3 front = game.Encounter[0].Position, back = game.Encounter[1].Position;
            game.Simulate(PracticeGame.SpinSlamSeconds(sample) + .14f, Vector3.zero);
            float pushedFront = Vector3.Dot(game.Encounter[0].Position - front, Vector3.forward);
            float pushedBack = Vector3.Dot(game.Encounter[1].Position - back, Vector3.back);
            check(reachedSlam && game.Encounter[0].Health == game.Encounter[0].MaxHealth - game.ActiveDamage
                && game.Encounter[1].Health == game.Encounter[1].MaxHealth - game.ActiveDamage && pushedFront > .80f && pushedBack > .80f,
                $"Landing pushes both slimes in opposite directions from its real center ({pushedFront:F2} and {pushedBack:F2} m)");
        }

        private static void CheckWallAndInterruption(PracticeGame game, SlimeArt[] gel, Action<bool, string> check)
        {
            game.ResetTrial();
            var encounter = game.Encounter;
            var hopper = encounter[0];
            Vector3 edge = SlimeMotion.ClampBody(Vector3.right * PracticeGame.ArenaHalfWidth);
            Vector3 start = edge - Vector3.right * .055f;
            Vector3 knockback = new Vector3(1.5f, 0f, .90f);
            gel[0].transform.position = start;
            encounter.Hurt(0, 8, knockback);
            bool bounded = true;
            for (int i = 0; i < 60 && hopper.Phase == SlimePhase.Stagger; i++)
            {
                encounter.Tick(Tick, Vector3.zero, Vector3.zero, null);
                bounded &= hopper.Position.x <= edge.x + .0001f;
            }
            check(bounded && hopper.Phase != SlimePhase.Stagger && Mathf.Abs(hopper.Position.x - edge.x) < .001f
                && Mathf.Abs(hopper.Position.z - .90f) < .01f,
                "A diagonal knockback clips into the arena edge, keeps its tangent and finishes without a rebound teleport");

            encounter.Reset(Vector3.zero);
            gel[1].transform.position = Vector3.forward * 3.5f;
            encounter.Tick(.90f, Vector3.zero, Vector3.zero, null);
            bool telegraph = encounter[1].Phase == SlimePhase.Telegraph;
            encounter.Hurt(1, 10, Vector3.forward * .58f);
            bool stagger = encounter[1].Phase == SlimePhase.Stagger && encounter[1].AttackLength == 0f;
            encounter.Tick(.80f, Vector3.zero, Vector3.zero, null);
            check(telegraph && stagger && encounter.OrbCount == 0,
                "A sword hit interrupts the queued goo shot and replans from the displaced position");

            encounter.Reset(Vector3.zero);
            start = hopper.Position;
            encounter.Hurt(0, hopper.MaxHealth, Vector3.right * 1.4f);
            encounter.Tick(.12f, Vector3.zero, Vector3.zero, null);
            check(!hopper.Alive && hopper.Phase == SlimePhase.Dead && hopper.Position.x - start.x > .88f && !encounter.Hurt(0, 1),
                "The finishing blow still moves the defeated slime while it dissolves and leaves it untargetable");
        }
    }
}
