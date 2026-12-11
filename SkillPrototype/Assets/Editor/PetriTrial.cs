using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static class PetriTrial
    {
        internal const string ScenePath = "Assets/Scenes/PetriDish.unity";
        private const string Snapshot = "BladeLab.PetriTrial.Layout";

        static PetriTrial()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseString(Snapshot);
            };
        }

        internal static void Play(PetriDishLayout layout)
        {
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            if (!scene || !layout || EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetString(Snapshot, JsonUtility.ToJson(layout));
            LevelSceneAuthoring.Play(scene);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ListenForTrial()
        {
            SceneManager.sceneLoaded -= ApplySnapshot;
            if (SessionState.GetString(Snapshot, "").Length > 0) SceneManager.sceneLoaded += ApplySnapshot;
        }

        private static void ApplySnapshot(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            SceneManager.sceneLoaded -= ApplySnapshot;
            var snapshot = ScriptableObject.CreateInstance<PetriDishLayout>();
            try
            {
                JsonUtility.FromJsonOverwrite(SessionState.GetString(Snapshot, ""), snapshot);
                foreach (var root in scene.GetRootGameObjects())
                    if (root.TryGetComponent<PetriDishGame>(out var game)) game.UseLayout(snapshot);
            }
            finally { Object.DestroyImmediate(snapshot); }
        }
    }
}
