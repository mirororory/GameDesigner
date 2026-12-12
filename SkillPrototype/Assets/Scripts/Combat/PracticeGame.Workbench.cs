#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private bool workbenchEffectsVisible = true;
        private List<GunProjectile> workbenchVolley;

        internal void InitializeWorkbench(FighterArt actor, DummyArt target, Camera camera, PracticeSettingsData settings)
        {
            enabled = false;
            MonstersEnabled = false;
            moveSettings = settings;
            workbenchVolley = new List<GunProjectile>(8);
            InitializeWorld(actor.transform, target.transform, camera, actor, target, false, false);
        }

        internal void ShowPostureSample() => Pose(0,0);

        internal void ResetWorkbenchTake(PracticeSettingsData settings, Vector3 target)
        {
            moveSettings = settings;
            dummyStart = target;
            workbenchVolley.Clear();
            ResetTrial();
            fighter.rotation = Quaternion.identity;
            Pose(0f, 0f);
        }

        internal void SampleWorkbenchSword(SwordMove move, GunPreviewOptions options, float charge, float seconds, bool sampleEffects)
        {
            SelectMove(move);
            PreviewGaitMode = (PreviewGait)options.Gait;
            previewSide = options.Side < 0 ? -1 : 1;
            SwordPreviewCharge01 = Mathf.Clamp01(charge);
            BeginPosePreview(seconds, sampleEffects);
        }

        internal void AdvanceWorkbenchMotion(float seconds, Vector3 movement, bool sprint)
            => Advance(seconds, movement, false, sprint);

        internal void RefreshWorkbenchGuides()
        {
            UpdateSector();
            sector.HideTarget();
        }

        partial void ObserveWorkbenchProjectile(GunProjectile projectile, int pellet)
        {
            if (workbenchVolley == null) return;
            if (pellet == 0) workbenchVolley.Clear();
            workbenchVolley.Add(projectile);
        }

        internal int WorkbenchVolleyCount => HasLastGunShotAim ? workbenchVolley?.Count ?? 0 : 0;

        internal GunTrajectory WorkbenchPelletPath(int index, out float span)
        {
            GunProjectile projectile = workbenchVolley[index];
            GunTrajectory path = projectile.Path;
            span = projectile.Distance;
            if (projectile.Flying) ClosestGunTarget(path, span, path.Range, out span);
            return path;
        }

        internal void SetWorkbenchEffectsVisible(bool visible)
        {
            if (visible && workbenchEffectsVisible) return;
            workbenchEffectsVisible = visible;
            if (dashStreak != null) dashStreak.forceRenderingOff = !visible;
            foreach (WaveArt effect in GetComponentsInChildren<WaveArt>(true))
                foreach (Renderer view in effect.GetComponentsInChildren<Renderer>(true)) view.forceRenderingOff = !visible;
            foreach (GunShotArt effect in GetComponentsInChildren<GunShotArt>(true))
                foreach (Renderer view in effect.GetComponentsInChildren<Renderer>(true)) view.forceRenderingOff = !visible;
        }

        internal void ReleaseWorkbench()
        {
            workbenchVolley?.Clear();
            foreach (WaveArt view in GetComponentsInChildren<WaveArt>(true)) view.ReleaseArt();
            foreach (GunShotArt view in GetComponentsInChildren<GunShotArt>(true)) view.ReleaseArt();
            fighterArt?.ReleaseArt();
            dummyArt?.ReleaseArt();
            ReleaseWorld();
        }
    }
}
#endif
