using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab.Editor
{
    internal static class WorkbenchTerrainScene
    {
        internal const string Path = "Assets/Scenes/TerrainPractice.unity";
        [MenuItem("Blade Lab/创建坡面试验场")]
        public static void Create()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path)) { Debug.Log("WORKBENCH TERRAIN SCENE CREATED"); return; }
            Scene active = SceneManager.GetActiveScene();
            if (!AssetDatabase.CopyAsset("Assets/Scenes/Practice.unity", Path)) throw new InvalidOperationException("无法创建测试场景副本");
            Scene scene = EditorSceneManager.OpenScene(Path, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                new GameObject("Environment sampling").AddComponent<PracticeEnvironment>();
                void Box(string name, Vector3 position, Vector3 size, Color color, Vector3 rotation = default)
                {
                    var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.name = name; box.transform.position = position; box.transform.localScale = size; box.transform.eulerAngles = rotation;
                    string materialPath = "Assets/Settings/" + name.Replace(" ", "") + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    if (!material)
                    {
                        material = new Material(Shader.Find("Standard")) { color = color };
                        AssetDatabase.CreateAsset(material, materialPath);
                    }
                    box.GetComponent<Renderer>().sharedMaterial = material;
                }
                Box("Training ramp", new Vector3(0, .48f, 2.8f), new Vector3(2.4f, .2f, 3), new Color(.35f, .5f, .48f), new Vector3(-18, 0, 0));
                for (int i = 0; i < 4; i++)
                    Box("Training step " + i, new Vector3(-3, .1f * (i + 1), .7f + i * .6f), new Vector3(1.8f, .2f * (i + 1), .6f), new Color(.43f, .48f, .55f));
                Box("Training wall", new Vector3(3, 1.05f, 1.3f), new Vector3(.25f, 2.1f, 3), new Color(.55f, .43f, .32f));
                Box("Training platform", new Vector3(-3, .4f, 3.2f), new Vector3(2, .8f, 1.4f), new Color(.43f, .48f, .55f));
                if (!EditorSceneManager.SaveScene(scene, Path)) throw new InvalidOperationException("无法保存坡面试验场");
                Debug.Log("WORKBENCH TERRAIN SCENE CREATED");
            }
            finally
            {
                SceneManager.SetActiveScene(active);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
