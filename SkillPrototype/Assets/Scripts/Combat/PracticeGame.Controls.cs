using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using WorkbenchInput = BladeLab.WorkbenchInputAction;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        internal const float SwordHoldSeconds = .14f;
        private const string ControlPresetKey = "BladeLab.MouseSwordControls";
        private static readonly Key[] KeyboardMoves = { Key.Q, Key.E, Key.F, Key.C, Key.V };
        private static readonly Key[] NumberMoves = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };
        private ButtonControl swordButton;
        private SwordMove heldSwordMove;
        private float swordHoldTime;
        private bool swordInputCharging;
        private Gamepad activePad;
        private Vector3 padAim;
        private bool padAimSet, padSprint;
        private bool controlsOpen;
        private bool tuningInputCaptured;
        private int tuningInputReleaseFrame = -1;

        public bool MouseSwordControls { get; private set; }
        public bool ControlsOpen => controlsOpen;
        public bool PrefersGamepad => activePad != null && activePad.added;
        public bool HasGamepad => Gamepad.current != null;
        internal bool UsesPlayStationPad => activePad is DualShockGamepad;
        private WorkbenchInputProfile DesktopProfile => MouseSwordControls ? WorkbenchInputProfile.Mouse : WorkbenchInputProfile.Keyboard;
        private WorkbenchInputBindings AuthoredBindings => CombatPresentation.Current.Inputs;

        private ButtonControl DesktopButton(WorkbenchInput action, ButtonControl fallback, bool allowMouse = true)
        {
            string path = AuthoredBindings?.PathFor(DesktopProfile, action);
            return path == null ? fallback : WorkbenchInputBindings.Read<ButtonControl>(path, Keyboard.current,
                allowMouse ? Mouse.current : null, null);
        }

        private T PadControl<T>(WorkbenchInput action, T fallback) where T : InputControl
        {
            string path = AuthoredBindings?.PathFor(WorkbenchInputProfile.Gamepad, action);
            return path == null ? fallback : WorkbenchInputBindings.Read<T>(path, null, null, Gamepad.current);
        }

        private bool HasDesktopOverride(WorkbenchInput action) => AuthoredBindings?.PathFor(DesktopProfile, action) != null;
        internal bool DesktopTuningPressed => Pressed(DesktopButton(WorkbenchInput.Tuning, Keyboard.current?.tabKey, false));
        internal bool PadTuningPressed => Pressed(PadControl(WorkbenchInput.Tuning, Gamepad.current?.rightStickButton));
        internal string InputHint(WorkbenchInput action, string fallback, bool gamepad)
            => InputHint(action, fallback, gamepad ? WorkbenchInputProfile.Gamepad : DesktopProfile);

        internal string InputHint(WorkbenchInput action, string fallback, WorkbenchInputProfile profile)
        {
            string path = AuthoredBindings?.PathFor(profile, action);
            return path == null ? fallback : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }

        internal void SetTuningInputCapture(bool capture)
        {
            if (tuningInputCaptured == capture) return;
            tuningInputCaptured = capture;
            tuningInputReleaseFrame = Time.frameCount;
            ClearHeldControls();
            if (capture && Gamepad.current != null)
            {
                activePad = Gamepad.current;
                padSprint = false;
                CancelGunTrial();
            }
        }

        internal void SetMouseSwordControls(bool useMouse, bool save = true)
        {
            if (useMouse == MouseSwordControls) return;
            ClearHeldControls();
            MouseSwordControls = useMouse;
            if (save && workbenchTrial == null)
            {
                PlayerPrefs.SetInt(ControlPresetKey, useMouse ? 1 : 0);
                PlayerPrefs.Save();
                AddEvent(useMouse ? "键位已切换 · 鼠标流" : "键位已切换 · 键盘流");
            }
        }

        internal void SetControlsOpen(bool open)
        {
            if (open == controlsOpen) return;
            controlsOpen = open;
            if (!open) return;
            TakeWorkbenchControl();
            ClearHeldControls();
            CancelGunTrial();
        }

        private void ClearHeldControls()
        {
            ForgetSwordInput();
            if (!IsPosePreview) CancelCharge();
            ClearGunInput();
            ClearBufferedInput();
        }

        private void ForgetSwordInput()
        {
            swordButton = null;
            swordHoldTime = 0f;
            swordInputCharging = false;
        }

        internal void TickControls(float dt)
        {
            if(PlayControlFrame(dt))return;
            if (fighter == null) return;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            Vector2 pointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            bool onField = mouse != null && aimCamera.pixelRect.Contains(pointer)
                && !(PointerOverHud?.Invoke(pointer) ?? false);
            Vector2 stick = PadControl<Vector2Control>(WorkbenchInput.MoveStick, pad?.leftStick)?.ReadValue() ?? Vector2.zero;
            Vector2 aimStick = PadControl<Vector2Control>(WorkbenchInput.AimStick, pad?.rightStick)?.ReadValue() ?? Vector2.zero;
            Vector3 keys = KeyboardMovement(keyboard);
            ButtonControl sword = ReadSwordPress(keyboard, mouse, pad, onField, out SwordMove move);
            bool padAction = pad != null && (stick.sqrMagnitude > .01f || aimStick.sqrMagnitude > .01f
                || Pressed(pad.startButton) || Pressed(pad.selectButton) || Pressed(pad.buttonSouth)
                || Pressed(pad.buttonEast) || Pressed(pad.leftShoulder) || Pressed(pad.leftStickButton) || Pressed(pad.rightStickButton)
                || Pressed(pad.leftTrigger) || Pressed(pad.rightTrigger) || pad.dpad.ReadValue() != Vector2.zero
                || sword?.device == pad || (AuthoredBindings?.Pressed(WorkbenchInputProfile.Gamepad, null, null, pad) ?? false));
            bool desktopAction = keys.sqrMagnitude > 0f || Pressed(keyboard?.zKey) || Pressed(keyboard?.xKey)
                || Pressed(keyboard?.rKey) || Pressed(keyboard?.gKey) || Pressed(keyboard?.spaceKey)
                || Pressed(keyboard?.leftCtrlKey) || Pressed(keyboard?.rightCtrlKey)
                || (sword != null && sword.device != pad)
                || (onField && (Pressed(mouse.leftButton) || Pressed(mouse.rightButton)
                    || MouseSwordControls && (Pressed(mouse.backButton) || Pressed(mouse.forwardButton))))
                || (AuthoredBindings?.Pressed(DesktopProfile, keyboard, onField ? mouse : null, null) ?? false);
            bool mouseMoved = onField && mouse.delta.ReadValue().sqrMagnitude > 1f;
            Gamepad nextPad = tuningInputCaptured ? activePad : pad != null && padAction && !desktopAction ? pad
                : desktopAction || mouseMoved || activePad == null || !activePad.added ? null : activePad;
            if (activePad != nextPad)
            {
                ClearHeldControls();
                padAimSet = padSprint = false;
                activePad = nextPad;
            }

            if (Pressed(DesktopButton(WorkbenchInput.Preset, keyboard?.f2Key, onField)))
            {
                SetMouseSwordControls(!MouseSwordControls);
                return;
            }
            if (Pressed(DesktopButton(WorkbenchInput.Guide, keyboard?.f1Key, onField)) || Pressed(PadControl(WorkbenchInput.Guide, pad?.selectButton)))
            {
                SetControlsOpen(!controlsOpen);
                return;
            }
            if (controlsOpen)
            {
                if (Pressed(keyboard?.escapeKey) || Pressed(pad?.buttonEast))
                    SetControlsOpen(false);
                else if (Pressed(keyboard?.mKey) || Pressed(pad?.buttonNorth))
                    SetMonstersEnabled(!MonstersEnabled);
                else if (Pressed(keyboard?.f8Key) || Pressed(pad?.buttonWest))
                    ResetPracticeFromInput();
                return;
            }
            if (tuningInputCaptured || tuningInputReleaseFrame == Time.frameCount || Pressed(PadControl(WorkbenchInput.Tuning, pad?.rightStickButton))) return;
            if (Pressed(DesktopButton(WorkbenchInput.Pause, keyboard?.pKey, onField)) || Pressed(PadControl(WorkbenchInput.Pause, pad?.startButton)))
            {
                if (IsPosePreview)
                {
                    EndPosePreview();
                    Paused = false;
                }
                else Paused = !Paused;
                if (!workbenchAutomatic) ClearHeldControls();
                return;
            }
            if (Pressed(DesktopButton(WorkbenchInput.Slimes, keyboard?.mKey, onField)) || Pressed(PadControl<ButtonControl>(WorkbenchInput.Slimes, null)))
            {
                TakeWorkbenchControl();
                SetMonstersEnabled(!MonstersEnabled);
                return;
            }
            if (Pressed(DesktopButton(WorkbenchInput.Reset, keyboard?.f8Key, onField)) || Pressed(PadControl<ButtonControl>(WorkbenchInput.Reset, null)))
            {
                ResetPracticeFromInput();
                return;
            }
            if (Paused)
            {
                gunTriggerHeld = false;
                if (!workbenchAutomatic) CancelJumpHold();
            }

            bool padActive = PrefersGamepad;
            if (Pressed(DesktopButton(WorkbenchInput.Pistol, keyboard?.zKey, onField))) { TakeWorkbenchControl(); ToggleGun(GunKind.Pistol); }
            else if (Pressed(DesktopButton(WorkbenchInput.MachineGun, keyboard?.xKey, onField))) { TakeWorkbenchControl(); ToggleGun(GunKind.MachineGun); }
            else if (Pressed(keyboard?.digit6Key) || Pressed(PadControl(WorkbenchInput.Pistol, pad?.dpad.right)))
            { TakeWorkbenchControl(); SelectGun(GunKind.Pistol); }
            else if (Pressed(keyboard?.digit7Key) || Pressed(PadControl(WorkbenchInput.MachineGun, pad?.dpad.up)))
            { TakeWorkbenchControl(); SelectGun(GunKind.MachineGun); }
            else if (Pressed(PadControl(WorkbenchInput.Holster, pad?.dpad.left)))
            { TakeWorkbenchControl(); SelectGun(GunKind.None); }
            else if (keyboard != null)
            {
                for (int i = 0; i < NumberMoves.Length; i++)
                    if (Pressed(keyboard[NumberMoves[i]]))
                    {
                        TakeWorkbenchControl();
                        SelectMove((SwordMove)i);
                        break;
                    }
            }
            // Shared triggers are interpreted using the weapon equipped at the moment of the press.
            bool step = Pressed(DesktopButton(WorkbenchInput.Step, keyboard?.periodKey, onField)) || Pressed(PadControl<ButtonControl>(WorkbenchInput.Step, null));
            if (IsPosePreview)
            {
                if (sword != null) SelectMove(move);
                if (step) Step();
                return;
            }

            Vector3 movement = padActive ? WorldStick(stick) : keys;
            if (padActive && stick.sqrMagnitude <= .01f) padSprint = false;
            if (padActive && stick.sqrMagnitude > .01f && Pressed(PadControl(WorkbenchInput.Sprint, pad.leftStickButton))) padSprint = !padSprint;
            bool sprint = padActive ? padSprint : Held(DesktopButton(WorkbenchInput.Sprint, keyboard?.leftShiftKey, onField))
                || !HasDesktopOverride(WorkbenchInput.Sprint) && Held(keyboard?.rightShiftKey);
            var jump = padActive ? PadControl(WorkbenchInput.Jump, pad.buttonSouth) : DesktopButton(WorkbenchInput.Jump, keyboard?.spaceKey, onField);
            bool roll = Pressed(padActive ? PadControl(WorkbenchInput.Roll, pad.buttonEast) : DesktopButton(WorkbenchInput.Roll, keyboard?.leftCtrlKey, onField))
                || !padActive && !HasDesktopOverride(WorkbenchInput.Roll) && (Pressed(keyboard?.rightCtrlKey) || MouseSwordControls && onField && Pressed(mouse.backButton));
            bool dash = Pressed(padActive ? PadControl(WorkbenchInput.Dash, pad.leftShoulder) : DesktopButton(WorkbenchInput.Dash, keyboard?.gKey, onField))
                || !padActive && !HasDesktopOverride(WorkbenchInput.Dash) && MouseSwordControls && onField && Pressed(mouse.forwardButton);
            bool reload = Pressed(padActive ? PadControl(WorkbenchInput.Reload, pad.dpad.down) : DesktopButton(WorkbenchInput.Reload, keyboard?.rKey, onField));
            bool interrupt = Pressed(DesktopButton(WorkbenchInput.Interrupt, keyboard?.hKey, onField)) || Pressed(PadControl<ButtonControl>(WorkbenchInput.Interrupt, null));
            ButtonControl fire = padActive ? PadControl<ButtonControl>(WorkbenchInput.Fire, pad.rightTrigger) : DesktopButton(WorkbenchInput.Fire, mouse?.leftButton, onField);
            ButtonControl aimButton = padActive ? PadControl<ButtonControl>(WorkbenchInput.Aim, pad.leftTrigger) : DesktopButton(WorkbenchInput.Aim, mouse?.rightButton, onField);
            if (SelectedGun != GunKind.None && (sword == fire || sword == aimButton)) sword = null;
            bool fireAllowed = padActive || onField || fire?.device is Keyboard;
            bool aimAllowed = padActive || onField || aimButton?.device is Keyboard;
            bool takingControl = movement.sqrMagnitude > .01f || aimStick.sqrMagnitude > .01f
                || sword != null || Pressed(jump) || roll || dash || reload || interrupt
                || fireAllowed && Pressed(fire) || aimAllowed && Pressed(aimButton);
            if (UpdateWorkbenchTrial(dt, takingControl, step) || UpdateGunTrial(takingControl, step)) return;

            currentMovementInput = movement;
            Vector3 aim = fighter.forward;
            bool hasAim = padActive ? ReadPadAim(aimStick, movement, out aim) : TryGetAim(pointer, onField, out aim);
            Vector3 direction = hasAim ? aim : fighter.forward;
            BeginControlFrame(movement,direction,hasAim,sprint);
            if (SelectedGun != GunKind.None)
                ReadGunPointers(fire, aimButton, fireAllowed, aimAllowed, hasAim,
                    padActive ? direction.normalized * SelectedGunSettings.Range : aim);
            else if (hasAim && !Paused) AimDuringAction(aim);

            if (interrupt) { CaptureButton(TakeInput.Interrupt); Interrupt(); }
            else if (!Paused && roll && TryControlRoll(movement)) ForgetSwordInput();
            else if (!Paused && dash && TryControlDash(Ground(fighter.position) +
                (padActive || !hasAim ? direction.normalized * DashRange : aim))) ForgetSwordInput();
            else if (sword != null || swordButton != null)
                TickSwordInput(sword, move, direction, onField, dt / Mathf.Max(.01f, Speed));
            else if (!Paused && SelectedGun != GunKind.None) ReadGunInput(fire, fireAllowed, reload);

            if (!Paused)
            {
                if (Pressed(jump))
                {
                    bool airborne = IsAirborne;
                    bool allowed = airborne ? CanDoubleJump : JumpAllowed && !JumpHoldActive;
                    CaptureButton(TakeInput.Jump); PressJump(movement);
                    ReportWorkbenchInput(airborne ? "DoubleJump" : "Jump", allowed, airborne ? "二段跳" : "跳跃准备",
                        airborne ? "超出二段跳窗口或当前状态无法起跳" : null);
                }
                if (jump != null && jump.wasReleasedThisFrame && JumpHoldActive)
                {
                    string action = JumpCharge01 > 0f ? "ChargeJump" : "Jump";
                    CaptureButton(TakeInput.JumpUp); ReleaseJump(movement);
                    ReportWorkbenchInput(action, IsAirborne, "释放跳跃");
                }
            }
            EndControlFrame(step ? StepSeconds : !Paused && UnityEngine.Rendering.SplashScreen.isFinished ? dt : 0f);
            if (step) Step();
            else if (!Paused && UnityEngine.Rendering.SplashScreen.isFinished)
                Advance(dt, movement, false, sprint);
        }

        private void ToggleGun(GunKind gun) => SelectGun(SelectedGun == gun ? GunKind.None : gun);

        private bool TryControlRoll(Vector3 movement)
        {
            CaptureButton(TakeInput.Roll);
            bool accepted = TryRoll(movement);
            ReportWorkbenchInput("Roll", accepted, "翻滚");
            return accepted;
        }

        private bool TryControlDash(Vector3 target)
        {
            CaptureButton(TakeInput.Dash); if(captureControls)capturingFrame.Destination=target;
            bool accepted = TryDashTo(target);
            ReportWorkbenchInput("Dash", accepted, "瞬移", "动作未结束或移动路径被挡");
            return accepted;
        }

        private ButtonControl ReadSwordPress(Keyboard keyboard, Mouse mouse, Gamepad pad, bool onField, out SwordMove move)
        {
            bool swordEquipped = SelectedGun == GunKind.None;
            for (int i = 0; i < KeyboardMoves.Length; i++)
            {
                ButtonControl button = MouseSwordControls ? i switch
                {
                    0 => swordEquipped && onField ? mouse.leftButton : null,
                    1 => swordEquipped && onField ? mouse.rightButton : null,
                    2 => onField ? mouse.middleButton : null,
                    3 => keyboard?.qKey,
                    _ => keyboard?.eKey
                } : keyboard?[KeyboardMoves[i]];
                button = DesktopButton((WorkbenchInput)((int)WorkbenchInput.Horizontal + i), button, onField);
                if (!swordEquipped && (button == DesktopButton(WorkbenchInput.Fire, mouse?.leftButton, onField) ||
                    button == DesktopButton(WorkbenchInput.Aim, mouse?.rightButton, onField))) continue;
                if (Pressed(button))
                {
                    move = (SwordMove)i;
                    return button;
                }
            }
            // In the keyboard-heavy preset, mouse buttons remain reserved for pointing and guns.
            if (pad != null)
            {
                for (int i = 0; i < KeyboardMoves.Length; i++)
                {
                    ButtonControl fallback = i switch
                    {
                        0 => pad.buttonWest, 1 => pad.buttonNorth, 2 => pad.rightShoulder,
                        3 => pad.rightTrigger, _ => pad.leftTrigger
                    };
                    ButtonControl button = PadControl((WorkbenchInput)((int)WorkbenchInput.Horizontal + i), fallback);
                    if (!swordEquipped && (button == PadControl<ButtonControl>(WorkbenchInput.Fire, pad.rightTrigger) ||
                        button == PadControl<ButtonControl>(WorkbenchInput.Aim, pad.leftTrigger))) continue;
                    if (Pressed(button)) { move = (SwordMove)i; return button; }
                }
            }
            move = default;
            return null;
        }

        private void TickSwordInput(ButtonControl press, SwordMove move, Vector3 aim, bool onField, float dt)
        {
            if (swordButton != null && (!swordButton.device.added || swordButton.device is Mouse && !onField))
            {
                if (swordInputCharging) { CaptureButton(TakeInput.Cancel); CancelCharge(); }
                ForgetSwordInput();
            }
            if (swordButton != null && (!swordButton.isPressed || swordButton.wasReleasedThisFrame))
            {
                bool release = swordButton.wasReleasedThisFrame;
                var attack = heldSwordMove;
                bool charged = swordInputCharging;
                bool tapped = swordHoldTime < SwordHoldSeconds;
                ForgetSwordInput();
                if (release)
                {
                    if (charged) { CaptureButton(TakeInput.Release); ReportWorkbenchInput(attack.ToString(), ReleaseCharge(aim), "释放蓄力"); }
                    else if (tapped) ReportWorkbenchAttack(aim, attack);
                    else ReportWorkbenchInput(attack.ToString(), false, "长按蓄力失败");
                }
                else if (charged) { CaptureButton(TakeInput.Cancel); CancelCharge(); }
            }
            if (press != null && swordButton == null)
            {
                SelectMove(move);
                heldSwordMove = move;
                swordButton = press;
                // Press and release can both arrive in one Input System update.
                if (!press.isPressed && press.wasReleasedThisFrame)
                {
                    ForgetSwordInput();
                    ReportWorkbenchAttack(aim, move);
                }
                return;
            }
            if (swordButton == null || swordInputCharging) return;
            swordHoldTime += dt;
            if (swordHoldTime >= SwordHoldSeconds) CaptureButton(TakeInput.Charge);
            if (swordHoldTime >= SwordHoldSeconds && BeginCharge(heldSwordMove))
            {
                swordInputCharging = true;
                Face(aim);
            }
        }

        private bool ReadPadAim(Vector2 stick, Vector3 movement, out Vector3 aim)
        {
            if (stick.sqrMagnitude > .01f)
            {
                padAim = WorldStick(stick).normalized;
                padAimSet = true;
            }
            else if (!padAimSet)
                padAim = movement.sqrMagnitude > .01f ? movement.normalized : fighter.forward;
            aim = padAim;
            return true;
        }

        private void ReportWorkbenchAttack(Vector3 aim, SwordMove attack)
        {
            CaptureButton(TakeInput.Attack);
            bool started = RequestAttack(aim, attack);
            ReportWorkbenchInput(attack.ToString(), started || attackBuffer > 0f,
                !started && attackBuffer > 0f ? "攻击已缓冲，等待可用窗口" : "攻击");
        }

        private Vector3 ReadMovement() => PrefersGamepad ? WorldStick(PadControl<Vector2Control>(WorkbenchInput.MoveStick, activePad.leftStick)?.ReadValue() ?? Vector2.zero)
            : KeyboardMovement(Keyboard.current);

        private Vector3 KeyboardMovement(Keyboard keyboard)
        {
            return new Vector3(
                MovementAxis(WorkbenchInput.MoveRight, keyboard?.dKey, keyboard?.rightArrowKey)
                    - MovementAxis(WorkbenchInput.MoveLeft, keyboard?.aKey, keyboard?.leftArrowKey),
                0f,
                MovementAxis(WorkbenchInput.MoveForward, keyboard?.wKey, keyboard?.upArrowKey)
                    - MovementAxis(WorkbenchInput.MoveBackward, keyboard?.sKey, keyboard?.downArrowKey));
        }

        private float MovementAxis(WorkbenchInput action, ButtonControl primary, ButtonControl alternate)
            => Held(DesktopButton(action, primary, false)) || !HasDesktopOverride(action) && Held(alternate) ? 1f : 0f;

        private static Vector3 WorldStick(Vector2 stick) => new Vector3(stick.x, 0f, stick.y);
        private static bool Pressed(ButtonControl button) => button != null && button.wasPressedThisFrame;
        private static bool Held(ButtonControl button) => button != null && button.isPressed;
    }
}
