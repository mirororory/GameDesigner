using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeLab.Editor
{
    // Batch-mode input regression. Send IMGUI events to the production panel without touching the desktop cursor.
    internal sealed class TuningPanelInputCheck : EditorWindow
    {
        private const string Pending = "BladeLab.CheckTuningPanel";
        private PracticeHud hud;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Practice.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void AfterReload()
        {
            if (SessionState.GetBool(Pending, false))
                EditorApplication.update += RunWhenReady;
        }

        private static void RunWhenReady()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var game = FindObjectOfType<PracticeGame>();
            if (game == null || game.PracticeCamera == null) return;
            SessionState.EraseBool(Pending);
            EditorApplication.update -= RunWhenReady;
            try
            {
                game.SetMonstersEnabled(false);
                game.Paused = true;
                var window = CreateInstance<TuningPanelInputCheck>();
                window.hud = FindObjectOfType<PracticeHud>();
                window.hud.SetTuningOpen(true);
                window.position = new Rect(20, 20, 1280, 800);
                window.ShowUtility();
                window.SendEvent(new Event { type = EventType.Layout });
                window.Verify(game);
                Debug.Log("TUNING PANEL INPUT PASSED");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private void OnGUI()
        {
            if (hud == null) return;
            panelScale = Mathf.Min(1.35f, Mathf.Min(Screen.width / 1120f, Screen.height / 760f));
            panelOrigin = new Vector2(Screen.width - 360f * panelScale, 18f * panelScale);
            hud.SendMessage("OnGUI");
        }

        private void Verify(PracticeGame game)
        {
            // Read the actual render size from this window's GUI context.
            SendEvent(new Event { type = EventType.Layout });
            VerifyGuns(game);
            VerifyTravelAndStability(game);
            Click(216, 60);
            Require(game.SelectedMove == SwordMove.Spin, "Click selects the fifth technique");
            Click(148, 146);
            Require(game.IsPosePreview && !game.IsSpinActive &&
                Mathf.Approximately(game.PreviewTime, game.Settings.ChargeSeconds),
                "Fifth technique rotation marker samples full charge without starting a live spin");
            game.EndPosePreview();
            Click(81, 60);
            Require(game.SelectedMove == SwordMove.Vertical, "Click selects vertical cleave");
            float horizontalWindup = game.SettingsFor(SwordMove.Horizontal).Windup;
            float originalWindup = game.Settings.Windup;
            float thumbX = 21f + 139f * Mathf.InverseLerp(.025f, 2f, originalWindup);
            float targetX = thumbX < 84f ? 117f : 52f;
            Mouse(EventType.MouseDown, thumbX, 275);
            Mouse(EventType.MouseDrag, targetX, 275);
            Mouse(EventType.MouseUp, targetX, 275);
            float editedWindup = game.Settings.Windup;
            Require(Mathf.Abs(editedWindup - originalWindup) > .1f &&
                Mathf.Approximately(horizontalWindup, game.SettingsFor(SwordMove.Horizontal).Windup),
                "Dragging the startup slider changes only the selected move");
            Mouse(EventType.MouseDown, 75, 115);
            Require(game.IsPosePreview, "Mouse-down enters preview");
            Mouse(EventType.MouseDrag, 282, 115);
            float later = game.PreviewTime;
            Mouse(EventType.MouseDrag, 92, 115);
            Require(game.PreviewTime < later && game.Health == 100, "Dragging back samples an earlier pose without damage");
            Mouse(EventType.MouseDrag, -40, 114);
            Mouse(EventType.MouseUp, -40, 114);
            Require(game.PreviewTime == 0f && game.IsPosePreview, "Drag outside clamps to zero and releases capture");
            Mouse(EventType.MouseDrag, 230, 115);
            Require(game.PreviewTime == 0f, "Released pointer no longer scrubs");
            Click(139, 148);
            Require(Mathf.Abs(game.PreviewTime - game.Settings.VisualContact) < .001f, "Blade marker seeks exact contact");
            Click(281, 223);
            Require(game.PreviewGaitMode == PreviewGait.SideRun && game.IsPosePreview &&
                Mathf.Abs(game.PreviewTime - game.Settings.VisualContact) < .001f,
                "Side-running preview retains the exact blade marker");
            Click(140, 24);
            Mouse(EventType.MouseDown, 22, 365);
            Mouse(EventType.MouseDrag, 244, 365);
            Mouse(EventType.MouseUp, 244, 365);
            Require(game.SwordPreviewCharge01 > .6f && game.IsPosePreview && game.Health == PracticeGame.MaxHealth,
                "Dragging sword preview charge changes the inspected strike without hitting the live target");
            game.SetSwordPreviewCharge(0f);
            Click(192, 24);
            float walkSpeed = game.MotionSettings.WalkSpeed;
            thumbX = 21f + 139f * Mathf.InverseLerp(1f, 9f, walkSpeed);
            targetX = thumbX < 84f ? 121f : 51f;
            Mouse(EventType.MouseDown, thumbX, 300);
            Mouse(EventType.MouseDrag, targetX, 300);
            Mouse(EventType.MouseUp, targetX, 300);
            Require(Mathf.Abs(game.MotionSettings.WalkSpeed - walkSpeed) > .4f &&
                Mathf.Approximately(game.Settings.Windup, editedWindup), "Movement slider edits live motor parameters only");
            VerifyJumpSettings(game);
            Click(100, 475);
            Require(!game.IsPosePreview && game.IsCasting && game.ActiveMove == SwordMove.Vertical && !game.Paused &&
                Mathf.Approximately(game.ActiveSettings.Windup, editedWindup),
                "Test button starts selected real cast");
        }

        private void VerifyJumpSettings(PracticeGame game)
        {
            MovementSettings before = game.MotionSettings;
            float bladeTime = game.PreviewTime;
            Click(165, 258);
            DragJumpSlider(21f, 379f, before.DoubleJumpApex, MovementSettings.MinDoubleJumpApex, MovementSettings.MaxDoubleJumpApex);
            DragJumpSlider(182f, 379f, before.DoubleJumpWindow, MovementSettings.MinDoubleJumpWindow, MovementSettings.MaxDoubleJumpWindow);
            MovementSettings second = game.MotionSettings;
            Require(Mathf.Abs(second.DoubleJumpApex - before.DoubleJumpApex) > .12f &&
                Mathf.Abs(second.DoubleJumpWindow - before.DoubleJumpWindow) > .06f &&
                Mathf.Approximately(second.ChargedJumpApex, before.ChargedJumpApex) &&
                Mathf.Approximately(second.JumpChargeSeconds, before.JumpChargeSeconds),
                "Air panel edits the second-jump height and window independently of charged jump");

            DragJumpSlider(21f, 415f, before.ChargedJumpApex, MovementSettings.MinChargedJumpApex, MovementSettings.MaxChargedJumpApex);
            DragJumpSlider(182f, 415f, before.JumpChargeSeconds, MovementSettings.MinJumpChargeSeconds, MovementSettings.MaxJumpChargeSeconds);
            MovementSettings charge = game.MotionSettings;
            Require(Mathf.Abs(charge.ChargedJumpApex - before.ChargedJumpApex) > .15f &&
                Mathf.Abs(charge.JumpChargeSeconds - before.JumpChargeSeconds) > .10f &&
                Mathf.Approximately(charge.DoubleJumpApex, second.DoubleJumpApex) &&
                Mathf.Approximately(charge.DoubleJumpWindow, second.DoubleJumpWindow),
                "Air panel edits charged-jump height and full-charge time independently of second jump");
            Require(Mathf.Approximately(charge.JumpApex, before.JumpApex) &&
                Mathf.Approximately(charge.RiseGravity, before.RiseGravity) &&
                Mathf.Approximately(charge.FallGravity, before.FallGravity) &&
                Mathf.Approximately(charge.WalkSpeed, before.WalkSpeed) &&
                game.IsPosePreview && Mathf.Approximately(game.PreviewTime, bladeTime) && !game.IsAirborne,
                "Jump tuning preserves existing motor values and the paused sword preview without making the fighter jump");

            game.MotionSettings = before;
            Click(66, 258);
        }

        private void DragJumpSlider(float travelStart, float y, float value, float min, float max)
        {
            float thumb = travelStart + 139f * Mathf.InverseLerp(min, max, value);
            float target = travelStart + (thumb < travelStart + 69.5f ? 105f : 35f);
            Drag(thumb, target, y);
        }

        private void VerifyTravelAndStability(PracticeGame game)
        {
            string original = game.ExportSettingsJson();
            game.ResetTrial();
            Click(81, 60);
            Click(192, 24);
            Click(275, 258);
            var skill = game.Settings;
            skill.LightStepDistance = 0f;
            skill.FullChargeStepDistance = 0f;
            skill.UseDefaultFullChargeStep = false;
            game.Settings = skill;
            Drag(90, 42, 380);
            Drag(251, 300, 380);
            Require(game.Settings.LightStepDistance < 0f && game.Settings.FullChargeStepDistance > 0f,
                "Sword movement sliders independently set a backward tap and forward charged strike");
            Click(90, 409);
            Require(game.Settings.UseDefaultFullChargeStep && game.Settings.LightStepDistance < 0f &&
                SwordMoves.Footprint(SwordMove.Vertical, game.Settings, 1f).Step < 0f,
                "Restore range link restores charged cleave recoil and keeps the custom tap");
            Click(306, 60);
            Click(183, 24);
            var machine = GunSettings.Default(GunKind.MachineGun);
            machine.RecoilDistance = 0f;
            game.SetGunSettings(GunKind.MachineGun, machine);
            Drag(21, 92, 395);
            float hip = game.SelectedGunSettings.HipBurstStability;
            Require(hip > .30f && game.SelectedGunSettings.AimBurstStability == 0f,
                "Hip stability slider changes only machine-gun hip fire");
            Drag(182, 310, 395);
            Require(game.SelectedGunSettings.AimBurstStability > .70f && Mathf.Approximately(hip, game.SelectedGunSettings.HipBurstStability),
                "ADS stability slider is independent of hip stability");
            Drag(251, 203, 354);
            float machineDistance = game.SelectedGunSettings.RecoilDistance;
            Click(261, 60);
            var pistol = GunSettings.Default(GunKind.Pistol);
            pistol.RecoilDistance = 0f;
            game.SetGunSettings(GunKind.Pistol, pistol);
            Drag(251, 296, 354);
            Require(machineDistance < 0f && game.SelectedGunSettings.RecoilDistance > 0f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).RecoilDistance, machineDistance),
                "Each weapon's signed recoil distance can be dragged and survives switching weapons");
            game.ImportSettingsJson(original);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            Click(192, 24);
            Click(64, 258);
            Click(86, 24);
        }

        private void Drag(float fromX, float toX, float y)
        {
            Mouse(EventType.MouseDown, fromX, y);
            Mouse(EventType.MouseDrag, toX, y);
            Mouse(EventType.MouseUp, toX, y);
        }

        private void VerifyGuns(PracticeGame game)
        {
            string settingsBefore = game.ExportSettingsJson();
            game.SetGunSettings(GunKind.Pistol, GunSettings.Default(GunKind.Pistol));
            game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
            game.ResetTrial();
            game.PositionDummy(6f, 0f);
            Click(261, 60);
            Require(game.SelectedGun == GunKind.Pistol, "Click equips the pistol");

            int ammo = game.GunAmmo;
            float speed = game.SelectedGunSettings.BulletSpeed;
            float machineGunSpeed = game.GunSettingsFor(GunKind.MachineGun).BulletSpeed;
            float thumb = 21f + 139f * Mathf.InverseLerp(3f, 60f, speed);
            Mouse(EventType.MouseDown, thumb, 199);
            Mouse(EventType.MouseDrag, 124, 199);
            Mouse(EventType.MouseUp, 124, 199);
            Require(Mathf.Abs(game.SelectedGunSettings.BulletSpeed - speed) > 1f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).BulletSpeed, machineGunSpeed),
                "Pistol speed slider edits only the equipped gun profile");
            float spread = game.SelectedGunSettings.SpreadDegrees;
            float machineGunSpread = game.GunSettingsFor(GunKind.MachineGun).SpreadDegrees;
            float spreadThumb = 21f + 139f * Mathf.InverseLerp(0f, 45f, spread);
            Mouse(EventType.MouseDown, spreadThumb, 367);
            Mouse(EventType.MouseDrag, 119, 367);
            Mouse(EventType.MouseUp, 119, 367);
            Require(Mathf.Abs(game.SelectedGunSettings.SpreadDegrees - spread) > 5f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).SpreadDegrees, machineGunSpread),
                "The scatter angle slider edits only the selected pistol's full cone angle");
            Require(game.GunAmmo == ammo && game.GunProjectileCount == 0,
                "Selecting and dragging gun controls leaves the magazine and projectile count intact");

            Click(105, 470);
            Require(game.GunAmmo == ammo - 1 && game.GunProjectileCount == 1,
                "Explicit test-shot button consumes one round and spawns its projectile");
            Click(275, 470);
            Require(game.IsReloading && game.ReloadRemaining > 0f, "Reload button starts the configured pistol reload");
            Click(306, 60);
            Require(game.SelectedGun == GunKind.MachineGun && !game.IsReloading &&
                game.GunAmmo == game.SelectedGunSettings.MagazineSize,
                "Machine-gun selection cancels pistol reload and displays its own independent magazine");
            game.ResetTrial();
            Click(285, 429);
            int health = game.Health;
            Click(105, 470);
            Require(game.GunProjectileCount == 1, "Out-of-range test spawns a real machine-gun projectile");
            GunSettings machineGun = game.SelectedGunSettings;
            game.Simulate(machineGun.Range / machineGun.BulletSpeed + .45f, Vector3.zero);
            Require(game.Health == health && game.GunProjectileCount == 0,
                "The out-of-range preset lets the round expire without damaging the dummy");
            bool guide = game.ShowSector;
            Click(257, 551);
            Require(game.ShowSector != guide, "Gun panel toggles ballistic preview");
            game.ShowSector = guide;

            Click(241, 24);
            Require(game.IsPosePreview && game.PreviewFighterTransform != null,
                "Gun timeline tab opens an isolated preview character");
            Click(133, 98);
            Click(44, 132);
            Click(280, 132);
            Click(168, 163);
            Require(game.GunPreviewOptions.Gait == GunPreviewGait.SideWalk && game.GunPreviewOptions.Side == -1 &&
                game.GunPreviewOptions.Aim && game.GunPreviewOptions.Mode == GunPreviewMode.Burst &&
                game.GunPreviewShotTimes.Count == 6, "Gun timeline accepts leftward aimed six-shot movement");
            int liveAmmo = game.GunAmmo;
            Mouse(EventType.MouseDown, 34, 283);
            Mouse(EventType.MouseDrag, 282, 283);
            float gunLater = game.PreviewTime;
            Mouse(EventType.MouseDrag, 61, 283);
            Mouse(EventType.MouseUp, 61, 283);
            Require(game.IsPosePreview && gunLater > game.PreviewTime && game.GunAmmo == liveAmmo &&
                game.Health == health && game.GunProjectileCount == 0,
                "Dragging the gun timeline back preserves live ammo, target health, and projectiles");
            Click(174, 348);
            Require(game.GunPreviewAtShot && game.GunPreviewShotCount == 6,
                "The last-shot shortcut samples the sixth frozen muzzle");
            float oldShotTime = game.PreviewTime;
            Click(129, 24);
            float interval = game.SelectedGunSettings.FireInterval;
            float intervalThumb = 21f + 139f * Mathf.InverseLerp(.04f, .80f, interval);
            Mouse(EventType.MouseDown, intervalThumb, 328);
            Mouse(EventType.MouseDrag, 104, 328);
            Mouse(EventType.MouseUp, 104, 328);
            Click(240, 24);
            Require(game.GunPreviewAtShot && game.GunPreviewShotCount == 6 &&
                game.PreviewTime > oldShotTime && game.GunAmmo == liveAmmo,
                "Editing fire interval resamples the same sixth-shot event without firing live");
            Click(183, 24);
            float heat = game.SelectedGunSettings.HeatPerShot;
            float heatThumb = 21f + 139f * Mathf.Clamp01(heat);
            Mouse(EventType.MouseDown, heatThumb, 273);
            Mouse(EventType.MouseDrag, 123, 273);
            Mouse(EventType.MouseUp, 123, 273);
            Require(game.SelectedGunSettings.HeatPerShot > heat + .1f && game.GunPreviewAtShot,
                "Handling sliders edit the selected gun while retaining its timeline event");
            Click(239, 24);
            Click(272, 474);
            Require(!game.IsPosePreview && game.PreviewFighterTransform == null && game.GunAmmo == liveAmmo,
                "The preview exit restores the live character without firing");
            Click(128, 24);

            game.ImportSettingsJson(settingsBefore);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            game.Paused = true;
        }

        private void Click(float x, float y)
        {
            Mouse(EventType.MouseDown, x, y);
            Mouse(EventType.MouseUp, x, y);
        }

        private Vector2 panelOrigin;
        private float panelScale;

        private void Mouse(EventType type, float x, float y)
        {
            SendEvent(new Event { type = type, button = 0,
                mousePosition = panelOrigin + new Vector2(x, y) * panelScale });
        }

        private static void Require(bool passed, string description)
        {
            if (!passed) throw new InvalidOperationException(description);
            Debug.Log("Panel input verified: " + description);
        }
    }
}
