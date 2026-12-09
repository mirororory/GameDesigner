using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private void DrawGunHandling(Rect rect, GunKind gun, ref GunSettings settings)
        {
            Text(At(rect, 15, 84, 140, 23), GunKinds.Label(gun) + "手感", heading, TextColor);
            Text(At(rect, 165, 84, 162, 23), game.IsPosePreview ? "编辑同步到时间轴" : "使用时间轴对比", captionRight, Muted);
            Fill(At(rect, 15, 115, TuningContent, 1), BorderColor);
            bool priorChange = GUI.changed;
            GUI.changed = false;
            settings.AimHalfLife = Slider(HalfRow(rect, 123, false), "跟枪半衰", settings.AimHalfLife, .005f, .30f, .001f,
                Milliseconds(settings.AimHalfLife));
            settings.AimTurnSpeed = Slider(HalfRow(rect, 123, true), "转角上限", settings.AimTurnSpeed, 60f, 1800f, 5f,
                $"{settings.AimTurnSpeed:0}°/s");
            settings.IdleSway = Slider(HalfRow(rect, 164, false), "站立摇摆", settings.IdleSway, 0f, 12f, .1f, $"{settings.IdleSway:0.#}°");
            settings.WalkSway = Slider(HalfRow(rect, 164, true), "行走摇摆", settings.WalkSway, 0f, 12f, .1f, $"{settings.WalkSway:0.#}°");
            settings.RunSway = Slider(HalfRow(rect, 205, false), "疾跑摇摆", settings.RunSway, 0f, 12f, .1f, $"{settings.RunSway:0.#}°");
            settings.AimSwayScale = Slider(HalfRow(rect, 205, true), "瞄射摇摆", settings.AimSwayScale, 0f, 1f, .01f, $"{settings.AimSwayScale:P0}");
            settings.HeatPerShot = Slider(HalfRow(rect, 246, false), "单发积累", settings.HeatPerShot, 0f, 1f, .01f, $"{settings.HeatPerShot:0.00}");
            settings.HeatHalfLife = Slider(HalfRow(rect, 246, true), "回稳半衰", settings.HeatHalfLife, .05f, 2f, .01f,
                Milliseconds(settings.HeatHalfLife));
            settings.HipRecoilYaw = Slider(HalfRow(rect, 287, false), "腰射偏角", settings.HipRecoilYaw, 0f, 30f, .25f, $"{settings.HipRecoilYaw:0.##}°");
            settings.AimRecoilYaw = Slider(HalfRow(rect, 287, true), "瞄射偏角", settings.AimRecoilYaw, 0f, 30f, .25f, $"{settings.AimRecoilYaw:0.##}°");
            settings.PushThreshold = Slider(HalfRow(rect, 328, false), "位移热阈值", settings.PushThreshold, 0f, 1f, .01f,
                settings.PushThreshold == 0f ? "每发" : $"{settings.PushThreshold:P0}");
            settings.RecoilDistance = SignedDistanceSlider(HalfRow(rect, 328, true), "每发位移", settings.RecoilDistance,
                GunSettings.MaxRecoilDistance, .01f, SignedDistance(settings.RecoilDistance));
            if (gun == GunKind.MachineGun)
            {
                settings.HipBurstStability = Slider(HalfRow(rect, 369, false), "腰射稳定", settings.HipBurstStability, 0f, 1f, .01f,
                    $"{settings.HipBurstStability:P0}");
                settings.AimBurstStability = Slider(HalfRow(rect, 369, true), "瞄射稳定", settings.AimBurstStability, 0f, 1f, .01f,
                    $"{settings.AimBurstStability:P0}");
            }
            if (GUI.changed)
            {
                game.SetGunSettings(gun, settings);
                settings = game.GunSettingsFor(gun);
            }
            GUI.changed |= priorChange;
            if (gun == GunKind.Pistol)
                Text(At(rect, 15, 377, TuningContent, 18), "每发位移按出膛方向计算，正值向前，负值向后。", small, Muted);
            Fill(At(rect, 15, 408, TuningContent, 1), BorderColor);
        }

        private void DrawGunTimeline(Rect rect, GunKind gun)
        {
            GunPreviewOptions options = game.GunPreviewOptions;
            bool optionsChanged = DrawGunTimelineOptions(rect, ref options);
            if (optionsChanged)
                game.ConfigureGunPreview(options);

            if (game.IsPosePreview)
            {
                DrawGunTimelineRuler(rect);
                DrawGunTimelineReadout(rect);
            }
            else
            {
                if (Button(At(rect, 15, 285, TuningContent, 33), "打开预演", true))
                    game.BeginPosePreview(0f);
                Text(At(rect, 15, 367, TuningContent, 18), "选择步态、瞄法与起始弹量后可查看每次出膛。", small, Muted);
            }

            bool canTest = !game.MonstersEnabled && game.IsPosePreview;
            if (Button(At(rect, 15, 456, 197, 33), "试射本段  ▶", true, canTest))
            {
                ReleaseScrub();
                game.TestGunPreviewSegment();
            }
            if (Button(At(rect, 220, 456, 107, 33), "退出预览", false, game.IsPosePreview))
            {
                ReleaseScrub();
                game.EndPosePreview();
            }

            if (Button(At(rect, 15, 502, 53, 27), "1×", game.Speed == 1f))
                game.Speed = 1f;
            if (Button(At(rect, 74, 502, 61, 27), "0.25×", game.Speed == .25f))
                game.Speed = .25f;
            if (Button(At(rect, 141, 502, 106, 27), game.ShowSector ? "轴上弹道  开" : "轴上弹道  关", game.ShowSector))
            {
                game.ShowSector = !game.ShowSector;
                game.DrawGunTimelineGuide();
            }
            if (Button(At(rect, 253, 502, 74, 27), "单步  .", false, game.IsPosePreview || game.Paused))
                game.Step();

            string help = game.MonstersEnabled ? "按 M 转到木桩场可试射本段。" : "按所选弹量、步态与瞄点重放这段动作。";
            Text(At(rect, 15, 543, TuningContent, 18), help, small, Muted);
            Fill(At(rect, 15, 581, TuningContent, 1), BorderColor);
            if (Button(At(rect, 15, 596, 153, 29), "保存到本机"))
            {
                game.SaveSettings();
                ShowFeedback("已保存剑招、枪械与移动参数。");
            }
            if (Button(At(rect, 174, 596, 153, 29), "恢复本枪"))
            {
                game.RestoreGunDefaults(gun);
                ShowFeedback($"已恢复{GunKinds.Label(gun)}的初始值。");
            }

            Text(At(rect, 15, 648, TuningContent, 18), Time.unscaledTime < feedbackUntil ? feedbackMessage
                : "倒拖查看枪口、脚步、弹丸和装填进度。", small, Muted);
        }

        private bool DrawGunTimelineOptions(Rect rect, ref GunPreviewOptions options)
        {
            bool changed = false;
            if (Button(At(rect, 15, 85, 73, 26), "站立", options.Gait == GunPreviewGait.Standing))
            { options.Gait = GunPreviewGait.Standing; changed = true; }
            if (Button(At(rect, 95, 85, 73, 26), "侧走", options.Gait == GunPreviewGait.SideWalk))
            { options.Gait = GunPreviewGait.SideWalk; changed = true; }
            if (Button(At(rect, 175, 85, 73, 26), "侧跑", options.Gait == GunPreviewGait.SideRun))
            { options.Gait = GunPreviewGait.SideRun; changed = true; }
            if (Button(At(rect, 254, 85, 73, 26), "后退", options.Gait == GunPreviewGait.Backward))
            { options.Gait = GunPreviewGait.Backward; changed = true; }

            bool sideways = options.Gait == GunPreviewGait.SideWalk || options.Gait == GunPreviewGait.SideRun;
            if (Button(At(rect, 15, 119, 61, 24), "向左", options.Side < 0, sideways))
            { options.Side = -1; changed = true; }
            if (Button(At(rect, 82, 119, 61, 24), "向右", options.Side > 0, sideways))
            { options.Side = 1; changed = true; }
            if (Button(At(rect, 159, 119, 76, 24), "腰射", !options.Aim))
            { options.Aim = false; changed = true; }
            if (Button(At(rect, 241, 119, 86, 24), "右键瞄准", options.Aim))
            { options.Aim = true; changed = true; }

            if (Button(At(rect, 15, 152, 100, 25), "单发", options.Mode == GunPreviewMode.Single))
            { options.Mode = GunPreviewMode.Single; changed = true; }
            if (Button(At(rect, 121, 152, 100, 25), "六发", options.Mode == GunPreviewMode.Burst))
            { options.Mode = GunPreviewMode.Burst; changed = true; }
            if (Button(At(rect, 227, 152, 100, 25), "换弹", options.Mode == GunPreviewMode.Reload))
            { options.Mode = GunPreviewMode.Reload; changed = true; }

            int capacity = game.SelectedGunSettings.MagazineSize;
            int limit = options.Mode == GunPreviewMode.Reload ? capacity - 1 : capacity;
            int shownAmmo = Mathf.Clamp(options.StartAmmo, 0, limit);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && limit > 0;
            int ammo = Mathf.RoundToInt(Slider(HalfRow(rect, 188, false), "起始弹量", shownAmmo,
                0f, Mathf.Max(1, limit), 1f, $"{shownAmmo} 发"));
            GUI.enabled = enabled;
            Text(At(rect, 176, 184, 151, 20), $"起始后坐量 {game.GunPreviewInitialHeat:0.00}", markerLabel, Muted);
            Text(At(rect, 176, 205, 151, 20), "移动预热半个步态周期", markerLabel, Muted);
            if (ammo != options.StartAmmo)
            {
                options.StartAmmo = ammo;
                changed = true;
            }
            Fill(At(rect, 15, 231, TuningContent, 1), BorderColor);
            return changed;
        }

        private void DrawGunTimelineRuler(Rect rect)
        {
            float duration = game.GunPreviewDuration;
            Rect scrub = At(rect, 15, 270, TuningContent, 29);
            ScrubTimeline(scrub, duration);
            float time = game.PreviewTime;
            Text(At(rect, 15, 240, 107, 22), "动作时间轴", label, TextColor);
            Text(At(rect, 124, 240, 203, 22), $"{Milliseconds(time)} / {Milliseconds(duration)}", number, Cyan);
            Fill(At(rect, 15, 278, TuningContent, 9), scrub.Contains(Event.current.mousePosition) ? HoverColor : BorderColor);
            IReadOnlyList<GunSequenceMark> marks = game.GunPreviewMarks;
            int current = 0;
            for (int i = 0; i < marks.Count; i++)
            {
                if (marks[i].Time <= time + .00005f) current = i;
                float mark = TimeToX(scrub, marks[i].Time, duration);
                Fill(new Rect(mark - 1, rect.y + 274, 2f, 18f), ColorForGunMark(marks[i].Label));
            }
            Fill(new Rect(TimeToX(scrub, game.PreviewTime, duration) - 1f, rect.y + 269, 2f, 28f), TextColor);
            if (marks.Count == 0)
                return;

            int first = current;
            while (first > 0 && Mathf.Abs(marks[first].Time - marks[first - 1].Time) < .00005f)
                first--;
            int previous = marks[current].Time + .001f < time ? current : first - 1;
            string markLabel = current == first ? marks[current].Label : $"{marks[first].Label} · {marks[current].Label}";
            if (Button(At(rect, 15, 305, 72, 24), "上一事件", false, previous >= 0))
                game.BeginPosePreview(marks[previous].Time);
            if (Button(At(rect, 93, 305, 156, 24), markLabel, true, contentStyle: markerLabel))
                game.BeginPosePreview(marks[current].Time);
            if (Button(At(rect, 255, 305, 72, 24), "下一事件", false, current + 1 < marks.Count))
                game.BeginPosePreview(marks[current + 1].Time);

            IReadOnlyList<float> shots = game.GunPreviewShotTimes;
            if (shots.Count > 0)
            {
                JumpTo(rect, 0, 337, "第1发", shots[0], Amber);
                int last = shots.Count - 1;
                if (last > 0)
                    JumpTo(rect, 1, 337, $"第{shots.Count}发", shots[last], Amber);
            }
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                if (!marks[i].Label.Contains("完成"))
                    continue;
                JumpTo(rect, 2, 337, "装填完", marks[i].Time, CancelColor);
                break;
            }
        }

        private static Color ColorForGunMark(string label)
        {
            if (label.Contains("发") && !label.Contains("回"))
                return Amber;
            return label.Contains("匣") || label.Contains("装填") || label.Contains("换弹") ? CancelColor : Cyan;
        }

        private void DrawGunTimelineReadout(Rect rect)
        {
            bool atShot = game.GunPreviewAtShot;
            GunAimSample aim = atShot ? game.GunPreviewLastShotAim : game.GunPreviewAim;
            string yawLabel = atShot ? "出膛偏差" : "枪口偏差";
            Text(At(rect, 15, 377, 151, 22), $"{yawLabel} {aim.YawError:+0.0;-0.0;0.0}°", label, atShot ? Amber : TextColor);
            Text(At(rect, 176, 377, 151, 22), $"后坐量 {game.GunPreviewHeat:0.00}", label, TextColor);
            Text(At(rect, 15, 404, 151, 22), $"模拟弹量 {game.GunPreviewAmmo} 发", label, Cyan);
            Text(At(rect, 176, 404, 151, 22), $"后坐累计 {Distance(game.GunPreviewRecoilTravel)}", label, Muted);
            if (game.GunPreviewIsReloading)
            {
                float progress = game.GunPreviewReloadProgress;
                Text(At(rect, 15, 428, 107, 17), $"装填 {progress:P0}", small, Amber);
                Fill(At(rect, 124, 435, 203, 3), BorderColor);
                Fill(At(rect, 124, 435, 203 * progress, 3), Amber);
            }
        }
    }
}
