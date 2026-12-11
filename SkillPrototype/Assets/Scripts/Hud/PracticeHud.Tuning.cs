using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private void DrawArenaTuning(Rect rect)
        {
            if (game.Level)
                Text(At(rect, 15, 99, TuningContent, 27), "关卡遭遇", heading, TextColor);
            else
            {
                Text(At(rect, 15, 99, TuningContent, 27), "练习对象", heading, TextColor);
                if (Button(At(rect, 15, 135, 153, 34), "史莱姆", game.MonstersEnabled)) game.SetMonstersEnabled(true);
                if (Button(At(rect, 174, 135, 153, 34), "木桩", !game.MonstersEnabled)) game.SetMonstersEnabled(false);
            }
            Text(At(rect, 15, 193, TuningContent, 23), "实战工具", label, TextColor);
            if (Button(At(rect, 15, 222, 153, 32), "重置站位与生命")) game.ResetPracticeFromInput();
            if (Button(At(rect, 174, 222, 153, 32), "模拟受击打断"))
            {
                game.EndPosePreview();
                game.Interrupt();
            }
            if (Button(At(rect, 15, 262, TuningContent, 32), game.ShowSector ? "判定范围 / 轴上弹道 · 开" : "判定范围 / 轴上弹道 · 关", game.ShowSector))
            {
                game.ShowSector = !game.ShowSector;
                game.DrawGunTimelineGuide();
            }
            if (game.MonstersEnabled) return;
            Text(At(rect, 15, 329, TuningContent, 23), "木桩站位", label, TextColor);
            bool canPlace = !game.IsCasting && !game.IsCharging && !game.IsPosePreview;
            if (game.SelectedGun != GunKind.None)
            {
                float range = game.SelectedGunSettings.Range;
                if (Button(At(rect, 15, 361, 102, 31), "近靶", false, canPlace)) game.PositionDummy(range * .36f, 0f);
                if (Button(At(rect, 120, 361, 102, 31), "中靶", false, canPlace)) game.PositionDummy(range * .70f, 0f);
                if (Button(At(rect, 225, 361, 102, 31), "超射程", false, canPlace)) game.PositionDummy(range + 2.5f, 0f);
            }
            else
            {
                SwordMove move = game.SelectedMove;
                SwordFootprint footprint = SwordMoves.Footprint(move, game.Settings,
                    move == SwordMove.Spin ? 1f : game.SwordPreviewCharge01);
                if (Button(At(rect, 15, 361, 102, 31), "内侧", false, canPlace)) game.PositionDummy(footprint.Reach * .65f, 0f);
                if (Button(At(rect, 120, 361, 102, 31), "过远", false, canPlace))
                    game.PositionDummy(footprint.Reach + (move == SwordMove.Thrust ? 0f : Mathf.Max(0f, footprint.Step)) + .75f, 0f);
                if (Button(At(rect, 225, 361, 102, 31), move == SwordMove.Spin ? "后方" : "偏侧", false, canPlace))
                    PositionOutsideFootprint(move, footprint);
            }
        }

        private void DrawTuningFooter(Rect rect)
        {
            bool preview = game.IsPosePreview;
            bool paused = game.Paused;
            Fill(At(rect, 15, 549, TuningContent, 1), BorderColor);
            DrawTrialAction(At(rect, 15, 562, 197, 34));
            if (preview)
            {
                if (Button(At(rect, 220, 562, 107, 34), "退出预览"))
                {
                    ReleaseScrub();
                    game.EndPosePreview();
                }
            }
            else if (page == TuningPage.Guns && gunPage != GunPage.Timeline
                && Button(At(rect, 220, 562, 107, 34), tuningPad != null ? "实战换弹" : $"换弹 {ReloadKey}", false,
                    !game.IsReloading && game.GunAmmo < game.SelectedGunSettings.MagazineSize))
            {
                game.Paused = false;
                if (game.TryReloadGun()) EndPadTuning();
            }

            if (Button(At(rect, 15, 605, 48, 29), "1×", game.Speed == 1f)) game.Speed = 1f;
            if (Button(At(rect, 68, 605, 64, 29), "0.25×", game.Speed == .25f)) game.Speed = .25f;
            string playback = preview || paused ? "继续" : "暂停";
            if (tuningPad == null) playback += " " + PauseKey;
            if (Button(At(rect, 138, 605, 109, 29), playback, preview || paused))
            {
                game.EndPosePreview();
                game.Paused = !preview && !paused;
                ReleaseScrub();
            }
            if (Button(At(rect, 253, 605, 74, 29), game.PrefersGamepad ? "单步" : "单步 .", false, paused || preview))
                game.Step();
            if (Button(At(rect, 15, 646, 153, 31), "保存全部设置"))
            {
                game.SaveSettings();
                ShowFeedback("已保存到本机。");
            }
            string restore = page switch
            {
                TuningPage.Sword => "恢复本招",
                TuningPage.Guns => "恢复本枪",
                TuningPage.Movement => movementPage switch
                {
                    MovementPage.Air => "恢复跳跃",
                    MovementPage.Roll => "恢复翻滚",
                    MovementPage.Dash => "恢复瞬移",
                    _ => "恢复走跑"
                },
                _ => null
            };
            if (restore != null && Button(At(rect, 174, 646, 153, 31), restore))
            {
                if (page == TuningPage.Sword) game.RestoreDefaults();
                else if (page == TuningPage.Guns) game.RestoreGunDefaults(game.SelectedGun);
                else RestoreMovementPage();
                ShowFeedback(restore + "默认值。");
            }
            Text(At(rect, 15, 687, TuningContent, 18),
                Time.unscaledTime < feedbackUntil ? feedbackMessage : TuningInputHint, small, Muted);
        }

        private void DrawTrialAction(Rect bounds)
        {
            switch (page)
            {
                case TuningPage.Sword:
                    string test = game.SelectedMove == SwordMove.Spin ? $"试这一招 · {game.SpinPreviewStamina:0.#} 耐力"
                        : game.SwordPreviewCharge01 > 0 ? $"试这一招 · {game.SwordPreviewCharge01:P0} 蓄力" : "试这一招";
                    if (Button(bounds, test, true))
                    {
                        ReleaseScrub();
                        game.TestSelectedMove();
                        EndPadTuning();
                    }
                    break;
                case TuningPage.Guns:
                    bool timeline = gunPage == GunPage.Timeline;
                    string fire = !timeline ? "试一发" : game.Level ? "预览本段" : game.MonstersEnabled ? "切到木桩试射"
                        : game.IsPosePreview ? "试射本段" : "打开预览";
                    if (!Button(bounds, fire, true, timeline || !game.IsReloading)) break;
                    ReleaseScrub();
                    if (!timeline)
                    {
                        if (game.TestGunShot()) EndPadTuning();
                        else ShowFeedback("等动作或换弹结束后再试射。");
                    }
                    else if (game.Level) game.BeginPosePreview(0f);
                    else if (game.MonstersEnabled)
                    {
                        game.SetMonstersEnabled(false);
                        game.BeginPosePreview(0f);
                    }
                    else if (game.IsPosePreview)
                    {
                        if (game.TestGunPreviewSegment()) EndPadTuning();
                    }
                    else game.BeginPosePreview(0f);
                    break;
                case TuningPage.Movement when movementPage == MovementPage.Roll:
                    if (Button(bounds, "试翻滚", true, game.CanTestRoll))
                    {
                        ReleaseScrub();
                        if (game.TestRoll()) EndPadTuning();
                    }
                    break;
                case TuningPage.Movement when movementPage == MovementPage.Air:
                    if (Button(bounds, "试跳", true))
                    {
                        game.Paused = false;
                        if (game.TryJump()) EndPadTuning();
                        else ShowFeedback("落地后再试跳。");
                    }
                    break;
                case TuningPage.Movement:
                    Text(bounds, movementPage == MovementPage.Dash ? $"在场上按 {DashKey} 试瞬移" : MoveHint, label, Muted);
                    break;
                case TuningPage.Arena:
                    Text(bounds, game.MonstersEnabled ? "当前 · 史莱姆对练" : "当前 · 木桩练习", label, Muted);
                    break;
            }
        }

        private void RestoreMovementPage()
        {
            var defaults = MovementSettings.Default;
            var motion = game.MotionSettings;
            switch (movementPage)
            {
                case MovementPage.Dash:
                    game.RestoreDashDefault();
                    return;
                case MovementPage.Roll:
                    motion.Roll = defaults.Roll;
                    break;
                case MovementPage.Air:
                    motion.AirControl = defaults.AirControl;
                    motion.JumpApex = defaults.JumpApex;
                    motion.RiseGravity = defaults.RiseGravity;
                    motion.FallGravity = defaults.FallGravity;
                    motion.DoubleJumpApex = defaults.DoubleJumpApex;
                    motion.DoubleJumpWindow = defaults.DoubleJumpWindow;
                    motion.ChargedJumpApex = defaults.ChargedJumpApex;
                    motion.JumpChargeSeconds = defaults.JumpChargeSeconds;
                    break;
                default:
                    motion.WalkSpeed = defaults.WalkSpeed;
                    motion.SprintSpeed = defaults.SprintSpeed;
                    motion.WalkAcceleration = defaults.WalkAcceleration;
                    motion.SprintAcceleration = defaults.SprintAcceleration;
                    motion.WalkBraking = defaults.WalkBraking;
                    motion.SprintBraking = defaults.SprintBraking;
                    motion.GroundFriction = defaults.GroundFriction;
                    motion.SideSpeed = defaults.SideSpeed;
                    motion.BackSpeed = defaults.BackSpeed;
                    break;
            }
            ApplyMotionSettings(motion);
        }
    }
}
