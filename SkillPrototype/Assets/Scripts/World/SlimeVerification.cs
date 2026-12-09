using System;
using UnityEngine;

namespace BladeLab
{
    internal static class SlimeVerification
    {
        public static void Run(PracticeGame game, Action<bool, string> check)
        {
            game.Paused = true;
            game.SetMonstersEnabled(true);
            SlimeEncounter encounter = game.Encounter;
            try
            {
                VerifyHopper(encounter, check);
                VerifySpitter(encounter, check);
                VerifyLifecycle(encounter, check);
                VerifyStepPartition(encounter, check);
            }
            finally
            {
                game.SetMonstersEnabled(true);
                game.ResetTrial();
            }
        }

        private static void VerifyHopper(SlimeEncounter encounter, Action<bool, string> check)
        {
            int hits = 0;
            Action<int, Vector3> count = (damage, _) => { if (damage == 18) hits++; };
            Vector3 ground = Vector3.zero;
            encounter.Reset(ground);
            Vector3 spawn = encounter[0].Position;
            encounter.Tick(.58f, ground, ground, count);
            check(encounter[0].Phase == SlimePhase.Approach && encounter[0].HopHeight > .2f
                && Vector3.Distance(spawn, encounter[0].Position) > .15f,
                "Hopper gains height and advances during approach");
            check(UntilPhase(encounter, 0, SlimePhase.Telegraph, ground, count), "Hopper warns before lunging");
            check(hits == 0, "Hopper approach and warning deal no damage");
            Vector3 aim = encounter[0].AttackForward;
            Vector3 side = Vector3.Cross(Vector3.up, aim) * 1.8f;
            encounter.Tick(.24f, ground, side, count);
            check(encounter[0].Phase == SlimePhase.Telegraph && encounter[0].AttackForward == aim,
                "Hopper locks its warning when the player dodges");
            check(UntilPhase(encounter, 0, SlimePhase.Recover, side, count) && hits == 0,
                "Lateral dodge avoids the hopper lunge");

            encounter.Reset(ground);
            check(UntilPhase(encounter, 0, SlimePhase.Recover, ground, count) && hits == 1,
                "Stationary fighter is hit exactly once by the lunge");

            encounter.Reset(ground);
            hits = 0;
            check(UntilPhase(encounter, 0, SlimePhase.Telegraph, ground, count), "Hopper prepares the next lunge");
            Vector3 high = Vector3.up * .85f;
            check(UntilPhase(encounter, 0, SlimePhase.Recover, high, count) && hits == 0,
                "Airborne fighter clears the low hopper lunge");
        }

        private static void VerifySpitter(SlimeEncounter encounter, Action<bool, string> check)
        {
            int hits = 0;
            Action<int, Vector3> count = (damage, _) => { if (damage == 13) hits++; };
            Vector3 ground = Vector3.zero;
            encounter.Reset(ground);
            check(UntilPhase(encounter, 1, SlimePhase.Telegraph, ground, count), "Spitter approaches and warns");
            Vector3 aim = encounter[1].AttackForward;
            Vector3 side = Vector3.Cross(Vector3.up, aim) * 1.6f;
            encounter.Tick(.65f, ground, side, count);
            check(encounter[1].Phase == SlimePhase.Telegraph && encounter[1].AttackForward == aim
                && encounter.OrbCount == 0, "Spitter uses a longer locked warning");
            check(UntilPhase(encounter, 1, SlimePhase.Recover, side, count) && encounter.OrbCount == 1 && hits == 0,
                "Goo launches after the warning and travels before it can hit");
            encounter.Tick(1.08f, side, side, count);
            check(hits == 0 && encounter.OrbCount == 0, "Lateral dodge avoids the traveling goo");

            encounter.Reset(ground);
            check(UntilPhase(encounter, 1, SlimePhase.Recover, ground, count) && hits == 0,
                "Spitting does not deal damage at launch");
            encounter.Tick(1.08f, ground, ground, count);
            check(hits == 1, "Traveling goo hits a stationary fighter once");

            encounter.Reset(ground);
            hits = 0;
            check(UntilPhase(encounter, 1, SlimePhase.Recover, ground, count), "Spitter launches again after reset");
            Vector3 high = Vector3.up * .85f;
            encounter.Tick(1.08f, high, high, count);
            check(hits == 0 && encounter.OrbCount == 0, "Jump height clears the goo's swept path");
        }

        private static void VerifyLifecycle(SlimeEncounter encounter, Action<bool, string> check)
        {
            Vector3 ground = Vector3.zero;
            encounter.Reset(ground);
            check(UntilPhase(encounter, 1, SlimePhase.Recover, ground, null) && encounter.OrbCount == 1,
                "Encounter has an active orb before reset");
            encounter.Reset(ground);
            encounter.Tick(.30f, ground, ground, (_, _) => throw new InvalidOperationException("Ghost attack after reset"));
            check(encounter.OrbCount == 0 && encounter[0].Phase == SlimePhase.Idle && encounter[1].Phase == SlimePhase.Idle,
                "Reset clears projectiles and restarts both slimes");

            check(encounter.Hurt(0, encounter[0].MaxHealth) && !encounter[0].Alive
                && encounter[0].Phase == SlimePhase.Dead && !encounter.Hurt(0, 1),
                "Lethal damage defeats the hopper and removes it as a valid target");
            encounter.Tick(3f, ground, ground, null);
            check(!encounter[0].Alive, "Dead slime stays out through the respawn delay");
            encounter.Tick(1.25f, ground, ground, null);
            check(encounter[0].Alive && encounter[0].Health == encounter[0].MaxHealth,
                "Slime returns at full health after its respawn delay");

            encounter.Reset(ground);
            check(UntilPhase(encounter, 1, SlimePhase.Recover, ground, null) && encounter.OrbCount == 1,
                "Encounter has an active orb before disabling");
            encounter.SetEnabled(false);
            encounter.Tick(2f, ground, ground, (_, _) => throw new InvalidOperationException("Ghost attack after disable"));
            check(!encounter.Enabled && encounter.OrbCount == 0 && !encounter.Hurt(0, 1),
                "Disabled encounter has no live projectiles or attackable slimes");
            encounter.SetEnabled(true);
        }

        private static void VerifyStepPartition(SlimeEncounter encounter, Action<bool, string> check)
        {
            Vector3 ground = Vector3.zero;
            int damage = 0;
            Action<int, Vector3> count = (amount, _) => damage += amount;
            encounter.Reset(ground);
            encounter.Tick(3.2f, ground, ground, count);
            int damageInOneCall = damage;
            Vector3 endPosition = encounter[0].Position;
            SlimePhase endPhase = encounter[1].Phase;

            damage = 0;
            encounter.Reset(ground);
            for (int i = 0; i < 320; i++)
                encounter.Tick(.01f, ground, ground, count);
            check(damage == damageInOneCall && damage > 0 && Vector3.Distance(encounter[0].Position, endPosition) < .01f
                && encounter[1].Phase == endPhase, "Large and small time steps agree on slime attacks");
        }

        private static bool UntilPhase(SlimeEncounter encounter, int slime, SlimePhase phase, Vector3 player,
            Action<int, Vector3> damage)
        {
            for (int i = 0; i < 340 && encounter[slime].Phase != phase; i++)
                encounter.Tick(.01f, player, player, damage);
            return encounter[slime].Phase == phase;
        }
    }
}
