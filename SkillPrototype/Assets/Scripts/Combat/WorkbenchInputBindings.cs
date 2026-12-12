using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BladeLab
{
    internal enum WorkbenchInputProfile { Keyboard, Mouse, Gamepad }
    internal enum WorkbenchInputAction
    {
        MoveForward, MoveBackward, MoveLeft, MoveRight, MoveStick, AimStick, Horizontal, Vertical, Thrust, Wave, Spin,
        Pistol, MachineGun, Holster, Fire, Aim, Reload, Jump, Sprint, Roll, Dash, Pause, Step, Reset, Slimes, Guide,
        Tuning, Preset, Interrupt, Crouch, Prone, Infuse, SwapStaff, RepairStaff, ChargeJump, ViewMode
    }

    [Serializable]
    public sealed class WorkbenchInputBindings
    {
        [Serializable]
        private struct Binding
        {
            public WorkbenchInputProfile Profile;
            public WorkbenchInputAction Action;
            public string Path;
        }

        [UnityEngine.SerializeField] private List<Binding> bindings = new List<Binding>();

        internal string PathFor(WorkbenchInputProfile profile, WorkbenchInputAction action)
        {
            foreach (var binding in bindings)
                if (binding.Profile == profile && binding.Action == action) return binding.Path;
            return null;
        }

        internal void Set(WorkbenchInputProfile profile, WorkbenchInputAction action, string path)
        {
            int index = bindings.FindIndex(binding => binding.Profile == profile && binding.Action == action);
            if (string.IsNullOrWhiteSpace(path))
            {
                if (index >= 0) bindings.RemoveAt(index);
                return;
            }
            var replacement = new Binding { Profile = profile, Action = action, Path = path.Trim() };
            if (index >= 0) bindings[index] = replacement;
            else bindings.Add(replacement);
        }

        internal static T Read<T>(string path, Keyboard keyboard, Mouse mouse, Gamepad gamepad) where T : InputControl
        {
            if (string.IsNullOrEmpty(path)) return null;
            InputDevice device = path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) ? keyboard :
                path.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase) ? mouse :
                path.StartsWith("<Gamepad>/", StringComparison.OrdinalIgnoreCase) ? gamepad : null;
            return device == null ? null : device.TryGetChildControl<T>(path.Substring(path.IndexOf('/') + 1));
        }

        internal bool Pressed(WorkbenchInputProfile profile, Keyboard keyboard, Mouse mouse, Gamepad gamepad)
        {
            foreach (var binding in bindings)
                if (binding.Profile == profile && Read<ButtonControl>(binding.Path, keyboard, mouse, gamepad)?.wasPressedThisFrame == true)
                    return true;
            return false;
        }
    }
}
