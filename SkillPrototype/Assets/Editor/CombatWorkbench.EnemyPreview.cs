using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private readonly WorkbenchEnemyPreview enemyPreview = new WorkbenchEnemyPreview();
    }

    internal sealed class WorkbenchEnemyPreview : IDisposable
    {
        private PreviewRenderUtility preview;
        private SlimeArt actor;
        private SlimeKind kind;
        private EnemyArchetype archetype;
        private float yaw = -12f, pitch = 17f, distance = 4.2f;
        private double previousTime;
        private float clock;
        private readonly Vector3[] path = new Vector3[33];
        private readonly Vector3[] landing = new Vector3[41];

        internal void FrameScene()
        {
            yaw = -12f;
            pitch = 17f;
            distance = 4.2f;
        }

        internal void Draw(Rect rect, CombatPresentation presentation, Rect toolRail = default)
        {
            if (rect.width < 8 || rect.height < 8 || !presentation) return;
            CameraInput(rect, toolRail);
            if (Event.current.type != EventType.Repaint || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            SlimeKind selected = WorkbenchPresentation.SelectedEnemyKind;
            EnemyArchetype model = FindModel(selected);
            if (preview == null || !actor || !preview.camera || selected != kind || model != archetype)
                Build(selected, model);

            SlimeTuning tuning = presentation.SlimeFor(kind);
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - previousTime), 0f, .1f);
            previousTime = now;
            clock = Mathf.Repeat(clock + dt, Mathf.Max(.01f, tuning.HopDuration) + .85f);
            float phase = Mathf.Clamp01(clock / Mathf.Max(.01f, tuning.HopDuration));
            actor.transform.position = Foot(tuning, phase);
            actor.Pose(phase < 1f ? SlimePhase.Approach : SlimePhase.Idle, phase,
                SlimeAgent.HopArc(phase, tuning.HopHeight), Vector3.right, dt);
            var camera = preview.camera;
            var focus = Vector3.up * (.72f + tuning.HopHeight * .35f);
            camera.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            camera.transform.position = focus - camera.transform.forward * 12f;
            camera.orthographicSize = distance * .65f;
            preview.BeginPreview(rect, GUIStyle.none);
            Texture image;
            try { preview.Render(false, false); }
            finally { image = preview.EndPreview(); }
            if (image) GUI.DrawTexture(rect, image, ScaleMode.StretchToFill, false);

            for (int i = 0; i < path.Length; i++)
            {
                float t = i / (float)(path.Length - 1);
                path[i] = Project(camera, rect, Foot(tuning, t) + Vector3.up * (.035f + SlimeAgent.HopArc(t, tuning.HopHeight)));
            }
            for (int i = 0; i < landing.Length; i++)
            {
                float angle = 2f * Mathf.PI * i / (landing.Length - 1);
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * tuning.BodyRadius;
                landing[i] = Project(camera, rect, Foot(tuning, 1f) + offset + Vector3.up * .035f);
            }
            using (new Handles.DrawingScope(new Color(.61f, .86f, .99f, .82f)))
            {
                Handles.DrawAAPolyLine(2f, path);
                Handles.DrawAAPolyLine(2f, landing);
            }
        }

        private static EnemyArchetype FindModel(SlimeKind selected)
        {
            LevelLayout level = WorkbenchTrials.SelectedLevel;
            var elements = level ? level.Data?.Elements : null;
            if (elements != null)
                foreach (var element in elements)
                    if (element.Kind == LevelElementKind.EnemySpawn && element.Enemy && element.Enemy.Kind == selected)
                        return element.Enemy;
            return null;
        }

        private static Vector3 Foot(SlimeTuning tuning, float phase) =>
            Vector3.right * (Mathf.SmoothStep(0f, 1f, phase) - .5f) * tuning.HopDistance;

        private static Vector3 Project(Camera camera, Rect rect, Vector3 point)
        {
            var uv = camera.WorldToViewportPoint(point);
            return new Vector3(rect.x + uv.x * rect.width, rect.yMax - uv.y * rect.height);
        }

        private void CameraInput(Rect rect, Rect toolRail)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID("BladeLab.EnemyCamera".GetHashCode(), FocusType.Passive);
            bool inside = rect.Contains(e.mousePosition) && !toolRail.Contains(e.mousePosition);
            if (e.type == EventType.MouseDown && inside && (e.button == 1 || e.button == 2))
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseDrag)
            {
                yaw += e.delta.x * .35f;
                pitch = Mathf.Clamp(pitch + e.delta.y * .3f, 4f, 70f);
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && inside)
            {
                distance = Mathf.Clamp(distance * Mathf.Exp(.07f * e.delta.y), 2.1f, 9f);
                e.Use();
            }
        }

        private void Build(SlimeKind selected, EnemyArchetype model)
        {
            Dispose();
            kind = selected;
            archetype = model;
            preview = new PreviewRenderUtility();
            var root = EditorUtility.CreateGameObjectWithHideFlags("Enemy tuning preview", HideFlags.HideAndDontSave);
            preview.AddSingleGO(root);
            var floor = ArenaArtParts.Child(root.transform, "Floor");
            floor.transform.localScale = Vector3.one * 8f;
            floor.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("New-Plane.fbx");
            floor.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/PracticeFloor.mat");
            actor = ArenaArtParts.Child(root.transform, "Enemy").AddComponent<SlimeArt>();
            actor.Build(selected, model);
            actor.transform.rotation = Quaternion.LookRotation(Vector3.right);
            preview.ambientColor = new Color(.36f, .39f, .43f);
            preview.lights[0].transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            preview.lights[0].intensity = 1.15f;
            preview.lights[1].intensity = .6f;
            preview.camera.clearFlags = CameraClearFlags.Color;
            preview.camera.backgroundColor = new Color(.10f, .13f, .16f);
            preview.camera.nearClipPlane = .1f;
            preview.camera.farClipPlane = 120f;
            preview.camera.orthographic = true;
            previousTime = EditorApplication.timeSinceStartup;
            clock = 0f;
        }

        public void Dispose()
        {
            preview?.Cleanup();
            preview = null;
            actor = null;
        }
    }
}
