using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud : MonoBehaviour
    {
        private enum TuningPage
        {
            Technique,
            Charge,
            Movement,
            DashAndWave
        }

        private enum MovementPage
        {
            Ground,
            Air,
            Attack
        }

        private const float TuningWidth = 342f;
        private const float TuningContent = TuningWidth - 30f;
        private const int ScrubControlHint = 0x424C71;
        private static readonly SwordMove[] Moves =
            { SwordMove.Horizontal, SwordMove.Vertical, SwordMove.Thrust, SwordMove.Wave, SwordMove.Spin };
        private static readonly Color PanelColor = new Color32(12, 26, 32, 250);
        private static readonly Color InsetColor = new Color32(20, 40, 47, 255);
        private static readonly Color HoverColor = new Color32(31, 58, 65, 255);
        private static readonly Color BorderColor = new Color32(43, 69, 75, 255);
        private static readonly Color TextColor = new Color32(231, 243, 242, 255);
        private static readonly Color Muted = new Color32(148, 180, 181, 255);
        private static readonly Color Cyan = new Color32(101, 231, 210, 255);
        private static readonly Color Amber = new Color32(249, 188, 111, 255);
        private static readonly Color Red = new Color32(255, 151, 132, 255);
        private static readonly Color CancelColor = new Color32(195, 162, 255, 255);

        private PracticeGame game;
        private Func<Vector2, bool> pointerQuery;
        private bool tuningOpen;
        private int capturedScrubId;
        private TuningPage page;
        private MovementPage movementPage;
        private string feedbackMessage;
        private float feedbackUntil;
        private Font font;
        private Texture2D sliderTrackTexture;
        private Texture2D sliderThumbTexture;
        private GUIStyle title;
        private GUIStyle heading;
        private GUIStyle label;
        private GUIStyle small;
        private GUIStyle number;
        private GUIStyle captionRight;
        private GUIStyle buttonLabel;
        private GUIStyle markerLabel;
        private GUIStyle sliderTrack;
        private GUIStyle sliderThumb;
        private bool Compact => game.MonstersEnabled && !tuningOpen;

        public void Initialize(PracticeGame practiceGame)
        {
            game = practiceGame;
            pointerQuery = ContainsPointer;
            game.PointerOverHud = pointerQuery;
        }

        public bool ContainsPointer(Vector2 screenPosition)
        {
            if (!isActiveAndEnabled)
                return false;
            if (capturedScrubId != 0)
                return true;

            GetLayout(out float scale, out Rect controls, out Rect trial, out Rect tuning);
            Vector2 guiPointer = new Vector2(screenPosition.x, Screen.height - screenPosition.y) / scale;
            return controls.Contains(guiPointer) || trial.Contains(guiPointer) || tuning.Contains(guiPointer);
        }

        private void Update()
        {
            if (game == null) return;

            if (!game.IsPosePreview)
                ReleaseScrub();
            if (Input.GetKeyDown(KeyCode.Tab))
                SetTuningOpen(!tuningOpen);
        }

        public void SetTuningOpen(bool open)
        {
            tuningOpen = open;
            if (open)
                return;

            ReleaseScrub();
            if (game != null)
                game.EndPosePreview();
        }

        public void OpenMovementTuning(bool jump = false)
        {
            page = TuningPage.Movement;
            movementPage = jump ? MovementPage.Air : MovementPage.Ground;
            SetTuningOpen(true);
        }

        internal void OpenTravelTuning()
        {
            page = TuningPage.Movement;
            movementPage = MovementPage.Attack;
            gunPage = GunPage.Handling;
            SetTuningOpen(true);
        }

        private void OnGUI()
        {
            if (game == null)
                return;

            if (title == null)
                CreateStyles();

            GetLayout(out float scale, out Rect controls, out Rect trial, out Rect tuning);
            Matrix4x4 originalMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (game.MonstersEnabled)
            {
                for (int i = 0; i < game.Encounter.Count; i++)
                {
                    var slime = game.Encounter[i];
                    if (slime.Alive)
                        DrawHealth(scale, slime.HealthAnchor, i == 0 ? "冲撞" : "吐球", slime.Health, slime.MaxHealth,
                            i == 0 ? Amber : new Color32(174, 179, 255, 255));
                }
            }
            else DrawHealth(scale, game.DummyHealthAnchor, "", game.Health, PracticeGame.MaxHealth, Cyan);
            DrawControls(controls);
            DrawTrial(trial);

            if (tuningOpen)
                DrawTuning(tuning);
            else if (Button(tuning, "展开调试  Tab", true))
                SetTuningOpen(true);

            GUI.matrix = originalMatrix;
        }

        private void GetLayout(out float scale, out Rect controls, out Rect trial, out Rect tuning)
        {
            scale = Mathf.Min(1.35f, Mathf.Min(Screen.width / 1120f, Screen.height / 760f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            const float margin = 18f;
            controls = Compact ? new Rect(margin, margin, 244f, 319f) : new Rect(margin, margin, 278f, tuningOpen ? 549f : 477f);
            trial = new Rect(margin, height - margin - 132f, 342f, 132f);
            tuning = tuningOpen
                ? new Rect(width - margin - TuningWidth, margin, TuningWidth, 716f)
                : new Rect(width - margin - 122f, margin, 122f, 34f);
        }

        private void DrawControls(Rect rect)
        {
            Panel(rect);
            if (Compact)
            {
                DrawCombatControls(rect);
                return;
            }
            Text(At(rect, 15, 9, 246, 32), game.MonstersEnabled ? "史莱姆对练场" : "木桩练习场", title, TextColor);
            Text(At(rect, 15, 45, 248, 19), "WASD 移动  ·  空格 跳跃", label, Muted);
            Text(At(rect, 15, 66, 248, 19), "Shift 疾跑  ·  E 朝鼠标冲刺", label, Muted);
            bool gunEquipped = game.SelectedGun != GunKind.None;
            Text(At(rect, 15, 87, 248, 19), gunEquipped ? "Q / 左键 射击  ·  鼠标瞄准" : "Q / 左键 出招  ·  鼠标瞄准", label, TextColor);
            Text(At(rect, 15, 108, 248, 19), gunEquipped ? GunControlHint : game.SelectedMove == SwordMove.Spin
                ? "Q 自动蓄力，右键蓄满后松开" : "按住右键蓄力，松开出招", label, TextColor);
            Fill(At(rect, 15, 135, 248, 1), BorderColor);

            float stamina = Mathf.Clamp(game.Stamina, 0f, PracticeGame.MaxStamina);
            Color staminaColor = stamina < PracticeGame.DashCost ? Red : Cyan;
            string staminaReadout = $"{Mathf.RoundToInt(stamina)} / {PracticeGame.MaxStamina:0}";
            if (game.IsSprinting)
                staminaReadout = "疾跑中  " + staminaReadout;
            DrawControlGauge(rect, 142, "耐力", staminaReadout, stamina / PracticeGame.MaxStamina, staminaColor);

            float charge = game.Charge01;
            bool full = game.IsCharging && charge >= 1f;
            string chargeLabel = game.IsCharging
                ? full ? "已蓄满 · 松开出刀" : $"{Mathf.FloorToInt(charge * 100f)}%"
                : "待命";
            Color chargeColor = !game.IsCharging ? Muted : full ? new Color32(255, 219, 151, 255) : Amber;
            if (gunEquipped)
                DrawGunReadiness(rect, 177);
            else if (game.IsSpinActive)
                DrawControlGauge(rect, 177, "旋风斩", SpinStageName(game.SpinPhase), game.SpinProgress01, Amber);
            else
                DrawControlGauge(rect, 177, "蓄力", chargeLabel, charge, chargeColor);

            Text(At(rect, 15, 216, 123, 18), "本次冲刺实走", label, TextColor);
            Text(At(rect, 146, 216, 117, 18), Distance(game.LastDashDistance), number, Cyan);
            Text(At(rect, 15, 238, 123, 18), $"最远纪录 {Distance(game.BestDashDistance)}", small, Muted);
            Text(At(rect, 146, 238, 117, 18), $"上限 {Distance(game.DashRange)}", captionRight, Muted);
            Fill(At(rect, 15, 265, 248, 1), BorderColor);

            DrawWeaponButtons(At(rect, 15, 274, 248, 28));
            DrawGunQuickStrip(At(rect, 15, 307, 248, 27));

            Text(At(rect, 15, 347, 248, 17), "P 暂停  ·  R 重置  ·  Tab 调试", small, Muted);
            DrawControlGauge(rect, 370, "玩家生命", game.PlayerHealth == 0 ? "倒下 · 即将重开" :
                $"{game.PlayerHealth} / {PracticeGame.MaxHealth}", (float)game.PlayerHealth / PracticeGame.MaxHealth,
                game.HurtFraction > 0f || game.PlayerHealth < 35 ? Red : Cyan);
            if (Button(At(rect, 15, 408, 248, 25), game.MonstersEnabled ? "M   转去木桩练习" : "M   进入史莱姆对练"))
                game.SetMonstersEnabled(!game.MonstersEnabled);
            DrawJumpFeedback(At(rect, 15, 440, 248, 29));
            if (tuningOpen)
                DrawLiveMovement(rect);
        }

        private void DrawLiveMovement(Rect rect)
        {
            Fill(At(rect, 15, 477, 248, 1), BorderColor);
            string gait = game.MotorState switch
            {
                LocomotionState.Walk => "行走",
                LocomotionState.Sprint => "疾跑",
                LocomotionState.Rise => "上升",
                LocomotionState.Fall => "下落",
                LocomotionState.Landing => "落地",
                LocomotionState.Dash => "瞬移",
                _ => "站立"
            };
            string action = game.ActionState switch
            {
                FighterAction.Charging => "蓄力",
                FighterAction.FullyCharged => "蓄满",
                FighterAction.Spinning => SpinStageName(game.SpinPhase),
                FighterAction.Windup => "前摇",
                FighterAction.Recovery => "后摇",
                FighterAction.HitStun => "受击",
                FighterAction.Down => "倒下",
                _ => "自由"
            };
            Vector3 input = game.DesiredWorldDirection;
            Vector3 velocity = game.LocalVelocity;
            float speed = game.WorldVelocity.magnitude;
            Text(At(rect, 15, 483, 248, 18), $"步态 {gait}  ·  动作 {action}", small, Cyan);
            Text(At(rect, 15, 503, 248, 17), $"目标方向  X {input.x:+0.00;-0.00;0.00}   Z {input.z:+0.00;-0.00;0.00}", small, Muted);
            Text(At(rect, 15, 523, 248, 17),
                $"{speed:0.00} m/s  ·  横 {velocity.x:+0.00;-0.00;0.00}  前 {velocity.z:+0.00;-0.00;0.00}", small, TextColor);
        }

        private void DrawCombatControls(Rect rect)
        {
            Text(At(rect, 13, 7, 190, 31), "史莱姆对练场", title, TextColor);
            if (game.Paused) Text(At(rect, 176, 12, 55, 19), "已暂停", captionRight, Amber);
            float fraction = (float)game.PlayerHealth / PracticeGame.MaxHealth;
            Color healthColor = game.HurtFraction > 0f || fraction < .35f ? Red : Cyan;
            Text(At(rect, 14, 44, 60, 19), "生命", label, healthColor);
            Text(At(rect, 78, 44, 152, 19), game.PlayerHealth > 0 ? $"{game.PlayerHealth} / 100" : "倒下 · 即将重开", captionRight, healthColor);
            Fill(At(rect, 14, 67, 216, 6), BorderColor);
            if (fraction > 0f) Fill(At(rect, 14, 67, 216 * fraction, 6), healthColor);
            bool charging = game.IsCharging;
            bool spinning = game.IsSpinActive;
            float value = charging ? game.Charge01 : game.Stamina / PracticeGame.MaxStamina;
            Color gaugeColor = charging || spinning ? Amber : Muted;
            Text(At(rect, 14, 79, 83, 18), charging ? "蓄力" : spinning ? SpinStageName(game.SpinPhase) + " · 耐力" : "耐力", small, gaugeColor);
            Text(At(rect, 99, 79, 131, 18), charging ? $"{value:P0}" : $"{game.Stamina:0} / 100", captionRight, gaugeColor);
            Fill(At(rect, 14, 101, 216, 3), BorderColor);
            if (value > 0f) Fill(At(rect, 14, 101, 216 * value, 3), gaugeColor);
            DrawWeaponButtons(At(rect, 14, 116, 216, 27));
            DrawGunQuickStrip(At(rect, 14, 148, 216, 27));
            Text(At(rect, 14, 183, 220, 18), "WASD 移动  ·  Shift 跑", small, TextColor);
            Text(At(rect, 14, 202, 220, 18), game.SelectedGun != GunKind.None ? "左键射击 · 右键瞄准 · F 换弹" : game.SelectedMove == SwordMove.Spin
                ? "Q 自动蓄力  ·  右键蓄满松开" : "Q / 左键出招  ·  右键蓄力", small, TextColor);
            Text(At(rect, 14, 221, 220, 18), "E 朝鼠标瞬移  ·  P 暂停  ·  R 重开", small, Muted);
            DrawJumpFeedback(At(rect, 14, 244, 216, 27));
            if (Button(At(rect, 14, 280, 216, 24), "M   转去木桩练习"))
                game.SetMonstersEnabled(false);
        }

        private void DrawJumpFeedback(Rect row)
        {
            float charge = 0f;
            string status = "短按跳 · 按住蓄力";
            Color color = Muted;
            if (game.IsPosePreview)
                status = "动作预演中";
            else if (game.JumpHoldActive)
            {
                charge = Mathf.Clamp01(game.JumpCharge01);
                status = charge >= .9999f ? "蓄满 · 松开起跳" : charge > 0f
                    ? $"蓄力 {Mathf.FloorToInt(100f * charge)}% · 松开起跳" : "松开短跳 · 按住蓄力";
                color = Amber;
            }
            else if (game.IsAirborne)
            {
                bool canJump = game.CanDoubleJump;
                status = canJump ? $"再按二段 · {Distance(game.JumpHeight)}" : $"离地 {Distance(game.JumpHeight)}";
                color = canJump ? Cyan : Muted;
            }

            Text(At(row, 0, 0, 50, 21), "空格", label, color);
            Text(At(row, 53, 0, row.width - 53, 21), status, captionRight, color);
            Fill(At(row, 0, 24, row.width, 3), BorderColor);
            if (charge > 0f) Fill(At(row, 0, 24, row.width * charge, 3), color);
        }

        private void DrawControlGauge(Rect rect, float y, string name, string value, float fraction, Color color)
        {
            Text(At(rect, 15, y, 74, 19), name, label, color);
            Text(At(rect, 98, y, 165, 19), value, captionRight, color);
            Fill(At(rect, 15, y + 23, 248, 5), BorderColor);
            if (fraction > 0f)
                Fill(At(rect, 15, y + 23, 248 * fraction, 5), color);
        }

        private void DrawWeaponButtons(Rect row, bool includeGuns = false)
        {
            const float gap = 3f;
            int count = Moves.Length + (includeGuns ? 2 : 0);
            float width = (row.width - gap * (count - 1)) / count;
            bool compact = row.width < 250f || includeGuns;
            for (int i = 0; i < Moves.Length; i++)
            {
                SwordMove move = Moves[i];
                string name = compact && move == SwordMove.Spin ? "旋风" : SwordMoves.Label(move);
                string keyAndName = compact ? $"{i + 1}{name}" : $"{i + 1} {name}";
                if (Button(At(row, (width + gap) * i, 0f, width, row.height), keyAndName,
                    game.SelectedGun == GunKind.None && game.SelectedMove == move, contentStyle: compact ? markerLabel : buttonLabel))
                    game.SelectMove(move);
            }
            if (includeGuns)
            {
                DrawGunSelection(At(row, (width + gap) * Moves.Length, 0f, width, row.height), GunKind.Pistol, true);
                DrawGunSelection(At(row, (width + gap) * (Moves.Length + 1), 0f, width, row.height), GunKind.MachineGun, true);
            }
        }

        private void DrawHealth(float scale, Vector3 world, string name, int hp, int max, Color color)
        {
            if (Event.current.type != EventType.Repaint || game.PracticeCamera == null)
                return;

            Vector3 anchor = game.PracticeCamera.WorldToScreenPoint(world);
            if (anchor.z <= 0f || !game.PracticeCamera.pixelRect.Contains((Vector2)anchor))
                return;

            const float width = 86f;
            const float height = 24f;
            Rect card = new Rect(anchor.x / scale - width * .5f, (Screen.height - anchor.y) / scale - height, width, height);
            float fraction = Mathf.Clamp01((float)hp / max);
            Panel(card);
            Text(At(card, 0, 0, width, 17), name.Length > 0 ? $"{name}  {hp}" : $"{hp} / {max}", buttonLabel,
                hp == 0 ? Red : color);
            Rect bar = At(card, 5, 17, width - 10, 3);
            Fill(bar, BorderColor);
            if (fraction > 0f)
                Fill(new Rect(bar.x, bar.y, bar.width * fraction, bar.height), color);
        }

        private void DrawTrial(Rect rect)
        {
            Panel(rect);
            Text(At(rect, 15, 9, 110, 24), "本轮记录", label, TextColor);
            var events = game.RecentEvents;
            if (events.Count == 0)
            {
                string hint = game.MonstersEnabled ? "冲撞前会压身，吐球前会鼓腮。"
                    : game.SelectedGun != GunKind.None ? "朝木桩开火，查看弹丸命中与扣血。"
                    : "试一刀，查看判定时间和掉血结果。";
                Text(At(rect, 15, 37, 312, 22), hint, small, Muted);
                return;
            }

            int first = Mathf.Max(0, events.Count - 5);
            for (int i = first; i < events.Count; i++)
            {
                string entry = events[i];
                Color color = entry.Contains("命中") ? Cyan
                    : entry.Contains("挥空") || entry.Contains("打断") ? Amber
                    : TextColor;
                Text(At(rect, 15, 34 + 17 * (i - first), 312, 17), entry, small, color);
            }
        }

        private void DrawTuning(Rect rect)
        {
            Panel(rect);
            if (game.SelectedGun != GunKind.None)
            {
                DrawGunTuning(rect);
                return;
            }
            Text(At(rect, 15, 10, 45, 30), "调试", heading, TextColor);
            if (Button(At(rect, 62, 10, 49, 30), "招式", page == TuningPage.Technique))
                page = TuningPage.Technique;
            if (Button(At(rect, 116, 10, 49, 30), "蓄力", page == TuningPage.Charge))
                page = TuningPage.Charge;
            if (Button(At(rect, 170, 10, 49, 30), "移动", page == TuningPage.Movement))
                page = TuningPage.Movement;
            if (Button(At(rect, 224, 10, 49, 30), "扩展", page == TuningPage.DashAndWave))
                page = TuningPage.DashAndWave;
            if (Button(At(rect, 278, 10, 49, 30), "收起"))
                SetTuningOpen(false);

            DrawWeaponButtons(At(rect, 15, 47, TuningContent, 26), includeGuns: true);

            SwordMove selectedMove = game.SelectedMove;
            SlashSettings settings = game.Settings;
            if (selectedMove == SwordMove.Spin)
                DrawSpinTimeline(rect, settings);
            else
                DrawTimeline(rect, selectedMove, settings);
            DrawPreviewGait(rect);
            Fill(At(rect, 15, 240, TuningContent, 1), BorderColor);

            bool priorChange = GUI.changed;
            GUI.changed = false;
            switch (page)
            {
                case TuningPage.Charge:
                    DrawChargeSettings(rect, ref settings);
                    break;
                case TuningPage.DashAndWave:
                    DrawDashAndWaveSettings(rect);
                    break;
                case TuningPage.Movement:
                    DrawMovementSettings(rect, selectedMove, ref settings);
                    break;
                default:
                    DrawMoveSettings(rect, selectedMove, ref settings);
                    break;
            }

            if (GUI.changed && (page == TuningPage.Technique || page == TuningPage.Charge
                || page == TuningPage.Movement && movementPage == MovementPage.Attack))
                game.Settings = settings;
            GUI.changed |= priorChange;

            Fill(At(rect, 15, 446, TuningContent, 1), BorderColor);
            DrawPlayback(rect, selectedMove, game.Settings);
        }

        private void DrawPreviewGait(Rect rect)
        {
            bool canRun = game.SelectedMove != SwordMove.Spin;
            Text(At(rect, 15, 215, 52, 19), "预览", small, Muted);
            if (Button(At(rect, 72, 213, 81, 23), "站姿", game.PreviewGaitMode == PreviewGait.Standing))
                game.SetPreviewGait(PreviewGait.Standing);
            if (Button(At(rect, 159, 213, 81, 23), "侧走", game.PreviewGaitMode == PreviewGait.SideWalk ||
                (!canRun && game.PreviewGaitMode == PreviewGait.SideRun)))
                game.SetPreviewGait(PreviewGait.SideWalk);
            if (Button(At(rect, 246, 213, 81, 23), "侧跑", game.PreviewGaitMode == PreviewGait.SideRun, canRun))
                game.SetPreviewGait(PreviewGait.SideRun);
        }

        private void DrawMoveSettings(Rect rect, SwordMove move, ref SlashSettings settings)
        {
            if (move == SwordMove.Spin)
            {
                DrawSpinSettings(rect, ref settings);
                return;
            }

            settings.Windup = Slider(HalfRow(rect, 248, false), "前摇", settings.Windup, .025f, 2f, .005f,
                Milliseconds(settings.Windup));
            settings.Recovery = Slider(HalfRow(rect, 248, true), "后摇", settings.Recovery, .03f, 1.7f, .005f,
                Milliseconds(settings.Recovery));
            bool wave = move == SwordMove.Wave;
            settings.PoseOffset = Slider(HalfRow(rect, 283, false), wave ? "横劈起动" : "刀锋时差", settings.PoseOffset,
                -.15f, .15f, .005f, wave ? Milliseconds(FighterArt.WaveSweepStart(settings.Windup, settings.PoseOffset))
                    : $"{Mathf.RoundToInt(settings.PoseOffset * 1000):+0;-0;0} ms");
            settings.Damage = Mathf.RoundToInt(Slider(HalfRow(rect, 283, true), "伤害", settings.Damage, 1f, 140f, 1f,
                $"{settings.Damage} HP"));

            if (move == SwordMove.Wave)
            {
                settings.WaveRange = Slider(HalfRow(rect, 318, false), "剑气射程", settings.WaveRange, 2f, 12f, .1f, Distance(settings.WaveRange));
                settings.WaveSpeed = Slider(HalfRow(rect, 318, true), "剑气速度", settings.WaveSpeed, 4f, 24f, .5f, $"{settings.WaveSpeed:0.#} m/s");
            }
            else
            {
                string shape = move == SwordMove.Horizontal ? "攻击半径" : "直线长度";
                settings.Radius = Slider(HalfRow(rect, 318, false), shape, settings.Radius, .5f, 4.8f, .05f, Distance(settings.Radius));
                if (move == SwordMove.Horizontal)
                    settings.Angle = Slider(HalfRow(rect, 318, true), "扇形角度", settings.Angle, 20f, 200f, 1f, $"{settings.Angle:0}°");
            }

            Text(At(rect, 15, 356, 211, 22), "移动取消窗口", label, TextColor);
            if (Button(At(rect, 253, 356, 74, 22), settings.AllowMoveCancel ? "开启" : "关闭", settings.AllowMoveCancel))
            {
                settings.AllowMoveCancel = !settings.AllowMoveCancel;
                GUI.changed = true;
            }

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && settings.AllowMoveCancel;
            float shownOpen = Mathf.Min(settings.CancelDelay, settings.Recovery);
            float shownClose = settings.CancelWindowEnd;
            float open = Slider(HalfRow(rect, 381, false), "打开时刻", shownOpen, 0f, settings.Recovery, .005f,
                Milliseconds(shownOpen));
            float close = Slider(HalfRow(rect, 381, true), "关闭时刻", shownClose, 0f, settings.Recovery, .005f,
                Milliseconds(shownClose));
            if (!Mathf.Approximately(open, shownOpen))
                settings.CancelDelay = open;
            if (!Mathf.Approximately(close, shownClose))
                settings.CancelEnd = close;
            GUI.enabled = previousEnabled;

            bool empty = settings.AllowMoveCancel && settings.CancelWindowEnd <= settings.CancelDelay;
            Text(At(rect, 15, 417, TuningContent, 14), empty ? "关闭时刻需要晚于打开时刻。" : "取消时刻从命中或发射起算，最多到收招。", small, empty ? Amber : Muted);
            Text(At(rect, 15, 431, TuningContent, 14), wave ? "调整左侧留拍，刀尖过中线时发出剑气。"
                : "刀锋时差为正时，动画比判定晚。", small, Muted);
        }

        private void DrawSpinSettings(Rect rect, ref SlashSettings settings)
        {
            settings.SpinRevolutionSeconds = Slider(HalfRow(rect, 248, false), "单圈用时", settings.SpinRevolutionSeconds,
                .35f, 1.35f, .01f, Milliseconds(settings.SpinRevolutionSeconds));
            settings.SpinStaminaPerSecond = Slider(HalfRow(rect, 248, true), "每秒耗耐", settings.SpinStaminaPerSecond,
                20f, 100f, 1f, $"{settings.SpinStaminaPerSecond:0}/s");
            settings.Windup = Slider(HalfRow(rect, 283, false), "空中时间", settings.Windup, .025f, 2f, .005f,
                Milliseconds(settings.Windup));
            settings.Recovery = Slider(HalfRow(rect, 283, true), "落地后摇", settings.Recovery, .03f, 1.7f, .005f,
                Milliseconds(settings.Recovery));
            settings.Radius = Slider(HalfRow(rect, 318, false), "圆形半径", settings.Radius, .5f, 4.8f, .05f,
                Distance(settings.Radius));
            settings.Damage = Mathf.RoundToInt(Slider(HalfRow(rect, 318, true), "基础伤害", settings.Damage,
                1f, 140f, 1f, $"{settings.Damage} HP"));
            Text(At(rect, 15, 360, TuningContent, 18),
                $"每圈每目标 {PracticeGame.SpinRevolutionDamage(settings)} HP  ·  落地 {PracticeGame.SpinSlamDamage(settings)} HP", small, Cyan);
            Text(At(rect, 15, 388, TuningContent, 18), "旋转中可移动，耐力耗尽后自动腾空下砸。", small, Muted);
            Text(At(rect, 15, 414, TuningContent, 18), "移动页可调旋转移速，蓄力页可调整蓄满用时。", small, Muted);
        }

        private void DrawChargeSettings(Rect rect, ref SlashSettings settings)
        {
            settings.ChargeSeconds = Slider(FullRow(rect, 250), "蓄满所需时间", settings.ChargeSeconds, .2f, 3f, .05f,
                Milliseconds(settings.ChargeSeconds));
            settings.FullChargeMultiplier = Slider(FullRow(rect, 296), "满蓄力伤害倍率", settings.FullChargeMultiplier, 1f, 4f, .05f,
                $"{settings.FullChargeMultiplier:0.00}×");
            if (game.SelectedMove == SwordMove.Spin)
            {
                Text(At(rect, 15, 344, TuningContent, 18), "Q / 左键自动蓄满并旋转。", small, Muted);
                Text(At(rect, 15, 368, TuningContent, 18), "按住右键蓄满后松开，提前松开会取消。", small, Muted);
            }
            else
            {
                float fraction = game.SwordPreviewCharge01;
                float edited = Slider(FullRow(rect, 339), "预演蓄力", fraction, 0f, 1f, .05f, $"{fraction:P0}");
                if (edited != fraction)
                {
                    game.SetSwordPreviewCharge(edited);
                    if (!game.IsPosePreview) game.BeginPosePreview(settings.Windup);
                }
                Text(At(rect, 15, 382, TuningContent, 18), "右键蓄力并松开出招，范围会随蓄力增大。", small, Muted);
                Text(At(rect, 15, 404, TuningContent, 18), "拖动蓄力值预演，试招使用该比例。", small, Muted);
            }
            if (game.SelectedMove == SwordMove.Wave)
                Text(At(rect, 15, 426, TuningContent, 18), "剑气蓄满后可继续按住右键疾跑或跳跃。", small, Muted);
        }

        private void DrawMovementSettings(Rect rect, SwordMove move, ref SlashSettings skill)
        {
            if (Button(At(rect, 15, 246, 100, 24), "地面", movementPage == MovementPage.Ground))
                movementPage = MovementPage.Ground;
            if (Button(At(rect, 121, 246, 100, 24), "跳跃", movementPage == MovementPage.Air))
                movementPage = MovementPage.Air;
            if (Button(At(rect, 227, 246, 100, 24), "招式倍率", movementPage == MovementPage.Attack))
                movementPage = MovementPage.Attack;

            if (movementPage == MovementPage.Attack)
            {
                DrawAttackMotion(rect, move, ref skill);
                return;
            }

            bool priorChange = GUI.changed;
            GUI.changed = false;
            MovementSettings motion = game.MotionSettings;
            if (movementPage == MovementPage.Ground)
                DrawGroundMotion(rect, ref motion);
            else
                DrawAirMotion(rect, ref motion);

            if (GUI.changed)
                ApplyMotionSettings(motion);
            GUI.changed |= priorChange;
        }

        private void ApplyMotionSettings(MovementSettings motion)
        {
            game.MotionSettings = motion;
            if (game.IsPosePreview)
                game.BeginPosePreview(game.PreviewTime);
        }

        private void DrawGroundMotion(Rect rect, ref MovementSettings motion)
        {
            motion.WalkSpeed = Slider(HalfRow(rect, 273, false), "行走速度", motion.WalkSpeed, 1f, 9f, .1f, $"{motion.WalkSpeed:0.#} m/s");
            motion.SprintSpeed = Slider(HalfRow(rect, 273, true), "疾跑速度", motion.SprintSpeed, 1f, 13f, .1f, $"{motion.SprintSpeed:0.#} m/s");
            motion.WalkAcceleration = Slider(HalfRow(rect, 307, false), "行走加速", motion.WalkAcceleration, 5f, 100f, 1f, $"{motion.WalkAcceleration:0} m/s²");
            motion.SprintAcceleration = Slider(HalfRow(rect, 307, true), "疾跑加速", motion.SprintAcceleration, 5f, 100f, 1f, $"{motion.SprintAcceleration:0} m/s²");
            motion.WalkBraking = Slider(HalfRow(rect, 341, false), "行走刹车", motion.WalkBraking, 5f, 120f, 1f, $"{motion.WalkBraking:0} m/s²");
            motion.SprintBraking = Slider(HalfRow(rect, 341, true), "疾跑刹车", motion.SprintBraking, 5f, 120f, 1f, $"{motion.SprintBraking:0} m/s²");
            motion.SideSpeed = Slider(HalfRow(rect, 375, false), "侧移速度", motion.SideSpeed, .5f, 1f, .01f, $"{motion.SideSpeed:P0}");
            motion.BackSpeed = Slider(HalfRow(rect, 375, true), "后退速度", motion.BackSpeed, .5f, 1f, .01f, $"{motion.BackSpeed:P0}");
            motion.GroundFriction = Slider(HalfRow(rect, 409, false), "地面摩擦", motion.GroundFriction, 0f, 20f, .25f, $"{motion.GroundFriction:0.##}");
            Text(At(rect, 176, 411, 151, 19), "数值随移动实时生效。", markerLabel, Muted);
        }

        private void DrawAirMotion(Rect rect, ref MovementSettings motion)
        {
            motion.JumpApex = Slider(HalfRow(rect, 278, false), "短跳高度", motion.JumpApex, .25f, 1.6f, .05f, Distance(motion.JumpApex));
            motion.AirControl = Slider(HalfRow(rect, 278, true), "空中转向", motion.AirControl, 0f, 1f, .01f, $"{motion.AirControl:P0}");
            motion.RiseGravity = Slider(HalfRow(rect, 316, false), "上升重力", motion.RiseGravity, 6f, 38f, .25f, $"{motion.RiseGravity:0.##}");
            motion.FallGravity = Slider(HalfRow(rect, 316, true), "下落重力", motion.FallGravity, 6f, 38f, .25f, $"{motion.FallGravity:0.##}");
            motion.DoubleJumpApex = Slider(HalfRow(rect, 352, false), "二段升高", motion.DoubleJumpApex,
                MovementSettings.MinDoubleJumpApex, MovementSettings.MaxDoubleJumpApex, .05f, Distance(motion.DoubleJumpApex));
            motion.DoubleJumpWindow = Slider(HalfRow(rect, 352, true), "二段窗口", motion.DoubleJumpWindow,
                MovementSettings.MinDoubleJumpWindow, MovementSettings.MaxDoubleJumpWindow, .025f, Milliseconds(motion.DoubleJumpWindow));
            motion.ChargedJumpApex = Slider(HalfRow(rect, 388, false), "满蓄高度", motion.ChargedJumpApex,
                MovementSettings.MinChargedJumpApex, MovementSettings.MaxChargedJumpApex, .05f, Distance(motion.ChargedJumpApex));
            motion.JumpChargeSeconds = Slider(HalfRow(rect, 388, true), "蓄满时间", motion.JumpChargeSeconds,
                MovementSettings.MinJumpChargeSeconds, MovementSettings.MaxJumpChargeSeconds, .05f, Milliseconds(motion.JumpChargeSeconds));
            Text(At(rect, 15, 425, TuningContent, 18),
                $"短跳约 {Milliseconds(motion.JumpDuration)} · 二段窗口从首次离地计时。", small, Muted);
        }

        private void DrawAttackMotion(Rect rect, SwordMove move, ref SlashSettings skill)
        {
            bool spin = move == SwordMove.Spin;
            if (spin)
            {
                skill.StrikeMobility = Slider(FullRow(rect, 278), "旋转移速", skill.StrikeMobility, 0f, 1f, .01f, $"{skill.StrikeMobility:P0}");
                Text(At(rect, 15, 321, TuningContent, 18), "旋风斩在起转时位移。正值向前，负值向后。", small, Muted);
            }
            else
            {
                skill.WindupMobility = Slider(HalfRow(rect, 278, false), "前摇移速", skill.WindupMobility, 0f, 1f, .01f, $"{skill.WindupMobility:P0}");
                skill.StrikeMobility = Slider(HalfRow(rect, 278, true), "出刀移速", skill.StrikeMobility, 0f, 1f, .01f, $"{skill.StrikeMobility:P0}");
                skill.RecoveryMobility = Slider(HalfRow(rect, 316, false), "后摇移速", skill.RecoveryMobility, 0f, 1f, .01f, $"{skill.RecoveryMobility:P0}");
                Text(At(rect, 176, 317, 151, 20), "位移正前，负后。", markerLabel, Muted);
            }

            float span = SlashSettings.MaxStepDistance;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !spin;
            skill.LightStepDistance = SignedDistanceSlider(HalfRow(rect, 354, false), "轻击位移", skill.LightStepDistance,
                span, .05f, spin ? "仅满蓄" : SignedDistance(skill.LightStepDistance));
            GUI.enabled = enabled;
            float full = skill.UseDefaultFullChargeStep ? SwordMoves.DefaultFullChargeStep(move, skill) : skill.FullChargeStepDistance;
            float edited = SignedDistanceSlider(HalfRow(rect, 354, true), "满蓄位移", full, span, .05f, SignedDistance(full));
            if (edited != full)
            {
                skill.UseDefaultFullChargeStep = false;
                skill.FullChargeStepDistance = edited;
            }
            bool followsRange = move == SwordMove.Thrust || move == SwordMove.Vertical;
            string follow = followsRange ? (skill.UseDefaultFullChargeStep ? "跟随范围中" : "恢复跟随范围")
                : (skill.UseDefaultFullChargeStep ? "使用默认位移" : "恢复默认位移");
            if (Button(At(rect, 15, 396, 151, 25), follow, false, !skill.UseDefaultFullChargeStep))
            {
                skill.UseDefaultFullChargeStep = true;
                GUI.changed = true;
            }
            string rule = move switch
            {
                SwordMove.Thrust => "蓄力默认前冲当次刺距",
                SwordMove.Vertical => "蓄力默认后退当次劈距的一半",
                SwordMove.Horizontal => "默认前冲 0.50 m",
                _ => "默认原地出招"
            };
            Text(At(rect, 176, 399, 151, 19), rule, markerLabel, Muted);
            float fraction = spin ? 1f : game.SwordPreviewCharge01;
            float step = SwordMoves.Footprint(move, skill, fraction).Step;
            Text(At(rect, 15, 425, TuningContent, 18), $"本次预演位移 {SignedDistance(step)} · 撞障碍会缩短。", small, Cyan);
        }

        private void DrawDashAndWaveSettings(Rect rect)
        {
            float dash = Slider(FullRow(rect, 249), "冲刺距离上限", game.DashRange, 1f, 6f, .05f, Distance(game.DashRange));
            if (!Mathf.Approximately(dash, game.DashRange))
                game.DashRange = dash;
            Text(At(rect, 15, 286, TuningContent, 18), $"E 朝鼠标冲刺，耗 {PracticeGame.DashCost:0} 耐力。场边和木桩会挡。", small, Muted);
            Fill(At(rect, 15, 309, TuningContent, 1), BorderColor);

            SlashSettings wave = game.SettingsFor(SwordMove.Wave);
            float range = Slider(FullRow(rect, 318), "剑气射程", wave.WaveRange, 2f, 12f, .1f, Distance(wave.WaveRange));
            float speed = Slider(FullRow(rect, 358), "剑气速度", wave.WaveSpeed, 4f, 24f, .5f, $"{wave.WaveSpeed:0.#} m/s");
            if (!Mathf.Approximately(range, wave.WaveRange) || !Mathf.Approximately(speed, wave.WaveSpeed))
            {
                wave.WaveRange = range;
                wave.WaveSpeed = speed;
                game.SetMoveSettings(SwordMove.Wave, wave);
            }

            Text(At(rect, 15, 400, TuningContent, 18), "发射时锁定射程和速度，飞到目标才结算。", small, Muted);
            Text(At(rect, 15, 422, TuningContent, 18), "冲刺距离是全局设置，剑气两项只作用于第 4 招。", small, Muted);
        }

        private void DrawTimeline(Rect rect, SwordMove move, SlashSettings settings)
        {
            float duration = game.PosePreviewDuration(move, settings);
            bool castingThisMove = game.IsCasting && game.ActiveMove == move;
            bool playingTimeline = castingThisMove && HasSameTimeline(game.ActiveSettings, settings);
            string status = game.IsPosePreview ? $"预览 {Milliseconds(game.PreviewTime)}"
                : playingTimeline ? $"实战 {Milliseconds(game.Elapsed)}"
                : castingThisMove ? "时序已改 · 待试招"
                : game.IsCasting ? "场上正在执行另一招"
                : "拖动时间轴查看姿势";
            Text(At(rect, 15, 78, 132, 22), SwordMoves.Label(move) + "时间轴", label, TextColor);
            Text(At(rect, 150, 78, 177, 22), status, captionRight, game.IsPosePreview ? Cyan : Muted);

            Rect scrub = At(rect, 15, 104, TuningContent, 28);
            ScrubTimeline(scrub, duration);
            float left = scrub.x;
            float hit = TimeToX(scrub, settings.Windup, duration);
            bool wave = move == SwordMove.Wave;
            float bladeMarker = wave ? FighterArt.WaveSweepStart(settings.Windup, settings.PoseOffset) : settings.VisualContact;
            float visual = TimeToX(scrub, bladeMarker, duration);
            Fill(At(rect, 15, 111, TuningContent, 9), scrub.Contains(Event.current.mousePosition) ? HoverColor : BorderColor);
            Fill(new Rect(left, rect.y + 111, hit - left, 9), new Color32(47, 110, 108, 255));
            Fill(new Rect(left, rect.y + 111, 2f, 9), Muted);
            Fill(new Rect(scrub.xMax - 2f, rect.y + 111, 2f, 9), Muted);
            Fill(new Rect(visual - 2, rect.y + 105, 4f, 6f), Cyan);
            Fill(new Rect(hit - 1, rect.y + 109, 2f, 13f), Amber);

            bool hasCancel = settings.AllowMoveCancel && settings.CancelWindowEnd > settings.CancelDelay;
            float cancelOpen = settings.Windup + settings.CancelDelay;
            float cancelClose = settings.Windup + settings.CancelWindowEnd;
            if (hasCancel)
            {
                float a = TimeToX(scrub, cancelOpen, duration);
                float b = TimeToX(scrub, cancelClose, duration);
                Fill(new Rect(a, rect.y + 124, Mathf.Max(1f, b - a), 4f), CancelColor);
            }

            if (game.IsPosePreview || playingTimeline)
            {
                float t = game.IsPosePreview ? game.PreviewTime : game.Elapsed;
                float cursor = TimeToX(scrub, t, duration);
                Fill(new Rect(cursor - 1, rect.y + 104, 2f, 25f), TextColor);
            }

            JumpTo(rect, 0, 135, "起手", 0f, Muted);
            JumpTo(rect, 1, 135, wave ? "开挥" : "刀锋", bladeMarker, Cyan);
            JumpTo(rect, 2, 135, wave ? "离手" : "判定", settings.Windup, Amber);
            JumpTo(rect, 0, 162, "取消开", cancelOpen, CancelColor, hasCancel);
            JumpTo(rect, 1, 162, "取消关", cancelClose, CancelColor, hasCancel);
            JumpTo(rect, 2, 162, "收招", settings.Duration, Muted);

            SwordFootprint shown = (castingThisMove || game.IsCharging && game.PreviewMove == move) && !game.IsPosePreview
                ? game.PreviewFootprint : SwordMoves.Footprint(move, settings, game.SwordPreviewCharge01);
            string footprint = move switch
            {
                SwordMove.Horizontal => $"扇形 {Distance(shown.Reach)} · {shown.Angle:0}°",
                SwordMove.Wave => $"射程 {Distance(shown.Reach)} · 半宽 {Distance(shown.HalfWidth)} · {settings.WaveSpeed:0.#} m/s",
                _ => $"直线 {Distance(shown.Reach)} · 半宽 {Distance(shown.HalfWidth)}"
            };
            if (shown.Step != 0f) footprint += $" · {(shown.Step > 0f ? "前冲" : "后滑")} {Distance(Mathf.Abs(shown.Step))}";
            Text(At(rect, 15, 191, TuningContent, 17), footprint, small, Muted);
        }

        private void DrawSpinTimeline(Rect rect, SlashSettings settings)
        {
            float stamina = game.SpinPreviewStamina;
            float start = settings.ChargeSeconds;
            float rise = start + PracticeGame.SpinRotationSeconds(settings, stamina);
            float drop = rise + PracticeGame.SpinRiseSeconds(settings);
            float land = start + PracticeGame.SpinLandingSeconds(settings, stamina);
            float end = game.PosePreviewDuration(SwordMove.Spin, settings);
            bool spinning = game.IsSpinActive;
            bool charging = game.IsCharging && game.PreviewMove == SwordMove.Spin;
            SlashSettings active = spinning ? game.ActiveSettings : game.PreviewSettings;
            bool aligned = (spinning || charging) && HasSameSpinTimeline(active, settings);
            float cursor = game.IsPosePreview ? game.PreviewTime : spinning ? start + game.Elapsed : start * game.Charge01;
            string status = game.IsPosePreview ? $"预览 {Milliseconds(cursor)}"
                : aligned ? (spinning ? SpinStageName(game.SpinPhase) : "蓄力") + $" {Milliseconds(cursor)}"
                : spinning || charging ? "时序已改 · 待试招" : "拖动查看整招姿势";
            Text(At(rect, 15, 78, 132, 22), "旋风斩时间轴", label, TextColor);
            Text(At(rect, 150, 78, 177, 22), status, captionRight, game.IsPosePreview ? Cyan : Muted);

            Rect scrub = At(rect, 15, 104, TuningContent, 28);
            ScrubTimeline(scrub, end);
            Fill(At(rect, 15, 111, TuningContent, 9), scrub.Contains(Event.current.mousePosition) ? HoverColor : BorderColor);
            FillSpinBand(scrub, rect.y + 111, 0f, start, end, new Color32(66, 103, 119, 255));
            FillSpinBand(scrub, rect.y + 111, start, rise, end, new Color32(47, 110, 108, 255));
            FillSpinBand(scrub, rect.y + 111, rise, drop, end, new Color32(123, 99, 166, 255));
            FillSpinBand(scrub, rect.y + 111, drop, land, end, new Color32(170, 102, 57, 255));

            for (int turn = 1; start + turn * settings.SpinRevolutionSeconds <= rise + .00001f; turn++)
            {
                float tick = TimeToX(scrub, start + turn * settings.SpinRevolutionSeconds, end);
                Fill(new Rect(tick - 1f, rect.y + 121, 2f, 6f), Amber);
            }
            float impact = TimeToX(scrub, land, end);
            Fill(new Rect(impact - 1f, rect.y + 105, 2f, 18f), Amber);
            if (game.IsPosePreview || aligned)
                Fill(new Rect(TimeToX(scrub, cursor, end) - 1f, rect.y + 104, 2f, 25f), TextColor);

            JumpTo(rect, 0, 135, "蓄力", 0f, Muted);
            JumpTo(rect, 1, 135, "旋转", start, Cyan);
            JumpTo(rect, 2, 135, "升空", rise, CancelColor);
            JumpTo(rect, 0, 162, "下砸", drop, Amber);
            JumpTo(rect, 1, 162, "落地", land, Amber);
            JumpTo(rect, 2, 162, "收招", end, Muted);
            Text(At(rect, 15, 191, TuningContent, 17),
                $"满蓄半径 {Distance(SwordMoves.Footprint(SwordMove.Spin, settings, 1f).Reach)}  ·  {stamina:0} 耐力  ·  短线标整圈", small, Muted);
        }

        private static void FillSpinBand(Rect scrub, float y, float from, float to, float end, Color color)
        {
            float left = TimeToX(scrub, from, end);
            Fill(new Rect(left, y, TimeToX(scrub, to, end) - left, 9f), color);
        }

        private static bool HasSameSpinTimeline(SlashSettings active, SlashSettings selected)
            => Mathf.Approximately(active.ChargeSeconds, selected.ChargeSeconds)
                && Mathf.Approximately(active.Windup, selected.Windup)
                && Mathf.Approximately(active.Recovery, selected.Recovery)
                && Mathf.Approximately(active.SpinRevolutionSeconds, selected.SpinRevolutionSeconds)
                && Mathf.Approximately(active.SpinStaminaPerSecond, selected.SpinStaminaPerSecond);

        private static string SpinStageName(SpinStage stage)
            => stage switch
            {
                SpinStage.Rotating => "旋转",
                SpinStage.Rising => "升空",
                SpinStage.Slamming => "下砸",
                SpinStage.Recovery => "落地收招",
                _ => "待命"
            };

        private static bool HasSameTimeline(SlashSettings active, SlashSettings selected)
        {
            return Mathf.Approximately(active.Windup, selected.Windup)
                && Mathf.Approximately(active.Recovery, selected.Recovery)
                && Mathf.Approximately(active.VisualContact, selected.VisualContact)
                && active.AllowMoveCancel == selected.AllowMoveCancel
                && (!selected.AllowMoveCancel || Mathf.Approximately(active.CancelDelay, selected.CancelDelay)
                    && Mathf.Approximately(active.CancelWindowEnd, selected.CancelWindowEnd));
        }

        private void ScrubTimeline(Rect bounds, float duration)
        {
            if (!tuningOpen)
                return;

            int id = GUIUtility.GetControlID(ScrubControlHint, FocusType.Passive, bounds);
            Event input = Event.current;
            switch (input.GetTypeForControl(id))
            {
                case EventType.MouseDown when input.button == 0 && bounds.Contains(input.mousePosition):
                    capturedScrubId = id;
                    GUIUtility.hotControl = id;
                    game.BeginPosePreview(Mathf.InverseLerp(bounds.xMin, bounds.xMax, input.mousePosition.x) * duration);
                    input.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    game.BeginPosePreview(Mathf.InverseLerp(bounds.xMin, bounds.xMax, input.mousePosition.x) * duration);
                    input.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id && input.button == 0:
                    ReleaseScrub();
                    input.Use();
                    break;
            }
        }

        private void ReleaseScrub()
        {
            if (capturedScrubId == 0)
                return;

            if (GUIUtility.hotControl == capturedScrubId)
                GUIUtility.hotControl = 0;
            capturedScrubId = 0;
        }

        private void JumpTo(Rect rect, int column, float y, string name, float time, Color accent, bool enabled = true)
        {
            Rect button = At(rect, 15 + 105f * column, y, 102f, 23f);
            string content = enabled ? $"{name} {Milliseconds(time)}" : name + " —";
            bool selected = enabled && game.IsPosePreview && Mathf.Abs(game.PreviewTime - time) < .0005f;
            if (Button(button, content, selected, enabled, markerLabel))
                game.BeginPosePreview(time);
            if (enabled)
                Fill(new Rect(button.x + 1f, button.y + 5f, 2f, button.height - 10f), accent);
        }

        private static float TimeToX(Rect bounds, float time, float duration)
            => bounds.x + bounds.width * Mathf.Clamp01(time / duration);

        private void DrawPlayback(Rect rect, SwordMove move, SlashSettings settings)
        {
            string testLabel = move == SwordMove.Spin
                ? $"试这一招  ▶  耐力 {game.SpinPreviewStamina:0.#}"
                : game.SwordPreviewCharge01 > 0f ? $"试这一招  ▶  蓄力 {game.SwordPreviewCharge01:P0}" : "试这一招  ▶";
            if (Button(At(rect, 15, 457, 197, 33), testLabel, true))
            {
                ReleaseScrub();
                game.TestSelectedMove();
            }
            if (Button(At(rect, 220, 457, 107, 33), "退出预览", false, game.IsPosePreview))
                game.EndPosePreview();

            bool preview = game.IsPosePreview;
            if (Button(At(rect, 15, 501, 53, 27), "1×", game.Speed == 1f))
                game.Speed = 1f;
            if (Button(At(rect, 74, 501, 61, 27), "0.25×", game.Speed == .25f))
                game.Speed = .25f;
            if (Button(At(rect, 141, 501, 106, 27), game.Paused || preview ? "继续  P" : "暂停  P", game.Paused || preview))
            {
                game.EndPosePreview();
                game.Paused = !preview && !game.Paused;
            }
            if (Button(At(rect, 253, 501, 74, 27), "单步  .", false, game.Paused || preview))
                game.Step();

            if (Button(At(rect, 15, 539, 92, 27), "打断  H"))
            {
                game.EndPosePreview();
                game.Interrupt();
            }
            if (Button(At(rect, 113, 539, 92, 27), "重置  R"))
            {
                game.EndPosePreview();
                game.ResetTrial();
            }
            if (Button(At(rect, 211, 539, 116, 27), game.ShowSector ? "判定范围  开" : "判定范围  关", game.ShowSector))
                game.ShowSector = !game.ShowSector;

            bool canPlace = !game.IsCasting && !game.IsCharging && !game.MonstersEnabled && !preview;
            SwordFootprint testFootprint = SwordMoves.Footprint(move, settings, move == SwordMove.Spin ? 1f : game.SwordPreviewCharge01);
            Text(At(rect, 15, 577, 69, 29), "木桩站位", small, Muted);
            if (Button(At(rect, 87, 577, 76, 29), "内侧", false, canPlace))
                game.PositionDummy(testFootprint.Reach * .65f, 0f);
            if (Button(At(rect, 169, 577, 76, 29), "过远", false, canPlace))
                game.PositionDummy(testFootprint.Reach + (move == SwordMove.Thrust ? 0f : Mathf.Max(0f, testFootprint.Step)) + .75f, 0f);
            if (Button(At(rect, 251, 577, 76, 29), move == SwordMove.Spin ? "后方" : "偏侧", false, canPlace))
                PositionOutsideFootprint(move, testFootprint);

            Fill(At(rect, 15, 619, TuningContent, 1), BorderColor);
            if (Button(At(rect, 15, 631, 153, 29), "保存到本机"))
            {
                game.SaveSettings();
                ShowFeedback("已保存剑招、枪械与移动参数。");
            }

            bool restoringMotor = page == TuningPage.Movement && movementPage != MovementPage.Attack;
            if (Button(At(rect, 174, 631, 153, 29), restoringMotor ? "恢复移动" : "恢复本招"))
            {
                if (restoringMotor)
                {
                    ApplyMotionSettings(MovementSettings.Default);
                    ShowFeedback("已恢复移动初始值。");
                }
                else
                {
                    game.RestoreDefaults();
                    ShowFeedback($"已恢复{SwordMoves.Label(game.SelectedMove)}的初始值。");
                }
            }

            string note = Time.unscaledTime < feedbackUntil ? feedbackMessage
                : move == SwordMove.Spin ? "试招使用时间轴的起转耐力。"
                : game.IsPosePreview ? "只预览姿势。单步推进 1/60 秒。"
                : game.IsCasting || game.IsCharging ? "当前动作沿用起手参数，新数值从下次生效。"
                : "试招从 0 开始。拖时间轴可单独看姿势。";
            Text(At(rect, 15, 675, TuningContent, 18), note, small, Muted);
        }

        private static Rect FullRow(Rect panel, float y) => At(panel, 15, y, TuningContent, 35);

        private static Rect HalfRow(Rect panel, float y, bool right) => At(panel, right ? 176f : 15f, y, 151f, 35);

        private void PositionOutsideFootprint(SwordMove move, SwordFootprint footprint)
        {
            if (move == SwordMove.Horizontal)
                game.PositionDummy(footprint.Reach * .75f, footprint.Angle * .5f + 18f);
            else if (move == SwordMove.Spin)
                game.PositionDummy(footprint.Reach * .70f, 180f);
            else
                game.PositionDummy(Mathf.Max(1.15f, footprint.Reach * .5f), 60f);
        }

        private float Slider(Rect row, string name, float value, float min, float max, float increment, string displayValue)
        {
            float readoutWidth = row.width < 200f ? 76f : 100f;
            Text(At(row, 0, 0, row.width - readoutWidth, 21), name, label, GUI.enabled ? TextColor : Muted);
            Text(At(row, row.width - readoutWidth, 0, readoutWidth, 21), displayValue, number, GUI.enabled ? Cyan : Muted);
            Rect track = At(row, 0, 20, row.width, 14);
            float nextValue = GUI.HorizontalSlider(track, value, min, max, sliderTrack, sliderThumb);
            if (Mathf.Approximately(nextValue, value))
                return value;
            if (nextValue == min || nextValue == max)
                return nextValue;

            return Mathf.Clamp(Mathf.Round(nextValue / increment) * increment, min, max);
        }

        private float SignedDistanceSlider(Rect row, string name, float value, float limit, float increment, string displayValue)
        {
            Text(At(row, 0, 0, row.width - 76f, 21), name, label, GUI.enabled ? TextColor : Muted);
            Text(At(row, row.width - 76f, 0, 76f, 21), displayValue, number, GUI.enabled ? Cyan : Muted);
            Rect track = At(row, 0, 20, row.width, 14);
            float thumb = Mathf.Sign(value) * Mathf.Sqrt(Mathf.Clamp01(Mathf.Abs(value) / limit));
            float next = GUI.HorizontalSlider(track, thumb, -1f, 1f, sliderTrack, sliderThumb);
            float middle = track.center.x;
            float halfSpan = track.width * .5f - 6f;
            float line = track.yMax + 1f;
            Fill(new Rect(middle - halfSpan, line, halfSpan, 1f), GUI.enabled ? Amber : BorderColor);
            Fill(new Rect(middle, line, halfSpan, 1f), GUI.enabled ? Cyan : BorderColor);
            Fill(new Rect(middle - .5f, line - 4f, 1f, 7f), GUI.enabled ? TextColor : Muted);
            if (Mathf.Approximately(next, thumb)) return value;

            float metres = Mathf.Sign(next) * next * next * limit;
            return Mathf.Clamp(Mathf.Round(metres / increment) * increment, -limit, limit);
        }

        private bool Button(Rect bounds, string content, bool selected = false, bool enabled = true, GUIStyle contentStyle = null)
        {
            bool hover = enabled && bounds.Contains(Event.current.mousePosition);
            Fill(bounds, selected && enabled ? Cyan : BorderColor);
            Fill(new Rect(bounds.x + 1, bounds.y + 1, bounds.width - 2, bounds.height - 2),
                !enabled ? PanelColor : hover ? HoverColor : InsetColor);
            Text(bounds, content, contentStyle ?? buttonLabel, !enabled ? Muted : selected ? Cyan : TextColor);

            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool pressed = GUI.Button(bounds, GUIContent.none, GUIStyle.none);
            GUI.enabled = wasEnabled;
            return pressed;
        }

        private void ShowFeedback(string message)
        {
            feedbackMessage = message;
            feedbackUntil = Time.unscaledTime + 2.5f;
        }

        private void CreateStyles()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Microsoft JhengHei", "DengXian", "SimSun" }, 16);
            title = Style(24, FontStyle.Bold);
            heading = Style(20, FontStyle.Bold);
            label = Style(15);
            small = Style(13);
            number = Style(15, FontStyle.Bold, TextAnchor.MiddleRight);
            captionRight = Style(13, FontStyle.Normal, TextAnchor.MiddleRight);
            buttonLabel = Style(13, FontStyle.Bold, TextAnchor.MiddleCenter);
            markerLabel = Style(12, FontStyle.Normal, TextAnchor.MiddleCenter);

            sliderTrackTexture = SolidTexture(BorderColor);
            sliderThumbTexture = SolidTexture(Cyan);
            sliderTrack = new GUIStyle { fixedHeight = 7, margin = new RectOffset(0, 0, 4, 0) };
            sliderTrack.normal.background = sliderTrackTexture;
            sliderThumb = new GUIStyle { fixedWidth = 12, fixedHeight = 14 };
            sliderThumb.normal.background = sliderThumbTexture;
            sliderThumb.hover.background = sliderThumbTexture;
            sliderThumb.active.background = sliderThumbTexture;
        }

        private GUIStyle Style(int size, FontStyle weight = FontStyle.Normal,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            return new GUIStyle
            {
                font = font,
                fontSize = size,
                fontStyle = weight,
                alignment = alignment,
                clipping = TextClipping.Clip
            };
        }

        private static string Milliseconds(float seconds) => $"{Mathf.RoundToInt(seconds * 1000)} ms";

        private static string Distance(float metres) => $"{metres:0.00} m";
        private static string SignedDistance(float metres) => $"{metres:+0.00;-0.00;0.00} m";

        private static Rect At(Rect parent, float x, float y, float width, float height)
            => new Rect(parent.x + x, parent.y + y, width, height);

        private static void Panel(Rect rect)
        {
            Fill(rect, BorderColor);
            Fill(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), PanelColor);
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            Color original = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = original;
        }

        private static void Text(Rect rect, string text, GUIStyle style, Color color)
        {
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        private static Texture2D SolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, color);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDisable()
        {
            ReleaseScrub();
            if (game != null)
                game.EndPosePreview();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ReleaseScrub();
        }

        private void OnDestroy()
        {
            if (game != null && game.PointerOverHud == pointerQuery)
                game.PointerOverHud = null;

            Destroy(font);
            Destroy(sliderTrackTexture);
            Destroy(sliderThumbTexture);
        }
    }
}
