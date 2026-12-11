using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public static class EnemyDecisionChecks
    {
        public static void Run()
        {
            var archetype = AssetDatabase.LoadAssetAtPath<EnemyArchetype>("Assets/Settings/EnemyArchetypes/RangedSentry.asset");
            Require(archetype && archetype.Behavior && archetype.Logic, "远程哨兵样例资产与两张图");
            var fixture = new GameObject("敌人行为验证");
            var layout = ScriptableObject.CreateInstance<LevelLayout>();
            try
            {
                var player = CreateChild<FighterArt>(fixture.transform, "玩家");
                var dummy = CreateChild<DummyArt>(fixture.transform, "木桩");
                var camera = CreateChild<Camera>(fixture.transform, "相机");
                player.Build();
                dummy.Build();
                var level = fixture.AddComponent<PracticeLevel>();
                layout.Data.Elements = new[]
                {
                    new LevelElement { Id = "player", Kind = LevelElementKind.PlayerSpawn },
                    new LevelElement { Id = "sentry-a", Kind = LevelElementKind.EnemySpawn, Enemy = archetype, Position = Vector3.forward * 5.5f },
                    new LevelElement { Id = "sentry-b", Kind = LevelElementKind.EnemySpawn, Enemy = archetype, Position = -Vector3.forward * 5.5f }
                };
                level.Configure(layout);
                var game = fixture.AddComponent<PracticeGame>();
                game.Initialize(player.transform, dummy.transform, camera, player, dummy,
                    AssetDatabase.LoadAssetAtPath<SlashDefinition>("Assets/Settings/Slash.asset"), false, level);
                game.TrialGraphIds[archetype.Behavior] = "sentry-behavior";
                game.TrialGraphIds[archetype.Logic] = "sentry-logic";
                var input = new TrialControlTake { MonitoredSpawn = "sentry-a", MonitoredGeneration = 1, MonitorStep = 1 };
                for (int i = 0; i < 96; i++) input.Frames.Add(new TrialControlFrame { Delta = 1f / 120f, Monsters = true });
                var request = new WorkbenchTrialRequest
                {
                    Action = "Horizontal", AuthoredLevel = true, SettingsJson = game.ExportSettingsJson()
                };
                string setup = JsonUtility.ToJson(request);
                string setupVersion = WorkbenchTrials.CheckableTrialVersion(request, layout, "Assets/Scenes/Practice.unity");
                request.Replay = input;
                Require(JsonUtility.ToJson(request) == setup, "请求签名独立于已录制输入");
                Require(WorkbenchTrials.CheckableTrialVersion(request, layout, "Assets/Scenes/Practice.unity") == setupVersion,
                    "重放附加输入不会改变环境签名");
                Require(game.BeginWorkbenchTrial(request), "启动旧阈值回放");
                for (int i = 0; i < input.Frames.Count; i++) game.StepTrialInput();
                var baseline = game.EnemyDecisions.Where(entry => entry.Kind != EnemyDecisionKind.Applied).ToArray();
                var old = baseline.First(entry => entry.Kind == EnemyDecisionKind.Condition && entry.Detail == "TooClose");
                Require(Mathf.Abs(old.Left - 5.5f) < .001f && Mathf.Abs(old.Right - 4.698f) < .001f && !old.Result,
                    "旧哨兵在 5.5 米距离没有选中后跳");
                Require(baseline.All(entry => entry.Spawn == "sentry-a"), "仅记录选中的首次生成实例");
                Require(baseline.Any(entry => entry.Kind == EnemyDecisionKind.Skipped && entry.Node == "retreat-do"), "失败条件短路后跳任务");
                Require(game.BeginWorkbenchTrial(request), "以相同输入再次启动");
                for (int i = 0; i < input.Frames.Count; i++) game.StepTrialInput();
                Require(WorkbenchTrials.FirstEnemyDecisionDifference(baseline, game.EnemyDecisions.ToArray()) < 0, "相同版本相同输入会得到一致的决策");

                var changed = layout.Data.Elements[1];
                changed.OverrideRetreatRange = true;
                changed.RetreatRange = 6f;
                layout.Data.Elements[1] = changed;
                Require(WorkbenchTrials.CheckableTrialVersion(request, layout, "Assets/Scenes/Practice.unity") == setupVersion,
                    "仅后跳阈值变化仍允许同输入比较");
                changed.Position += Vector3.forward;
                layout.Data.Elements[1] = changed;
                Require(WorkbenchTrials.CheckableTrialVersion(request, layout, "Assets/Scenes/Practice.unity") != setupVersion,
                    "改变出生点初态会使比较不可用");
                changed.Position -= Vector3.forward;
                layout.Data.Elements[1] = changed;
                level.Configure(layout);
                game.BindWorkbenchEnemyArchetypes(enemy => enemy);
                game.SetWorkbenchGraphs(null, null, null);
                Require(game.BeginWorkbenchTrial(request), "启动单实例覆盖回放");
                for (int i = 0; i < input.Frames.Count; i++) game.StepTrialInput();
                var current = game.EnemyDecisions.ToArray();
                int first = WorkbenchTrials.FirstEnemyDecisionDifference(baseline, current);
                Require(first > 0 && current[first].Detail == "TooClose" && current[first].Result &&
                    Mathf.Abs(current[first].Left - 5.5f) < .001f && current[first].Right == 6f, "首差指向真实条件的 5.5 < 6");
                Require(current.Any(entry => entry.Kind == EnemyDecisionKind.Skipped && entry.Node == "attack-if0"), "后跳选中后低优先分支未求值");
                Require(Mathf.Abs(game.Encounter[1].RetreatRange - old.Right) < .001f, "另一处同原型出生点仍使用派生值");

                Require(game.BeginWorkbenchTrial(request), "启动仅此试招应用测试");
                Require(game.QueueTrialRetreat("sentry-a", 0f) && game.RetreatApplicationPending("sentry-a"), "零值阈值等待安全步");
                game.StepTrialInput();
                Require(game.ThresholdApplications.Count == 1 && game.ThresholdApplications[0].Step == 1 &&
                    game.Encounter[0].RetreatRange == 0f && layout.Data.Elements[1].RetreatRange == 6f, "零值应用记录步号，资产值不变");

                game.BreakGraph = "sentry-behavior";
                game.BreakNode = "retreat-if0";
                Require(game.BeginWorkbenchTrial(request), "启动断点验证");
                for (int i = 0; i < input.Frames.Count && !game.Paused; i++) game.TickControls(1f / 120f);
                Require(game.Paused && game.BreakHit is EnemyDecision hit && hit.Spawn == "sentry-a" && hit.Generation == 1,
                    "节点进入断点只暂停监视实例");
                game.Encounter.Hurt(0, 1, Vector3.forward);
                Require(game.EnemyDecisions.Any(entry => entry.Kind == EnemyDecisionKind.Interrupted && entry.Detail.Contains("受击硬直")), "硬直原因被记录");
                game.Encounter.Reset(Vector3.zero);
                Require(game.Encounter[0].SpawnGeneration == 2 && game.BreakHit.Value.Generation == 1, "重生拥有新生成序号，保留原断点快照");

                game.SetDecisionBreakpoint("sentry-logic", "guard", EnemyBreakpointTrigger.StateTransition);
                Require(game.BeginWorkbenchTrial(request), "启动状态过渡断点验证");
                for (int i = 0; i < input.Frames.Count && !game.Paused; i++) game.TickControls(1f / 120f);
                Require(game.Paused && game.BreakHit is EnemyDecision transition && transition.Kind == EnemyDecisionKind.Transition &&
                    transition.Node == "guard" && transition.Spawn == "sentry-a", "在选中哨兵离开 guard 的真实转移时暂停");

                for (int i = 0; i < 360; i++) input.Frames.Add(new TrialControlFrame { Delta = 1f / 120f, Monsters = true });
                game.SetDecisionBreakpoint("sentry-behavior", "retreat-if0", EnemyBreakpointTrigger.ConditionChanged);
                Require(game.BeginWorkbenchTrial(request), "启动条件变化断点验证");
                Require(game.QueueTrialRetreat("sentry-a", 0f), "从有效原阈值切换到只失败条件");
                for (int i = 0; i < 100 && !game.EnemyDecisions.Any(e => e.Detail == "TooClose"); i++) game.TickControls(1f / 120f);
                Require(!game.Paused && game.BreakHit == null && game.EnemyDecisions.Any(e => e.Detail == "TooClose" && !e.Result),
                    "第一次条件失败只建立基准");
                Require(game.QueueTrialRetreat("sentry-a", 30f), "应用能使条件结果变化的阈值");
                for (int i = 0; i < 300 && !game.Paused; i++) game.TickControls(1f / 120f);
                Require(game.Paused && game.BreakHit is EnemyDecision condition && condition.Kind == EnemyDecisionKind.Condition &&
                    condition.Result && condition.Right == 30f && condition.Spawn == "sentry-a", "监视实例的条件从失败改为成立时暂停");
                Debug.Log("BLADELAB_ENEMY_DECISIONS_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
                UnityEngine.Object.DestroyImmediate(layout);
            }
        }

        private static T CreateChild<T>(Transform parent, string name) where T : Component
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.AddComponent<T>();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("38 号敌人决策验收失败 · " + message);
        }
    }
}
