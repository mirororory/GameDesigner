using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private enum WidgetKind { Button, Value }
        private readonly List<(Rect Bounds, WidgetKind Kind)> padWidgets = new();
        private Gamepad tuningPad;
        private bool collectPadWidgets;
        private Rect? padFocus;
        private bool editingPadValue, activatePadButton;
        private int padAdjustment;
        private Vector2 heldPadDirection;
        private float repeatPadAt;

        private string TuningInputHint => tuningPad != null
            ? editingPadValue ? $"十字键左右微调 · {BackKey} 完成" : $"十字键移动 · {ConfirmKey} 选择 · {BackKey} 回实战"
            : game.PrefersGamepad ? "按右摇杆进入手柄调参" : "滑条可拖动 · 滚轮微调 · Shift 加快";

        private void UpdateTuningNavigation()
        {
            var pad = Gamepad.current;
            if (game.ControlsOpen || (tuningPad != null && !tuningPad.added))
            {
                EndPadTuning();
                return;
            }
            if (pad != null && pad.rightStickButton.wasPressedThisFrame)
            {
                if (tuningPad != null) SetTuningOpen(false);
                else BeginPadTuning(pad);
                return;
            }
            if (tuningPad == null) return;
            if (tuningPad.buttonEast.wasPressedThisFrame)
            {
                if (editingPadValue) editingPadValue = false;
                else
                {
                    game.EndPosePreview();
                    EndPadTuning();
                }
                return;
            }
            if (!padFocus.HasValue || padWidgets.Count == 0) return;
            if (tuningPad.buttonSouth.wasPressedThisFrame)
            {
                var focused = padWidgets.Find(widget => widget.Bounds == padFocus.Value);
                if (focused.Kind == WidgetKind.Value) editingPadValue = !editingPadValue;
                else activatePadButton = true;
                return;
            }

            Vector2 direction = ReadTuningDirection();
            if (editingPadValue)
                padAdjustment += (int)direction.x;
            else if (direction != Vector2.zero)
                MovePadFocus(direction);
        }

        private Vector2 ReadTuningDirection()
        {
            Vector2 dpad = tuningPad.dpad.ReadValue();
            Vector2 direction = dpad.x != 0 ? new Vector2(Mathf.Sign(dpad.x), 0) : new Vector2(0, -dpad.y);
            bool justPressed = direction != heldPadDirection;
            heldPadDirection = direction;
            if (direction == Vector2.zero || !justPressed && Time.unscaledTime < repeatPadAt)
                return Vector2.zero;
            repeatPadAt = Time.unscaledTime + (justPressed ? .32f : .10f);
            return direction;
        }

        private void BeginPadTuning(Gamepad pad)
        {
            SetTuningOpen(true);
            tuningPad = pad;
            game.SetTuningInputCapture(true);
            padFocus = null;
        }

        private void EndPadTuning()
        {
            if (tuningPad == null) return;
            tuningPad = null;
            padFocus = null;
            editingPadValue = activatePadButton = false;
            padAdjustment = 0;
            heldPadDirection = Vector2.zero;
            padWidgets.Clear();
            game.SetTuningInputCapture(false);
        }

        private void MovePadFocus(Vector2 direction)
        {
            Vector2 current = padFocus.Value.center;
            float nearest = float.PositiveInfinity;
            Rect best = padFocus.Value;
            foreach (var widget in padWidgets)
            {
                Vector2 offset = widget.Bounds.center - current;
                float along = Vector2.Dot(offset, direction);
                if (along <= .1f) continue;
                float across = Mathf.Abs(direction.x * offset.y - direction.y * offset.x);
                float score = along + across * 2.5f;
                if (score >= nearest) continue;
                nearest = score;
                best = widget.Bounds;
            }
            padFocus = best;
        }

        private void BeginPadWidgets()
        {
            collectPadWidgets = tuningPad != null && Event.current.type == EventType.Repaint;
            if (collectPadWidgets) padWidgets.Clear();
        }

        private void EndPadWidgets(Rect panel)
        {
            if (!collectPadWidgets) return;
            collectPadWidgets = false;
            if (tuningPad == null || padWidgets.Count == 0) return;
            if (!padFocus.HasValue || !padWidgets.Exists(widget => widget.Bounds == padFocus.Value))
            {
                var home = At(panel, 15 + 79 * (int)page, 48, page == TuningPage.Arena ? 75 : 76, 31);
                padFocus = padWidgets.Exists(widget => widget.Bounds == home) ? home : padWidgets[0].Bounds;
                editingPadValue = false;
            }
            Rect frame = padFocus.Value;
            var color = editingPadValue ? Cyan : Amber;
            Fill(new Rect(frame.x - 2, frame.y - 2, frame.width + 4, 2), color);
            Fill(new Rect(frame.x - 2, frame.yMax, frame.width + 4, 2), color);
            Fill(new Rect(frame.x - 2, frame.y, 2, frame.height), color);
            Fill(new Rect(frame.xMax, frame.y, 2, frame.height), color);
        }

        private bool RegisterPadWidget(Rect bounds, WidgetKind kind)
        {
            if (!collectPadWidgets || tuningPad == null || !GUI.enabled) return false;
            padWidgets.Add((bounds, kind));
            return padFocus == bounds;
        }

        private int ConsumePadAdjustment(Rect bounds)
        {
            if (!RegisterPadWidget(bounds, WidgetKind.Value) || !editingPadValue) return 0;
            int value = padAdjustment;
            padAdjustment = 0;
            return value;
        }

        private float NudgeSlider(Rect row, float value, float min, float max, float increment)
        {
            int steps = ConsumePadAdjustment(row);
            var input = Event.current;
            if (GUI.enabled && input.type == EventType.ScrollWheel && row.Contains(input.mousePosition) && input.delta.y != 0f)
            {
                steps = input.delta.y < 0f ? 1 : -1;
                if (input.shift) steps *= 5;
                input.Use();
            }
            if (steps == 0) return value;
            float next = Mathf.Clamp(value + steps * increment, min, max);
            if (!Mathf.Approximately(next, value)) GUI.changed = true;
            return next;
        }
    }
}
