using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        private const string TakePath = "Library/BladeLabTrialControlTake.json";
        private static TrialControlTake ReadSavedTake() => File.Exists(TakePath)
            ? JsonUtility.FromJson<TrialControlTake>(File.ReadAllText(TakePath)) : null;

        private static void SaveLastTake(TrialControlTake take)
        {
            if (take?.Frames == null || take.Frames.Count == 0) return;
            take.ScenePath = SessionState.GetString(Session + "ActiveScenePath", "");
            take.SceneVersion = SessionState.GetString(Session + "SceneVersion", "");
            take.RequestJson = SessionState.GetString(Session + "Request", "");
            take.LoadoutJson = SessionState.GetString(Session + "GraphLoadout", "");
            take.ComparisonVersion = SessionState.GetString(Session + "ComparisonVersion", "");
            take.Revision = game.TrialDraftRevision;
            take.MonitoredSpawn = game.MonitoredSpawn;
            take.MonitoredGeneration = game.MonitoredGeneration;
            take.MonitorStep = game.MonitorStep;
            take.Decisions = game.EnemyDecisions.Where(e => e.Spawn == take.MonitoredSpawn && e.Generation == take.MonitoredGeneration &&
                e.Step >= take.MonitorStep && e.Kind != EnemyDecisionKind.Applied).ToArray();
            take.DecisionsTruncated = game.FirstDroppedDecision is EnemyDecision dropped && dropped.Step >= take.MonitorStep;
            take.Applications = game.ThresholdApplications.ToArray();
            take.Contacts = game.CollisionTrace.ToArray();
            take.ContactsTruncated = game.CollisionTraceTruncated;
            File.WriteAllText(TakePath + ".tmp", JsonUtility.ToJson(take));
            if (File.Exists(TakePath)) File.Replace(TakePath + ".tmp", TakePath, null);
            else File.Move(TakePath + ".tmp", TakePath);
        }

        private static void DrawReplayTake(string settings, CombatPresentation presentation)
        {
            if (!File.Exists(TakePath)) return;
            bool original = GUILayout.Button("按上次试玩版本重放手动输入", WorkbenchChrome.Standard);
            bool current = GUILayout.Button("按当前草稿重放同一段手动输入", WorkbenchChrome.Standard);
            if (original || current) ReplaySavedTake(original, settings, presentation);
        }

        internal static void ReplaySavedTake(bool original, string settings, CombatPresentation presentation)
        {
            var take = ReadSavedTake();
            if (string.IsNullOrEmpty(take?.LoadoutJson) || string.IsNullOrEmpty(take.RequestJson))
            {
                problem = "旧录制缺少初态和依赖版本。原事件仍可回看，请重新录制比较基准。";
                return;
            }
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(take.ScenePath);
            var request = JsonUtility.FromJson<WorkbenchTrialRequest>(take.RequestJson);
            if (request == null) { problem = "原试招请求损坏，请重新录制。"; return; }
            request.Replay = take;
            var baselineLoadout = JsonUtility.FromJson<GraphLoadout>(take.LoadoutJson);
            LevelLayout level = null;
            try
            {
                if (request.AuthoredLevel)
                {
                    level = AssetDatabase.LoadAssetAtPath<LevelLayout>(AssetDatabase.GUIDToAssetPath(baselineLoadout.Level?.Guid ?? ""));
                    if (!level) throw new InvalidOperationException("原关卡资产缺失，请重新录制。");
                    if (original && ReplayDependencyVersion(request, take.LoadoutJson, take.ScenePath) != take.SceneVersion)
                        throw new InvalidOperationException("原试玩的外部依赖已改变。可以用当前草稿重放，原记录仍可回看。");
                    if (!original)
                        scene = LevelSceneAuthoring.Generate(level, WorkbenchDocumentStore.IsDirty(level) ? WorkbenchDocumentStore.ExistingDraft(level) : null);
                    else
                    {
                        var previous = ScriptableObject.CreateInstance<LevelLayout>();
                        try
                        {
                            EditorJsonUtility.FromJsonOverwrite(baselineLoadout.Level.Json, previous);
                            scene = LevelSceneAuthoring.Generate(level, previous, replay: true);
                        }
                        finally { UnityEngine.Object.DestroyImmediate(previous); }
                    }
                }
                if (!scene) throw new InvalidOperationException("原试招场景已移动，请重新录制。");
                if (original && !request.AuthoredLevel && ReplayDependencyVersion(request, take.LoadoutJson, take.ScenePath) != take.SceneVersion)
                    throw new InvalidOperationException("原场景或场景依赖已更改。可以用当前草稿重放，原记录仍可回看。");
                if (!original)
                {
                    request.SettingsJson = settings;
                    request.PresentationJson = presentation ? EditorJsonUtility.ToJson(presentation) : "";
                }
                Launch(request, scene, true, level, original ? take.LoadoutJson : null);
                if (original && request.AuthoredLevel && IsActive)
                    SessionState.SetString(Session + "TransientReplayScene", AssetDatabase.GetAssetPath(scene));
            }
            catch (Exception error) { problem = error.Message; }
        }

        internal static string CheckableTrialVersion(WorkbenchTrialRequest request, LevelLayout level, string scenePath) =>
            ComparisonVersion(request, CaptureGraphLoadout(request, level), scenePath);

        private static string ReplayDependencyVersion(WorkbenchTrialRequest request, string loadoutJson, string scenePath) =>
            ContentRevision(ExternalVersions(request, JsonUtility.FromJson<GraphLoadout>(loadoutJson), scenePath));

        private static string ComparisonVersion(WorkbenchTrialRequest request, string loadoutJson, string scenePath)
        {
            var loadout = JsonUtility.FromJson<GraphLoadout>(loadoutJson);
            if (loadout.Level != null)
            {
                var layout = ScriptableObject.CreateInstance<LevelLayout>();
                try
                {
                    EditorJsonUtility.FromJsonOverwrite(loadout.Level.Json, layout);
                    for (int i = 0; i < layout.Data.Elements.Length; i++)
                    {
                        layout.Data.Elements[i].OverrideRetreatRange = false;
                        layout.Data.Elements[i].RetreatRange = 0f;
                    }
                    loadout.Level.Json = EditorJsonUtility.ToJson(layout);
                }
                finally { UnityEngine.Object.DestroyImmediate(layout); }
            }
            foreach (var item in loadout.Archetypes ?? Array.Empty<TrialDocument>())
            {
                var enemy = ScriptableObject.CreateInstance<EnemyArchetype>();
                try
                {
                    EditorJsonUtility.FromJsonOverwrite(item.Json, enemy);
                    enemy.OverrideRetreatRange = false;
                    enemy.RetreatRange = 0f;
                    item.Json = EditorJsonUtility.ToJson(enemy);
                }
                finally { UnityEngine.Object.DestroyImmediate(enemy); }
            }
            return ContentRevision(JsonUtility.ToJson(loadout) + JsonUtility.ToJson(request) + ExternalVersions(request, loadout, scenePath));
        }

        private static string ExternalVersions(WorkbenchTrialRequest request, GraphLoadout loadout, string scenePath)
        {
            var managed = new[] { loadout.Skill, loadout.Flow, loadout.EntryAction, loadout.Behavior, loadout.Logic,
                loadout.Animation, loadout.Level, loadout.Equipment, loadout.SeedStatus }
                .Concat(loadout.EnemyGraphs ?? Array.Empty<TrialDocument>()).Concat(loadout.Archetypes ?? Array.Empty<TrialDocument>())
                .Concat(loadout.EnemyWeapons ?? Array.Empty<TrialDocument>()).Concat(loadout.EnemyActions ?? Array.Empty<TrialDocument>())
                .Where(doc => doc != null).Select(doc => AssetDatabase.GUIDToAssetPath(doc.Guid)).Where(path => !string.IsNullOrEmpty(path)).Distinct().ToArray();
            // Generated scenes encode the captured level. Their path and YAML identities differ between draft and saved builds.
            var visuals = loadout.EnemyPresentationGuids ?? Array.Empty<string>();
            var visualPaths = visuals.Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var roots = managed.Append(request.AuthoredLevel ? ScenePath : scenePath)
                .Concat(visualPaths.Where(path => !string.IsNullOrEmpty(path))).ToArray();
            var dependencies = AssetDatabase.GetDependencies(roots, true).Except(managed).OrderBy(path => path, StringComparer.Ordinal);
            var missing = visuals.Where((guid, index) => string.IsNullOrEmpty(visualPaths[index])).Select(guid => guid + "=missing");
            return string.Join("\n", dependencies.Select(path => path + "=" + AssetDatabase.GetAssetDependencyHash(path)).Concat(missing));
        }
    }
}
