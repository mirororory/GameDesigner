using UnityEngine;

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
        public PracticeGame Game { get; private set; }

        public void Configure(Camera sceneCamera, FighterArt fighterArt, DummyArt dummyArt, SlashDefinition skill)
        {
            practiceCamera = sceneCamera;
            fighter = fighterArt;
            dummy = dummyArt;
            slash = skill;
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            designCameraSize = practiceCamera.orthographicSize;
            designCameraPosition = practiceCamera.transform.position;
            fighter.Build();
            dummy.Build();
            Game = gameObject.AddComponent<PracticeGame>();
            Game.Initialize(fighter.transform, dummy.transform, practiceCamera, fighter, dummy, slash);
            gameObject.AddComponent<PracticeHud>().Initialize(Game);
        }

        private void LateUpdate()
        {
            float aspect = practiceCamera.aspect;
            if (Game.IsPosePreview)
            {
                if (liveSizeBeforePreview == 0f) liveSizeBeforePreview = practiceCamera.orthographicSize;
                Transform gunSubject = Game.PreviewFighterTransform;
                Vector3 focus = gunSubject != null
                    ? gunSubject.position + gunSubject.forward * .38f
                    : fighter.SwordPreviewFeet + fighter.transform.forward * .38f;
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
            practiceCamera.transform.position = designCameraPosition + (Game.MonstersEnabled
                ? new Vector3(-1.9f, 0f, .75f) : Vector3.zero);
            float minSize = designCameraSize * Mathf.Max(1f, 1.6f / aspect);
            float needed = Mathf.Max(minSize, FrameSize(fighter.transform.position, aspect));
            if (Game.MonstersEnabled)
            {
                for (int i = 0; i < Game.Encounter.Count; i++)
                    if (Game.Encounter[i].Alive)
                        needed = Mathf.Max(needed, FrameSize(Game.Encounter[i].Position, aspect, .85f));
            }
            else needed = Mathf.Max(needed, FrameSize(dummy.transform.position, aspect));
            // Keep the same angle/position. Allow a long dash to enter frame immediately.
            float fall = 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime);
            practiceCamera.orthographicSize = Mathf.Max(needed, Mathf.Lerp(practiceCamera.orthographicSize, needed, fall));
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
