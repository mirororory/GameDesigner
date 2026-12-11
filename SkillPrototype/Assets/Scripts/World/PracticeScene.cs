using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab
{
    public sealed class PracticeScene : MonoBehaviour
    {
        [SerializeField] private Camera practiceCamera;
        [SerializeField] private FighterArt fighter;
        [SerializeField] private DummyArt dummy;
        [SerializeField] private SlashDefinition slash;
        private float designCameraSize;
        private Vector3 designCameraPosition;
        private float liveSizeBeforePreview;
        private PracticeLevel level;
        private LevelSoundscape soundscape;
        public PracticeGame Game { get; private set; }

        private static void SelectPracticeArena()
        {
            if (SceneManager.sceneCount < 2) return;
            var arenas = new HashSet<Scene>();
            foreach (var practice in FindObjectsByType<PracticeScene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (practice.enabled && practice.gameObject.activeSelf)
                    arenas.Add(practice.gameObject.scene);
            }
            if (arenas.Count < 2) return;

            Scene selected = SceneManager.GetActiveScene();
            if (!arenas.Contains(selected))
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene candidate = SceneManager.GetSceneAt(i);
                    if (!arenas.Contains(candidate)) continue;
                    selected = candidate;
                    break;
                }
            }

            // These scenes each own a complete arena, including root-level cameras and colliders.
            foreach (Scene arena in arenas)
            {
                if (arena == selected) continue;
                foreach (GameObject root in arena.GetRootGameObjects()) root.SetActive(false);
            }
        }

        public void Configure(Camera sceneCamera, FighterArt fighterArt, DummyArt dummyArt, SlashDefinition skill)
        {
            practiceCamera = sceneCamera;
            fighter = fighterArt;
            dummy = dummyArt;
            slash = skill;
        }

        private void Awake()
        {
            SelectPracticeArena();
            if (!gameObject.activeInHierarchy) return;

            Application.targetFrameRate = 60;
            designCameraSize = practiceCamera.orthographicSize;
            designCameraPosition = practiceCamera.transform.position;
            fighter.Build();
            dummy.Build();
            Game = gameObject.AddComponent<PracticeGame>();
            level = GetComponent<PracticeLevel>();
            Game.Initialize(fighter.transform, dummy.transform, practiceCamera, fighter, dummy, slash, level: level);
            Game.SetEnvironment(FindArenaEnvironment());
            gameObject.AddComponent<PracticeHud>().Initialize(Game);
            soundscape = new LevelSoundscape(gameObject, level);
        }

        private PracticeEnvironment FindArenaEnvironment()
        {
            if (TryGetComponent(out PracticeEnvironment environment)) return environment;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (!root.activeInHierarchy) continue;
                environment = root.GetComponentInChildren<PracticeEnvironment>();
                if (environment) return environment;
            }
            return null;
        }

        private void LateUpdate()
        {
            soundscape.Advance(Time.unscaledDeltaTime);
            float aspect = practiceCamera.aspect;
            if (Game.IsPosePreview)
            {
                if (liveSizeBeforePreview == 0f) liveSizeBeforePreview = practiceCamera.orthographicSize;
                Transform gunSubject = Game.PreviewFighterTransform;
                Vector3 focus = gunSubject != null
                    ? gunSubject.position + gunSubject.forward * .38f
                    : fighter.PreviewFeet + fighter.transform.forward * .38f;
                focus += Vector3.up * .95f;
                practiceCamera.transform.position = designCameraPosition +
                    Vector3.ProjectOnPlane(focus - designCameraPosition, practiceCamera.transform.forward);
                practiceCamera.orthographicSize = 2.65f * Mathf.Max(1f, 1.6f / aspect);
                return;
            }
            if (liveSizeBeforePreview > 0f)
            {
                practiceCamera.orthographicSize = liveSizeBeforePreview;
                liveSizeBeforePreview = 0f;
            }
            // Centre the wider encounter in the clear part of the frame; keep the authored viewing angle.
            Vector3 follow = level ? fighter.transform.position - level.Spawn.Position : Vector3.zero;
            practiceCamera.transform.position = designCameraPosition + follow + (Game.MonstersEnabled
                ? new Vector3(-1.9f, 0f, .75f) : Vector3.zero);
            float minSize = designCameraSize * Mathf.Max(1f, 1.6f / aspect);
            float needed = Mathf.Max(minSize, FrameSize(fighter.transform.position, aspect));
            if (Game.MonstersEnabled)
            {
                for (int i = 0; i < Game.Encounter.Count; i++)
                    if (Game.Encounter[i].Alive &&
                        (!level || (Game.Encounter[i].Position - fighter.transform.position).sqrMagnitude < 100f))
                        needed = Mathf.Max(needed, FrameSize(Game.Encounter[i].Position, aspect, .85f));
            }
            else needed = Mathf.Max(needed, FrameSize(dummy.transform.position, aspect));
            // Keep the same angle/position. Allow a long dash to enter frame immediately.
            float fall = 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime);
            practiceCamera.orthographicSize = Mathf.Max(needed, Mathf.Lerp(practiceCamera.orthographicSize, needed, fall));
            practiceCamera.transform.position += Game.CameraShake;
        }

        private float FrameSize(Vector3 feet, float aspect, float rightLimit = .40f)
        {
            Vector3 point = practiceCamera.transform.InverseTransformPoint(feet + Vector3.up * .9f);
            // Keep the actors between the two HUD columns as they move outward.
            float horizontal = (Mathf.Abs(point.x) + .75f) / (point.x > 0f ? rightLimit : .46f) / aspect;
            return Mathf.Max(horizontal, (Mathf.Abs(point.y) + 1.1f) / .80f);
        }
    }
}
