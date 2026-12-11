using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud : MonoBehaviour
    {
        private enum TuningPage
        {
            Sword,
            Guns,
            Movement,
            Arena
        }

        private enum SwordPage
        {
            Timing,
            Charge,
            Travel,
            Details
        }

        private enum MovementPage
        {
            Ground,
            Air,
            Roll,
            Dash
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
        private SwordPage swordPage;
        private MovementPage movementPage;
        private GunKind observedGun;
        private GunKind lastGun = GunKind.Pistol;
        private bool showTuningLog;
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
            if (game.ControlsOpen || capturedScrubId != 0)
                return true;

            GetLayout(new Vector2(Screen.width, Screen.height), out float scale, out Rect controls, out Rect trial, out Rect tuning);
            Vector2 guiPointer = new Vector2(screenPosition.x, Screen.height - screenPosition.y) / scale;
            return controls.Contains(guiPointer) || showTuningLog && trial.Contains(guiPointer)
                || TuningLogButton(trial).Contains(guiPointer) || tuning.Contains(guiPointer)
                || !tuningOpen && KeyGuideButton(tuning).Contains(guiPointer);
        }

        private void Update()
        {
            if (game == null) return;

            if (!game.IsPosePreview)
                ReleaseScrub();
            if (!game.ControlsOpen && game.DesktopTuningPressed)
                SetTuningOpen(!tuningOpen);
            UpdateTuningNavigation();
        }

        public void SetTuningOpen(bool open)
        {
            tuningOpen = open;
            if (open)
            {
                FollowEquippedWeapon();
                return;
            }

            ReleaseScrub();
            EndPadTuning();
            if (game != null)
                game.EndPosePreview();
        }

        public void OpenMovementTuning(bool jump = false)
        {
            SelectTuningPage(TuningPage.Movement);
            SelectMovementPage(jump ? MovementPage.Air : MovementPage.Ground);
            SetTuningOpen(true);
        }

        internal void OpenSwordTuning()
        {
            SelectTuningPage(TuningPage.Sword);
            swordPage = SwordPage.Timing;
            SetTuningOpen(true);
        }

        internal void OpenTravelTuning()
        {
            if (game.SelectedGun == GunKind.None)
            {
                SelectTuningPage(TuningPage.Sword);
                swordPage = SwordPage.Travel;
            }
            else
            {
                SelectTuningPage(TuningPage.Guns);
                gunPage = GunPage.Handling;
            }
            SetTuningOpen(true);
        }

        internal void OpenRollTuning()
        {
            SelectTuningPage(TuningPage.Movement);
            SelectMovementPage(MovementPage.Roll);
            SetTuningOpen(true);
        }

        private void SelectTuningPage(TuningPage next)
        {
            if (next == page) return;
            ReleaseScrub();
            bool keepPreview = next == TuningPage.Arena || (page == TuningPage.Arena &&
                (game.IsRollPreview ? next == TuningPage.Movement && movementPage == MovementPage.Roll
                : next == (game.SelectedGun == GunKind.None ? TuningPage.Sword : TuningPage.Guns)));
            if (!keepPreview) game.EndPosePreview();
            page = next;
            if (next == TuningPage.Sword)
                game.SelectMove(game.SelectedMove);
            else if (next == TuningPage.Guns && game.SelectedGun == GunKind.None)
                game.SelectGun(lastGun);
            FollowEquippedWeapon();
        }

        private void FollowEquippedWeapon()
        {
            GunKind gun = game.SelectedGun;
            if (observedGun == gun) return;
            observedGun = gun;
            ReleaseScrub();
            if (gun != GunKind.None) lastGun = gun;
            if (page == TuningPage.Sword || page == TuningPage.Guns)
                page = gun == GunKind.None ? TuningPage.Sword : TuningPage.Guns;
        }

        private void SelectMovementPage(MovementPage next)
        {
            if (next == movementPage) return;
            if (game.IsRollPreview) game.EndPosePreview();
            movementPage = next;
        }

        private void OnGUI() => DrawHud(new Vector2(Screen.width, Screen.height));

        private void DrawHud(Vector2 viewport)
        {
            if (game == null)
                return;

            if (title == null)
                CreateStyles();

            GetLayout(viewport, out float scale, out Rect controls, out Rect trial, out Rect tuning);
            Matrix4x4 originalMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (game.ControlsOpen)
            {
                DrawKeyGuide(viewport / scale);
                GUI.matrix = originalMatrix;
                return;
            }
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
            if (tuningOpen)
            {
                FollowEquippedWeapon();
                DrawTuningStatus(controls);
            }
            else
                DrawControls(controls);
            if (showTuningLog)
                DrawTrial(trial);
            if (Button(TuningLogButton(trial), showTuningLog ? "收起记录" : "战斗记录"))
                showTuningLog = !showTuningLog;

            if (tuningOpen)
            {
                BeginPadWidgets();
                DrawTuning(tuning);
                EndPadWidgets(tuning);
            }
            else
            {
                if (Button(tuning, $"手感调试  {TuningKey}", true))
                    SetTuningOpen(true);
                if (Button(KeyGuideButton(tuning), $"键位  {GuideKey}"))
                    game.SetControlsOpen(true);
            }

            GUI.matrix = originalMatrix;
        }

        private static Rect KeyGuideButton(Rect tuning) => At(tuning, 0, 42, tuning.width, tuning.height);

        private Rect TuningLogButton(Rect trial) => At(trial, 0, showTuningLog ? -35 : trial.height - 27, 92, 27);

        private void GetLayout(Vector2 viewport, out float scale, out Rect controls, out Rect trial, out Rect tuning)
        {
            scale = Mathf.Min(1.35f, Mathf.Min(viewport.x / 1120f, viewport.y / 760f));
            float width = viewport.x / scale;
            float height = viewport.y / scale;
            const float margin = 18f;
            controls = tuningOpen ? new Rect(margin, margin, 218f, page == TuningPage.Movement ? 168f : 146f)
                : new Rect(margin, margin, 264f, 273f);
            trial = new Rect(margin, height - margin - 132f, 342f, 132f);
            tuning = tuningOpen
                ? new Rect(width - margin - TuningWidth, margin, TuningWidth, 716f)
                : new Rect(width - margin - 122f, margin, 122f, 34f);
        }

        private void DrawControls(Rect rect)
        {
            Panel(rect);
            Text(At(rect, 14, 8, 150, 26), ArenaHeading, heading, game.Level && game.Level.Completed ? Cyan : TextColor);
            Text(At(rect, 161, 10, 89, 22), game.Paused ? "已暂停" : game.PrefersGamepad ? "手柄" : PresetName,
                captionRight, game.Paused ? Amber : Muted);
            DrawStatusGauge(rect, 41, "生命", game.PlayerHealth, PracticeGame.MaxHealth, game.PlayerHealth < 35 ? Red : Cyan);
            DrawStatusGauge(rect, 71, "耐力", game.Stamina, PracticeGame.MaxStamina, game.IsSprinting ? Cyan : Muted);
            DrawGunSelection(At(rect, 14, 103, 78, 27), GunKind.Pistol);
            DrawGunSelection(At(rect, 98, 103, 78, 27), GunKind.MachineGun);
            if (game.SelectedGun != GunKind.None &&
                Button(At(rect, 182, 103, 68, 27), game.PrefersGamepad ? "左 收枪" : "收枪"))
                game.SelectGun(GunKind.None);

            if (game.SelectedGun == GunKind.None)
                DrawWeaponButtons(At(rect, 14, 138, 236, 27), showKeys: true);
            else
            {
                string ammo = game.IsReloading ? "换弹中" : $"弹匣  {game.GunAmmo} / {game.SelectedGunSettings.MagazineSize}";
                Text(At(rect, 14, 137, 236, 22), ammo, label, game.IsReloading ? Amber : Cyan);
                Text(At(rect, 14, 161, 236, 18), GunHint, small, Muted);
            }
            Text(At(rect, 14, 188, 236, 18), MoveHint, small, Muted);
            Text(At(rect, 14, 208, 236, 18), MobilityHint, small, Muted);
            DrawJumpFeedback(At(rect, 14, 232, 236, 27));
        }

        private void DrawTuningStatus(Rect rect)
        {
            Panel(rect);
            Text(At(rect, 14, 8, 190, 26), ArenaHeading, heading, TextColor);
            string state = game.IsPosePreview ? "预览中" : tuningPad != null ? "手柄调参中" : game.Paused ? "已暂停"
                : game.IsRolling ? (game.RollInvulnerable ? "翻滚 · 无敌" : "翻滚 · 可受击")
                : game.IsStunned ? "受击硬直" : game.IsCasting ? "出招中" : game.IsCharging ? "蓄力中" : "实战";
            Text(At(rect, 14, 38, 190, 20), state, label, game.IsPosePreview ? Amber : Cyan);
            DrawStatusGauge(rect, 63, "生命", game.PlayerHealth, PracticeGame.MaxHealth,
                game.PlayerHealth < 35 ? Red : Cyan);
            DrawStatusGauge(rect, 96, "耐力", game.Stamina, PracticeGame.MaxStamina, Muted);
            if (page == TuningPage.Guns)
                Text(At(rect, 14, 123, 190, 17), $"弹匣 {game.GunAmmo} / {game.SelectedGunSettings.MagazineSize}", small, Muted);
            else if (page == TuningPage.Movement)
            {
                Text(At(rect, 14, 123, 190, 17), $"移速 {game.WorldVelocity.magnitude:0.00} m/s · 高度 {Distance(game.JumpHeight)}", small, Muted);
                Vector3 speed = game.LocalVelocity;
                Text(At(rect, 14, 142, 190, 17), $"横移 {speed.x:+0.00;-0.00;0.00} · 前后 {speed.z:+0.00;-0.00;0.00}", small, Muted);
            }
        }

        private void DrawStatusGauge(Rect rect, float y, string name, float value, float max, Color color)
        {
            Text(At(rect, 14, y, 78, 18), name, small, color);
            Text(At(rect, 91, y, rect.width - 105, 18), $"{Mathf.RoundToInt(value)} / {max:0}", captionRight, color);
            Fill(At(rect, 14, y + 19, rect.width - 28, 4), BorderColor);
            Fill(At(rect, 14, y + 19, (rect.width - 28) * Mathf.Clamp01(value / max), 4), color);
        }

        private string ArenaHeading => game.Level ? (game.Level.Completed ? "关卡已完成" : "关卡实战")
            : game.MonstersEnabled ? "史莱姆对练" : "木桩练习";



        private void DrawJumpFeedback(Rect row)
        {
            float charge = 0f;
            string status = "短按跳 · 按住蓄力";
            Color color = Muted;
            if (game.IsPosePreview)
                status = "动作预演中";
            else if (game.IsRolling)
            {
                charge = game.RollElapsed / game.CurrentRoll.Duration;
                status = game.RollInvulnerable ? "闪避中 · 无敌" : "翻滚中 · 可受击";
                color = game.RollInvulnerable ? Cyan : Amber;
            }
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

            Text(At(row, 0, 0, 50, 21), game.IsRolling && !game.IsPosePreview ? RollKey : JumpKey, label, color);
            Text(At(row, 53, 0, row.width - 53, 21), status, captionRight, color);
            Fill(At(row, 0, 24, row.width, 3), BorderColor);
            if (charge > 0f) Fill(At(row, 0, 24, row.width * charge, 3), color);
        }

        private void DrawWeaponButtons(Rect row, bool showKeys = false)
        {
            const float gap = 3f;
            float width = (row.width - gap * (Moves.Length - 1)) / Moves.Length;
            for (int i = 0; i < Moves.Length; i++)
            {
                SwordMove move = Moves[i];
                string name = move == SwordMove.Spin ? "旋风" : SwordMoves.Label(move);
                if (!showKeys) name = $"{SwordKey(move)} {name}";
                var button = At(row, (width + gap) * i, 0, width, row.height);
                bool selected = game.SelectedGun == GunKind.None && game.SelectedMove == move;
                if (Button(button, name, selected, contentStyle: showKeys ? buttonLabel : markerLabel)) game.SelectMove(move);
                if (showKeys)
                    Text(At(button, 0, button.height + 1, button.width, 17), SwordKey(move), markerLabel, selected ? Cyan : Muted);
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
            Text(At(rect, 15, 10, 205, 30), "手感调试", heading, TextColor);
            string close = tuningPad != null ? "收起 R3" : game.PrefersGamepad ? "收起" : "收起 Tab";
            if (Button(At(rect, 253, 10, 74, 29), close))
                SetTuningOpen(false);

            if (Button(At(rect, 15, 48, 76, 31), "剑招", page == TuningPage.Sword))
                SelectTuningPage(TuningPage.Sword);
            if (Button(At(rect, 94, 48, 76, 31), "枪械", page == TuningPage.Guns))
                SelectTuningPage(TuningPage.Guns);
            if (Button(At(rect, 173, 48, 76, 31), "移动", page == TuningPage.Movement))
                SelectTuningPage(TuningPage.Movement);
            if (Button(At(rect, 252, 48, 75, 31), "场地", page == TuningPage.Arena))
                SelectTuningPage(TuningPage.Arena);

            switch (page)
            {
                case TuningPage.Sword: DrawSwordTuning(rect); break;
                case TuningPage.Guns: DrawGunTuning(rect); break;
                case TuningPage.Movement: DrawMovementSettings(rect); break;
                case TuningPage.Arena: DrawArenaTuning(rect); break;
            }
            DrawTuningFooter(rect);
        }

        private void DrawSwordTuning(Rect rect)
        {
            DrawWeaponButtons(At(rect, 15, 88, TuningContent, 27));
            if (Button(At(rect, 15, 123, 76, 26), "节奏", swordPage == SwordPage.Timing))
                swordPage = SwordPage.Timing;
            if (Button(At(rect, 94, 123, 76, 26), "蓄力", swordPage == SwordPage.Charge))
                swordPage = SwordPage.Charge;
            if (Button(At(rect, 173, 123, 76, 26), "位移", swordPage == SwordPage.Travel))
                swordPage = SwordPage.Travel;
            if (Button(At(rect, 252, 123, 75, 26), "伤害与范围", swordPage == SwordPage.Details))
                swordPage = SwordPage.Details;

            Rect content = At(rect, 0, 78, rect.width, rect.height);
            SwordMove move = game.SelectedMove;
            SlashSettings settings = game.Settings;
            if (move == SwordMove.Spin) DrawSpinTimeline(content, settings);
            else DrawTimeline(content, move, settings);
            DrawPreviewGait(content);
            Fill(At(content, 15, 240, TuningContent, 1), BorderColor);

            bool priorChange = GUI.changed;
            GUI.changed = false;
            switch (swordPage)
            {
                case SwordPage.Charge: DrawChargeSettings(content, ref settings); break;
                case SwordPage.Travel: DrawAttackMotion(At(content, 0, -27, rect.width, rect.height), move, ref settings); break;
                case SwordPage.Details: DrawMoveDetails(content, move, ref settings); break;
                default: DrawMoveSettings(content, move, ref settings); break;
            }
            if (GUI.changed) game.Settings = settings;
            GUI.changed |= priorChange;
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
            DrawCancelSettings(rect, ref settings);
        }

        private void DrawMoveDetails(Rect rect, SwordMove move, ref SlashSettings settings)
        {
            if (move == SwordMove.Spin)
            {
                settings.Radius = Slider(HalfRow(rect, 248, false), "圆形半径", settings.Radius, .5f, 4.8f, .05f, Distance(settings.Radius));
                settings.Damage = Mathf.RoundToInt(Slider(HalfRow(rect, 248, true), "基础伤害", settings.Damage,
                    1f, 140f, 1f, $"{settings.Damage} HP"));
                Text(At(rect, 15, 295, TuningContent, 18),
                    $"每圈每目标 {PracticeGame.SpinRevolutionDamage(settings)} HP · 落地 {PracticeGame.SpinSlamDamage(settings)} HP", small, Cyan);
                return;
            }

            bool wave = move == SwordMove.Wave;
            settings.PoseOffset = Slider(HalfRow(rect, 248, false), wave ? "横劈起动" : "刀锋时差", settings.PoseOffset,
                -.15f, .15f, .005f, wave ? Milliseconds(FighterArt.WaveSweepStart(settings.Windup, settings.PoseOffset))
                    : $"{Mathf.RoundToInt(settings.PoseOffset * 1000):+0;-0;0} ms");
            settings.Damage = Mathf.RoundToInt(Slider(HalfRow(rect, 248, true), "伤害", settings.Damage, 1f, 140f, 1f,
                $"{settings.Damage} HP"));

            if (move == SwordMove.Wave)
            {
                settings.WaveRange = Slider(HalfRow(rect, 297, false), "剑气射程", settings.WaveRange, 2f, 12f, .1f, Distance(settings.WaveRange));
                settings.WaveSpeed = Slider(HalfRow(rect, 297, true), "剑气速度", settings.WaveSpeed, 4f, 24f, .5f, $"{settings.WaveSpeed:0.#} m/s");
            }
            else
            {
                string shape = move == SwordMove.Horizontal ? "攻击半径" : "直线长度";
                settings.Radius = Slider(HalfRow(rect, 297, false), shape, settings.Radius, .5f, 4.8f, .05f, Distance(settings.Radius));
                if (move == SwordMove.Horizontal)
                    settings.Angle = Slider(HalfRow(rect, 297, true), "扇形角度", settings.Angle, 20f, 200f, 1f, $"{settings.Angle:0}°");
            }
            Text(At(rect, 15, 345, TuningContent, 17), wave ? "刀尖过中线时发出剑气。" : "时差为正时，刀锋动作比判定晚。", small, Muted);
        }

        private void DrawCancelSettings(Rect rect, ref SlashSettings settings)
        {
            Text(At(rect, 15, 299, 211, 25), "移动取消窗口", label, TextColor);
            if (Button(At(rect, 253, 298, 74, 26), settings.AllowMoveCancel ? "已开启" : "已关闭", settings.AllowMoveCancel))
            {
                settings.AllowMoveCancel = !settings.AllowMoveCancel;
                GUI.changed = true;
            }

            if (!settings.AllowMoveCancel)
            {
                Text(At(rect, 15, 334, TuningContent, 17), "开启后，可在部分后摇内用移动收招。", small, Muted);
                return;
            }
            float shownOpen = Mathf.Min(settings.CancelDelay, settings.Recovery);
            float shownClose = settings.CancelWindowEnd;
            float open = Slider(HalfRow(rect, 333, false), "打开时刻", shownOpen, 0f, settings.Recovery, .005f,
                Milliseconds(shownOpen));
            float close = Slider(HalfRow(rect, 333, true), "关闭时刻", shownClose, 0f, settings.Recovery, .005f,
                Milliseconds(shownClose));
            if (!Mathf.Approximately(open, shownOpen))
                settings.CancelDelay = open;
            if (!Mathf.Approximately(close, shownClose))
                settings.CancelEnd = close;
            bool empty = settings.CancelWindowEnd <= settings.CancelDelay;
            Text(At(rect, 15, 377, TuningContent, 17), empty ? "关闭时刻需要晚于打开时刻。" : "从判定或发射开始计时。", small, empty ? Amber : Muted);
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
            Text(At(rect, 15, 328, TuningContent, 18), "旋转中可移动，耐力耗尽后自动腾空下砸。", small, Muted);
        }

        private void DrawChargeSettings(Rect rect, ref SlashSettings settings)
        {
            settings.ChargeSeconds = Slider(FullRow(rect, 250), "蓄满所需时间", settings.ChargeSeconds, .2f, 3f, .05f,
                Milliseconds(settings.ChargeSeconds));
            settings.FullChargeMultiplier = Slider(FullRow(rect, 296), "满蓄力伤害倍率", settings.FullChargeMultiplier, 1f, 4f, .05f,
                $"{settings.FullChargeMultiplier:0.00}×");
            if (game.SelectedMove == SwordMove.Spin)
            {
                Text(At(rect, 15, 344, TuningContent, 18), "轻点旋风斩键会自动蓄满并旋转。", small, Muted);
                Text(At(rect, 15, 368, TuningContent, 18), "也可按住蓄满后松开，提前松开会取消。", small, Muted);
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
                Text(At(rect, 15, 382, TuningContent, 18), "按住招式键蓄力，松开出招，范围随蓄力增大。", small, Muted);
                Text(At(rect, 15, 404, TuningContent, 18), "拖动蓄力值预演，试招使用该比例。", small, Muted);
            }
            if (game.SelectedMove == SwordMove.Wave)
                Text(At(rect, 15, 426, TuningContent, 18), "剑气蓄满后可继续按住招式键疾跑或跳跃。", small, Muted);
        }

        private void DrawMovementSettings(Rect rect)
        {
            if (Button(At(rect, 15, 90, 76, 29), "走跑", movementPage == MovementPage.Ground))
                SelectMovementPage(MovementPage.Ground);
            if (Button(At(rect, 94, 90, 76, 29), "跳跃", movementPage == MovementPage.Air))
                SelectMovementPage(MovementPage.Air);
            if (Button(At(rect, 173, 90, 76, 29), "翻滚", movementPage == MovementPage.Roll))
                SelectMovementPage(MovementPage.Roll);
            if (Button(At(rect, 252, 90, 75, 29), "瞬移", movementPage == MovementPage.Dash))
                SelectMovementPage(MovementPage.Dash);

            if (movementPage == MovementPage.Dash)
            {
                DrawDashSettings(rect);
                return;
            }
            if (movementPage == MovementPage.Roll)
            {
                DrawRollTimeline(At(rect, 0, 51, rect.width, rect.height));
                Fill(At(rect, 15, 297, TuningContent, 1), BorderColor);
            }
            else
                Text(At(rect, 15, 139, TuningContent, 27),
                    movementPage == MovementPage.Ground ? "走跑参数" : "跳跃参数", heading, TextColor);

            bool priorChange = GUI.changed;
            GUI.changed = false;
            MovementSettings motion = game.MotionSettings;
            Rect content = At(rect, 0, -94, rect.width, rect.height);
            if (movementPage == MovementPage.Ground)
                DrawGroundMotion(content, ref motion);
            else if (movementPage == MovementPage.Roll)
                DrawRollMotion(At(rect, 0, 39, rect.width, rect.height), ref motion);
            else DrawAirMotion(content, ref motion);

            if (GUI.changed) ApplyMotionSettings(motion);
            GUI.changed |= priorChange;
        }

        private void ApplyMotionSettings(MovementSettings motion)
        {
            game.MotionSettings = motion;
            if (game.IsPosePreview && !game.IsRollPreview)
                game.BeginPosePreview(game.PreviewTime);
        }

        private void DrawRollMotion(Rect rect, ref MovementSettings motion)
        {
            RollSettings roll = motion.Roll;
            roll.Distance = Slider(HalfRow(rect, 278, false), "翻滚距离", roll.Distance, .25f, 5f, .05f, Distance(roll.Distance));
            roll.Duration = Slider(HalfRow(rect, 278, true), "总时长", roll.Duration, .24f, 1f, .01f, Milliseconds(roll.Duration));
            roll.InvulnerableUntil = Mathf.Min(roll.InvulnerableUntil, roll.Duration);
            roll.InvulnerableFrom = Mathf.Min(roll.InvulnerableFrom, roll.InvulnerableUntil);
            roll.InvulnerableFrom = Slider(HalfRow(rect, 314, false), "无敌起点", roll.InvulnerableFrom, 0f, roll.Duration, .005f,
                Milliseconds(roll.InvulnerableFrom));
            roll.InvulnerableUntil = Slider(HalfRow(rect, 314, true), "无敌终点", roll.InvulnerableUntil, 0f, roll.Duration, .005f,
                Milliseconds(roll.InvulnerableUntil));
            roll.InvulnerableFrom = Mathf.Min(roll.InvulnerableFrom, roll.InvulnerableUntil);
            roll.StaminaCost = Slider(HalfRow(rect, 350, false), "耐力消耗", roll.StaminaCost, 0f, 50f, 1f, $"{roll.StaminaCost:0}");
            motion.Roll = roll;

            float window = roll.InvulnerableUntil - roll.InvulnerableFrom;
            Text(At(rect, 176, 351, 151, 19), window > 0f ? $"无敌 {Milliseconds(window)}" : "无敌已关闭", markerLabel, Cyan);
            string direction = game.PrefersGamepad ? "左摇杆可改向" : "按移动键可改向";
            Text(At(rect, 15, 399, TuningContent, 19), $"试滚沿当前朝向，{direction}。已躲过 {game.RollAvoidedHits} 次。", small, Muted);
        }

        private void DrawRollTimeline(Rect rect)
        {
            RollSettings authored = game.MotionSettings.Roll;
            Rect scrub = At(rect, 15, 104, TuningContent, 28);
            ScrubTimeline(scrub, authored.Duration, roll: true);
            bool preview = game.IsRollPreview;
            bool live = !preview && game.IsRolling;
            RollSettings roll = live ? game.CurrentRoll : authored;
            float time = preview ? game.PreviewTime : game.RollElapsed;
            float stand = PracticeGame.RollStandTime(roll);
            bool protectedNow = (preview || live) && roll.ProtectsAt(time);

            Text(At(rect, 15, 78, 132, 22), "翻滚时间轴", label, TextColor);
            string status = preview ? $"预览 {Milliseconds(time)}" : live ? $"实战 {Milliseconds(time)}" : "拖动时间轴查看姿势";
            Text(At(rect, 150, 78, 177, 22), status, captionRight, preview ? Cyan : Muted);
            Rect track = At(rect, 15, 111, TuningContent, 9);
            Fill(track, BorderColor);
            float standX = TimeToX(track, stand, roll.Duration);
            Fill(new Rect(standX, track.y, track.xMax - standX, track.height), new Color32(121, 87, 56, 255));
            if (roll.HasInvulnerability)
            {
                float openX = TimeToX(track, roll.InvulnerableFrom, roll.Duration);
                float closeX = TimeToX(track, roll.InvulnerableUntil, roll.Duration);
                Fill(new Rect(openX, track.y, closeX - openX, track.height), Cyan);
                Fill(new Rect(openX, track.y - 4, 2, track.height + 7), Cyan);
                Fill(new Rect(closeX - 1, track.y - 4, 2, track.height + 7), Cyan);
            }
            Fill(new Rect(standX - 1, track.y - 4, 2, track.height + 7), Amber);
            Fill(new Rect(track.xMax - 2, track.y - 4, 2, track.height + 7), CancelColor);
            if (preview || live)
            {
                float cursor = Mathf.Min(track.xMax - 1f, TimeToX(track, time, roll.Duration));
                Fill(new Rect(cursor - 1, scrub.y, 2, scrub.height), TextColor);
            }

            JumpTo(rect, 0, 135, "起手", 0f, Muted, roll: true);
            JumpTo(rect, 1, 135, "无敌开", authored.InvulnerableFrom, Cyan, authored.HasInvulnerability, true);
            JumpTo(rect, 2, 135, "无敌关", authored.InvulnerableUntil, Cyan, authored.HasInvulnerability, true);
            JumpTo(rect, 0, 162, "起身", PracticeGame.RollStandTime(authored), Amber, roll: true);
            JumpTo(rect, 1, 162, "可接招", authored.Duration, CancelColor, roll: true);
            int chainFrame = Mathf.CeilToInt(roll.Duration / PracticeGame.StepSeconds - .0001f);
            Text(At(rect, 15, 188, TuningContent, 18), $"60 Hz · 第 {chainFrame} 帧可接招（起手为第 0 帧）", small, Muted);

            string phase = preview || live
                ? time >= roll.Duration ? "已起身 · 可接招"
                : protectedNow ? "无敌中"
                : time >= stand ? "起身中 · 可受击" : "翻滚中 · 可受击"
                : "青色区间免伤";
            Text(At(rect, 15, 214, 134, 20), phase, small, protectedNow ? Cyan : Muted);
            if (Button(At(rect, 159, 211, 81, 24), "上一帧", false, preview && time > 0f))
                game.StepRollPreview(-1);
            if (Button(At(rect, 246, 211, 81, 24), game.PrefersGamepad ? "下一帧" : "下一帧  .",
                false, !preview || time < authored.Duration))
                game.StepRollPreview(1);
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

        private void DrawDashSettings(Rect rect)
        {
            Text(At(rect, 15, 139, TuningContent, 27), "瞬移距离", heading, TextColor);
            float dash = Slider(FullRow(rect, 179), "距离上限", game.DashRange, 1f, 6f, .05f, Distance(game.DashRange));
            if (!Mathf.Approximately(dash, game.DashRange))
                game.DashRange = dash;
            Text(At(rect, 15, 225, TuningContent, 19), $"{DashKey} 瞬移 · 消耗 {PracticeGame.DashCost:0} 耐力", label, Muted);
            Text(At(rect, 15, 251, TuningContent, 19),
                $"本次 {Distance(game.LastDashDistance)} · 最远 {Distance(game.BestDashDistance)}", label, Cyan);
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

        private void ScrubTimeline(Rect bounds, float duration, bool roll = false)
        {
            if (!tuningOpen)
                return;

            int adjustment = ConsumePadAdjustment(bounds);
            if (adjustment != 0)
                SeekTimeline(Mathf.Clamp((game.IsPosePreview ? game.PreviewTime : 0f) +
                    adjustment * PracticeGame.StepSeconds, 0f, duration), roll);
            int id = GUIUtility.GetControlID(ScrubControlHint, FocusType.Passive, bounds);
            Event input = Event.current;
            switch (input.GetTypeForControl(id))
            {
                case EventType.MouseDown when input.button == 0 && bounds.Contains(input.mousePosition):
                    capturedScrubId = id;
                    GUIUtility.hotControl = id;
                    SeekTimeline(Mathf.InverseLerp(bounds.xMin, bounds.xMax, input.mousePosition.x) * duration, roll);
                    input.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    SeekTimeline(Mathf.InverseLerp(bounds.xMin, bounds.xMax, input.mousePosition.x) * duration, roll);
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

        private void SeekTimeline(float time, bool roll)
        {
            if (roll) game.BeginRollPreview(time);
            else game.BeginPosePreview(time);
        }

        private void JumpTo(Rect rect, int column, float y, string name, float time, Color accent, bool enabled = true, bool roll = false)
        {
            Rect button = At(rect, 15 + 105f * column, y, 102f, 23f);
            string content = enabled ? $"{name} {Milliseconds(time)}" : name + " —";
            bool selected = enabled && game.IsPosePreview && game.IsRollPreview == roll && Mathf.Abs(game.PreviewTime - time) < .0005f;
            if (Button(button, content, selected, enabled, markerLabel))
                SeekTimeline(time, roll);
            if (enabled)
                Fill(new Rect(button.x + 1f, button.y + 5f, 2f, button.height - 10f), accent);
        }

        private static float TimeToX(Rect bounds, float time, float duration)
            => bounds.x + bounds.width * Mathf.Clamp01(time / duration);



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
                return NudgeSlider(row, value, min, max, increment);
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
            if (Mathf.Approximately(next, thumb)) return NudgeSlider(row, value, -limit, limit, increment);

            float metres = Mathf.Sign(next) * next * next * limit;
            return Mathf.Clamp(Mathf.Round(metres / increment) * increment, -limit, limit);
        }

        private bool Button(Rect bounds, string content, bool selected = false, bool enabled = true, GUIStyle contentStyle = null)
        {
            bool padPress = enabled && RegisterPadWidget(bounds, WidgetKind.Button) && activatePadButton;
            if (padPress)
            {
                activatePadButton = false;
                GUI.changed = true;
            }
            bool hover = enabled && bounds.Contains(Event.current.mousePosition);
            Fill(bounds, selected && enabled ? Cyan : BorderColor);
            Fill(new Rect(bounds.x + 1, bounds.y + 1, bounds.width - 2, bounds.height - 2),
                !enabled ? PanelColor : hover ? HoverColor : InsetColor);
            Text(bounds, content, contentStyle ?? buttonLabel, !enabled ? Muted : selected ? Cyan : TextColor);

            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool pressed = GUI.Button(bounds, GUIContent.none, GUIStyle.none);
            GUI.enabled = wasEnabled;
            return pressed || padPress;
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
            EndPadTuning();
            if (game != null)
                game.EndPosePreview();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                ReleaseScrub();
                EndPadTuning();
            }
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
