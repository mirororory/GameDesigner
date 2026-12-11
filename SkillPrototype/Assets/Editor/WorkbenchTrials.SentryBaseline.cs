using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        internal const string SentryRoomPath = "Assets/Settings/Levels/三敌训练室.asset";
        internal const string SentrySpawnId = "sentry";

        internal static bool StartSentryBaseline(string settingsJson, CombatPresentation presentation, Action begin,
            SwordMove? collisionMove = null)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
            try
            {
                var level = AssetDatabase.LoadAssetAtPath<LevelLayout>(SentryRoomPath);
                if (!level) throw new InvalidOperationException("项目中未找到三敌训练室。");
                var draft = WorkbenchDocumentStore.IsDirty(level) ? WorkbenchDocumentStore.ExistingDraft(level) : null;
                var effective = draft ? draft : level;
                if (effective.Data?.Elements?.Any(e => e.Id == SentrySpawnId && e.Kind == LevelElementKind.EnemySpawn && e.Enemy) != true)
                    throw new InvalidOperationException("三敌训练室缺少远程哨兵出生点。");
                if (!PracticeSettingsData.TryRead(settingsJson, out _))
                    throw new InvalidOperationException("当前战斗草稿的参数无效。");
                var scene = LevelSceneAuthoring.Generate(level, draft);
                var request = CreateRequest((collisionMove ?? SwordMove.Horizontal).ToString(), settingsJson, presentation, default, 0f, default);
                request.AuthoredLevel = true;
                request.SentryBaselineSpawn = SentrySpawnId;
                request.SentryCollisionTake = collisionMove.HasValue;
                SelectedLevel = level;
                begin();
                Launch(request, scene, reuseInput: true, level: level);
                return IsActive;
            }
            catch (Exception error)
            {
                problem = error.Message;
                return false;
            }
        }

        private static bool SaveSentryBaseline()
        {
            if (string.IsNullOrEmpty(ReadRequest()?.SentryBaselineSpawn) ||
                SessionState.GetBool(Session + "ReplayManual", false))
                return false;
            if (game.ReplayCompleted) SaveLastTake(game.LastTake);
            return true;
        }

        public static void VerifySentryBaseline()
        {
            var room = AssetDatabase.LoadAssetAtPath<LevelLayout>(SentryRoomPath);
            var sentry = room.Data.Elements.First(e => e.Id == SentrySpawnId);
            var fixture = new GameObject("三敌训练室试招基准验证");
            try
            {
                var player = ArenaArtParts.Child(fixture.transform, "玩家").AddComponent<FighterArt>();
                var dummy = ArenaArtParts.Child(fixture.transform, "木桩").AddComponent<DummyArt>();
                var camera = ArenaArtParts.Child(fixture.transform, "相机").AddComponent<Camera>();
                player.Build();
                dummy.Build();
                var level = fixture.AddComponent<PracticeLevel>();
                level.Configure(room);
                var game = fixture.AddComponent<PracticeGame>();
                game.Initialize(player.transform, dummy.transform, camera, player, dummy,
                    AssetDatabase.LoadAssetAtPath<SlashDefinition>("Assets/Settings/Slash.asset"), false, level);
                game.TrialGraphIds[sentry.Enemy.Behavior] = "sentry-behavior";
                game.TrialGraphIds[sentry.Enemy.Logic] = "sentry-logic";
                var request = new WorkbenchTrialRequest
                {
                    Action = "Horizontal", AuthoredLevel = true, SentryBaselineSpawn = SentrySpawnId,
                    SettingsJson = game.ExportSettingsJson()
                };
                if (!game.BeginWorkbenchTrial(request) || level.Source != room || game.Encounter.Count != 3 ||
                    game.Encounter.Count > 0 && !Enumerable.Range(0, game.Encounter.Count).All(i => game.Encounter[i].InWorkbenchGroup))
                    throw new InvalidOperationException("未从原三敌训练室启动完整遭遇。");
                if (Mathf.Abs(Vector3.ProjectOnPlane(sentry.Position - game.WorkbenchPlayerPosition, Vector3.up).magnitude - 5.5f) > .001f)
                    throw new InvalidOperationException("玩家未放置到哨兵的 5.5 米处。");
                var take = game.LastTake;
                for (int i = 0; i < take.Frames.Count; i++) game.StepTrialInput();
                var first = game.EnemyDecisions.First(e => e.Kind == EnemyDecisionKind.Condition && e.Detail == "TooClose");
                if (!game.ReplayCompleted || first.Spawn != SentrySpawnId || Mathf.Abs(first.Left - 5.5f) > .001f ||
                    Mathf.Abs(first.Right - 4.698f) > .001f || first.Result)
                    throw new InvalidOperationException("固定输入未复现旧哨兵在 5.5 米处的后跳判断。");
                request.Replay = take;
                if (!game.BeginWorkbenchTrial(request)) throw new InvalidOperationException("固定输入无法用于再次试招。");
                for (int i = 0; i < take.Frames.Count; i++) game.StepTrialInput();
                var replayed = game.EnemyDecisions.First(e => e.Kind == EnemyDecisionKind.Condition && e.Detail == "TooClose");
                if (first.Step != replayed.Step || first.Left != replayed.Left || first.Right != replayed.Right || first.Result != replayed.Result)
                    throw new InvalidOperationException("使用同段固定输入重放得到不同判断。");
                Debug.Log("WORKBENCH_SENTRY_BASELINE_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }
    }
}
