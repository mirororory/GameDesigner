using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private PracticeGame gunPreviewShadow;
        private GunKind configuredGunPreview;
        private GunPreviewOptions configuredGunOptions;
        private GunSequence gunPreviewSequence;
        private float gunPreviewCursor = -1f;
        private bool gunPreviewHasPartialTick;
        private readonly List<(Renderer renderer, bool hidden)> gunPreviewHidden = new List<(Renderer, bool)>();
        private bool hasGunPreviewStart;

        public Vector3 GunPreviewStartPosition { get; private set; }
        public Quaternion GunPreviewStartRotation { get; private set; }
        public Vector3 GunPreviewTarget { get; private set; }
        internal GunSequenceSeed GunPreviewSeed { get; private set; }
        public Transform PreviewFighterTransform => IsPosePreview && hasGunPreviewStart && gunPreviewShadow != null
            ? gunPreviewShadow.fighter : null;
        public IReadOnlyList<GunSequenceMark> GunPreviewMarks => gunPreviewSequence?.Marks ?? Array.Empty<GunSequenceMark>();
        public IReadOnlyList<float> GunPreviewShotTimes => gunPreviewSequence?.ShotTimes ?? Array.Empty<float>();
        public float GunPreviewDuration => gunPreviewSequence?.Duration ?? 0f;
        public int GunPreviewAmmo => hasGunPreviewStart ? gunPreviewShadow.GunAmmo : GunPreviewOptions.StartAmmo;
        public float GunPreviewHeat => hasGunPreviewStart ? gunPreviewShadow.GunAimHeat : 0f;
        public float GunPreviewInitialHeat => hasGunPreviewStart ? GunPreviewSeed.Handling.Heat : GunAimHeat;
        public float GunPreviewRecoilTravel => hasGunPreviewStart ? gunPreviewShadow.GunRecoilTravel : 0f;
        public bool GunPreviewIsReloading => hasGunPreviewStart && gunPreviewShadow.IsReloading;
        public float GunPreviewReloadProgress => hasGunPreviewStart ? gunPreviewShadow.ReloadProgress01 : 0f;
        public GunAimSample GunPreviewAim => hasGunPreviewStart ? gunPreviewShadow.CurrentGunAim : default;
        public GunAimSample GunPreviewLastShotAim => hasGunPreviewStart ? gunPreviewShadow.LastGunShotAim : default;
        public int GunPreviewShotCount => hasGunPreviewStart ? gunPreviewShadow.GunShotCount : 0;
        public bool GunPreviewAtShot
        {
            get
            {
                if (GunPreviewShotCount == 0 || !gunPreviewShadow.HasLastGunShotAim)
                    return false;
                foreach (float shot in gunPreviewSequence.ShotTimes)
                    if (Mathf.Abs(PreviewTime - shot) < .00005f) return true;
                return false;
            }
        }
        public GunPreviewOptions GunPreviewOptions => configuredGunPreview == SelectedGun ? configuredGunOptions
            : new GunPreviewOptions
            {
                Gait = GunPreviewGait.Standing,
                Mode = SelectedGun == GunKind.MachineGun ? GunPreviewMode.Burst : GunPreviewMode.Single,
                Side = 1,
                StartAmmo = GunAmmo
            };

        public void ConfigureGunPreview(GunPreviewOptions options)
        {
            if (SelectedGun == GunKind.None)
                return;

            options.Side = options.Side < 0 ? -1 : 1;
            int capacity = SelectedGunSettings.MagazineSize;
            options.StartAmmo = Mathf.Clamp(options.StartAmmo, 0, options.Mode == GunPreviewMode.Reload ? capacity - 1 : capacity);
            configuredGunPreview = SelectedGun;
            configuredGunOptions = options;
            if (hasGunPreviewStart)
                RefreshGunPreview();
            else
                BeginPosePreview(0f);
        }

        public void RefreshGunPreview()
        {
            if (!hasGunPreviewStart || SelectedGun == GunKind.None)
                return;

            GunSequence previous = gunPreviewSequence;
            gunPreviewSequence = new GunSequence(GunPreviewOptions, SelectedGunSettings, SelectedGun);
            configuredGunOptions = gunPreviewSequence.Options;
            gunPreviewCursor = -1f;
            SampleGunPreview(RemapGunPreviewTime(previous, gunPreviewSequence, PreviewTime));
        }

        private void BeginGunPosePreview(float seconds)
        {
            if (!hasGunPreviewStart)
            {
                GunPreviewSeed = CaptureGunSequenceSeed();
                GunPreviewStartPosition = Ground(fighter.position);
                GunPreviewStartRotation = fighter.rotation;
                GunPreviewTarget = GunPreviewSeed.AimPoint;
                GunPreviewOptions options = GunPreviewOptions;
                configuredGunOptions = options;
                configuredGunPreview = SelectedGun;
                hasGunPreviewStart = true;
                IsPosePreview = true;
                SetCombatWaveVisibility(false);
                HideGunPreviewRenderers(fighter.GetComponentsInChildren<Renderer>(true));
                foreach (GunShotArt shot in GetComponentsInChildren<GunShotArt>())
                {
                    if (gunPreviewShadow == null || !shot.transform.IsChildOf(gunPreviewShadow.transform))
                        HideGunPreviewRenderers(shot.GetComponentsInChildren<Renderer>(true));
                }
                EnsureGunPreviewShadow();
                gunPreviewSequence = new GunSequence(options, SelectedGunSettings, SelectedGun);
                configuredGunOptions = gunPreviewSequence.Options;
                gunPreviewCursor = -1f;
            }

            SampleGunPreview(seconds);
        }

        private void EnsureGunPreviewShadow()
        {
            if (gunPreviewShadow == null)
            {
                var world = new GameObject("Gun timeline preview");
                world.transform.SetParent(transform, false);
                gunPreviewShadow = world.AddComponent<PracticeGame>();
                gunPreviewShadow.enabled = false;
                gunPreviewShadow.MonstersEnabled = false;
                var ghost = new GameObject("Preview fighter").AddComponent<FighterArt>();
                ghost.transform.SetParent(world.transform, false);
                ghost.transform.SetPositionAndRotation(GunPreviewStartPosition, GunPreviewStartRotation);
                ghost.Build();
                var hiddenDummy = new GameObject("Preview target collision").AddComponent<DummyArt>();
                hiddenDummy.transform.SetParent(world.transform, false);
                hiddenDummy.transform.position = GunPreviewSeed.DummyPosition;
                hiddenDummy.Build();
                foreach (Renderer view in hiddenDummy.GetComponentsInChildren<Renderer>(true))
                    view.forceRenderingOff = true;
                gunPreviewShadow.Initialize(ghost.transform, hiddenDummy.transform, aimCamera, ghost, hiddenDummy, null,
                    enableCombatAudio: false);
                gunPreviewShadow.SetPresentationOverride(presentationOverride);
                gunPreviewShadow.persistSettings = false;
                gunPreviewShadow.ShowSector = false;
                gunPreviewShadow.Paused = true;
            }

            gunPreviewShadow.gameObject.SetActive(true);
        }

        private void SampleGunPreview(float seconds)
        {
            float next = Mathf.Clamp(seconds, 0f, gunPreviewSequence.Duration);
            if (gunPreviewCursor >= 0f && next == PreviewTime) return;
            if (gunPreviewCursor < 0f || next < PreviewTime || gunPreviewHasPartialTick)
            {
                gunPreviewShadow.MotionSettings = MotionSettings;
                gunPreviewShadow.SetGunSettings(SelectedGun, SelectedGunSettings);
                gunPreviewSequence.Prepare(gunPreviewShadow, GunPreviewStartPosition, GunPreviewStartRotation,
                    GunPreviewTarget, GunPreviewSeed);
                gunPreviewCursor = -1f;
            }
            PreviewTime = next;
            gunPreviewSequence.PlayTo(gunPreviewShadow, GunPreviewTarget, ref gunPreviewCursor, PreviewTime);
            // A scrub can stop between fixed ticks. Show that exact pose, and discard the fractional
            // step on the next seek so the path taken by the slider cannot affect later poses.
            float remainder = PreviewTime - gunPreviewCursor;
            gunPreviewHasPartialTick = remainder > .0000002f;
            if (gunPreviewHasPartialTick)
                gunPreviewSequence.SampleMotion(gunPreviewShadow, GunPreviewTarget, remainder);
            DrawGunTimelineGuide();
            UpdateSector();
        }

        internal void DrawGunTimelineGuide()
        {
            if (!hasGunPreviewStart || gunPreviewShadow == null)
                return;

            bool frozenShot = GunPreviewAtShot;
            if (!ShowSector || (gunPreviewShadow.IsReloading && !frozenShot))
            {
                if (gunPreviewShadow.gunPreview != null)
                    gunPreviewShadow.gunPreview.enabled = false;
                return;
            }

            if (gunPreviewShadow.gunPreview == null)
            {
                var line = new GameObject("Timeline muzzle guide").AddComponent<LineRenderer>();
                line.transform.SetParent(gunPreviewShadow.transform, false);
                gunPreviewShadow.gunPreview = line;
                var material = new Material(Resources.Load<Shader>("PracticeSector"));
                material.color = new Color(.55f, .89f, 1f, .68f);
                gunPreviewShadow.gunPreviewMaterial = material;
                line.sharedMaterial = material;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.useWorldSpace = true;
                line.positionCount = gunPreviewShadow.gunPreviewPoints.Length;
                line.widthMultiplier = .022f;
            }

            GunAimSample aim = frozenShot ? gunPreviewShadow.LastGunShotAim : gunPreviewShadow.CurrentGunAim;
            GunTrajectory path = aim.Trajectory;
            gunPreviewShadow.ClosestGunTarget(path, 0f, path.Range, out float span);
            Vector3[] points = gunPreviewShadow.gunPreviewPoints;
            for (int i = 0; i < points.Length; i++)
                points[i] = path.Position(span * i / (points.Length - 1));
            gunPreviewShadow.gunPreviewMaterial.color = frozenShot ? new Color(1f, .73f, .39f, .82f)
                : new Color(.55f, .89f, 1f, .68f);
            gunPreviewShadow.gunPreview.SetPositions(points);
            gunPreviewShadow.gunPreview.enabled = true;
        }

        private void HideGunPreviewRenderers(Renderer[] renderers)
        {
            foreach (Renderer view in renderers)
            {
                gunPreviewHidden.Add((view, view.forceRenderingOff));
                view.forceRenderingOff = true;
            }
        }

        private void EndGunPosePreview()
        {
            if (!hasGunPreviewStart)
                return;

            hasGunPreviewStart = false;
            gunPreviewSequence = null;
            gunPreviewCursor = -1f;
            if (gunPreviewShadow != null)
                gunPreviewShadow.gameObject.SetActive(false);
            foreach (var (view, hidden) in gunPreviewHidden)
            {
                if (view != null)
                    view.forceRenderingOff = hidden;
            }
            gunPreviewHidden.Clear();
        }

        private static float RemapGunPreviewTime(GunSequence previous, GunSequence next, float time)
        {
            if (previous == null || previous.Marks.Count == 0)
                return Mathf.Clamp(time, 0f, next.Duration);

            IReadOnlyList<GunSequenceMark> marks = previous.Marks;
            int selected = 0;
            for (int i = 1; i < marks.Count && marks[i].Time <= time; i++)
                selected = i;
            float from = marks[selected].Time;
            float to = selected + 1 < marks.Count ? marks[selected + 1].Time : previous.Duration;
            float fraction = Mathf.InverseLerp(from, to, time);
            string label = marks[selected].Label;
            int occurrence = 0;
            for (int i = 0; i <= selected; i++)
                if (marks[i].Label == label) occurrence++;

            for (int i = 0; i < next.Marks.Count; i++)
            {
                if (next.Marks[i].Label != label || --occurrence > 0)
                    continue;
                float end = i + 1 < next.Marks.Count ? next.Marks[i + 1].Time : next.Duration;
                return Mathf.Lerp(next.Marks[i].Time, end, fraction);
            }
            return Mathf.Clamp(time, 0f, next.Duration);
        }
    }
}
