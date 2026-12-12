using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeHud : MonoBehaviour
    {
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

        private PracticeGame game;
        private PracticeScene arena;
        private Func<Vector2, bool> pointerQuery;
        private bool showLog;
        private Font font;
        private GUIStyle title;
        private GUIStyle heading;
        private GUIStyle label;
        private GUIStyle small;
        private GUIStyle captionRight;
        private GUIStyle buttonLabel;
        private GUIStyle markerLabel;

        public void Initialize(PracticeGame practiceGame)
        {
            game = practiceGame;
            arena = practiceGame.GetComponent<PracticeScene>();
            pointerQuery = ContainsPointer;
            game.PointerOverHud = pointerQuery;
        }

        public bool ContainsPointer(Vector2 screenPosition)
        {
            if (!isActiveAndEnabled)
                return false;
            if (game.ControlsOpen)
                return true;

            GetLayout(new Vector2(Screen.width, Screen.height), out float scale, out Rect controls, out Rect trial, out Rect guide);
            Vector2 guiPointer = new Vector2(screenPosition.x, Screen.height - screenPosition.y) / scale;
            var size = new Vector2(Screen.width, Screen.height)/scale;
            if (game.Course != null && (Navigation(size).Contains(guiPointer) || Coordination(size).Contains(guiPointer) || RestNavigation(size).Contains(guiPointer) || Reading(size).Contains(guiPointer))) return true;
            if (CanChangeLevel && LevelButton(guide).Contains(guiPointer)) return true;
            return controls.Contains(guiPointer) || showLog && trial.Contains(guiPointer)
                || LogButton(trial).Contains(guiPointer) || guide.Contains(guiPointer);
        }

        private void OnGUI() => DrawHud(new Vector2(Screen.width, Screen.height));

        private void DrawHud(Vector2 viewport)
        {
            if (game == null)
                return;

            if (title == null)
                CreateStyles();

            GetLayout(viewport, out float scale, out Rect controls, out Rect trial, out Rect guide);
            Matrix4x4 originalMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (game.ControlsOpen)
            {
                if (levelMenu) DrawLevelMenu(viewport/scale);
                else DrawKeyGuide(viewport / scale);
                GUI.matrix = originalMatrix;
                return;
            }
            levelMenu=false;
            if (game.MonstersEnabled)
            {
                for (int i = 0; i < game.Encounter.Count; i++)
                {
                    var slime = game.Encounter[i];
                    if (arena && arena.Visibility?.Concealed(slime) == true) continue;
                    if (slime.IsRangeTarget)
                    {
                        if (slime.Alive && game.CurrentZone == 5) DrawRangeHealth(scale,slime);
                        continue;
                    }
                    if (slime.Alive)
                        DrawHealth(scale, slime.HealthAnchor, slime.DisplayName, slime.Health, slime.MaxHealth,
                            slime.Kind == SlimeKind.Hopper ? Amber : new Color32(174, 179, 255, 255));
                }
            }
            else DrawHealth(scale, game.DummyHealthAnchor, "", game.Health, PracticeGame.MaxHealth, Cyan);
            DrawControls(controls);
            if (game.RestWheelOpen)
            {
                var size=viewport/scale;
                var center=size*.5f;
                Fill(new Rect(Vector2.zero,size),new Color(.02f,.04f,.06f,.56f));
                for (int i=0;i<game.RestCount;i++)
                {
                    float a=i*Mathf.PI*2/game.RestCount;
                    var p=center+new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*183;
                    var tile=new Rect(p.x-62,p.y-23,124,46);
                    bool selected=i==game.RestChoice;
                    Fill(tile,selected?Cyan:PanelColor);
                    Text(tile,game.RestLabel(i),buttonLabel,selected?PanelColor:TextColor);
                }
                Text(new Rect(center.x-105,center.y-25,210,50),game.RestChoice>=0?"松开确认":"居中取消",buttonLabel,TextColor);
                GUI.matrix=originalMatrix;
                return;
            }
            var hint=game.PostureHint ?? (game.PosturePhase!=PostureTransition.Free ? Postures.Names[(int)game.Posture]+" · 长按姿态键切换":null);
            if (hint!=null)
            {
                var rect=new Rect(viewport.x/scale*.5f-140,viewport.y/scale-118,280,32);
                Panel(rect); Text(rect,hint,buttonLabel,Cyan);
            }
            DrawCourseHud(viewport/scale,guide);
            if (showLog) DrawTrial(trial);
            if (Button(LogButton(trial), showLog ? "收起记录" : "战斗记录"))
                showLog = !showLog;
            if (Button(guide, $"键位  {GuideKey}")) game.SetControlsOpen(true);

            GUI.matrix = originalMatrix;
        }

        private Rect LogButton(Rect trial) => At(trial, 0, showLog ? -35 : trial.height - 27, 92, 27);

        private void GetLayout(Vector2 viewport, out float scale, out Rect controls, out Rect trial, out Rect guide)
        {
            scale = Mathf.Min(1.35f, Mathf.Min(viewport.x / 1120f, viewport.y / 760f));
            float width = viewport.x / scale;
            float height = viewport.y / scale;
            const float margin = 18f;
            controls = new Rect(margin, margin, 264f, game.MagicActive && game.SpellCast.Staff!=null ? 379f : 273f);
            trial = new Rect(margin, height - margin - 132f, 342f, 132f);
            guide = new Rect(width - margin - 122f, margin, 122f, 34f);
        }

        private void DrawControls(Rect rect)
        {
            Panel(rect);
            Text(At(rect, 14, 8, 150, 26), ArenaHeading, heading, game.Level && game.Level.Completed ? Cyan : TextColor);
            Text(At(rect, 161, 10, 89, 22), game.Paused ? "已暂停" : game.PrefersGamepad ? "手柄" : PresetName,
                captionRight, game.Paused ? Amber : Muted);
            DrawStatusGauge(rect, 41, "生命", game.PlayerHealth, PracticeGame.MaxHealth, game.PlayerHealth < 35 ? Red : Cyan);
            DrawStatusGauge(rect, 71, "耐力", game.Stamina, PracticeGame.MaxStamina, game.IsSprinting ? Cyan : Muted);
            if(game.MagicActive)
            {
                var c=game.SpellCast;
                DrawStatusGauge(rect,101,"法力",c.Mana,c.Resources.MaxMana,new Color32(113,165,255,255));
                Text(At(rect,14,135,235,25),c.Stats.Spell.Label+"  ·  "+c.Stage,heading,Amber);
                Text(At(rect,14,165,235,24),$"{(c.Stats.Recipe.Multiple?"数量":"等级")}  {c.Count}/{c.Stats.Limit}    引导 {c.Held:0.00} 秒",captionRight,TextColor);
                Text(At(rect,14,193,235,24),$"每档 {c.Stats.Cost:0.#} 法力   护盾 {game.SpellShield:0}",captionRight,Cyan);
                Text(At(rect,14,221,235,24),c.Staff?.Broken==true && !c.Busy?"法杖损坏 · 修复或换杖":c.Aiming && c.Full?"停止凝聚 · 松开释放":"按住左键画圈 · 松开释放",captionRight,Amber);
                Text(At(rect,14,249,235,24),"鼠标瞄准 · 右键取消 · Ctrl 翻滚",captionRight,TextColor);
                if(c.Staff is StaffRuntimeState staff)
                {
                    Text(At(rect,14,274,235,24),staff.Staff.Label+(c.Infusing?" · 注能中":"  J 注能  K 换杖  L 修复"),captionRight,Amber);
                    DrawStatusGauge(rect,304,"储能",staff.Stored,staff.MaxEnergy,Cyan);
                    DrawStatusGauge(rect,334,"耐久",staff.Remaining,staff.MaxDurability,staff.Condition<.3f?Red:Amber);
                }
                Text(At(rect,14,277,235,24),"M 切换敌人 · F8 重试",captionRight,Muted);
                return;
            }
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

        private void DrawStatusGauge(Rect rect, float y, string name, float value, float max, Color color)
        {
            Text(At(rect, 14, y, 78, 18), name, small, color);
            Text(At(rect, 91, y, rect.width - 105, 18), $"{Mathf.RoundToInt(value)} / {max:0}", captionRight, color);
            Fill(At(rect, 14, y + 19, rect.width - 28, 4), BorderColor);
            Fill(At(rect, 14, y + 19, (rect.width - 28) * Mathf.Clamp01(value / Mathf.Max(.001f,max)), 4), color);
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
                    ? $"蓄力 {Mathf.FloorToInt(100f * charge)}% · 松开起跳" : "蓄力中 · 松开起跳";
                color = Amber;
            }
            else if (game.IsAirborne)
            {
                bool canJump = game.CanDoubleJump;
                status = canJump ? $"再按二段 · {Distance(game.JumpHeight)}" : $"离地 {Distance(game.JumpHeight)}";
                color = canJump ? Cyan : Muted;
            }

            Text(At(row, 0, 0, 50, 21), game.IsRolling && !game.IsPosePreview ? RollKey : game.JumpHoldActive ? Hint(WorkbenchInputAction.ChargeJump, game.PrefersGamepad ? "组合" : "T") : JumpKey, label, color);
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

        private void DrawGunSelection(Rect bounds, GunKind gun)
        {
            string key = gun == GunKind.Pistol ? (game.PrefersGamepad ? "→" : "Z")
                : (game.PrefersGamepad ? "↑" : "X");
            string name = key + " " + GunKinds.Label(gun);
            if (Button(bounds, name, game.SelectedGun == gun))
                game.SelectGun(gun);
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

        private void CreateStyles()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Microsoft JhengHei", "DengXian", "SimSun" }, 16);
            title = Style(24, FontStyle.Bold);
            heading = Style(20, FontStyle.Bold);
            label = Style(15);
            small = Style(13);
            captionRight = Style(13, FontStyle.Normal, TextAnchor.MiddleRight);
            buttonLabel = Style(13, FontStyle.Bold, TextAnchor.MiddleCenter);
            markerLabel = Style(12, FontStyle.Normal, TextAnchor.MiddleCenter);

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


        private static string Distance(float metres) => $"{metres:0.00} m";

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

        private void OnDestroy()
        {
            if (game != null && game.PointerOverHud == pointerQuery)
                game.PointerOverHud = null;

            Destroy(font);
        }
    }
}
