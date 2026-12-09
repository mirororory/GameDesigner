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
            // An EditorWindow is laid out in GUI points, even when Screen reports device pixels.
            Vector2 viewport = position.size;
            panelScale = Mathf.Min(1.35f, Mathf.Min(viewport.x / 1120f, viewport.y / 760f));
            panelOrigin = new Vector2(viewport.x - 360f * panelScale, 18f * panelScale);
            hud.SendMessage("DrawHud", viewport);
        }

        private void Verify(PracticeGame game)
        {
            // Read the actual render size from this window's GUI context.
            SendEvent(new Event { type = EventType.Layout });
            VerifyGuns(game);
            VerifyTravelAndStability(game);
            Click(296, 101);
            Require(game.SelectedMove == SwordMove.Spin, "Click selects the fifth technique");
            Click(148, 224);
            Require(game.IsPosePreview && !game.IsSpinActive &&
                Mathf.Approximately(game.PreviewTime, game.Settings.ChargeSeconds),
                "Fifth technique rotation marker samples full charge without starting a live spin");
            game.EndPosePreview();
            Click(107, 101);
            Require(game.SelectedMove == SwordMove.Vertical, "Click selects vertical cleave");
            float horizontalWindup = game.SettingsFor(SwordMove.Horizontal).Windup;
            float originalWindup = game.Settings.Windup;
            float thumbX = 21f + 139f * Mathf.InverseLerp(.025f, 2f, originalWindup);
            float targetX = thumbX < 84f ? 117f : 52f;
            Mouse(EventType.MouseDown, thumbX, 353);
            Mouse(EventType.MouseDrag, targetX, 353);
            Mouse(EventType.MouseUp, targetX, 353);
            float editedWindup = game.Settings.Windup;
            Require(Mathf.Abs(editedWindup - originalWindup) > .1f &&
                Mathf.Approximately(horizontalWindup, game.SettingsFor(SwordMove.Horizontal).Windup),
                "Dragging the startup slider changes only the selected move");
            Wheel(51, 331, -1);
            Require(Mathf.Abs(game.Settings.Windup - editedWindup - .005f) < .0001f, "Wheel over the slider label nudges exactly 5 ms");
            Wheel(51, 331, -1, true);
            Require(Mathf.Abs(game.Settings.Windup - editedWindup - .030f) < .0001f, "Shift-wheel advances five steps");
            editedWindup = game.Settings.Windup;
            Mouse(EventType.MouseDown, 75, 193);
            Require(game.IsPosePreview, "Mouse-down enters preview");
            Mouse(EventType.MouseDrag, 282, 193);
            float later = game.PreviewTime;
            Mouse(EventType.MouseDrag, 92, 193);
            Require(game.PreviewTime < later && game.Health == 100, "Dragging back samples an earlier pose without damage");
            Mouse(EventType.MouseDrag, -40, 192);
            Mouse(EventType.MouseUp, -40, 192);
            Require(game.PreviewTime == 0f && game.IsPosePreview, "Drag outside clamps to zero and releases capture");
            Mouse(EventType.MouseDrag, 230, 193);
            Require(game.PreviewTime == 0f, "Released pointer no longer scrubs");
            Click(139, 226);
            Require(Mathf.Abs(game.PreviewTime - game.Settings.VisualContact) < .001f, "Blade marker seeks exact contact");
            Click(281, 301);
            Require(game.PreviewGaitMode == PreviewGait.SideRun && game.IsPosePreview &&
                Mathf.Abs(game.PreviewTime - game.Settings.VisualContact) < .001f,
                "Side-running preview retains the exact blade marker");
            Click(132, 136);
            Mouse(EventType.MouseDown, 22, 443);
            Mouse(EventType.MouseDrag, 244, 443);
            Mouse(EventType.MouseUp, 244, 443);
            Require(game.SwordPreviewCharge01 > .6f && game.IsPosePreview && game.Health == PracticeGame.MaxHealth,
                "Dragging sword preview charge changes the inspected strike without hitting the live target");
            game.SetSwordPreviewCharge(0f);
            Click(211, 63);
            float walkSpeed = game.MotionSettings.WalkSpeed;
            thumbX = 21f + 139f * Mathf.InverseLerp(1f, 9f, walkSpeed);
            targetX = thumbX < 84f ? 121f : 51f;
            Mouse(EventType.MouseDown, thumbX, 206);
            Mouse(EventType.MouseDrag, targetX, 206);
            Mouse(EventType.MouseUp, targetX, 206);
            Require(Mathf.Abs(game.MotionSettings.WalkSpeed - walkSpeed) > .4f &&
                Mathf.Approximately(game.Settings.Windup, editedWindup), "Movement slider edits live motor parameters only");
            VerifyJumpSettings(game);
            VerifyRollSettings(game);
            Click(52, 63);
            Click(52, 136);
            Click(100, 578);
            Require(!game.IsPosePreview && game.IsCasting && game.ActiveMove == SwordMove.Vertical && !game.Paused &&
                Mathf.Approximately(game.ActiveSettings.Windup, editedWindup),
                "Test button starts selected real cast");
            VerifyControlsGuide(game);
        }

        private void VerifyControlsGuide(PracticeGame game)
        {
            const string presetKey = "BladeLab.MouseSwordControls";
            bool hadPreset = PlayerPrefs.HasKey(presetKey);
            int oldPreset = PlayerPrefs.GetInt(presetKey);
            hud.SetTuningOpen(false);
            game.ResetTrial();
            game.Paused = true;
            Vector2 viewport = position.size / panelScale;
            Vector2 origin = (viewport - new Vector2(868f, 582f)) * .5f;
            try
            {
                ClickAt(new Vector2(viewport.x - 70f, 77f));
                Require(game.ControlsOpen, "The on-screen controls button opens the preset comparison");
                ClickAt(origin + new Vector2(455f, 105f));
                Require(game.ControlsOpen && game.MouseSwordControls, "The mouse preset can be selected by clicking its column");
                ClickAt(origin + new Vector2(270f, 105f));
                Require(game.ControlsOpen && !game.MouseSwordControls, "The keyboard preset can be selected by clicking its column");
                ClickAt(origin + new Vector2(503f, 36f));
                Require(game.ControlsOpen && game.MonstersEnabled, "The controls guide can switch to slimes without closing");
                ClickAt(origin + new Vector2(786f, 36f));
                Require(!game.ControlsOpen && game.MonstersEnabled && game.Paused && !game.IsCasting,
                    "Closing the controls guide returns to the same paused field without casting");
            }
            finally
            {
                if (hadPreset) PlayerPrefs.SetInt(presetKey, oldPreset);
                else PlayerPrefs.DeleteKey(presetKey);
                PlayerPrefs.Save();
            }
        }

        private void ClickAt(Vector2 point)
        {
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = point * panelScale });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = point * panelScale });
        }

        private void Wheel(float x, float y, float delta, bool accelerated = false)
        {
            SendEvent(new Event { type = EventType.ScrollWheel, delta = new Vector2(0, delta),
                modifiers = accelerated ? EventModifiers.Shift : EventModifiers.None,
                mousePosition = panelOrigin + new Vector2(x, y) * panelScale });
        }

        private void VerifyJumpSettings(PracticeGame game)
        {
            MovementSettings before = game.MotionSettings;
            int health = game.Health;
            Click(131, 104);
            DragJumpSlider(21f, 285f, before.DoubleJumpApex, MovementSettings.MinDoubleJumpApex, MovementSettings.MaxDoubleJumpApex);
            DragJumpSlider(182f, 285f, before.DoubleJumpWindow, MovementSettings.MinDoubleJumpWindow, MovementSettings.MaxDoubleJumpWindow);
            MovementSettings second = game.MotionSettings;
            Require(Mathf.Abs(second.DoubleJumpApex - before.DoubleJumpApex) > .12f &&
                Mathf.Abs(second.DoubleJumpWindow - before.DoubleJumpWindow) > .06f &&
                Mathf.Approximately(second.ChargedJumpApex, before.ChargedJumpApex) &&
                Mathf.Approximately(second.JumpChargeSeconds, before.JumpChargeSeconds),
                "Air panel edits the second-jump height and window independently of charged jump");

            DragJumpSlider(21f, 321f, before.ChargedJumpApex, MovementSettings.MinChargedJumpApex, MovementSettings.MaxChargedJumpApex);
            DragJumpSlider(182f, 321f, before.JumpChargeSeconds, MovementSettings.MinJumpChargeSeconds, MovementSettings.MaxJumpChargeSeconds);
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
                !game.IsPosePreview && game.Health == health && !game.IsAirborne,
                "Jump tuning preserves motor values and target health without making the fighter jump");

            game.MotionSettings = before;
            Click(54, 104);
        }

        private void DragJumpSlider(float travelStart, float y, float value, float min, float max)
        {
            float thumb = travelStart + 139f * Mathf.InverseLerp(min, max, value);
            float target = travelStart + (thumb < travelStart + 69.5f ? 105f : 35f);
            Drag(thumb, target, y);
        }

        private void VerifyRollSettings(PracticeGame game)
        {
            MovementSettings before = game.MotionSettings;
            Click(211, 104);
            Click(59, 196);
            Require(game.IsRollPreview && game.PreviewTime == 0f, "Roll startup marker replaces the sword preview with a roll sample");
            Mouse(EventType.MouseDown, 43f, 166f);
            Mouse(EventType.MouseDrag, 251f, 166f);
            float later = game.PreviewTime;
            Mouse(EventType.MouseDrag, 84f, 166f);
            Mouse(EventType.MouseUp, 84f, 166f);
            Require(game.IsRollPreview && game.PreviewTime > 0f && game.PreviewTime < later && !game.IsRolling,
                "Roll timeline scrubs backward without starting a live roll");
            DragJumpSlider(21f, 343f, before.Roll.Distance, .25f, 5f);
            DragJumpSlider(182f, 343f, before.Roll.Duration, .24f, 1f);
            RollSettings changed = game.MotionSettings.Roll;
            Drag(21f + 139f * changed.InvulnerableFrom / changed.Duration, 56f, 379f);
            Drag(182f + 139f * changed.InvulnerableUntil / changed.Duration, 294f, 379f);
            RollSettings timed = game.MotionSettings.Roll;
            DragJumpSlider(21f, 415f, timed.StaminaCost, 0f, 50f);
            RollSettings after = game.MotionSettings.Roll;
            Require(Mathf.Abs(after.Distance - before.Roll.Distance) > .15f
                && Mathf.Abs(after.Duration - before.Roll.Duration) > .05f
                && Mathf.Abs(after.StaminaCost - before.Roll.StaminaCost) > 4f,
                "Roll panel separately edits distance, duration and stamina");
            Require(timed.InvulnerableFrom > before.Roll.InvulnerableFrom
                && timed.InvulnerableUntil > before.Roll.InvulnerableUntil
                && timed.InvulnerableFrom < timed.InvulnerableUntil && timed.InvulnerableUntil <= timed.Duration
                && game.IsRollPreview && game.MotionSettings.JumpApex == before.JumpApex,
                "Each invulnerability handle edits its own time while preserving roll preview and jump tuning");
            Click(166, 196);
            Require(Mathf.Approximately(game.PreviewTime, timed.InvulnerableFrom), "The updated invulnerability-open marker seeks its exact edited time");
            Click(276, 196);
            Require(Mathf.Approximately(game.PreviewTime, timed.InvulnerableUntil), "The invulnerability-close marker seeks its exact edited time");
            Click(165, 225);
            Require(Mathf.Approximately(game.PreviewTime, timed.Duration), "The next-action marker seeks the last roll frame");
            Click(208, 275);
            Require(Mathf.Abs(game.PreviewTime - (timed.Duration - 1f / 60f)) < .0001f, "Previous frame goes back a single 60 Hz step");
            Click(288, 275);
            Require(Mathf.Approximately(game.PreviewTime, timed.Duration), "Next frame returns to the roll's exact end");
            game.SetMonstersEnabled(true);
            Click(166, 196);
            float stamina = game.Stamina;
            Click(96, 578);
            Require(!game.IsPosePreview && game.IsRolling && game.MonstersEnabled && !game.Paused
                && Mathf.Approximately(game.Stamina, stamina - after.StaminaCost),
                "Roll trial starts from preview in the live slime encounter using the edited cost");
            game.SetMonstersEnabled(false);
            game.Paused = true;
            Click(253, 660);
            Require(Mathf.Approximately(game.MotionSettings.Roll.Duration, MovementSettings.Default.Roll.Duration) &&
                Mathf.Approximately(game.MotionSettings.WalkSpeed, before.WalkSpeed) &&
                Mathf.Approximately(game.MotionSettings.JumpApex, before.JumpApex),
                "Restore roll affects only the currently visible roll settings");
            game.MotionSettings = before;
            Click(54, 104);
        }

        private void VerifyTravelAndStability(PracticeGame game)
        {
            string original = game.ExportSettingsJson();
            game.ResetTrial();
            Click(107, 101);

            Click(215, 136);
            var skill = game.Settings;
            skill.LightStepDistance = 0f;
            skill.FullChargeStepDistance = 0f;
            skill.UseDefaultFullChargeStep = false;
            game.Settings = skill;
            Drag(90, 42, 431);
            Drag(251, 300, 431);
            Require(game.Settings.LightStepDistance < 0f && game.Settings.FullChargeStepDistance > 0f,
                "Sword movement sliders independently set a backward tap and forward charged strike");
            Click(90, 460);
            Require(game.Settings.UseDefaultFullChargeStep && game.Settings.LightStepDistance < 0f &&
                SwordMoves.Footprint(SwordMove.Vertical, game.Settings, 1f).Step < 0f,
                "Restore range link restores charged cleave recoil and keeps the custom tap");
            Click(132, 63);
            Click(248, 101);
            Click(171, 136);
            var machine = GunSettings.Default(GunKind.MachineGun);
            machine.RecoilDistance = 0f;
            game.SetGunSettings(GunKind.MachineGun, machine);
            Drag(21, 92, 320);
            float hip = game.SelectedGunSettings.HipBurstStability;
            Require(hip > .30f && game.SelectedGunSettings.AimBurstStability == 0f,
                "Hip stability slider changes only machine-gun hip fire");
            Drag(182, 310, 320);
            Require(game.SelectedGunSettings.AimBurstStability > .70f && Mathf.Approximately(hip, game.SelectedGunSettings.HipBurstStability),
                "ADS stability slider is independent of hip stability");
            Drag(251, 203, 271);
            float machineDistance = game.SelectedGunSettings.RecoilDistance;
            Click(92, 101);
            var pistol = GunSettings.Default(GunKind.Pistol);
            pistol.RecoilDistance = 0f;
            game.SetGunSettings(GunKind.Pistol, pistol);
            Drag(251, 296, 271);
            Require(machineDistance < 0f && game.SelectedGunSettings.RecoilDistance > 0f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).RecoilDistance, machineDistance),
                "Each weapon's signed recoil distance can be dragged and survives switching weapons");
            game.ImportSettingsJson(original);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();


            Click(52, 63);
            Click(52, 136);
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
            Click(132, 63);
            Require(game.SelectedGun == GunKind.Pistol, "Click equips the pistol");

            int ammo = game.GunAmmo;
            float speed = game.SelectedGunSettings.BulletSpeed;
            float machineGunSpeed = game.GunSettingsFor(GunKind.MachineGun).BulletSpeed;
            float thumb = 21f + 139f * Mathf.InverseLerp(3f, 60f, speed);
            Mouse(EventType.MouseDown, thumb, 271);
            Mouse(EventType.MouseDrag, 124, 271);
            Mouse(EventType.MouseUp, 124, 271);
            Require(Mathf.Abs(game.SelectedGunSettings.BulletSpeed - speed) > 1f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).BulletSpeed, machineGunSpeed),
                "Pistol speed slider edits only the equipped gun profile");
            float spread = game.SelectedGunSettings.SpreadDegrees;
            float machineGunSpread = game.GunSettingsFor(GunKind.MachineGun).SpreadDegrees;
            float spreadThumb = 21f + 139f * Mathf.InverseLerp(0f, 45f, spread);
            Mouse(EventType.MouseDown, spreadThumb, 439);
            Mouse(EventType.MouseDrag, 119, 439);
            Mouse(EventType.MouseUp, 119, 439);
            Require(Mathf.Abs(game.SelectedGunSettings.SpreadDegrees - spread) > 5f &&
                Mathf.Approximately(game.GunSettingsFor(GunKind.MachineGun).SpreadDegrees, machineGunSpread),
                "The scatter angle slider edits only the selected pistol's full cone angle");
            Require(game.GunAmmo == ammo && game.GunProjectileCount == 0,
                "Selecting and dragging gun controls leaves the magazine and projectile count intact");

            Click(105, 578);
            Require(game.GunAmmo == ammo - 1 && game.GunProjectileCount == 1,
                "Explicit test-shot button consumes one round and spawns its projectile");
            Click(275, 578);
            Require(game.IsReloading && game.ReloadRemaining > 0f, "Reload button starts the configured pistol reload");
            Click(248, 101);
            Require(game.SelectedGun == GunKind.MachineGun && !game.IsReloading &&
                game.GunAmmo == game.SelectedGunSettings.MagazineSize,
                "Machine-gun selection cancels pistol reload and displays its own independent magazine");
            game.ResetTrial();
            Click(290, 63);
            Click(285, 373);
            Click(132, 63);
            int health = game.Health;
            Click(105, 578);
            Require(game.GunProjectileCount == 1, "Out-of-range test spawns a real machine-gun projectile");
            GunSettings machineGun = game.SelectedGunSettings;
            game.Simulate(machineGun.Range / machineGun.BulletSpeed + .45f, Vector3.zero);
            Require(game.Health == health && game.GunProjectileCount == 0,
                "The out-of-range preset lets the round expire without damaging the dummy");
            bool guide = game.ShowSector;
            Click(290, 63);
            Click(257, 278);
            Click(132, 63);
            Require(game.ShowSector != guide, "Gun panel toggles ballistic preview");
            game.ShowSector = guide;

            Click(275, 136);
            Require(game.IsPosePreview && game.PreviewFighterTransform != null,
                "Gun timeline tab opens an isolated preview character");
            Click(133, 170);
            Click(44, 204);
            Click(280, 204);
            Click(168, 235);
            Require(game.GunPreviewOptions.Gait == GunPreviewGait.SideWalk && game.GunPreviewOptions.Side == -1 &&
                game.GunPreviewOptions.Aim && game.GunPreviewOptions.Mode == GunPreviewMode.Burst &&
                game.GunPreviewShotTimes.Count == 6, "Gun timeline accepts leftward aimed six-shot movement");
            int liveAmmo = game.GunAmmo;
            Mouse(EventType.MouseDown, 34, 355);
            Mouse(EventType.MouseDrag, 282, 355);
            float gunLater = game.PreviewTime;
            Mouse(EventType.MouseDrag, 61, 355);
            Mouse(EventType.MouseUp, 61, 355);
            Require(game.IsPosePreview && gunLater > game.PreviewTime && game.GunAmmo == liveAmmo &&
                game.Health == health && game.GunProjectileCount == 0,
                "Dragging the gun timeline back preserves live ammo, target health, and projectiles");
            Click(174, 420);
            Require(game.GunPreviewAtShot && game.GunPreviewShotCount == 6,
                "The last-shot shortcut samples the sixth frozen muzzle");
            float oldShotTime = game.PreviewTime;
            Click(290, 63);
            Click(257, 278);
            Click(132, 63);
            Require(game.ShowSector != guide && game.GunPreviewAtShot && game.PreviewTime == oldShotTime,
                "Toggling the arena overlay preserves the exact gun timeline pose");
            game.ShowSector = guide;
            Click(64, 136);
            float interval = game.SelectedGunSettings.FireInterval;
            float intervalThumb = 21f + 139f * Mathf.InverseLerp(.04f, .80f, interval);
            Mouse(EventType.MouseDown, intervalThumb, 400);
            Mouse(EventType.MouseDrag, 104, 400);
            Mouse(EventType.MouseUp, 104, 400);
            Click(275, 136);
            Require(game.GunPreviewAtShot && game.GunPreviewShotCount == 6 &&
                game.PreviewTime > oldShotTime && game.GunAmmo == liveAmmo,
                "Editing fire interval resamples the same sixth-shot event without firing live");
            Click(169, 136);
            Click(274, 167);
            float heat = game.SelectedGunSettings.HeatPerShot;
            float heatThumb = 21f + 139f * Mathf.Clamp01(heat);
            Mouse(EventType.MouseDown, heatThumb, 345);
            Mouse(EventType.MouseDrag, 123, 345);
            Mouse(EventType.MouseUp, 123, 345);
            Require(game.SelectedGunSettings.HeatPerShot > heat + .1f && game.GunPreviewAtShot,
                "Handling sliders edit the selected gun while retaining its timeline event");
            Click(275, 136);
            Click(272, 578);
            Require(!game.IsPosePreview && game.PreviewFighterTransform == null && game.GunAmmo == liveAmmo,
                "The preview exit restores the live character without firing");
            Click(169, 136);
            Click(274, 167);
            Click(64, 136);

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
