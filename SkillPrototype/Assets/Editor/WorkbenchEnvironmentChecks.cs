using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static class WorkbenchEnvironmentChecks
    {
        private const string Pending = "BladeLab.CheckEnvironment";
        static WorkbenchEnvironmentChecks()
        {
            if (SessionState.GetBool(Pending, false)) EditorApplication.update += Check;
        }
        public static void Run()
        {
            WorkbenchTerrainScene.Create();
            EditorSceneManager.OpenScene(WorkbenchTerrainScene.Path);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        public static void CheckCollisionChannels()
        {
            var root = new GameObject("Collision check");
            try
            {
                var environment = root.AddComponent<PracticeEnvironment>();
                Vector3 origin = new Vector3(100f, 0f, 100f);
                LevelCollisionBlocker Box(string id, Vector3 centre, Vector3 scale, LevelCollisionChannel channels)
                {
                    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.transform.SetParent(root.transform);
                    box.transform.position = origin + centre;
                    box.transform.localScale = scale;
                    return new LevelCollisionBlocker
                    {
                        BlockerId = id, Collider = box.GetComponent<BoxCollider>(), Channels = channels
                    };
                }
                var floor = Box("floor", new Vector3(0f, -.25f, 3f), new Vector3(12f, .5f, 14f), LevelCollisionChannel.All);
                var fence = Box("fence", new Vector3(0f, 1f, 2f), new Vector3(5f, 2f, .2f), LevelCollisionChannel.Movement);
                fence.Collider.transform.rotation = Quaternion.Euler(0f, 15f, 0f);
                var melee = Box("melee", new Vector3(0f, 1f, 4f), new Vector3(5f, 2f, .1f), LevelCollisionChannel.Melee);
                var shot = Box("shot", new Vector3(0f, 1f, 5f), new Vector3(5f, 2f, .1f), LevelCollisionChannel.Projectile);
                var step = Box("step", new Vector3(4f, .1f, 1.5f), new Vector3(1.5f, .2f, 1f), LevelCollisionChannel.Movement);
                environment.ConfigureBlockers(new[] { floor, fence, melee, shot, step });
                Physics.SyncTransforms();
                Vector3 from = origin + Vector3.up;
                Vector3 to = from + Vector3.forward * 8f;
                Require(environment.Contact(from, to, .04f, LevelCollisionChannel.Melee, out var meleeHit) &&
                    meleeHit.BlockerId == "melee", "Melee picks only its authored blocker");
                Require(environment.Contact(from, to, .04f, LevelCollisionChannel.Projectile, out var shotHit) &&
                    shotHit.BlockerId == "shot" && shotHit.Fraction > meleeHit.Fraction, "Projectile blocker is independent");
                Require(environment.Contact(shot.Collider.transform.position, to, .04f, LevelCollisionChannel.Projectile, out var overlap) &&
                    overlap.Fraction == 0f && overlap.BlockerId == "shot", "Projectile contact catches an initial overlap");
                Vector3 smaller = environment.MoveCapsule(origin, Vector3.forward * 7f, .20f, 1.7f, true, false, false, out var wall);
                Vector3 larger = environment.MoveCapsule(origin, Vector3.forward * 7f, .45f, 1.7f, true, false, false, out _);
                Require(wall.BlockerId == "fence" && smaller.z - larger.z > .22f,
                    "Continuous movement stops at the rotated fence using actor radius");
                Vector3 feet = origin + Vector3.forward * 2f;
                Vector3 resolved = environment.ResolveOverlap(feet, .28f, 1.7f, out var penetration);
                Require(penetration.BlockerId == "fence" && (resolved - feet).magnitude > .28f &&
                    environment.ResolveOverlap(resolved, .28f, 1.7f, out _) == resolved, "Spawn overlap resolves before travel");
                Vector3 slide = environment.MoveCapsule(origin, new Vector3(1.8f, 0f, 3f), .28f, 1.7f, true, false, true, out var slideHit);
                Require(slideHit.BlockerId == "fence" && slide.x > origin.x + .40f && slide.z < origin.z + 2f,
                    "Movement keeps the tangential component at a wall");
                Vector3 stepEnd = environment.MoveCapsule(origin + Vector3.right * 4f, Vector3.forward * 1.5f,
                    .28f, 1.7f, true, true, true, out _);
                Require(Mathf.Abs(stepEnd.y - .20f) < .02f && stepEnd.z > origin.z + 1.4f, "Capsule climbs authored step");
                Debug.Log("WORKBENCH COLLISION CHANNELS VERIFIED");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static void Check()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var scene = UnityEngine.Object.FindObjectOfType<PracticeScene>();
            if (!scene || !scene.Game) return;
            EditorApplication.update -= Check; SessionState.EraseBool(Pending);
            try
            {
                var game = scene.Game;
                game.Paused = true; game.SetMonstersEnabled(false);
                var actor = UnityEngine.Object.FindObjectOfType<FighterArt>().transform;
                game.Simulate(.8f, Vector3.forward);
                Require(actor.position.y > .15f && !game.IsAirborne, "Player climbs the ramp");
                game.TryJump(Vector3.forward); game.Simulate(1.8f, Vector3.forward);
                Require(!game.IsAirborne && Mathf.Abs(actor.position.y) < .03f, "Jump from slope falls and lands on the lower floor");
                game.ResetTrial();
                actor.position = new Vector3(-3, 0, -.3f);
                game.Simulate(.8f, Vector3.forward);
                Require(actor.position.y > .6f && !game.IsAirborne, "Player steps up onto the platform");
                game.Simulate(.9f, Vector3.forward);
                Require(!game.IsAirborne && Mathf.Abs(actor.position.y) < .03f, "Walking off the platform produces a fall and landing");
                game.ResetTrial(); game.Simulate(.45f, Vector3.forward); game.Simulate(1.2f, Vector3.right);
                Require(actor.position.x < 2.65f, "Player stops before the wall");
                Debug.Log("WORKBENCH ACTUAL TERRAIN SCENE VERIFIED");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }
        private static void Require(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException(detail);
            Debug.Log("Terrain verified: " + detail);
        }
    }
}
