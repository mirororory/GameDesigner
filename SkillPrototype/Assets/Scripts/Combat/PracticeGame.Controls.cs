using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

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
            if (save)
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
            if (fighter == null) return;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            Vector2 pointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            bool onField = mouse != null && aimCamera.pixelRect.Contains(pointer)
                && !(PointerOverHud?.Invoke(pointer) ?? false);
            Vector2 stick = pad != null ? pad.leftStick.ReadValue() : Vector2.zero;
            Vector2 aimStick = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            Vector3 keys = KeyboardMovement(keyboard);
            ButtonControl sword = ReadSwordPress(keyboard, mouse, pad, onField, out SwordMove move);
            bool padAction = pad != null && (stick.sqrMagnitude > .01f || aimStick.sqrMagnitude > .01f
                || Pressed(pad.startButton) || Pressed(pad.selectButton) || Pressed(pad.buttonSouth)
                || Pressed(pad.buttonEast) || Pressed(pad.leftShoulder) || Pressed(pad.leftStickButton) || Pressed(pad.rightStickButton)
                || Pressed(pad.leftTrigger) || Pressed(pad.rightTrigger) || pad.dpad.ReadValue() != Vector2.zero
                || sword?.device == pad);
            bool desktopAction = keys.sqrMagnitude > 0f || Pressed(keyboard?.zKey) || Pressed(keyboard?.xKey)
                || Pressed(keyboard?.rKey) || Pressed(keyboard?.gKey) || Pressed(keyboard?.spaceKey)
                || Pressed(keyboard?.leftCtrlKey) || Pressed(keyboard?.rightCtrlKey)
                || (sword != null && sword.device != pad)
                || (onField && (Pressed(mouse.leftButton) || Pressed(mouse.rightButton)
                    || MouseSwordControls && (Pressed(mouse.backButton) || Pressed(mouse.forwardButton))));
            bool mouseMoved = onField && mouse.delta.ReadValue().sqrMagnitude > 1f;
            Gamepad nextPad = tuningInputCaptured ? activePad : pad != null && padAction && !desktopAction ? pad
                : desktopAction || mouseMoved || activePad == null || !activePad.added ? null : activePad;
            if (activePad != nextPad)
            {
                ClearHeldControls();
                padAimSet = padSprint = false;
                activePad = nextPad;
            }

            if (Pressed(keyboard?.f2Key))
            {
                SetMouseSwordControls(!MouseSwordControls);
                return;
            }
            if (Pressed(keyboard?.f1Key) || Pressed(pad?.selectButton))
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
                    ResetTrial();
                return;
            }
            if (tuningInputCaptured || tuningInputReleaseFrame == Time.frameCount || Pressed(pad?.rightStickButton)) return;
            if (Pressed(keyboard?.pKey) || Pressed(pad?.startButton))
            {
                if (IsPosePreview)
                {
                    EndPosePreview();
                    Paused = false;
                }
                else Paused = !Paused;
                ClearHeldControls();
                return;
            }
            if (Pressed(keyboard?.mKey))
            {
                SetMonstersEnabled(!MonstersEnabled);
                return;
            }
            if (Pressed(keyboard?.f8Key))
            {
                ResetTrial();
                return;
            }
            if (Paused)
            {
                gunTriggerHeld = false;
                CancelJumpHold();
            }

            bool padActive = PrefersGamepad;
            if (Pressed(keyboard?.zKey)) ToggleGun(GunKind.Pistol);
            else if (Pressed(keyboard?.xKey)) ToggleGun(GunKind.MachineGun);
            else if (Pressed(keyboard?.digit6Key) || Pressed(pad?.dpad.right))
                SelectGun(GunKind.Pistol);
            else if (Pressed(keyboard?.digit7Key) || Pressed(pad?.dpad.up))
                SelectGun(GunKind.MachineGun);
            else if (Pressed(pad?.dpad.left))
                SelectGun(GunKind.None);
            else if (keyboard != null)
            {
                for (int i = 0; i < NumberMoves.Length; i++)
                    if (Pressed(keyboard[NumberMoves[i]]))
                    {
                        SelectMove((SwordMove)i);
                        break;
                    }
            }
            // Shared triggers are interpreted using the weapon equipped at the moment of the press.
            if (sword != null && SelectedGun != GunKind.None &&
                (sword == mouse?.leftButton || sword == mouse?.rightButton ||
                 sword == pad?.leftTrigger || sword == pad?.rightTrigger))
                sword = null;

            bool step = Pressed(keyboard?.periodKey);
            if (IsPosePreview)
            {
                if (sword != null) SelectMove(move);
                if (step) Step();
                return;
            }

            Vector3 movement = padActive ? WorldStick(stick) : keys;
            if (padActive && stick.sqrMagnitude <= .01f) padSprint = false;
            if (padActive && stick.sqrMagnitude > .01f && Pressed(pad.leftStickButton)) padSprint = !padSprint;
            bool sprint = padActive ? padSprint : Held(keyboard?.leftShiftKey) || Held(keyboard?.rightShiftKey);
            var jump = padActive ? pad.buttonSouth : keyboard?.spaceKey;
            bool roll = Pressed(padActive ? pad.buttonEast : keyboard?.leftCtrlKey)
                || !padActive && (Pressed(keyboard?.rightCtrlKey) || MouseSwordControls && onField && Pressed(mouse.backButton));
            bool dash = Pressed(padActive ? pad.leftShoulder : keyboard?.gKey)
                || !padActive && MouseSwordControls && onField && Pressed(mouse.forwardButton);
            bool reload = Pressed(padActive ? pad.dpad.down : keyboard?.rKey);
            bool interrupt = Pressed(keyboard?.hKey);
            ButtonControl fire = padActive ? pad.rightTrigger : mouse?.leftButton;
            ButtonControl aimButton = padActive ? pad.leftTrigger : mouse?.rightButton;
            bool pointerAllowed = padActive || onField;
            if (UpdateGunTrial(movement.sqrMagnitude > .01f || aimStick.sqrMagnitude > .01f
                || sword != null || Pressed(jump) || roll || dash || reload || interrupt
                || pointerAllowed && (Pressed(fire) || Pressed(aimButton)), step)) return;

            currentMovementInput = movement;
            Vector3 aim = fighter.forward;
            bool hasAim = padActive ? ReadPadAim(aimStick, movement, out aim) : TryGetAim(pointer, onField, out aim);
            Vector3 direction = hasAim ? aim : fighter.forward;
            if (SelectedGun != GunKind.None)
                ReadGunPointers(fire, aimButton, pointerAllowed, hasAim,
                    padActive ? direction.normalized * SelectedGunSettings.Range : aim);
            else if (hasAim && !Paused) AimDuringAction(aim);

            if (interrupt) Interrupt();
            else if (!Paused && roll && TryRoll(movement)) ForgetSwordInput();
            else if (!Paused && dash && TryDashTo(Ground(fighter.position) +
                (padActive || !hasAim ? direction.normalized * DashRange : aim))) ForgetSwordInput();
            else if (sword != null || swordButton != null)
                TickSwordInput(sword, move, direction, onField, dt / Mathf.Max(.01f, Speed));
            else if (!Paused && SelectedGun != GunKind.None) ReadGunInput(fire, pointerAllowed, reload);

            if (!Paused)
            {
                if (Pressed(jump)) PressJump(movement);
                if (jump != null && jump.wasReleasedThisFrame) ReleaseJump(movement);
            }
            if (step) Step();
            else if (!Paused && UnityEngine.Rendering.SplashScreen.isFinished)
                Advance(dt, movement, false, sprint);
        }

        private void ToggleGun(GunKind gun) => SelectGun(SelectedGun == gun ? GunKind.None : gun);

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
                if (Pressed(button))
                {
                    move = (SwordMove)i;
                    return button;
                }
            }
            // In the keyboard-heavy preset, mouse buttons remain reserved for pointing and guns.
            if (pad != null)
            {
                if (Pressed(pad.buttonWest)) { move = SwordMove.Horizontal; return pad.buttonWest; }
                if (Pressed(pad.buttonNorth)) { move = SwordMove.Vertical; return pad.buttonNorth; }
                if (Pressed(pad.rightShoulder)) { move = SwordMove.Thrust; return pad.rightShoulder; }
                if (swordEquipped && Pressed(pad.rightTrigger)) { move = SwordMove.Wave; return pad.rightTrigger; }
                if (swordEquipped && Pressed(pad.leftTrigger)) { move = SwordMove.Spin; return pad.leftTrigger; }
            }
            move = default;
            return null;
        }

        private void TickSwordInput(ButtonControl press, SwordMove move, Vector3 aim, bool onField, float dt)
        {
            if (swordButton != null && (!swordButton.device.added || swordButton.device is Mouse && !onField))
            {
                if (swordInputCharging) CancelCharge();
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
                    if (charged) ReleaseCharge(aim);
                    else if (tapped) RequestAttack(aim, attack);
                }
                else if (charged) CancelCharge();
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
                    RequestAttack(aim, move);
                }
                return;
            }
            if (swordButton == null || swordInputCharging) return;
            swordHoldTime += dt;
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

        private Vector3 ReadMovement() => PrefersGamepad ? WorldStick(activePad.leftStick.ReadValue())
            : KeyboardMovement(Keyboard.current);

        private static Vector3 KeyboardMovement(Keyboard keyboard)
        {
            if (keyboard == null) return Vector3.zero;
            return new Vector3(
                (Held(keyboard.dKey) || Held(keyboard.rightArrowKey) ? 1f : 0f)
                    - (Held(keyboard.aKey) || Held(keyboard.leftArrowKey) ? 1f : 0f),
                0f,
                (Held(keyboard.wKey) || Held(keyboard.upArrowKey) ? 1f : 0f)
                    - (Held(keyboard.sKey) || Held(keyboard.downArrowKey) ? 1f : 0f));
        }

        private static Vector3 WorldStick(Vector2 stick) => new Vector3(stick.x, 0f, stick.y);
        private static bool Pressed(ButtonControl button) => button != null && button.wasPressedThisFrame;
        private static bool Held(ButtonControl button) => button != null && button.isPressed;
    }
}
