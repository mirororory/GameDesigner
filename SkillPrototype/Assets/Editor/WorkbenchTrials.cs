using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static partial class WorkbenchTrials
    {
        private const string ScenePath = "Assets/Scenes/Practice.unity";
        private const string Session = "BladeLab.WorkbenchTrial.";
        private static readonly string[] Scenarios = { "当前动作与木桩", "史莱姆冲撞与吐球", "固定种子横移连射", "满蓄快刺", "翻滚无敌边界", "移动与跳跃" };
        private static readonly string[] Boundaries = { "无敌开始前 1 ms", "无敌开始", "无敌结束前 1 ms", "无敌结束" };
        private static readonly string[] ResultLabels = { "收到", "受阻", "命中", "落空", "闪避" };
        private static PracticeGame game;
        private static CombatPresentation trialPresentation;
        private static string problem;
        private static float nextRepaint;
        private static Vector2 trialScroll;
        private static string cachedJson;
        private static WorkbenchTrialRecord[] cachedRecords;

        [Serializable]
        private sealed class SavedRecords
        {
            public WorkbenchTrialRecord[] Entries;
        }

        static WorkbenchTrials()
        {
            SceneView.duringSceneGui += DrawEnemyRanges;
            EditorApplication.playModeStateChanged += OnPlayState;
            EditorApplication.update += RepaintPlayingWindow;
            if (IsActive)
            {
                ApplyPresentation();
                if (EditorApplication.isPlaying) EditorApplication.delayCall += BindPracticeGame;
            }
        }

        internal static bool IsActive => SessionState.GetBool(Session + "Active", false);
        internal static PracticeGame ActiveGame => game;
        internal static GunPreviewOptions? FocusedGunOptions { get; private set; }
        internal static float? FocusedCharge { get; private set; }

        internal static void Start(string action, string settingsJson, CombatPresentation presentation, Vector2 target,
            float charge, GunPreviewOptions gunOptions)
            => Launch(CreateRequest(action, settingsJson, presentation, target, charge, gunOptions));

        internal static void Stop()
        {
            if (IsActive) EditorApplication.isPlaying = false;
        }

        internal static void Draw(string action, string settingsJson, CombatPresentation presentation, Vector2 target,
            float charge, GunPreviewOptions gunOptions, Action<string, float> focusTimeline,
            Func<bool> prepareLevelPlay = null, Action beginLevelPlay = null)
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(trialScroll))
            {
                trialScroll = scroll.scrollPosition;
                DrawContent(action, settingsJson, presentation, target, charge, gunOptions, focusTimeline, prepareLevelPlay, beginLevelPlay);
            }
        }

        private static void DrawContent(string action, string settingsJson, CombatPresentation presentation, Vector2 target,
            float charge, GunPreviewOptions gunOptions, Action<string, float> focusTimeline, Func<bool> prepareLevelPlay,
            Action beginLevelPlay)
        {
            if (IsActive)
            {
                DrawLiveControls();
                DrawTrialVersion(settingsJson, presentation);
            }
            else
            {
                if(GUILayout.Button("魔法试验 · 法杖与施法", WorkbenchChrome.Standard)) CombatWorkbench.OpenMagicWorkbench();
                DrawGraphBindings();
                if(graphBindingFold)DrawCases(settingsJson,presentation);
                string previous=SessionState.GetString(Session+"LastInput","");
                if (previous.Length>0 && GUILayout.Button("用上一次脚本输入重试当前草稿", WorkbenchChrome.Standard))
                {
                    var replay=JsonUtility.FromJson<WorkbenchTrialRequest>(previous);
                    replay.SettingsJson=settingsJson;
                    replay.PresentationJson=presentation ? EditorJsonUtility.ToJson(presentation) : null;
                    Launch(replay,null,true);
                }
                DrawReplayTake(settingsJson,presentation);
                DrawAuthoredLevel(action, settingsJson, presentation, target, charge, gunOptions, prepareLevelPlay, beginLevelPlay);
                var request = DrawArrangement(action, settingsJson, target, charge, gunOptions);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("进入实战试验", WorkbenchChrome.Standard, GUILayout.Height(28)))
                    {
                        request.PresentationJson = presentation == null ? null : EditorJsonUtility.ToJson(presentation);
                        Launch(request);
                    }
            }

            if (!string.IsNullOrEmpty(problem)) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            DrawEnemyDecisions();
            IReadOnlyList<WorkbenchTrialRecord> records = game != null ? game.WorkbenchRecords : ReadRecords();
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("最近实战记录", EditorStyles.boldLabel);
            DrawTrace(records,focusTimeline);
            DrawCollisionTrace(focusTimeline);
            if (records.Count == 0) EditorGUILayout.LabelField("实战中的输入与判定会显示在这里。", EditorStyles.wordWrappedMiniLabel);
            for (int index = records.Count - 1; index >= Mathf.Max(0, records.Count - 14); index--)
            {
                var record = records[index];
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{record.TrialSeconds,6:0.000}s · {ResultLabels[(int)record.Result]} · {record.Detail} {record.TargetId}  {record.DraftRevision}", EditorStyles.wordWrappedMiniLabel);
                    using (new EditorGUI.DisabledScope(focusTimeline == null))
                    {
                        if (GUILayout.Button("定位", WorkbenchChrome.Small, GUILayout.Width(44)))
                        {
                            FocusRecord(record, focusTimeline);
                        }
                    }
                }
            }
        }

        private static WorkbenchTrialRequest DrawArrangement(string action, string settingsJson, Vector2 target, float charge, GunPreviewOptions options)
        {
            string scenePath=SessionState.GetString(Session+"TestScene",ScenePath);
            var currentScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            var chosen=(SceneAsset)EditorGUILayout.ObjectField("实战测试场景",currentScene,typeof(SceneAsset),false);
            if(chosen!=currentScene) SessionState.SetString(Session+"TestScene",chosen?AssetDatabase.GetAssetPath(chosen):ScenePath);
            EditorGUILayout.LabelField("自建场景需要包含 PracticeScene 训练场入口。",EditorStyles.wordWrappedMiniLabel);
            if(GUILayout.Button("使用坡面、台阶与墙体试验场", WorkbenchChrome.Standard))
            {
                WorkbenchTerrainScene.Create();
                SessionState.SetString(Session+"TestScene",WorkbenchTerrainScene.Path);
            }
            var request = CreateRequest(action, settingsJson, null, target, charge, options);
            string guid = SessionState.GetString(Session + "Preset", "");
            var loaded = AssetDatabase.LoadAssetAtPath<WorkbenchTrainingPreset>(AssetDatabase.GUIDToAssetPath(guid));
            var preset = (WorkbenchTrainingPreset)EditorGUILayout.ObjectField("训练布置资产", loaded, typeof(WorkbenchTrainingPreset), false);
            if (loaded != preset)
                SessionState.SetString(Session + "Preset", preset == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(preset)));
            WorkbenchTrialRequest authored = preset == null ? null : preset.Read();
            if (authored == null)
            {
                request.Scenario = (WorkbenchScenario)WorkbenchChrome.Popup("实战场景", SessionState.GetInt(Session + "Scenario", 0), Scenarios);
                SessionState.SetInt(Session + "Scenario", (int)request.Scenario);
                if (request.Scenario is WorkbenchScenario.Selected or WorkbenchScenario.ChargedThrust or WorkbenchScenario.StrafeBurst)
                {
                    bool customTarget = EditorGUILayout.Toggle("自定木桩位置", SessionState.GetBool(Session + "CustomTarget", false));
                    SessionState.SetBool(Session + "CustomTarget", customTarget);
                    if (customTarget)
                    {
                        request.Distance = EditorGUILayout.Slider("距离（米）", SessionState.GetFloat(Session + "Distance", request.Distance), .25f, 38f);
                        request.Direction = EditorGUILayout.Slider("方向（度）", SessionState.GetFloat(Session + "Direction", request.Direction), -180f, 180f);
                        SessionState.SetFloat(Session + "Distance", request.Distance);
                        SessionState.SetFloat(Session + "Direction", request.Direction);
                    }
                }
                request.InitialStamina = EditorGUILayout.Slider("初始耐力", SessionState.GetFloat(Session + "Stamina", 100f), 0f, 100f);
                SessionState.SetFloat(Session + "Stamina", request.InitialStamina);
                if (request.Scenario == WorkbenchScenario.RollBoundary)
                {
                    request.Boundary = (WorkbenchRollBoundary)WorkbenchChrome.Popup("冲撞接触时刻", SessionState.GetInt(Session + "Boundary", 1), Boundaries);
                    SessionState.SetInt(Session + "Boundary", (int)request.Boundary);
                }
                if (request.Scenario == WorkbenchScenario.Slimes)
                {
                    request.Slimes = (WorkbenchSlimeGroup)WorkbenchChrome.Popup("出场怪物", SessionState.GetInt(Session + "Slimes", 0), new[] { "冲撞怪与吐球怪", "冲撞怪", "吐球怪" });
                    SessionState.SetInt(Session + "Slimes", (int)request.Slimes);
                }
                if (request.Scenario == WorkbenchScenario.ChargedThrust)
                {
                    bool barrier = EditorGUILayout.Toggle("快刺路径中放置障碍", SessionState.GetBool(Session + "Barrier", false));
                    SessionState.SetBool(Session + "Barrier", barrier);
                    if (barrier)
                    {
                        request.ObstacleDistance = EditorGUILayout.Slider("障碍距离（米）", SessionState.GetFloat(Session + "Obstacle", 1.25f), .65f, 6f);
                        SessionState.SetFloat(Session + "Obstacle", request.ObstacleDistance);
                    }
                }
                if (request.Scenario == WorkbenchScenario.StrafeBurst)
                {
                    request.Seed = EditorGUILayout.IntField("摆动种子", request.Seed, WorkbenchChrome.Number);
                    SessionState.SetInt(Session + "Seed", request.Seed);
                }
                if (GUILayout.Button("将当前布置保存为项目资产", WorkbenchChrome.Standard)) SaveArrangement(request);
            }
            else
            {
                string json = JsonUtility.ToJson(authored);
                request = JsonUtility.FromJson<WorkbenchTrialRequest>(json);
                request.SettingsJson = settingsJson;
                EditorGUILayout.LabelField("已选布置", $"{Scenarios[(int)request.Scenario]} · {request.Distance:0.##} m · {request.Direction:0}° · 耐力 {request.InitialStamina:0}");
                if (GUILayout.Button("在检视器编辑布置", WorkbenchChrome.Standard)) Selection.activeObject = preset;
            }
            return request;
        }

        private static void SaveArrangement(WorkbenchTrialRequest request)
        {
            string path = EditorUtility.SaveFilePanelInProject("保存训练布置", "WorkbenchTrainingPreset", "asset", "团队成员可从项目内选择此布置。");
            if (string.IsNullOrEmpty(path)) return;
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            var preset = ScriptableObject.CreateInstance<WorkbenchTrainingPreset>();
            preset.Capture(request);
            AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssets();
            SessionState.SetString(Session + "Preset", AssetDatabase.AssetPathToGUID(path));
        }

        internal static void FocusRecord(WorkbenchTrialRecord record, Action<string, float> focusTimeline)
        {
            SessionState.SetInt(Session+"TraceCursor",record.Sequence);
            SessionState.SetString(Session+"TraceActor",record.TargetId??"");
            if(record.HasActor) EditorWindow.GetWindow<CombatWorkbench>().SetTraceTarget(record);
            FocusedGunOptions = record.HasGunOptions ? record.GunOptions : null;
            FocusedCharge = record.Charge >= 0f ? record.Charge : null;
            try { focusTimeline?.Invoke(record.Action, record.TimelineSeconds); }
            finally
            {
                FocusedGunOptions = null;
                FocusedCharge = null;
            }
            if (!string.IsNullOrEmpty(record.GraphGuid))
            {
                var graph = AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(AssetDatabase.GUIDToAssetPath(record.GraphGuid));
                if (graph) EditorWindow.GetWindow<CombatWorkbench>().FocusGraphNode(graph,record.NodeId);
            }
            Stop();
        }

        internal static void DrawLiveControls()
        {
            if (game == null)
            {
                EditorGUILayout.LabelField("正在载入练习场…");
                if (GUILayout.Button("返回工作台", WorkbenchChrome.Standard)) Stop();
                return;
            }
            EditorGUILayout.LabelField($"{(game.ReplayingControls ? "输入回放" : game.WorkbenchAutomatic ? "脚本试验" : "手动操作")} · {game.WorkbenchTime:0.000}s · 生命 {game.PlayerHealth} · 耐力 {game.Stamina:0}");
            if (game.MonstersEnabled && game.Encounter != null)
            {
                foreach (var enemy in CurrentEnemies())
                {
                    float distance = Vector3.ProjectOnPlane(enemy.Position - game.WorkbenchPlayerPosition, Vector3.up).magnitude;
                    string decision = distance > enemy.DetectionRange ? "发现范围外"
                        : distance > enemy.AttackTriggerRange ? "已发现，攻击距离外" : "在攻击距离内";
                    EditorGUILayout.LabelField((enemy.Kind == SlimeKind.Hopper ? "冲撞怪" : "吐球怪") + " · " + PhaseName(enemy.Phase),
                        $"{distance:0.00} m · {decision} · 生命 {enemy.Health}");
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(game.Paused ? "继续" : "暂停", WorkbenchChrome.Standard)) game.Paused = !game.Paused;
                if (GUILayout.Button(game.ReplayingControls?"单步输入":"单步 1/60 s", WorkbenchChrome.Standard)) game.StepTrialInput();
                if (GUILayout.Button("运行到下个事件", WorkbenchChrome.Standard)) game.StepToNextTrialEvent();
                if (GUILayout.Button("重试", WorkbenchChrome.Standard)) game.RerunWorkbenchTrial();
                using (new EditorGUI.DisabledScope(!game.WorkbenchAutomatic && !game.ReplayingControls))
                    if (GUILayout.Button("手动接管", WorkbenchChrome.Standard)) game.ResumeManualControl();
                if (GUILayout.Button("返回工作台", WorkbenchChrome.Standard)) Stop();
            }
        }

        private static IEnumerable<SlimeAgent> CurrentEnemies()
        {
            for (int i = 0; i < game.Encounter.Count; i++)
                if (game.Encounter[i].InWorkbenchGroup) yield return game.Encounter[i];
        }

        private static string PhaseName(SlimePhase phase) => phase switch
        {
            SlimePhase.Approach => "接近", SlimePhase.Telegraph => "预警", SlimePhase.Lunge => "冲撞",
            SlimePhase.Recover => "恢复", SlimePhase.Stagger => "硬直", SlimePhase.Dead => "倒下", _ => "待机"
        };

        private static void DrawEnemyRanges(SceneView view)
        {
            if (!IsActive || !game || !game.MonstersEnabled || game.Encounter == null || !game.ShowSector) return;
            using (new Handles.DrawingScope())
                foreach (var enemy in CurrentEnemies())
                {
                    if (!enemy.Alive) continue;
                    var feet = enemy.Position + Vector3.up * .04f;
                    Handles.color = new Color(.40f,.78f,.85f,.55f);
                    Handles.DrawWireDisc(feet,Vector3.up,enemy.DetectionRange);
                    Handles.color = new Color(1f,.62f,.27f,.9f);
                    Handles.DrawWireDisc(feet,Vector3.up,enemy.AttackTriggerRange);
                    Handles.Label(enemy.HealthAnchor, PhaseName(enemy.Phase));
                }
        }

        private static WorkbenchTrialRequest CreateRequest(string action, string settingsJson, CombatPresentation presentation,
            Vector2 target, float charge, GunPreviewOptions options)
        {
            return new WorkbenchTrialRequest
            {
                Action = action, SettingsJson = settingsJson, PresentationJson = presentation == null ? null : EditorJsonUtility.ToJson(presentation),
                Distance = Mathf.Clamp(target.magnitude, .25f, 38f), Direction = Mathf.Atan2(target.x, target.y) * Mathf.Rad2Deg,
                Charge = Mathf.Clamp01(charge), Gait = options.Gait, GunMode = options.Mode, GunSide = options.Side,
                GunAim = options.Aim, GunAmmo = options.StartAmmo, Seed = SessionState.GetInt(Session + "Seed", 1)
            };
        }

        private static void Launch(WorkbenchTrialRequest request, SceneAsset overrideScene = null, bool reuseInput = false,
            LevelLayout level = null, string frozenLoadout = null)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string testScene=SessionState.GetString(Session+"TestScene",ScenePath);
            SceneAsset scene = overrideScene ? overrideScene : AssetDatabase.LoadAssetAtPath<SceneAsset>(testScene);
            if (scene == null)
            {
                problem = "找不到练习场景 " + ScenePath;
                return;
            }
            // Unity restores the edit-time scene setup itself. Reuse its start-scene mechanism, including for dirty scenes.
            problem = null;
            level ??= request.AuthoredLevel ? SelectedLevel : null;
            if (frozenLoadout == null) problem = WorkbenchIssues.CheckTrial(request, level);
            if (!string.IsNullOrEmpty(problem)) return;
            if (!reuseInput)
            {
                request.FollowupFrame = SessionState.GetInt(Session+"FollowFrame",-1);
                request.StatusGuid=SessionState.GetString(Session+"SeedStatus","");
                request.SeedTarget=SessionState.GetInt(Session+"SeedTarget",-1);
                request.SeedStacks=SessionState.GetInt(Session+"SeedStacks",1);
            }
            if (!request.AuthoredLevel) SessionState.SetString(Session+"LastInput",JsonUtility.ToJson(request));
            string scenePath = AssetDatabase.GetAssetPath(scene);
            string loadout = frozenLoadout ?? CaptureGraphLoadout(request, level);
            SessionState.SetString(Session + "GraphLoadout", loadout);
            SessionState.SetString(Session + "ActiveScenePath", scenePath);
            SessionState.SetString(Session + "SceneVersion", ReplayDependencyVersion(request, loadout, scenePath));
            SessionState.SetString(Session + "ComparisonVersion", ComparisonVersion(request, loadout, scenePath));
            SessionState.SetBool(Session+"ReplayManual",request.Replay?.Frames?.Count>0);
            SessionState.SetString(Session + "PreviousStart", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(Session + "Request", JsonUtility.ToJson(request));
            SessionState.SetBool(Session + "Active", true);
            EditorSceneManager.playModeStartScene = scene;
            EditorApplication.isPlaying = true;
        }

        private static WorkbenchTrialRequest ReadRequest() => JsonUtility.FromJson<WorkbenchTrialRequest>(SessionState.GetString(Session + "Request", ""));

        private static void ApplyPresentation()
        {
            if (trialPresentation != null) return;
            var request = ReadRequest();
            if (string.IsNullOrEmpty(request?.PresentationJson)) return;
            trialPresentation = ScriptableObject.CreateInstance<CombatPresentation>();
            EditorJsonUtility.FromJsonOverwrite(request.PresentationJson, trialPresentation);
            trialPresentation.hideFlags = HideFlags.HideAndDontSave;
            var loadout = JsonUtility.FromJson<GraphLoadout>(SessionState.GetString(Session + "GraphLoadout", ""));
            var equipment = Restore<WeaponActionSet>(loadout?.Equipment);
            if (equipment) trialPresentation.SwordEquipment = equipment;
            CombatPresentation.SetTrialOverride(trialPresentation);
        }

        private static void BindPracticeGame()
        {
            if (!IsActive || !EditorApplication.isPlaying || game != null) return;
            ApplyPresentation();
            var scene = UnityEngine.Object.FindFirstObjectByType<PracticeScene>();
            game = scene != null ? scene.Game : null;
            WorkbenchTrialRequest request = ReadRequest();
            if (game != null && trialPresentation != null && request?.AuthoredLevel == true)
                game.SetPresentationOverride(trialPresentation);
            if(request!=null && SessionState.GetBool(Session+"ReplayManual",false)) request.Replay=ReadSavedTake();
            if (game != null)
            {
                BindGraphs(request);
                RestoreEnemyDebugState();
            }
            if (game != null && game.BeginWorkbenchTrial(request)) return;
            problem = "练习场没有完成初始化，或试验参数无法读取。";
            Stop();
        }

        private static void OnPlayState(PlayModeStateChange change)
        {
            if (!IsActive) return;
            switch (change)
            {
                case PlayModeStateChange.ExitingEditMode: ApplyPresentation(); break;
                case PlayModeStateChange.EnteredPlayMode: BindPracticeGame(); break;
                case PlayModeStateChange.ExitingPlayMode:
                    if (game != null)
                    {
                        if (!SaveSentryBaseline()) SaveLastTake(game.RecordedTake);
                        SaveEnemyDecisionHistory();
                        SaveCollisionTrace();
                        var entries = new WorkbenchTrialRecord[game.WorkbenchRecords.Count];
                        for (int i = 0; i < entries.Length; i++) entries[i] = game.WorkbenchRecords[i];
                        SessionState.SetString(Session+"PreviousResults", SessionState.GetString(Session+"Results",""));
                        SessionState.SetString(Session + "Results", JsonUtility.ToJson(new SavedRecords { Entries = entries }));
                    }
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    string previousStart = SessionState.GetString(Session + "PreviousStart", "");
                    EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previousStart) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previousStart);
                    CombatPresentation.SetTrialOverride(null);
                    if (trialPresentation != null) UnityEngine.Object.DestroyImmediate(trialPresentation);
                    ReleaseGraphCopies();
                    game = null;
                    SessionState.SetBool(Session + "Active", false);
                    SessionState.EraseString(Session + "Request");
                    SessionState.EraseString(Session + "PreviousStart");
                    string replayScene = SessionState.GetString(Session + "TransientReplayScene", "");
                    SessionState.EraseString(Session + "TransientReplayScene");
                    if (!string.IsNullOrEmpty(replayScene)) AssetDatabase.DeleteAsset(replayScene);
                    AdvanceCase();
                    break;
            }
        }

        internal static WorkbenchTrialRecord[] ReadRecords()
        {
            string value = SessionState.GetString(Session + "Results", "");
            if(cachedRecords!=null && value==cachedJson)return cachedRecords;
            cachedJson=value;
            return cachedRecords=string.IsNullOrEmpty(value) ? Array.Empty<WorkbenchTrialRecord>()
                : JsonUtility.FromJson<SavedRecords>(value)?.Entries ?? Array.Empty<WorkbenchTrialRecord>();
        }

        private static void RepaintPlayingWindow()
        {
            if (!IsActive || EditorApplication.timeSinceStartup < nextRepaint) return;
            nextRepaint = (float)EditorApplication.timeSinceStartup + .10f;
            if(EditorApplication.isPlaying)TickCase();
            foreach (var window in Resources.FindObjectsOfTypeAll<CombatWorkbench>()) window.Repaint();
        }
    }
}
