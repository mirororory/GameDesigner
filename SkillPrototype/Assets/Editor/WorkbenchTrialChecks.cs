using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    public static class WorkbenchTrialChecks
    {
        private const string Stage = "BladeLab.WorkbenchTrialChecks.Stage";
        private const string Payload = "BladeLab.WorkbenchTrialChecks.Payload";
        private const string PreviousStart = "BladeLab.WorkbenchTrialChecks.PreviousStart";
        private const string PreviousScene = "BladeLab.WorkbenchTrialChecks.PreviousScene";
        private const float DraftDistance = 4.23f;

        static WorkbenchTrialChecks()
        {
            if (SessionState.GetInt(Stage, 0) != 0) EditorApplication.update += CheckTransition;
        }

        // Run without -quit so both editor play-mode transitions complete.
        public static void Run()
        {
            SessionState.SetString(PreviousStart, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(PreviousScene, EditorSceneManager.GetActiveScene().path);
            var data = WorkbenchDraft.Load();
            data.DashRange = DraftDistance;
            var presentation = ScriptableObject.CreateInstance<CombatPresentation>();
            presentation.Inputs.Set(WorkbenchInputProfile.Keyboard, WorkbenchInputAction.Horizontal, "<Keyboard>/k");
            string json = JsonUtility.ToJson(data);
            SessionState.SetString(Payload, json);
            var marker = new GameObject("试验场显隐验证");
            string markerPath = AssetDatabase.GenerateUniqueAssetPath("Assets/WorkbenchVisibilityFixture.prefab");
            var prefab = PrefabUtility.SaveAsPrefabAsset(marker, markerPath);
            UnityEngine.Object.DestroyImmediate(marker);
            SessionState.SetString(Stage + ".fixture", markerPath);
            var sequence = new ActionVisuals { Key = "Horizontal" };
            var item = new VisualAttachment { Id = "trial-visibility", Model = prefab, Name = "握点验证" };
            item.Windows.Add(new FrameSpan { First = 12, End = 30 });
            sequence.Objects.Add(item); presentation.VisualActions.Add(sequence);
            SessionState.SetInt(Stage, 1);
            EditorApplication.update -= CheckTransition;
            EditorApplication.update += CheckTransition;
            WorkbenchTrials.Start("Horizontal", json, presentation, new Vector2(0f, 1f), 0f, default);
            UnityEngine.Object.DestroyImmediate(presentation);
            if (!WorkbenchTrials.IsActive) Fail(new InvalidOperationException("Trial did not start."));
        }

        private static void CheckTransition()
        {
            try
            {
                int stage = SessionState.GetInt(Stage, 0);
                if (stage == 1 && EditorApplication.isPlaying && WorkbenchTrials.ActiveGame != null)
                {
                    var game = WorkbenchTrials.ActiveGame;
                    Require(game.gameObject.scene.path == "Assets/Scenes/Practice.unity", "Actual practice scene");
                    Require(Mathf.Abs(game.DashRange - DraftDistance) < .001f, "Draft gameplay settings in play mode");
                    Require(CombatPresentation.Current.Inputs.PathFor(WorkbenchInputProfile.Keyboard, WorkbenchInputAction.Horizontal) == "<Keyboard>/k",
                        "Draft input settings in play mode");
                    Require(game.BeginWorkbenchTrial(Request("Horizontal", WorkbenchScenario.Selected)), "Start frame visibility trial");
                    Step(game, .2f);
                    var actor = UnityEngine.Object.FindObjectsOfType<FighterArt>().First(f => f.AttachmentTransform("trial-visibility"));
                    Require(actor.AttachmentTransform("trial-visibility").gameObject.activeSelf, "Live trial shows attachment at frame 12");
                    Step(game, .3f);
                    Require(!actor.AttachmentTransform("trial-visibility").gameObject.activeSelf, "Live trial hides attachment at frame 30");
                    Debug.Log("LIVE ATTACHMENT VISIBILITY VERIFIED");
                    CheckRemapping(game);
                    CheckRollBoundaries(game);
                    CheckSeededBurst(game);
                    CheckSceneFixtures(game);
                    CombatWorkbench.VerifySequenceRuntime(game);
                    CombatWorkbench.VerifyTerrainIntegration(game);
                    CombatWorkbench.VerifyPreviewAfterPlay(false);
                    CheckTarget(game, 1f, 0f, WorkbenchResult.Hit);
                    CheckTarget(game, 7f, 0f, WorkbenchResult.Miss);
                    CheckTarget(game, 1f, 180f, WorkbenchResult.Miss);
                    WorkbenchTrialRecord hit = CheckTarget(game, 1f, 0f, WorkbenchResult.Hit);
                    SessionState.SetInt(Stage, 2);
                    WorkbenchTrials.FocusRecord(hit, (action, seconds) => Require(action == "Horizontal" && seconds > 0f,
                        "Actual event locates action and contact time"));
                }
                if (stage == 2 && !EditorApplication.isPlayingOrWillChangePlaymode && !WorkbenchTrials.IsActive)
                {
                    Require(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == SessionState.GetString(PreviousStart, ""), "Previous play-start scene restored");
                    Require(EditorSceneManager.GetActiveScene().path == SessionState.GetString(PreviousScene, ""), "Previous edit scene restored");
                    Require(WorkbenchTrials.ReadRecords().Any(r => r.Result == WorkbenchResult.Hit && r.Action == "Horizontal"), "Real record survived the return to Edit Mode");
                    Require(PracticeSettingsData.TryRead(SessionState.GetString(Payload, ""), out var retained) &&
                        Mathf.Abs(retained.DashRange - DraftDistance) < .001f, "Draft payload survived both domain reloads");
                    CombatWorkbench.VerifyPreviewAfterPlay(true);
                    Debug.Log("BLADELAB_WORKBENCH_TRIALS_OK");
                    Clear();
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private static WorkbenchTrialRequest Request(string action, WorkbenchScenario scenario, float distance = 1.8f, float direction = 0f)
            => new WorkbenchTrialRequest { Action = action, Scenario = scenario, SettingsJson = SessionState.GetString(Payload, ""),
                Distance = distance, Direction = direction, GunAmmo = 30, Gait = GunPreviewGait.SideWalk, Seed = 173, GunSide = 1 };

        private static void CheckRemapping(PracticeGame game)
        {
            Require(game.BeginWorkbenchTrial(Request("Walk", WorkbenchScenario.Selected)), "Configure keyboard fixture");
            game.TakeWorkbenchControl();
            game.SetMouseSwordControls(false, false);
            var background = InputSystem.settings.backgroundBehavior;
            var focus = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                InputSystem.Update();
                game.TickControls(PracticeGame.StepSeconds);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                game.TickControls(PracticeGame.StepSeconds);
                Require(game.CastCount == 0, "Replaced key no longer casts");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.K));
                InputSystem.Update();
                Require(keyboard.kKey.wasPressedThisFrame && Keyboard.current == keyboard, "Batch input route delivered mapped key K");
                game.TickControls(PracticeGame.StepSeconds);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                game.TickControls(PracticeGame.StepSeconds);
                Require(game.CastCount == 1 && game.ActiveMove == SwordMove.Horizontal,
                    $"Remapped key casts the real sword action (casts {game.CastCount}, action {game.ActiveMove}, records {game.WorkbenchRecords.Count})");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = focus;
            }
        }

        private static void CheckRollBoundaries(PracticeGame game)
        {
            foreach (WorkbenchRollBoundary boundary in Enum.GetValues(typeof(WorkbenchRollBoundary)))
            {
                var request = Request("Roll", WorkbenchScenario.RollBoundary);
                request.Boundary = boundary;
                Require(game.BeginWorkbenchTrial(request), "Start roll boundary trial");
                Step(game, .43f);
                bool avoided = boundary is WorkbenchRollBoundary.AtStart or WorkbenchRollBoundary.BeforeEnd;
                WorkbenchResult expected = avoided ? WorkbenchResult.Avoided : WorkbenchResult.Hit;
                Require(game.WorkbenchRecords.Any(r => r.Result == expected && r.Action == "Roll"), "Roll boundary " + boundary);
                Require(avoided ? game.PlayerHealth == 100 && game.RollAvoidedHits == 1 : game.PlayerHealth < 100,
                    "Roll boundary changes real encounter health " + boundary);
            }
        }

        private static void CheckSeededBurst(PracticeGame game)
        {
            var request = Request("MachineGun", WorkbenchScenario.StrafeBurst, 6f);
            Require(game.BeginWorkbenchTrial(request), "Start seeded strafe burst");
            Step(game, 2f);
            Require(game.GunShotCount == 6, "First run fired six times");
            GunAimSample last = game.LastGunShotAim;
            string entries = string.Join("|", game.WorkbenchRecords.Select(r => $"{r.Result}:{r.TrialSeconds:F5}:{r.Detail}"));
            game.RerunWorkbenchTrial();
            Step(game, 2f);
            Require(game.GunShotCount == 6 && Vector3.Distance(last.MuzzlePosition, game.LastGunShotAim.MuzzlePosition) < .00001f &&
                Mathf.Abs(last.YawError - game.LastGunShotAim.YawError) < .00001f &&
                entries == string.Join("|", game.WorkbenchRecords.Select(r => $"{r.Result}:{r.TrialSeconds:F5}:{r.Detail}")),
                "Seeded sixth shot and hit/miss sequence repeat exactly");
        }

        private static void CheckSceneFixtures(PracticeGame game)
        {
            var roll = Request("Roll", WorkbenchScenario.Selected);
            roll.InitialStamina = 0f;
            Require(game.BeginWorkbenchTrial(roll) && !game.IsRolling && game.WorkbenchRecords.Any(r => r.Result == WorkbenchResult.Blocked && r.Detail.Contains("耐力")),
                "Low starting stamina blocks a real roll and records the reason");

            var thrust = Request("Thrust", WorkbenchScenario.ChargedThrust, 2f);
            Require(game.BeginWorkbenchTrial(thrust), "Start charged thrust without barrier");
            Step(game, game.Settings.ChargeSeconds + game.Settings.Duration);
            Require(game.WorkbenchRecords.Any(r => r.Result == WorkbenchResult.Hit && r.Action == "Thrust"), "Charged thrust reaches the target");
            thrust.ObstacleDistance = .75f;
            Require(game.BeginWorkbenchTrial(thrust), "Start charged thrust with barrier");
            Step(game, game.Settings.ChargeSeconds + game.Settings.Duration);
            Require(game.Health == PracticeGame.MaxHealth && game.WorkbenchRecords.Any(r => r.Result == WorkbenchResult.Miss && r.Detail.Contains("障碍")),
                "Thrust barrier stops the real advance and leaves the target unharmed");

            var preset = ScriptableObject.CreateInstance<WorkbenchTrainingPreset>();
            try
            {
                preset.Capture(thrust);
                var arrangement = preset.Read();
                Require(arrangement.SettingsJson == null && arrangement.PresentationJson == null && arrangement.ObstacleDistance == .75f,
                    "Shared training arrangement excludes gameplay and presentation drafts");
            }
            finally { UnityEngine.Object.DestroyImmediate(preset); }

            var slimes = Request("Walk", WorkbenchScenario.Slimes);
            slimes.Slimes = WorkbenchSlimeGroup.Spitter;
            Require(game.BeginWorkbenchTrial(slimes) && !game.Encounter[0].Alive && game.Encounter[1].Alive, "Select only the spitter");
            int spits = 0;
            var sound = game.Encounter.Sound;
            game.Encounter.Sound = (cue, position) =>
            {
                if (cue == CombatCue.SlimeSpit) spits++;
                sound?.Invoke(cue, position);
            };
            try
            {
                Step(game, 8f);
                Require(spits >= 2, "Live selected spitter attacks repeatedly");
            }
            finally { game.Encounter.Sound = sound; }
        }

        private static WorkbenchTrialRecord CheckTarget(PracticeGame game, float distance, float direction, WorkbenchResult expected)
        {
            Require(game.BeginWorkbenchTrial(Request("Horizontal", WorkbenchScenario.Selected, distance, direction)), "Start target trial");
            Step(game, 1.5f);
            var record = game.WorkbenchRecords.FirstOrDefault(r => r.Result == expected && r.Action == "Horizontal");
            Require(record.Action == "Horizontal", $"Target at {distance} m / {direction} degrees produced {expected}");
            return record;
        }

        private static void Step(PracticeGame game, float duration)
        {
            game.Paused = true;
            for (int i = 0; i < Mathf.CeilToInt(duration / PracticeGame.StepSeconds); i++) game.Step();
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }

        private static void Clear()
        {
            string fixture = SessionState.GetString(Stage + ".fixture", "");
            if (fixture.StartsWith("Assets/WorkbenchVisibilityFixture", StringComparison.Ordinal)) AssetDatabase.DeleteAsset(fixture);
            SessionState.EraseString(Stage + ".fixture");
            SessionState.EraseInt(Stage);
            SessionState.EraseString(Payload);
            SessionState.EraseString(PreviousStart);
            SessionState.EraseString(PreviousScene);
            EditorApplication.update -= CheckTransition;
        }

        private static void Fail(Exception error)
        {
            Debug.LogException(error);
            Clear();
            WorkbenchTrials.Stop();
            EditorApplication.Exit(1);
        }
    }
}
