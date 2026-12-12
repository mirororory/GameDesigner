using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static class LevelSceneAuthoring
    {
        private const string Active = "BladeLab.LevelPlay";
        private const string PreviousStart = "BladeLab.LevelPlay.PreviousStart";
        private const string Template = "Assets/Scenes/Practice.unity";

        static LevelSceneAuthoring() => EditorApplication.playModeStateChanged += change =>
        {
            if (change != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(Active, false)) return;
            string previous = SessionState.GetString(PreviousStart, "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            SessionState.EraseBool(Active);
            SessionState.EraseString(PreviousStart);
        };

        internal static string ScenePath(LevelLayout asset) =>
            Path.ChangeExtension(AssetDatabase.GetAssetPath(asset), null) + " - Playable.unity";

        internal static SceneAsset Generate(LevelLayout asset, LevelLayout draft = null, bool replay = false)
        {
            var layout = draft ? draft : asset;
            var report = LevelLayoutValidation.Check(layout.Data, validateEnemyArchetypes: !replay);
            if (!report.CanPlay) throw new InvalidOperationException(string.Join("\n", report.Errors));
            string path = draft ? Path.ChangeExtension(AssetDatabase.GetAssetPath(asset), null) + (replay ? " - Replay.unity" : " - Draft.unity") : ScenePath(asset);
            string owner = "BladeLab.LevelLayout:" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            Scene previous = SceneManager.GetActiveScene();
            Scene existing = SceneManager.GetSceneByPath(path);
            bool wasOpen = existing.IsValid() && existing.isLoaded;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
            {
                if (AssetImporter.GetAtPath(path)?.userData != owner)
                    throw new InvalidOperationException("生成路径已被另一个场景使用。");
                if (wasOpen && existing.isDirty)
                    throw new InvalidOperationException("请先保存或关闭已打开的关卡场景。");
            }

            // Unity can open a saved scene beside an unsaved Untitled scene.
            string temporary = AssetDatabase.GenerateUniqueAssetPath("Assets/BladeLabLevelStaging.unity");
            if (!AssetDatabase.CopyAsset(Template, temporary))
                throw new InvalidOperationException("无法复制关卡生成模板。");
            Scene scene = default;
            bool keep = false;
            try
            {
                scene = EditorSceneManager.OpenScene(temporary, OpenSceneMode.Additive);
                if (!SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException("无法激活关卡生成场景。");
                foreach (GameObject root in scene.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(root);
                Populate(asset, layout);
                if (wasOpen)
                {
                    EditorSceneManager.MoveSceneBefore(scene, existing);
                    EditorSceneManager.CloseScene(existing, true);
                }
                if (!EditorSceneManager.SaveScene(scene, path))
                    throw new InvalidOperationException("无法保存关卡场景 " + path);
                var importer = AssetImporter.GetAtPath(path);
                if (importer.userData != owner)
                {
                    importer.userData = owner;
                    AssetDatabase.WriteImportSettingsIfDirty(path);
                }
                keep = wasOpen;
                return AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (!keep && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(temporary);
            }
        }

        private static void Populate(LevelLayout asset, LevelLayout layout)
        {
            LevelAtmosphere atmosphere = layout.Data.Atmosphere;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = atmosphere.AmbientColor;
            RenderSettings.fog = atmosphere.Fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = atmosphere.FogDensity;
            RenderSettings.fogColor = atmosphere.FogColor;

            var sun = new GameObject("关卡日光", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(atmosphere.SunRotation);
            sun.color = atmosphere.SunColor;
            sun.intensity = atmosphere.SunIntensity;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            var surfaces = new GameObject("关卡灰盒").transform;
            var lighting = new GameObject("局部灯光").transform;
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/ArtLighting.mat");
            var blockers = new List<LevelCollisionBlocker>();
            foreach (LevelElement element in layout.Data.Elements)
            {
                if (element.IsSolid)
                {
                    GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    block.name = element.DisplayName;
                    block.transform.SetParent(surfaces);
                    block.transform.SetPositionAndRotation(element.Centre, element.Orientation);
                    block.transform.localScale = element.Size;
                    if (material) block.GetComponent<MeshRenderer>().sharedMaterial = material;
                    block.AddComponent<LevelSurface>().SetColor(element.Color, element.Visibility.Resolve(element.Kind));
                    blockers.Add(new LevelCollisionBlocker
                    {
                        BlockerId = element.Id, Collider = block.GetComponent<BoxCollider>(),
                        Channels = element.EffectiveBlocking, Interaction = element.Interaction
                    });
                }
                else if (element.Kind == LevelElementKind.Light)
                {
                    var light = new GameObject(element.DisplayName, typeof(Light)).GetComponent<Light>();
                    light.transform.SetParent(lighting);
                    light.transform.SetPositionAndRotation(element.Position, element.Orientation);
                    light.type = LightType.Point;
                    light.color = element.Color;
                    light.intensity = element.LightIntensity;
                    light.range = element.Size.x;
                }
            }

            if (layout.Data.Course?.Enabled == true)
            {
                for (int i = 0; i < TrainingCourse.Names.Length; i++)
                {
                    var group = new GameObject(TrainingCourse.Names[i]).transform;
                    group.SetParent(surfaces, false);
                    group.position = TrainingCourse.Center(i);
                    int index = 0;
                    CourseGeometry.Draw(layout.Data.Course, i, (name, centre, size, rotation, color, solid) =>
                    {
                        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        block.name = name;
                        block.transform.SetParent(group, false);
                        block.transform.SetPositionAndRotation(centre, rotation);
                        block.transform.localScale = size;
                        if (material) block.GetComponent<MeshRenderer>().sharedMaterial = material;
                        block.AddComponent<LevelSurface>().SetColor(color, OcclusionTarget.CoursePart(i, name, centre.y, layout.Data.Course));
                        var collider = block.GetComponent<BoxCollider>();
                        if (!solid) UnityEngine.Object.DestroyImmediate(collider);
                        else blockers.Add(new LevelCollisionBlocker {
                            BlockerId = $"range-{i}-{index++}", Collider = collider, Channels = LevelCollisionChannel.All });
                    });
                }
            }

            var runtime = new GameObject("关卡运行时", typeof(PracticeEnvironment), typeof(PracticeLevel));
            runtime.GetComponent<PracticeEnvironment>().ConfigureBlockers(blockers.ToArray());
            var level = runtime.GetComponent<PracticeLevel>();
            level.Configure(asset, layout.Data, layout);
            if (level.Course != null) runtime.AddComponent<CourseMarkings>();
            var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            Vector3 focus = level.Spawn.Position + new Vector3(1.45f, .28f, .20f);
            cam.transform.position = focus + new Vector3(0f, 9f, -8f);
            cam.transform.LookAt(focus);
            cam.orthographic = true;
            cam.orthographicSize = 4.65f;
            cam.nearClipPlane = .1f;
            cam.farClipPlane = 160f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = atmosphere.BackgroundColor;
            if (layout.AmbientClip)
            {
                var audio = runtime.AddComponent<AudioSource>();
                audio.clip = layout.AmbientClip;
                audio.spatialBlend = 0f;
                audio.volume = atmosphere.AmbientVolume;
                audio.loop = audio.playOnAwake = true;
            }

            var fighter = new GameObject("玩家", typeof(FighterArt)).GetComponent<FighterArt>();
            fighter.transform.SetPositionAndRotation(level.Spawn.Position, level.Spawn.Orientation);
            var dummy = new GameObject("隐藏练习靶", typeof(DummyArt)).GetComponent<DummyArt>();
            dummy.transform.position = level.Spawn.Position + Vector3.forward * 2f;
            runtime.AddComponent<PracticeScene>().Configure(cam, fighter, dummy,
                AssetDatabase.LoadAssetAtPath<SlashDefinition>("Assets/Settings/Slash.asset"));
        }

        internal static void Play(SceneAsset scene)
        {
            if (!scene || EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetString(PreviousStart, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(Active, true);
            EditorSceneManager.playModeStartScene = scene;
            EditorApplication.EnterPlaymode();
        }

        internal static void Build(SceneAsset scene, string path)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { AssetDatabase.GetAssetPath(scene) },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("关卡播放器构建失败：" + report.summary.result);
            string folder = Path.GetDirectoryName(path);
            foreach (string notice in new[] { "CombatAudioCredits.md", "InputSystemNotice.md" })
                File.Copy(Path.Combine(Application.dataPath, "..", notice), Path.Combine(folder, notice), true);
        }
    }
}
