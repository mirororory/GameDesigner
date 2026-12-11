using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchCollisionChecks
    {
        public static void Run()
        {
            CheckShapeSweep();
            CheckEnemyBoneBinding();
            CheckSentryReplay();
            WorkbenchViewport.VerifyClippingScan();
            Debug.Log("WORKBENCH_COLLISION_CHECKS_OK");
        }

        private static void CheckEnemyBoneBinding()
        {
            var fixture = new GameObject("受击骨骼验证");
            var archetype = ScriptableObject.CreateInstance<EnemyArchetype>();
            try
            {
                var model = ArenaArtParts.Child(fixture.transform, "模型");
                var spine = ArenaArtParts.Child(model.transform, "Spine");
                ArenaArtParts.Child(spine.transform, "Head").transform.localPosition = Vector3.up * 1.2f;
                archetype.ModelPrefab = model;
                var actor = ArenaArtParts.Child(fixture.transform, "敌人").AddComponent<SlimeArt>();
                actor.Build(SlimeKind.Spitter, archetype);
                Require(CombatShapeAuthoring.EnemyAnchors(archetype).Contains("Model/Spine/Head"),
                    "模型骨骼应列入受击体绑定菜单");
                var head = actor.CollisionAnchor("Model/Spine/Head");
                Require(head && head.parent.name == "Spine" && !actor.CollisionAnchor("Model/Missing"),
                    "运行时必须解析实际模型的指定骨骼，并明确缺失绑定");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
                UnityEngine.Object.DestroyImmediate(archetype);
            }
        }

        private static void CheckShapeSweep()
        {
            var ball = CombatShape.Create(CombatShapeKind.Sphere, "高速箭");
            ball.Radius = .04f;
            var wall = CombatShape.Create(CombatShapeKind.Box, "薄墙");
            wall.Size = new Vector3(.025f, 2f, 2f);
            var blocker = new CombatShapePose(wall, Vector3.zero, Quaternion.identity);
            var previous = new CombatShapePose(ball, Vector3.left * 4f, Quaternion.identity);
            var next = new CombatShapePose(ball, Vector3.right * 4f, Quaternion.identity);
            Require(CombatShapeQuery.Sweep(previous, next, blocker, blocker, out var wallContact) &&
                wallContact.Fraction is > .48f and < .51f, "高速弹体必须命中两步之间的薄墙");
            var aboveStart = new CombatShapePose(ball, Vector3.left * 4f + Vector3.up * 2f, Quaternion.identity);
            var aboveEnd = new CombatShapePose(ball, Vector3.right * 4f + Vector3.up * 2f, Quaternion.identity);
            Require(!CombatShapeQuery.Sweep(aboveStart, aboveEnd, blocker, blocker, out _), "超过墙顶的箭不应被拦截");
            var cross = new CombatShapePose(ball, Vector3.zero, Quaternion.identity);
            Require(CombatShapeQuery.Sweep(cross, cross, blocker, blocker, out var start) && start.Fraction == 0f,
                "起点已重叠必须在同一步报告");
            var blade = CombatShape.Create(CombatShapeKind.Capsule, "旋转斧柄");
            blade.Radius = .05f;
            blade.Height = 2f;
            var bladeStart = new CombatShapePose(blade, Vector3.zero, Quaternion.Euler(0f, 0f, -70f));
            var bladeEnd = new CombatShapePose(blade, Vector3.zero, Quaternion.Euler(0f, 0f, 70f));
            var target = new CombatShapePose(ball, Vector3.up * .85f, Quaternion.identity);
            Require(CombatShapeQuery.Sweep(bladeStart, bladeEnd, target, target, out var swing) &&
                swing.Fraction is > .2f and < .8f, "旋转刃必须捕捉到端点之间的接触");
        }

        private static void CheckSentryReplay()
        {
            var source = AssetDatabase.LoadAssetAtPath<LevelLayout>(WorkbenchTrials.SentryRoomPath);
            var fixture = new GameObject("碰撞与回放验证");
            var levelCopy = UnityEngine.Object.Instantiate(source);
            try
            {
                var player = ArenaArtParts.Child(fixture.transform, "玩家").AddComponent<FighterArt>();
                var dummy = ArenaArtParts.Child(fixture.transform, "木桩").AddComponent<DummyArt>();
                var camera = ArenaArtParts.Child(fixture.transform, "相机").AddComponent<Camera>();
                player.Build();
                dummy.Build();
                var level = fixture.AddComponent<PracticeLevel>();
                var game = fixture.AddComponent<PracticeGame>();
                int sentryIndex = Array.FindIndex(levelCopy.Data.Elements, e => e.Id == WorkbenchTrials.SentrySpawnId);
                Require(sentryIndex >= 0, "三敌训练室需要哨兵出生点");
                var spawn = levelCopy.Data.Elements[sentryIndex];
                spawn.ActorCollision = CombatBody.Create(.35f, 1.5f);
                spawn.OverrideCollision = true;
                var chest = CombatShape.Create(CombatShapeKind.Sphere, "胸部", "Root");
                chest.Radius = .45f;
                chest.Center = Vector3.up * 3f;
                string chestId = chest.Id;
                spawn.ActorCollision.Hurtboxes = new[] { chest };
                levelCopy.Data = levelCopy.Data.Copy();
                levelCopy.Data.Elements[sentryIndex] = spawn;
                level.Configure(levelCopy);
                game.Initialize(player.transform, dummy.transform, camera, player, dummy,
                    AssetDatabase.LoadAssetAtPath<SlashDefinition>("Assets/Settings/Slash.asset"), false, level);
                var data = PracticeSettingsData.FromShared(SlashSettings.Default, false);
                var settings = data.Get(SwordMove.Horizontal);
                settings.Windup = .06f;
                settings.LightStepDistance = 0f;
                var axe = CombatShape.Create(CombatShapeKind.Sphere, "斧刃", "Root");
                axe.Center = new Vector3(0f, .85f, 1.68f);
                axe.Radius = .35f;
                settings.Score = new ActionScore
                {
                    UseAttackShapes = true, CustomHits = true,
                    Hits = new[] { new ActionHitWindow { FollowContact = false, Start = .06f, End = .14f, AttackShapes = new[] { axe } } }
                };
                data.Set(SwordMove.Horizontal, settings);
                var request = new WorkbenchTrialRequest
                {
                    Action = "Horizontal", AuthoredLevel = true, SentryCollisionTake = true,
                    SentryBaselineSpawn = WorkbenchTrials.SentrySpawnId, SettingsJson = JsonUtility.ToJson(data)
                };
                Require(game.BeginWorkbenchTrial(request), "可启动真实三敌训练室的固定输入碰撞试招");
                var take = game.LastTake;
                Play(game, take);
                Require(!game.CollisionTrace.Any(c => c.Target == spawn.Id && c.Outcome == CombatContactOutcome.Hit),
                    "受击体移高时应擦过哨兵");
                var frozenTrace = game.CollisionTrace.ToArray();
                request.Replay = take;
                Require(game.BeginWorkbenchTrial(request), "原版本必须能复用同一段输入");
                Play(game, take);
                Require(game.CollisionTrace.Count == frozenTrace.Length &&
                    game.CollisionTrace.Zip(frozenTrace, WorkbenchTrials.SameContact).All(match => match),
                    "原版本接触记录需可重复");

                chest.Center = Vector3.up * .85f;
                spawn.ActorCollision.Hurtboxes[0] = chest;
                levelCopy.Data.Elements[sentryIndex] = spawn;
                level.Configure(levelCopy);
                game.BindWorkbenchEnemyArchetypes(enemy => enemy);
                Require(game.BeginWorkbenchTrial(request), "当前草稿必须能复用同一段输入");
                Play(game, take);
                var hits = game.CollisionTrace.Where(c => c.Target == spawn.Id && c.Outcome == CombatContactOutcome.Hit).ToArray();
                Require(hits.Length == 1 && hits[0].HpBefore > hits[0].HpAfter &&
                    (hits[0].Hurt == chestId || hits[0].Hurt == chest.Label),
                    "调整后必须命中哨兵胸部且同一命中组只扣一次血");

                var world = fixture.AddComponent<PracticeEnvironment>();
                var floor = ArenaArtParts.Child(fixture.transform, "地面").AddComponent<BoxCollider>();
                floor.transform.position = spawn.Position + Vector3.down * .25f;
                floor.size = new Vector3(40f, .5f, 40f);
                var wall = ArenaArtParts.Child(fixture.transform, "近战遮挡").AddComponent<BoxCollider>();
                wall.transform.position = spawn.Position + Vector3.up * .85f;
                wall.size = new Vector3(.5f, 1.5f, .5f);
                world.ConfigureBlockers(new[]
                {
                    new LevelCollisionBlocker { BlockerId = "floor", Collider = floor, Channels = LevelCollisionChannel.Movement },
                    new LevelCollisionBlocker { BlockerId = "thin-wall", Collider = wall, Channels = LevelCollisionChannel.Melee }
                });
                Physics.SyncTransforms();
                game.SetEnvironment(world);
                Require(game.BeginWorkbenchTrial(request), "改变关卡碰撞规则后可重放");
                Play(game, take);
                Require(game.CollisionTrace.Any(c => c.Blocker == "thin-wall" && c.Outcome == CombatContactOutcome.Occluded) &&
                    !game.CollisionTrace.Any(c => c.Target == spawn.Id && c.Outcome == CombatContactOutcome.Hit),
                    "同帧接触墙与受击体时，墙优先");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
                UnityEngine.Object.DestroyImmediate(levelCopy);
            }
        }

        private static void Play(PracticeGame game, TrialControlTake take)
        {
            foreach (var _ in take.Frames) game.StepTrialInput();
            Require(game.ReplayCompleted, "固定输入必须重放完整");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
