using UnityEngine;
using WorkbenchInput = BladeLab.WorkbenchInputAction;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private static readonly float[] GuideColumns = { 24f, 207f, 379f, 597f };
        private static readonly float[] GuideWidths = { 179f, 165f, 211f, 247f };
        private static readonly string[,] GuideRows =
        {
            { "移动 / 朝向", "WASD / 鼠标", "WASD / 鼠标", "左摇杆 / 右摇杆" },
            { "横斩", "Q", "左键", "X / □" },
            { "竖劈", "E", "右键", "Y / △" },
            { "快刺", "F", "中键", "RB / R1" },
            { "剑气", "C", "Q", "RT / R2" },
            { "旋风斩", "V", "E", "LT / L2" },
            { "手枪 / 机枪", "Z / X", "Z / X", "方向键右 / 上" },
            { "开火 / 瞄准 / 换弹", "左键 / 右键 / R", "左键 / 右键 / R", "RT / LT / 方向键下" },
            { "跳 / 跑 / 蓄力", "空格 / Shift", "空格 / Shift", "A / × · 按下左摇杆跑" },
            { "翻滚 / 瞬移", "Ctrl / G", "Ctrl / G，或鼠标侧键", "B / ○ · LB / L1" },
            { "暂停 / 键位", "P / F1", "P / F1", "菜单键 / 视图键" }
        };

        private string PresetName => game.MouseSwordControls ? "鼠标流" : "键盘流";
        private string JumpKey => Hint(WorkbenchInput.Jump, game.PrefersGamepad ? ConfirmKey : "空格");
        private string RollKey => Hint(WorkbenchInput.Roll, game.PrefersGamepad ? BackKey : "Ctrl");
        private string DashKey => Hint(WorkbenchInput.Dash, game.PrefersGamepad ? (game.UsesPlayStationPad ? "L1" : "LB") : "G");
        private string ConfirmKey => game.UsesPlayStationPad ? "叉" : "A";
        private string BackKey => game.UsesPlayStationPad ? "圆" : "B";
        private string FireKey => Hint(WorkbenchInput.Fire, game.PrefersGamepad ? (game.UsesPlayStationPad ? "R2" : "RT") : "左键");
        private string AimKey => Hint(WorkbenchInput.Aim, game.PrefersGamepad ? (game.UsesPlayStationPad ? "L2" : "LT") : "右键");
        private string ReloadKey => Hint(WorkbenchInput.Reload, game.PrefersGamepad ? "十字键下" : "R");
        private string PauseKey => Hint(WorkbenchInput.Pause, game.PrefersGamepad ? (game.UsesPlayStationPad ? "Options" : "菜单键") : "P");
        private string GuideKey => Hint(WorkbenchInput.Guide, game.PrefersGamepad ? (game.UsesPlayStationPad ? "Create / Share" : "视图键") : "F1");
        private string MoveHint => game.PrefersGamepad
            ? $"{Hint(WorkbenchInput.MoveStick, "左摇杆")} 移动 · {Hint(WorkbenchInput.AimStick, "右摇杆")} 瞄准"
            : $"{MovementKeys(game.MouseSwordControls ? WorkbenchInputProfile.Mouse : WorkbenchInputProfile.Keyboard)} 移动 · {Hint(WorkbenchInput.Sprint, "Shift")} 跑";
        private string MobilityHint => !game.PrefersGamepad && game.MouseSwordControls
            ? "Ctrl/后侧 翻滚 · G/前侧 瞬移" : $"{RollKey} 翻滚 · {DashKey} 瞬移";
        private string GunHint => $"{FireKey} 开火 · {AimKey} 瞄准 · {ReloadKey} 换弹";
        private static readonly string[] PlayStationSwordKeys = { "方块", "三角", "R1", "R2", "L2" };
        private static readonly string[] XboxSwordKeys = { "X", "Y", "RB", "RT", "LT" };
        private string SwordKey(SwordMove move) => Hint((WorkbenchInput)((int)WorkbenchInput.Horizontal + (int)move), game.PrefersGamepad
            ? (game.UsesPlayStationPad ? PlayStationSwordKeys : XboxSwordKeys)[(int)move]
            : GuideRows[1 + (int)move, game.MouseSwordControls ? 2 : 1]);

        private string Hint(WorkbenchInput action, string fallback) => game.InputHint(action, fallback, game.PrefersGamepad);

        private string MovementKeys(WorkbenchInputProfile profile)
        {
            string forward = game.InputHint(WorkbenchInput.MoveForward, "W", profile);
            string left = game.InputHint(WorkbenchInput.MoveLeft, "A", profile);
            string back = game.InputHint(WorkbenchInput.MoveBackward, "S", profile);
            string right = game.InputHint(WorkbenchInput.MoveRight, "D", profile);
            return forward == "W" && left == "A" && back == "S" && right == "D" ? "WASD" : $"{forward}/{left}/{back}/{right}";
        }

        private string GuideCell(int row, int column)
        {
            if (column == 0) return GuideRows[row, column];
            var profile = (WorkbenchInputProfile)(column - 1);
            bool pad = profile == WorkbenchInputProfile.Gamepad;
            string Key(WorkbenchInput action, string fallback) => game.InputHint(action, fallback, profile);
            if (row >= 1 && row <= 5)
                return Key((WorkbenchInput)((int)WorkbenchInput.Horizontal + row - 1), GuideRows[row, column]);
            return row switch
            {
                0 => pad ? $"{Key(WorkbenchInput.MoveStick, "左摇杆")} / {Key(WorkbenchInput.AimStick, "右摇杆")}" : MovementKeys(profile) + " / 鼠标",
                6 => $"{Key(WorkbenchInput.Pistol, pad ? "方向键右" : "Z")} / {Key(WorkbenchInput.MachineGun, pad ? "方向键上" : "X")}",
                7 => $"{Key(WorkbenchInput.Fire, pad ? "RT / R2" : "左键")} / {Key(WorkbenchInput.Aim, pad ? "LT / L2" : "右键")} / {Key(WorkbenchInput.Reload, pad ? "方向键下" : "R")}",
                8 => $"{Key(WorkbenchInput.Jump, pad ? "A / ×" : "空格")} · {Key(WorkbenchInput.Sprint, pad ? "L3" : "Shift")} · {Key(WorkbenchInput.ChargeJump, pad ? "选择+跳" : "T")}",
                9 => $"{Key(WorkbenchInput.Roll, pad ? "B / ○" : "Ctrl")} · {Key(WorkbenchInput.Dash, pad ? "LB / L1" : "G")}",
                10 => $"{Key(WorkbenchInput.Pause, pad ? "菜单键" : "P")} / {Key(WorkbenchInput.Guide, pad ? "视图键" : "F1")}",
                _ => GuideRows[row, column]
            };
        }

        private void DrawKeyGuide(Vector2 viewport)
        {
            Fill(new Rect(Vector2.zero, viewport), new Color(0.02f, .05f, .07f, .77f));
            var bounds = new Rect((viewport.x - 868f) * .5f, (viewport.y - 556f) * .5f, 868f, 556f);
            Panel(bounds);
            Text(At(bounds, 24, 16, 210, 38), "操作键位", title, TextColor);
            Text(At(bounds, 24, 56, 780, 20),
                $"键鼠预设  {PresetName}   ·   {game.InputHint(WorkbenchInput.Preset, "F2", false)} 即时切换   ·   " + (game.PrefersGamepad ? "当前使用手柄"
                    : game.HasGamepad ? "已连接手柄" : "接入手柄即可游玩"), label, Muted);
            if (Button(At(bounds, 261, 22, 184, 28), game.Exploring ? "切到俯视战斗  Y" : "切到第三人称  Y", false, !game.ReplayingControls))
                game.SetExploration(!game.Exploring);
            if (!game.Level && Button(At(bounds, 454, 22, 133, 28), game.MonstersEnabled ? "换木桩  M / Y" : "换史莱姆  M / Y"))
                game.SetMonstersEnabled(!game.MonstersEnabled);
            if (Button(At(bounds, 596, 22, 123, 28), "重置  F8 / X"))
                game.ResetPracticeFromInput();
            if (Button(At(bounds, 728, 22, 116, 28), "返回  Esc / B"))
                game.SetControlsOpen(false);

            float[] x = GuideColumns;
            float[] width = GuideWidths;
            Text(At(bounds, x[0] + 10, 96, width[0], 27), "动作", label, Muted);
            if (Button(At(bounds, x[1], 91, width[1], 34), "键盘流", !game.MouseSwordControls))
                game.SetMouseSwordControls(false);
            if (Button(At(bounds, x[2], 91, width[2], 34), "鼠标流", game.MouseSwordControls))
                game.SetMouseSwordControls(true);
            Text(At(bounds, x[3] + 10, 96, width[3] - 16, 27), "手柄 · Xbox / PlayStation", label, Cyan);

            for (int row = 0; row < GuideRows.GetLength(0); row++)
            {
                float y = 135f + row * 32f;
                if (row % 2 == 0)
                    Fill(At(bounds, 24, y, 820, 32), InsetColor);
                for (int column = 0; column < GuideRows.GetLength(1); column++)
                    Text(At(bounds, x[column] + 10, y + 3, width[column] - 14, 26), GuideCell(row, column),
                        label, column == 0 ? Muted : TextColor);
            }
            Fill(At(bounds, 24, 498, 820, 1), BorderColor);
            Text(At(bounds, 32, 505, 807, 21), game.Level ?
                $"蹲下 / 起身  {Hint(WorkbenchInput.Crouch,"B")}    趴下 / 起身  {Hint(WorkbenchInput.Prone,"N")}    右摇杆按键循环    长按姿态键打开生活动作    F8 重试" : "剑招轻点即出，按住蓄力、松开释放。旋风斩轻点会自动蓄满。", label, TextColor);
            Text(At(bounds, 32, 528, 807, 21), $"键鼠再按一次当前枪的绑定收枪。手柄用 {game.InputHint(WorkbenchInput.Holster, "方向键左", true)} 收枪。", label, Muted);
        }
    }
}
