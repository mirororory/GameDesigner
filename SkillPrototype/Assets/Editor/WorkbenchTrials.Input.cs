using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using WorkbenchInput = BladeLab.WorkbenchInputAction;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        private static readonly string[] InputProfiles = { "键盘流", "鼠标流", "手柄" };
        private static readonly string[] MouseControls = { "leftButton", "rightButton", "middleButton", "backButton", "forwardButton" };
        private static readonly string[] PadControls = { "buttonSouth", "buttonEast", "buttonWest", "buttonNorth", "leftShoulder", "rightShoulder",
            "leftTrigger", "rightTrigger", "leftStickPress", "rightStickPress", "start", "select", "dpad/up", "dpad/down", "dpad/left", "dpad/right" };

        private readonly struct InputRow
        {
            public readonly WorkbenchInput Action;
            public readonly string Label, Keyboard, Mouse, Gamepad, Timeline;

            public InputRow(WorkbenchInput action, string label, string keyboard, string gamepad, string mouse = null, string timeline = null)
            {
                Action = action;
                Label = label;
                Keyboard = keyboard;
                Mouse = mouse ?? keyboard;
                Gamepad = gamepad;
                Timeline = timeline;
            }

            public string Default(WorkbenchInputProfile profile)
                => profile == WorkbenchInputProfile.Gamepad ? Gamepad : profile == WorkbenchInputProfile.Mouse ? Mouse : Keyboard;
        }

        private static readonly InputRow[] InputRows =
        {
            new InputRow(WorkbenchInput.MoveForward, "前进", "w", null),
            new InputRow(WorkbenchInput.MoveBackward, "后退", "s", null),
            new InputRow(WorkbenchInput.MoveLeft, "左移", "a", null),
            new InputRow(WorkbenchInput.MoveRight, "右移", "d", null),
            new InputRow(WorkbenchInput.MoveStick, "移动", null, "leftStick", timeline: "Walk"),
            new InputRow(WorkbenchInput.AimStick, "朝向", null, "rightStick"),
            new InputRow(WorkbenchInput.Horizontal, "横斩", "q", "buttonWest", "<Mouse>/leftButton", "Horizontal"),
            new InputRow(WorkbenchInput.Vertical, "竖劈", "e", "buttonNorth", "<Mouse>/rightButton", "Vertical"),
            new InputRow(WorkbenchInput.Thrust, "快刺", "f", "rightShoulder", "<Mouse>/middleButton", "Thrust"),
            new InputRow(WorkbenchInput.Wave, "剑气", "c", "rightTrigger", "q", "Wave"),
            new InputRow(WorkbenchInput.Spin, "旋风斩", "v", "leftTrigger", "e", "Spin"),
            new InputRow(WorkbenchInput.Pistol, "切换手枪", "z", "dpad/right", timeline: "Pistol"),
            new InputRow(WorkbenchInput.MachineGun, "切换机枪", "x", "dpad/up", timeline: "MachineGun"),
            new InputRow(WorkbenchInput.Holster, "收枪", null, "dpad/left"),
            new InputRow(WorkbenchInput.Fire, "开火", "<Mouse>/leftButton", "rightTrigger"),
            new InputRow(WorkbenchInput.Aim, "瞄准", "<Mouse>/rightButton", "leftTrigger"),
            new InputRow(WorkbenchInput.Reload, "换弹", "r", "dpad/down"),
            new InputRow(WorkbenchInput.Jump, "跳跃 / 二段跳", "space", "buttonSouth", timeline: "Jump"),
            new InputRow(WorkbenchInput.ChargeJump, "独立蓄力跳", "t", "", timeline: "ChargeJump"),
            new InputRow(WorkbenchInput.ViewMode, "探索 / 战斗", "y", ""),
            new InputRow(WorkbenchInput.Sprint, "奔跑", "leftShift", "leftStickPress", timeline: "Run"),
            new InputRow(WorkbenchInput.Roll, "翻滚", "leftCtrl", "buttonEast", timeline: "Roll"),
            new InputRow(WorkbenchInput.Dash, "瞬移", "g", "leftShoulder", timeline: "Dash"),
            new InputRow(WorkbenchInput.Pause, "暂停 / 继续", "p", "start"),
            new InputRow(WorkbenchInput.Step, "单步", "period", ""),
            new InputRow(WorkbenchInput.Reset, "重置训练", "f8", ""),
            new InputRow(WorkbenchInput.Slimes, "切换练习目标", "m", ""),
            new InputRow(WorkbenchInput.Guide, "打开键位指南", "f1", "select"),
            new InputRow(WorkbenchInput.Preset, "切换键鼠预设", "f2", null),
            new InputRow(WorkbenchInput.Crouch, "蹲下 / 起身", "b", "rightStickPress"),
            new InputRow(WorkbenchInput.Prone, "趴下 / 起身", "n", ""),
            new InputRow(WorkbenchInput.Infuse, "按住注能", "j", ""),
            new InputRow(WorkbenchInput.SwapStaff, "切换法杖", "k", ""),
            new InputRow(WorkbenchInput.RepairStaff, "试验修复", "l", ""),
            new InputRow(WorkbenchInput.Interrupt, "触发受击打断", "h", "")
        };

        private static string[] keyboardControls;

        internal static void DrawInput(CombatPresentation presentation, Action<string, float> focusTimeline = null)
        {
            if (presentation == null) return;
            presentation.Inputs ??= new WorkbenchInputBindings();
            var bindings = presentation.Inputs;
            int selection = WorkbenchChrome.Segments(SessionState.GetInt(Session + "InputProfile", 0), InputProfiles, WorkbenchChrome.Tab);
            SessionState.SetInt(Session + "InputProfile", selection);
            var profile = (WorkbenchInputProfile)selection;
            var used = new Dictionary<string, InputRow>(StringComparer.OrdinalIgnoreCase);
            var conflicts = new List<string>();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("动作 / 快捷键", EditorStyles.boldLabel);
                if (GUILayout.Button("恢复此预设", WorkbenchChrome.Small, GUILayout.Width(94)))
                {
                    Undo.RecordObject(presentation, "恢复输入预设");
                    foreach (var row in InputRows) bindings.Set(profile, row.Action, null);
                }
            }
            foreach (var row in InputRows)
            {
                string fallback = row.Default(profile);
                if (fallback == null) continue;
                string authoredDefault = InputPath(profile, fallback);
                string current = bindings.PathFor(profile, row.Action);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (row.Timeline == null || focusTimeline == null)
                        EditorGUILayout.LabelField(row.Label, GUILayout.Width(164));
                    else if (GUILayout.Button(row.Label, WorkbenchChrome.Small, GUILayout.Width(164)))
                        focusTimeline(row.Timeline, 0f);
                    string[] choices = BindingChoices(profile, row.Action, authoredDefault);
                    var labels = new string[choices.Length];
                    labels[0] = string.IsNullOrEmpty(authoredDefault) ? "默认（未绑定）" : "默认（" + NameOfBinding(authoredDefault) + "）";
                    if (profile == WorkbenchInputProfile.Gamepad && row.Action == WorkbenchInput.ChargeJump)
                        labels[0] = "默认（选择 + 跳跃）";
                    for (int i = 1; i < choices.Length; i++) labels[i] = NameOfBinding(choices[i]);
                    int index = Mathf.Max(0, Array.IndexOf(choices, current));
                    int chosen = WorkbenchChrome.Popup(index, labels);
                    if (chosen != index)
                    {
                        Undo.RecordObject(presentation, "编辑输入映射");
                        current = choices[chosen];
                        bindings.Set(profile, row.Action, current);
                    }
                }
                string active = current ?? authoredDefault;
                if (string.IsNullOrEmpty(active)) continue;
                if (used.TryGetValue(active, out var first) && !CanShareWeaponBinding(first.Action, row.Action))
                    conflicts.Add(first.Label + " / " + row.Label + "（" + NameOfBinding(active) + "）");
                else used[active] = row;
            }
            if (conflicts.Count != 0)
                EditorGUILayout.HelpBox("重复绑定 " + string.Join("、", conflicts), MessageType.Warning);
        }

        private static bool CanShareWeaponBinding(WorkbenchInput first, WorkbenchInput second)
            => first >= WorkbenchInput.Horizontal && first <= WorkbenchInput.Spin && second is WorkbenchInput.Fire or WorkbenchInput.Aim;

        private static string[] BindingChoices(WorkbenchInputProfile profile, WorkbenchInput action, string authoredDefault)
        {
            var choices = new List<string> { null };
            if (profile == WorkbenchInputProfile.Gamepad)
            {
                string[] names = action is WorkbenchInput.MoveStick or WorkbenchInput.AimStick ? new[] { "leftStick", "rightStick" } : PadControls;
                foreach (string name in names) choices.Add(InputPath(profile, name));
            }
            else
            {
                if (keyboardControls == null)
                {
                    var names = new List<string>();
                    foreach (var control in InputSystem.LoadLayout("Keyboard").controls)
                        if (control.layout == "Key" && !control.isSynthetic) names.Add(control.name.ToString());
                    keyboardControls = names.ToArray();
                }
                foreach (string name in keyboardControls) choices.Add(InputPath(profile, name));
                if (action is < WorkbenchInput.MoveForward or > WorkbenchInput.MoveRight)
                    foreach (string mouse in MouseControls) choices.Add("<Mouse>/" + mouse);
            }
            choices.Remove(authoredDefault);
            return choices.ToArray();
        }

        private static string InputPath(WorkbenchInputProfile profile, string name)
            => string.IsNullOrEmpty(name) || name[0] == '<' ? name : (profile == WorkbenchInputProfile.Gamepad ? "<Gamepad>/" : "<Keyboard>/") + name;

        private static string NameOfBinding(string path) => InputControlPath.ToHumanReadableString(path);
    }
}
