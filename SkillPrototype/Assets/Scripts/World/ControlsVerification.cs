using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BladeLab
{
    internal static class ControlsVerification
    {
        // Inject device state into Unity's input queue, then drive the same reader used by Update.
        public static void Run(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var pad = InputSystem.AddDevice<Gamepad>();
            var updateMode = InputSystem.settings.updateMode;
            bool wasPaused = game.Paused, wasMousePreset = game.MouseSwordControls;
            bool hadMonsters = game.MonstersEnabled;
            const string presetKey = "BladeLab.MouseSwordControls";
            bool hadPreset = PlayerPrefs.HasKey(presetKey);
            int savedPreset = PlayerPrefs.GetInt(presetKey);
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            Vector2 center = game.PracticeCamera.pixelRect.center;
            Vector2 pointer = center + Vector2.up * 100f;
            try
            {
                game.SetMonstersEnabled(false);
                game.SetMouseSwordControls(false, false);
                Key[] moves = { Key.Q, Key.E, Key.F, Key.C, Key.V };
                for (int i = 0; i < moves.Length; i++)
                {
                    Ready();
                    Keys(moves[i]);
                    Keys();
                    CheckMove((SwordMove)i, "Keyboard preset");
                }
                Ready();
                var home = hero.position;
                Keys(Key.D, Key.Q);
                Keys(Key.D);
                check(game.ActiveMove == SwordMove.Horizontal && game.IsCasting && hero.position.x > home.x,
                    "A direct sword tap works while a movement key is already held");

                Ready();
                Keys(Key.Tab, Key.Q);
                Keys(Key.Tab);
                check(!game.ControlsOpen && game.IsCasting && game.ActiveMove == SwordMove.Horizontal,
                    "Tab leaves the field active and a simultaneous sword tap still attacks");

                Ready();
                Keys(Key.E);
                Pump(PracticeGame.SwordHoldSeconds + .01f);
                check(game.IsCharging && game.SelectedMove == SwordMove.Vertical, "Holding E enters vertical-charge state");
                game.Simulate(.35f, Vector3.zero);
                Keys();
                check(game.ActiveMove == SwordMove.Vertical && game.IsCasting && game.ActiveCharge01 > .25f,
                    "Releasing the held direct key casts the selected charge");

                Ready();
                Keys(Key.Z);
                check(game.SelectedGun == GunKind.Pistol, "Z directly equips the pistol");
                Keys();
                Click(MouseButton.Left);
                Up();
                check(game.GunShotCount == 1 && !game.IsGunAiming, "Left mouse fires the pistol from the hip");
                Click(MouseButton.Right);
                check(game.IsGunAiming, "Right mouse holds precision aim");
                Up();
                Keys(Key.R);
                check(game.IsReloading, "R reloads the equipped weapon");
                Keys(Key.F);
                Keys();
                check(game.SelectedGun == GunKind.None && game.ActiveMove == SwordMove.Thrust && game.IsCasting,
                    "A direct sword key can holster a gun and perform the move");

                Ready();
                Keys(Key.X);
                Keys();
                Keys(Key.X);
                check(game.SelectedGun == GunKind.None, "Pressing the equipped gun key again returns to the sword");
                Keys(Key.F2);
                check(game.MouseSwordControls && PlayerPrefs.GetInt(presetKey) == 1,
                    "F2 activates and saves the mouse preset");
                var mouseMoves = new[] { MouseButton.Left, MouseButton.Right, MouseButton.Middle };
                for (int i = 0; i < mouseMoves.Length; i++)
                {
                    Ready();
                    Click(mouseMoves[i]);
                    Up();
                    CheckMove((SwordMove)i, "Mouse preset");
                }
                Ready();
                var fieldRight = new Vector2(game.PracticeCamera.pixelRect.xMax - 100f, center.y);
                check(game.PointerOverHud != null && !game.PointerOverHud(fieldRight),
                    "The former right-side tuning panel area belongs to the field");
                Click(MouseButton.Left, fieldRight);
                Up(fieldRight);
                CheckMove(SwordMove.Horizontal, "A click in the former tuning panel area");

                Ready();
                Keys(Key.Q);
                Keys();
                CheckMove(SwordMove.Wave, "Mouse preset");
                Ready();
                Keys(Key.E);
                Keys();
                CheckMove(SwordMove.Spin, "Mouse preset");

                Ready();
                Click(MouseButton.Left);
                Pump(PracticeGame.SwordHoldSeconds + .01f);
                check(game.IsCharging, "Mouse hold charges the move under that button");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(100f, Screen.height - 45f) });
                Pump();
                check(!game.IsCasting && !game.IsCharging, "Releasing over the HUD cancels a mouse sword charge");
                Ready();
                Click(MouseButton.Back);
                check(game.IsRolling, "Mouse back button starts a ground roll");
                Ready();
                Click(MouseButton.Forward);
                check(game.LastDashDistance > .1f, "Mouse forward button blinks toward the field cursor");

                Ready();
                Keys(Key.F1);
                check(game.ControlsOpen, "F1 opens the control comparison");
                home = hero.position;
                Keys(Key.D, Key.Q);
                Click(MouseButton.Left);
                Up();
                check(hero.position == home && !game.IsCasting && !game.IsCharging,
                    "The control guide freezes the encounter and prevents click-through or keyboard attacks");
                Keys(Key.Escape);
                check(!game.ControlsOpen && !game.IsCasting, "Escape returns from the guide without an attack");

                var padMoves = new[] { GamepadButton.West, GamepadButton.North, GamepadButton.RightShoulder,
                    GamepadButton.RightTrigger, GamepadButton.LeftTrigger };
                for (int i = 0; i < padMoves.Length; i++)
                {
                    Ready();
                    Pad(padMoves[i] switch
                    {
                        GamepadButton.RightTrigger => new GamepadState { rightTrigger = 1f },
                        GamepadButton.LeftTrigger => new GamepadState { leftTrigger = 1f },
                        _ => new GamepadState().WithButton(padMoves[i])
                    });
                    Pad(default);
                    CheckMove((SwordMove)i, "Gamepad");
                }

                Ready();
                home = hero.position;
                Pad(new GamepadState { leftStick = Vector2.left, rightStick = Vector2.up }.WithButton(GamepadButton.LeftStick), .13f);
                check(game.PrefersGamepad && game.IsSprinting && hero.position.x < home.x
                    && Vector3.Dot(hero.forward, Vector3.forward) > .97f,
                    "The left stick can sprint sideways while the right stick aims forward");
                Pad(new GamepadState { leftStick = Vector2.left }, .05f);
                check(Vector3.Dot(hero.forward, Vector3.forward) > .97f,
                    "Releasing the right stick preserves the last aim while strafing");
                Pad(default);
                check(!game.IsSprinting, "Returning the left stick to neutral releases gamepad sprint");

                Ready();
                Pad(new GamepadState().WithButton(GamepadButton.RightStick).WithButton(GamepadButton.DpadRight));
                check(!game.ControlsOpen && game.SelectedGun == GunKind.Pistol,
                    "R3 does not intercept the D-pad weapon action");
                Pad(default);
                home = hero.position;
                Pad(new GamepadState { leftStick = Vector2.left, rightTrigger = 1f }.WithButton(GamepadButton.RightStick), .13f);
                check(!game.ControlsOpen && game.GunShotCount == 1 && hero.position.x < home.x,
                    "R3 leaves movement and firing active when all three inputs are pressed");

                Ready();
                Pad(new GamepadState().WithButton(GamepadButton.DpadRight));
                check(game.SelectedGun == GunKind.Pistol, "Gamepad D-pad right equips the pistol");
                Pad(new GamepadState { rightStick = Vector2.right, leftTrigger = 1f });
                Pad(new GamepadState { rightStick = Vector2.right, leftTrigger = 1f, rightTrigger = 1f });
                check(game.IsGunAiming && game.GunShotCount == 1, "Gamepad can aim and fire the pistol together");
                Pad(new GamepadState().WithButton(GamepadButton.DpadDown));
                check(!game.IsGunAiming && game.IsReloading, "Releasing LT ends aim and D-pad down reloads");
                Pad(new GamepadState().WithButton(GamepadButton.DpadUp));
                check(game.SelectedGun == GunKind.MachineGun, "Gamepad D-pad up equips the machine gun");
                Pad(new GamepadState { rightTrigger = 1f }, .25f);
                check(game.GunShotCount > 2, "Holding the gamepad trigger fires repeated machine gun shots");
                Pad(new GamepadState().WithButton(GamepadButton.DpadLeft));
                check(game.SelectedGun == GunKind.None, "Gamepad D-pad left returns to sword mode");

                Ready();
                Pad(new GamepadState().WithButton(GamepadButton.South));
                check(game.IsAirborne, "Gamepad south button takes off immediately");
                Pad(default);
                Pad(new GamepadState().WithButton(GamepadButton.South));
                check(!game.CanDoubleJump, "The same gamepad button executes the second jump");
                Ready();
                Keys(Key.Space);
                check(game.IsAirborne && !game.JumpHoldActive, "Space jumps on press");
                Ready();
                Keys(Key.T);
                check(game.JumpHoldActive && !game.IsAirborne, "T charges independently");
                Keys();
                check(game.IsAirborne,"T release launches");
                Ready();
                Pad(new GamepadState().WithButton(GamepadButton.Select));
                Pad(new GamepadState().WithButton(GamepadButton.Select).WithButton(GamepadButton.South),.2f);
                check(!game.ControlsOpen && game.JumpHoldActive, "Select plus south charges without opening guide");
                Pad(default);
                check(!game.ControlsOpen && game.IsAirborne, "Chord releases once");
                Ready();
                Pad(new GamepadState { leftStick = Vector2.left }.WithButton(GamepadButton.East));
                check(game.IsRolling, "Gamepad east button rolls in the movement direction");
                Ready();
                Pad(new GamepadState { rightStick = Vector2.right }.WithButton(GamepadButton.LeftShoulder));
                check(game.LastDashDistance > .1f, "Gamepad left shoulder blinks in the aimed direction");
                Pad(new GamepadState().WithButton(GamepadButton.Select));
                Pad(default);
                check(game.ControlsOpen, "Gamepad view button opens its control guide");
                Pad(new GamepadState().WithButton(GamepadButton.North));
                check(game.ControlsOpen && game.MonstersEnabled && !game.IsCasting,
                    "Gamepad north button switches to the slime field inside the guide");
                Pad(new GamepadState().WithButton(GamepadButton.West));
                check(game.ControlsOpen && game.PlayerHealth == PracticeGame.MaxHealth && !game.IsCasting,
                    "Gamepad west button resets the field without an attack inside the guide");
                Pad(new GamepadState().WithButton(GamepadButton.North));
                Pad(new GamepadState().WithButton(GamepadButton.East));
                check(!game.ControlsOpen && !game.IsRolling, "Gamepad back from the guide does not roll");

                Ready();
                Pad(new GamepadState().WithButton(GamepadButton.DpadUp));
                Pad(new GamepadState { rightTrigger = 1f });
                int shots = game.GunShotCount;
                InputSystem.RemoveDevice(pad);
                Pump(.30f);
                check(!game.PrefersGamepad && game.GunShotCount == shots,
                    "Disconnecting a gamepad releases a held rapid-fire trigger");
                Keys(Key.Z);
                check(game.SelectedGun == GunKind.Pistol, "Keyboard control resumes after disconnect");
            }
            finally
            {
                if (pad.added) InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.updateMode = updateMode;
                if (hadPreset) PlayerPrefs.SetInt(presetKey, savedPreset);
                else PlayerPrefs.DeleteKey(presetKey);
                PlayerPrefs.Save();
                game.SetMouseSwordControls(wasMousePreset, false);
                game.SetControlsOpen(false);
                game.SelectMove(SwordMove.Horizontal);
                game.SetMonstersEnabled(hadMonsters);
                game.ResetTrial();
                game.Paused = wasPaused;
            }

            void CheckMove(SwordMove move, string layout)
            {
                check(move == SwordMove.Spin ? game.IsCharging && game.SelectedMove == move
                    : game.IsCasting && game.ActiveMove == move, $"{layout} directly begins {move}");
            }

            void Ready()
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
                if (pad.added) InputSystem.QueueStateEvent(pad, new GamepadState());
                Pump();
                game.SelectMove(SwordMove.Horizontal);
                game.ResetTrial();
                game.Paused = false;
            }
            void Keys(params Key[] keys)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                Pump();
            }
            void Click(MouseButton button, Vector2? at = null)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at ?? pointer }.WithButton(button));
                Pump();
            }
            void Up(Vector2? at = null)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at ?? pointer });
                Pump();
            }
            void Pad(GamepadState state, float dt = PracticeGame.StepSeconds)
            {
                InputSystem.QueueStateEvent(pad, state);
                Pump(dt);
            }
            void Pump(float dt = PracticeGame.StepSeconds)
            {
                InputSystem.Update();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                if (pad.added) pad.MakeCurrent();
                game.TickControls(dt);
            }
        }
    }
}
