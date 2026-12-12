using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    public static class LevelEditorChecks
    {
        private const string State = "BladeLab.LevelCheck.State";
        private const string Asset = "BladeLab.LevelCheck.Asset";
        private const string Scene = "BladeLab.LevelCheck.Scene";
        private const string Result = "BladeLab.LevelCheck.Result";
        private const string PreviousStart = "BladeLab.LevelCheck.PreviousStart";

        static LevelEditorChecks()
        {
            EditorApplication.update += CheckPlay;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetInt(State, 0) == 2)
                    EditorApplication.delayCall += Finish;
            };
        }

        public static void Run()
        {
            try
            {
                LevelLayoutData initial = LevelEditorWindow.StarterLayout();
                var wall = LevelEditorWindow.DefaultElement(LevelElementKind.Wall);
                wall.Id = "wall";
                wall.Position = new Vector3(0f, 0f, 1f);
                wall.Size = new Vector3(16f, 2.3f, .26f);
                var operation = new LevelDraftOperation { Kind = LevelDraftOperationKind.Upsert, Element = wall };
                Require(LevelLayoutDraft.TryApply(initial, new[] { operation }, out LevelLayoutData blocked, out string issue), issue);
                Require(initial.Elements.Length + 1 == blocked.Elements.Length, "A staged operation leaves the live layout unchanged");
                Require(LevelLayoutValidation.Check(blocked).Warnings.Any(message => message.Contains("另一侧出口") && message.Contains("不可达")),
                    "A solid wall across the floor blocks the exit");
                LevelElement left = wall, right = wall;
                left.Id = "narrow-left";
                right.Id = "narrow-right";
                left.Position = new Vector3(-.42f, 0f, -1.4f);
                right.Position = new Vector3(.42f, 0f, -1.4f);
                left.Size = right.Size = new Vector3(.16f, 2f, 2.3f);
                LevelLayoutData narrow = initial.Copy();
                narrow.Elements = narrow.Elements.Concat(new[] { left, right }).ToArray();
                Require(LevelLayoutValidation.Check(narrow).Warnings.Any(message => message.Contains("窄通道")),
                    "The clearance check flags a narrow passage bounded by two walls");
                var bad = new LevelDraftOperation { Kind = LevelDraftOperationKind.Remove, Id = "entry" };
                Require(!LevelLayoutDraft.TryApply(initial, new[] { bad }, out _, out _), "A dangling encounter relationship is rejected");
                Require(!LevelLayoutDraft.TryApply(initial, new[] { new LevelDraftOperation { Kind = (LevelDraftOperationKind)80 } },
                    out _, out _), "Unlisted operations are rejected");

                LevelElement trigger = LevelEditorWindow.DefaultElement(LevelElementKind.Trigger);
                trigger.Id = "release";
                trigger.Position = new Vector3(0f, 0f, -1.35f);
                trigger.EncounterId = "entry";
                wall.Position = new Vector3(3.65f, 0f, -.8f);
                wall.Size = new Vector3(.26f, 2.3f, 4f);
                wall.Visibility = new OcclusionTarget { Building = "测试楼", Floor = 1, Room = "一层",
                    Mode = OcclusionMode.CutWall, BaseHeight = .18f };
                LevelElement ramp = LevelEditorWindow.DefaultElement(LevelElementKind.Ramp);
                ramp.Id = "ramp";
                ramp.Position = new Vector3(-3.3f, .25f, 3.5f);
                LevelElement step = LevelEditorWindow.DefaultElement(LevelElementKind.Step);
                step.Id = "step";
                step.Position = new Vector3(-3.3f, 0f, 1.55f);
                LevelElement lamp = LevelEditorWindow.DefaultElement(LevelElementKind.Light);
                lamp.Id = "light";
                lamp.Position = new Vector3(1f, 2.2f, 1f);
                LevelLayoutData authored = initial.Copy();
                authored.Elements = authored.Elements.Concat(new[] { trigger, wall, ramp, step, lamp }).ToArray();
                authored.Atmosphere.Fog = true;
                authored.Elements[0].Visibility = new OcclusionTarget { Building = "测试楼", Floor = 1, Room = "一层" };
                authored.Atmosphere.Visibility = default(VisibilitySettings).Effective;
                authored.Atmosphere.Visibility.Delay = .16f;
                authored.Atmosphere.AmbientVolume = .21f;
                Require(LevelLayoutValidation.TrySnap(authored, new Vector3(-3.3f, .2f, 1.55f), null, out Vector3 contact) &&
                    Mathf.Abs(contact.y - .22f) < .001f, "Snap selects the terrain surface nearest the edit height");
                LevelValidationReport report = LevelLayoutValidation.Check(authored);
                Require(report.CanPlay && report.ReachableSamples > 300 &&
                    !report.Warnings.Any(message => message.Contains("另一侧出口") && message.Contains("不可达")), "Greybox has a reachable exit");

                var layout = ScriptableObject.CreateInstance<LevelLayout>();
                layout.Data = authored;
                layout.AmbientClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/CombatAudio/GooImpact-3.wav");
                layout.MusicClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/LevelAudio/StoneAndRain.ogg");
                layout.MusicVolume = .28f;
                Require(layout.MusicClip && layout.MusicClip.channels == 2 && layout.MusicClip.length > 60f,
                    "The original looping soundtrack imports as a stereo clip");
                string assetPath = $"Assets/BladeLabLevelVerification_{Guid.NewGuid():N}.asset";
                AssetDatabase.CreateAsset(layout, assetPath);
                AssetDatabase.SaveAssetIfDirty(layout);
                SessionState.SetString(Asset, assetPath);
                Scene activeBefore = SceneManager.GetActiveScene();
                var originalContents = new GameObject("Original authoring scene content");
                EditorSceneManager.MarkSceneDirty(activeBefore);
                SceneAsset scene = LevelSceneAuthoring.Generate(layout);
                SessionState.SetString(Scene, AssetDatabase.GetAssetPath(scene));
                Require(scene, "Generated scene is an asset");
                Require(LevelSceneAuthoring.Generate(layout) == scene, "Regeneration keeps the authored scene asset identity");
                Require(SceneManager.GetActiveScene() == activeBefore && originalContents &&
                    originalContents.scene == activeBefore && activeBefore.isDirty, "Generating keeps the untitled scene and its unsaved objects");
                var reopened = EditorSceneManager.OpenScene(AssetDatabase.GetAssetPath(scene), OpenSceneMode.Additive);
                try
                {
                    var roots = reopened.GetRootGameObjects();
                    var level = roots.Select(root => root.GetComponent<PracticeLevel>()).FirstOrDefault(item => item);
                    Require(level && level.Source == layout && level.Enemies.Count == 1, "Saved scene reopens with authored spawns");
                    Require(roots.Sum(root => root.GetComponentsInChildren<LevelSurface>().Length) == 4, "Saved solids preserve surface objects");
                    var part = roots.SelectMany(root => root.GetComponentsInChildren<LevelSurface>())
                        .Single(item => item.Visibility.Mode == OcclusionMode.CutWall);
                    Require(part.Visibility.Building == "测试楼" && part.Visibility.Floor == 1 &&
                        part.Visibility.Room == "一层" && part.Visibility.Role == SurfaceRole.Wall &&
                        part.Visibility.BaseHeight == .18f && level.Visibility.Delay == .16f,
                        "Visibility settings survive draft copy and scene baking");
                    var audio = level.GetComponent<AudioSource>();
                    Require(audio && audio.loop && audio.clip == layout.AmbientClip && Mathf.Abs(audio.volume - .21f) < .001f,
                        "Ambient sound is baked into the playable scene");
                    Require(level.MusicClip == layout.MusicClip && Mathf.Abs(level.MusicVolume - .28f) < .001f,
                        "The new scene snapshots the authored music and its independent volume");
                    Require(roots.Sum(root => root.GetComponentsInChildren<Light>().Length) == 2, "Authored lights are baked");
                }
                finally { EditorSceneManager.CloseScene(reopened, true); }
                var settings = WorkbenchDraft.Load();
                SlashSettings vertical = settings.Get(SwordMove.Vertical);
                vertical.Damage = 119;
                settings.Set(SwordMove.Vertical, vertical);
                string snapshot = JsonUtility.ToJson(settings);
                var presentation = ScriptableObject.CreateInstance<CombatPresentation>();
                presentation.Effects.EnemyWarning = false;
                SessionState.SetString(PreviousStart, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
                bool began = false;
                Require(!WorkbenchTrials.StartLevel(layout, "Vertical", snapshot, presentation, Vector2.up, 0f, default,
                    () => false, () => began = true) && !began && !WorkbenchTrials.IsActive,
                    "Canceling a level trial preserves the editor and current trial state");
                SessionState.SetInt(State, 1);
                try
                {
                    Require(WorkbenchTrials.StartLevel(layout, "Vertical", snapshot, presentation, Vector2.up, 0f, default,
                        begin: () => began = true) && began, "Workbench starts a hand-controlled level trial with the unsaved draft");
                }
                finally { UnityEngine.Object.DestroyImmediate(presentation); }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                SessionState.SetInt(Result, 1);
                Finish();
            }
        }

        private static void CheckPlay()
        {
            if (SessionState.GetInt(State, 0) != 1 || !EditorApplication.isPlaying) return;
            SessionState.SetInt(State, 2);
            try
            {
                var practice = UnityEngine.Object.FindFirstObjectByType<PracticeScene>();
                var level = practice.GetComponent<PracticeLevel>();
                var fighter = UnityEngine.Object.FindFirstObjectByType<FighterArt>().transform;
                PracticeGame game = practice.Game;
                game.Paused = true;
                Require(WorkbenchTrials.ActiveGame == game && !game.WorkbenchAutomatic && game.SelectedMove == SwordMove.Vertical &&
                    game.Settings.Damage == 119 && !game.Presentation.Effects.EnemyWarning,
                    "The selected action, unsaved damage and unsaved presentation are active in play");
                Require(RenderSettings.fog, "Authored fog is active");
                Require(level && game.Encounter.Count == 1 && !game.Encounter[0].Alive, "Play uses only the markers in the authored layout");
                AudioSource[] beds = practice.GetComponents<AudioSource>();
                Require(beds.Length == 2 && beds.Count(source => source.clip == level.MusicClip && source.loop) == 1 &&
                    beds.Count(source => source.clip == level.AmbientClip && source.loop) == 1,
                    "Play creates one music loop and reuses the authored ambience source");
                fighter.position = new Vector3(0f, 0f, 4.8f);
                game.Simulate(PracticeGame.StepSeconds, Vector3.zero);
                Require(!level.Completed, "Encounter gates the exit");
                fighter.position = new Vector3(0f, 0f, -2.2f);
                game.Simulate(PracticeGame.StepSeconds, Vector3.zero);
                Require(level.ActiveCheckpoint == "checkpoint", "Entering a checkpoint records a respawn");
                game.ResetTrial();
                Require((fighter.position - new Vector3(0f, 0f, -2.2f)).sqrMagnitude < .001f, "Reset spawns the fighter at the checkpoint");
                Require(beds.SequenceEqual(practice.GetComponents<AudioSource>()), "Reset keeps the existing level audio voices");
                fighter.position = new Vector3(0f, 0f, -1.35f);
                game.Simulate(PracticeGame.StepSeconds, Vector3.zero);
                Require(game.Encounter[0].Alive, "The trigger starts the linked authored encounter");
                Require((game.Encounter[0].Position - new Vector3(1.15f, 0f, 2.3f)).sqrMagnitude < .03f, "The enemy spawns on its marker");
                Require(game.Encounter.Hurt(0, 10000), "The encounter takes real combat damage");
                fighter.position = new Vector3(0f, 0f, 4.8f);
                game.Simulate(PracticeGame.StepSeconds, Vector3.zero);
                Require(level.Completed && !game.Encounter[0].Alive, "Defeating the encounter unlocks the exit");
                fighter.position = new Vector3(2f, 0f, -.8f);
                game.Simulate(1.1f, Vector3.right);
                Require(fighter.position.x < 3.53f, "Authored walls block the practice motor");
                SessionState.SetInt(Result, 0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                SessionState.SetInt(Result, 1);
            }
            finally { EditorApplication.ExitPlaymode(); }
        }

        private static void Finish()
        {
            string scene = SessionState.GetString(Scene, "");
            string asset = SessionState.GetString(Asset, "");
            int result = SessionState.GetInt(Result, 1);
            if (result == 0 && (WorkbenchTrials.IsActive ||
                AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) != SessionState.GetString(PreviousStart, "")))
            {
                Debug.LogError("Level trial did not restore the previous play-mode start scene.");
                result = 1;
            }
            var original = GameObject.Find("Original authoring scene content");
            if (result == 0 && (!original || original.scene != SceneManager.GetActiveScene() || !original.scene.isDirty))
            {
                Debug.LogError("Level trial did not restore the unsaved authoring scene and its contents.");
                result = 1;
            }
            if (original) UnityEngine.Object.DestroyImmediate(original);
            if (!string.IsNullOrEmpty(scene)) AssetDatabase.DeleteAsset(scene);
            if (!string.IsNullOrEmpty(asset)) AssetDatabase.DeleteAsset(asset);
            SessionState.EraseString(Asset);
            SessionState.EraseString(Scene);
            SessionState.EraseString(PreviousStart);
            SessionState.EraseInt(State);
            SessionState.EraseInt(Result);
            if (result == 0) Debug.Log("WORKBENCH LEVEL EDITOR VERIFIED");
            if (Application.isBatchMode) EditorApplication.Exit(result);
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Debug.Log("Level verified: " + description);
        }
    }
}
