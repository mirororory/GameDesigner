using System;
using System.IO;
using BladeLab;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab.Editor
{
    public static class PracticeBuild
    {
        private const string ScenePath = "Assets/Scenes/Practice.unity";
        private const string DefinitionPath = "Assets/Settings/Slash.asset";

        [MenuItem("Blade Lab/Open practice scene")]
        public static void OpenScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath))
                EditorSceneManager.OpenScene(ScenePath);
            else
                CreateScene();
        }

        private static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var skill = AssetDatabase.LoadAssetAtPath<SlashDefinition>(DefinitionPath);
            if (skill == null)
            {
                skill = ScriptableObject.CreateInstance<SlashDefinition>();
                AssetDatabase.CreateAsset(skill, DefinitionPath);
            }

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.70f, .79f, .83f);
            RenderSettings.ambientEquatorColor = new Color(.47f, .54f, .61f);
            RenderSettings.ambientGroundColor = new Color(.27f, .34f, .39f);
            RenderSettings.reflectionIntensity = .35f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Training floor · 64 m";
            floor.transform.localScale = new Vector3(6.4f, 1, 6.4f);
            const string floorMatPath = "Assets/Settings/PracticeFloor.mat";
            var floorMat = AssetDatabase.LoadAssetAtPath<Material>(floorMatPath);
            if (!floorMat)
            {
                floorMat = new Material(Shader.Find("BladeLab/Practice Floor"));
                AssetDatabase.CreateAsset(floorMat, floorMatPath);
            }
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            var focus = new Vector3(1.45f, .28f, .20f);
            cam.transform.position = focus + new Vector3(0, 9, -8);
            cam.transform.LookAt(focus);
            cam.orthographic = true;
            cam.orthographicSize = 4.65f;
            cam.nearClipPlane = .1f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.09f, .14f, .16f);
            cam.allowHDR = false;

            var key = AddLight("Warm key", new Vector3(48, -36, 4), new Color(1f, .90f, .76f), 1.04f);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = .72f;
            key.shadowBias = .025f;
            key.shadowNormalBias = .16f;
            AddLight("Cool rim", new Vector3(32, 150, 0), new Color(.48f, .77f, 1f), .58f);

            var fighter = new GameObject("Swordsman").AddComponent<FighterArt>();
            fighter.transform.position = new Vector3(-.82f, 0, -.55f);
            var dummy = new GameObject("Training dummy").AddComponent<DummyArt>();
            dummy.transform.position = new Vector3(.65f, 0, .30f);
            fighter.transform.LookAt(dummy.transform);
            new GameObject("Practice").AddComponent<PracticeScene>().Configure(cam, fighter, dummy, skill);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        private static Light AddLight(string name, Vector3 rotation, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.eulerAngles = rotation;
            light.color = color;
            light.intensity = intensity;
            return light;
        }

        [MenuItem("Blade Lab/Build Windows player")]
        public static void BuildWindows()
        {
            if (!File.Exists(ScenePath)) CreateScene();
            PlayerSettings.productName = "Blade Lab";
            PlayerSettings.companyName = "GameDesigner";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            // Runtime rig pieces create their Standard materials after the scene loads.
            // Retain an ordinary opaque variant without compiling every Standard variant.
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            const string lit = "Assets/Resources/ArtLighting.mat";
            if (!AssetDatabase.LoadAssetAtPath<Material>(lit))
                AssetDatabase.CreateAsset(new Material(Shader.Find("Standard")), lit);
            AssetDatabase.SaveAssets();
            string exe = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Playable/BladeLab.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = PublishedLevels.BuildScenes(ScenePath), locationPathName = exe,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Player build failed: " + report.summary.result);
            File.Copy(Path.Combine(Application.dataPath, "../CombatAudioCredits.md"),
                Path.Combine(Path.GetDirectoryName(exe), "CombatAudioCredits.md"), true);
            File.Copy(Path.Combine(Application.dataPath, "../InputSystemNotice.md"),
                Path.Combine(Path.GetDirectoryName(exe), "InputSystemNotice.md"), true);
            Debug.Log("PLAYER BUILT " + exe + " | " + report.summary.totalSize + " bytes");
        }
    }
}
