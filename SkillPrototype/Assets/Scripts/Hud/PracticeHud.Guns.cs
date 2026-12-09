using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private enum GunPage { Parameters, Handling, Timeline }
        private GunPage gunPage;

        internal void OpenGunParameters()
        {
            SelectTuningPage(TuningPage.Guns);
            gunPage = GunPage.Parameters;
            SetTuningOpen(true);
        }

        public void OpenGunTimeline()
        {
            if (game == null || game.SelectedGun == GunKind.None)
                return;

            SelectTuningPage(TuningPage.Guns);
            gunPage = GunPage.Timeline;
            SetTuningOpen(true);
            if (!game.IsPosePreview)
                game.BeginPosePreview(0f);
        }

        private void DrawGunSelection(Rect bounds, GunKind gun)
        {
            string key = gun == GunKind.Pistol ? (game.PrefersGamepad ? "→" : "Z")
                : (game.PrefersGamepad ? "↑" : "X");
            string name = key + " " + GunKinds.Label(gun);
            if (Button(bounds, name, game.SelectedGun == gun))
                game.SelectGun(gun);
        }

        private void DrawGunTuning(Rect rect)
        {
            DrawGunSelection(At(rect, 15, 88, 153, 27), GunKind.Pistol);
            DrawGunSelection(At(rect, 174, 88, 153, 27), GunKind.MachineGun);
            if (Button(At(rect, 15, 123, 102, 26), "弹道与弹匣", gunPage == GunPage.Parameters))
                gunPage = GunPage.Parameters;
            if (Button(At(rect, 120, 123, 102, 26), "瞄准与后坐", gunPage == GunPage.Handling))
                gunPage = GunPage.Handling;
            if (Button(At(rect, 225, 123, 102, 26), "动作时间轴", gunPage == GunPage.Timeline))
                OpenGunTimeline();

            GunKind gun = game.SelectedGun;
            GunSettings settings = game.SelectedGunSettings;
            Rect content = At(rect, 0, 72, rect.width, rect.height);
            if (gunPage == GunPage.Timeline)
                DrawGunTimeline(content);
            else if (gunPage == GunPage.Handling)
                DrawGunHandling(content, gun, ref settings);
            else
            {
                DrawGunMagazine(content, gun, settings.MagazineSize);
                DrawGunSliders(content, gun, ref settings);
            }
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
                : gun == GunKind.MachineGun ? $"按住 {FireKey} 连射 · {ReloadKey} 换弹"
                : $"点按 {FireKey} 单发 · {ReloadKey} 换弹", small, loading ? Amber : Muted);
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

    }
}
