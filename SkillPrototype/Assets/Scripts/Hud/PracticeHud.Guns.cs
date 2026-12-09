using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private const string GunControlHint = "按住右键瞄准  ·  F 换弹";
        private enum GunPage { Parameters, Handling, Timeline }
        private GunPage gunPage;

        public void OpenGunTimeline()
        {
            if (game == null || game.SelectedGun == GunKind.None)
                return;

            gunPage = GunPage.Timeline;
            SetTuningOpen(true);
            if (!game.IsPosePreview)
                game.BeginPosePreview(0f);
        }

        private void DrawGunSelection(Rect bounds, GunKind gun, bool compact)
        {
            string key = gun == GunKind.Pistol ? "6" : "7";
            string name = compact ? key + GunKinds.Label(gun) : key + " " + GunKinds.Label(gun);
            if (Button(bounds, name, game.SelectedGun == gun, contentStyle: compact ? markerLabel : buttonLabel))
                game.SelectGun(gun);
        }

        private void DrawGunQuickStrip(Rect row)
        {
            DrawGunSelection(At(row, 0f, 0f, 63f, row.height), GunKind.Pistol, false);
            DrawGunSelection(At(row, 69f, 0f, 63f, row.height), GunKind.MachineGun, false);
            if (game.SelectedGun == GunKind.None)
                return;

            bool loading = game.IsReloading;
            int capacity = game.SelectedGunSettings.MagazineSize;
            string ammo = game.IsPosePreview ? $"实战弹量 {game.GunAmmo}/{capacity}"
                : loading ? $"换弹 {game.ReloadRemaining:0.0}s" : $"弹匣 {game.GunAmmo}/{capacity}";
            Text(At(row, 139f, 0f, row.width - 139f, loading ? 21f : row.height), ammo, captionRight,
                loading ? Amber : game.GunAmmo > 0 ? Cyan : Red);
            if (loading)
            {
                Fill(At(row, 141f, 23f, row.width - 141f, 3f), BorderColor);
                Fill(At(row, 141f, 23f, (row.width - 141f) * game.ReloadProgress01, 3f), Amber);
            }
        }

        private void DrawGunReadiness(Rect rect, float y)
        {
            if (game.IsPosePreview)
            {
                DrawControlGauge(rect, y, "射击节奏", "实战已冻结", 0f, Muted);
                return;
            }
            if (game.IsReloading)
            {
                DrawControlGauge(rect, y, "射击节奏", $"换弹 {Milliseconds(game.ReloadRemaining)}", game.ReloadProgress01, Amber);
                return;
            }

            if (game.GunAmmo == 0)
            {
                DrawControlGauge(rect, y, "射击节奏", "空弹匣 · F 换弹", 0f, Red);
                return;
            }

            float cooldown = game.GunFireCooldown;
            bool ready = cooldown <= .000001f;
            float progress = 1f - Mathf.Clamp01(cooldown / game.SelectedGunSettings.FireInterval);
            DrawControlGauge(rect, y, "射击节奏", ready ? "就绪" : $"冷却 {Milliseconds(cooldown)}", progress, ready ? Cyan : Amber);
        }

        private void DrawGunTuning(Rect rect)
        {
            Text(At(rect, 15, 10, 172, 30), "枪械调试", heading, TextColor);
            if (Button(At(rect, 104, 10, 50, 30), "参数", gunPage == GunPage.Parameters))
                gunPage = GunPage.Parameters;
            if (Button(At(rect, 159, 10, 48, 30), "手感", gunPage == GunPage.Handling))
                gunPage = GunPage.Handling;
            if (Button(At(rect, 212, 10, 60, 30), "时间轴", gunPage == GunPage.Timeline))
                OpenGunTimeline();
            if (Button(At(rect, 278, 10, 49, 30), "收起"))
                SetTuningOpen(false);
            DrawWeaponButtons(At(rect, 15, 47, TuningContent, 26), includeGuns: true);
            GunKind gun = game.SelectedGun;
            if (gun == GunKind.None)
                return;

            GunSettings settings = game.SelectedGunSettings;
            if (gunPage == GunPage.Timeline)
            {
                DrawGunTimeline(rect, gun);
                return;
            }
            if (gunPage == GunPage.Handling)
            {
                DrawGunHandling(rect, gun, ref settings);
                DrawGunActions(rect, gun, settings);
                return;
            }

            DrawGunMagazine(rect, gun, settings.MagazineSize);
            DrawGunSliders(rect, gun, ref settings);
            DrawGunActions(rect, gun, settings);
        }

        private void DrawGunMagazine(Rect rect, GunKind gun, int capacity)
        {
            bool loading = game.IsReloading;
            Color color = loading ? Amber : game.GunAmmo > 0 ? Cyan : Red;
            Text(At(rect, 15, 84, 135, 25), GunKinds.Label(gun) + "弹匣", heading, TextColor);
            Text(At(rect, 169, 84, 158, 25), $"{game.GunAmmo} / {capacity}", number, color);
            float progress = loading ? game.ReloadProgress01 : Mathf.Clamp01((float)game.GunAmmo / capacity);
            Fill(At(rect, 15, 115, TuningContent, 8), BorderColor);
            if (progress > 0f)
                Fill(At(rect, 15, 115, TuningContent * progress, 8), color);
            Text(At(rect, 15, 131, TuningContent, 18), loading ? $"换弹中 · 剩余 {Milliseconds(game.ReloadRemaining)}"
                : gun == GunKind.MachineGun ? "按住 Q 或左键连续发射，F 换弹。" : "Q 或左键单发，F 换弹。", small, loading ? Amber : Muted);
            Fill(At(rect, 15, 159, TuningContent, 1), BorderColor);
        }

        private void DrawGunSliders(Rect rect, GunKind gun, ref GunSettings settings)
        {
            bool priorChange = GUI.changed;
            GUI.changed = false;
            settings.BulletSpeed = Slider(HalfRow(rect, 172, false), "子弹速度", settings.BulletSpeed, 3f, 60f, .5f,
                $"{settings.BulletSpeed:0.#} m/s");
            settings.BulletsPerShot = Mathf.RoundToInt(Slider(HalfRow(rect, 172, true), "每次弹数", settings.BulletsPerShot, 1f, 8f, 1f,
                $"{settings.BulletsPerShot} 发"));
            settings.MagazineSize = Mathf.RoundToInt(Slider(HalfRow(rect, 215, false), "弹匣容量", settings.MagazineSize, 1f, 60f, 1f,
                $"{settings.MagazineSize} 发"));
            settings.ReloadSeconds = Slider(HalfRow(rect, 215, true), "换弹时间", settings.ReloadSeconds, .20f, 4f, .05f,
                Milliseconds(settings.ReloadSeconds));
            settings.Range = Slider(HalfRow(rect, 258, false), "射程", settings.Range, 2f, 20f, .1f, Distance(settings.Range));
            settings.ArcHeight = Slider(HalfRow(rect, 258, true), "抛弧高度", settings.ArcHeight, 0f, 2.2f, .05f, Distance(settings.ArcHeight));
            settings.FireInterval = Slider(HalfRow(rect, 301, false), "射击间隔", settings.FireInterval, .04f, .80f, .005f,
                Milliseconds(settings.FireInterval));
            settings.Damage = Mathf.RoundToInt(Slider(HalfRow(rect, 301, true), "单弹伤害", settings.Damage, 1f, 100f, 1f,
                $"{settings.Damage} HP"));
            settings.SpreadDegrees = Slider(HalfRow(rect, 340, false), "散射角", settings.SpreadDegrees, 0f, 45f, 1f,
                $"{settings.SpreadDegrees:0}°");
            if (GUI.changed)
            {
                game.SetGunSettings(gun, settings);
                settings = game.GunSettingsFor(gun);
            }
            GUI.changed |= priorChange;
            Text(At(rect, 176, 342, 151, 17), "角度为整扇形宽度。", small, Muted);
            Text(At(rect, 176, 360, 151, 17), "0° 时多弹齐线。", small, Muted);
            Text(At(rect, 15, 381, TuningContent, 18), "新参数从下一次射击或换弹生效。", small, Muted);
            Fill(At(rect, 15, 401, TuningContent, 1), BorderColor);
        }

        private void DrawGunActions(Rect rect, GunKind gun, GunSettings settings)
        {
            bool dummyMode = !game.MonstersEnabled;
            Text(At(rect, 15, 415, 69, 25), "木桩站位", small, Muted);
            if (Button(At(rect, 87, 415, 76, 25), "近靶", false, dummyMode))
                game.PositionDummy(settings.Range * .36f, 0f);
            if (Button(At(rect, 169, 415, 76, 25), "中靶", false, dummyMode))
                game.PositionDummy(settings.Range * .70f, 0f);
            if (Button(At(rect, 251, 415, 76, 25), "超射程", false, dummyMode))
                game.PositionDummy(settings.Range + 2.5f, 0f);

            if (Button(At(rect, 15, 453, 197, 33), "朝木桩试射  ▶", true, dummyMode && !game.IsReloading))
            {
                game.EndPosePreview();
                game.Paused = false;
                Vector3 aim = game.DummyHealthAnchor;
                aim.y = 0f;
                if (!game.TryFireGun(aim))
                    ShowFeedback("等当前射击或换弹结束，再试下一发。");
            }
            if (Button(At(rect, 220, 453, 107, 33), "换弹  F", false, !game.IsReloading && game.GunAmmo < settings.MagazineSize))
            {
                game.EndPosePreview();
                game.Paused = false;
                game.TryReloadGun();
            }

            if (Button(At(rect, 15, 500, 53, 27), "1×", game.Speed == 1f))
                game.Speed = 1f;
            if (Button(At(rect, 74, 500, 61, 27), "0.25×", game.Speed == .25f))
                game.Speed = .25f;
            if (Button(At(rect, 141, 500, 106, 27), game.IsPosePreview ? "退出预览" : game.Paused ? "继续  P" : "暂停  P", game.Paused))
            {
                if (game.IsPosePreview) game.EndPosePreview();
                else game.Paused = !game.Paused;
            }
            if (Button(At(rect, 253, 500, 74, 27), "单步  .", false, game.IsPosePreview || game.Paused))
                game.Step();

            if (Button(At(rect, 15, 539, 153, 27), "重置与补弹  R"))
                game.ResetTrial();
            if (Button(At(rect, 174, 539, 153, 27), game.ShowSector ? "轴上弹道  开" : "轴上弹道  关", game.ShowSector))
            {
                game.ShowSector = !game.ShowSector;
                game.DrawGunTimelineGuide();
            }
            Fill(At(rect, 15, 583, TuningContent, 1), BorderColor);
            if (Button(At(rect, 15, 597, 153, 29), "保存到本机"))
            {
                game.SaveSettings();
                ShowFeedback("已保存剑招、枪械与移动参数。");
            }
            if (Button(At(rect, 174, 597, 153, 29), "恢复本枪"))
            {
                game.RestoreGunDefaults(gun);
                ShowFeedback($"已恢复{GunKinds.Label(gun)}的初始值。");
            }

            string message = Time.unscaledTime < feedbackUntil ? feedbackMessage
                : dummyMode ? $"空中弹丸 {game.GunProjectileCount}  ·  试射直接朝当前木桩发射。"
                : $"空中弹丸 {game.GunProjectileCount}  ·  按 M 转去木桩试射。";
            Text(At(rect, 15, 645, TuningContent, 18), message, small, Muted);
            if (gunPage == GunPage.Handling)
            {
                Text(At(rect, 15, 668, TuningContent, 18), "位移正前负后。热阈值 0 为每发触发，撞障碍会缩短。", small, Muted);
                if (gun == GunKind.MachineGun)
                    Text(At(rect, 15, 688, TuningContent, 18), "稳定到 100% 移除连射偏角，仍保留走跑摇摆。", small, Muted);
            }
        }
    }
}
