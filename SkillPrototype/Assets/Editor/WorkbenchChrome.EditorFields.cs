using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchChrome
    {
        // SerializedProperty, Vector3 and Slider draw child fields without a style parameter.
        // Only swap their paint states during the host repaint, never layout or input.
        private static EditorFieldPaint editorPaint;

        internal static IDisposable PaintEditorFields()
        {
            if (Event.current.type != EventType.Repaint) return null;
            if (editorPaint == null || !editorPaint.MatchesSkin)
                editorPaint = new EditorFieldPaint();
            return editorPaint.Begin();
        }

        private sealed class EditorFieldPaint : IDisposable
        {
            private readonly GUISkin skin = GUI.skin;
            private readonly bool dark = EditorGUIUtility.isProSkin;
            private readonly List<(GUIStyle target, GUIStyle original, GUIStyle themed)> fields = new();
            private int depth;

            internal bool MatchesSkin => dark == EditorGUIUtility.isProSkin && skin == GUI.skin;

            internal EditorFieldPaint()
            {
                var p = Colors;
                var input = Current.Number;
                Add(EditorStyles.numberField, input);
                Add(EditorStyles.textField, input);
                Add(EditorStyles.textArea, input);
                Add(EditorStyles.objectField, input);
                Add(EditorStyles.toolbarSearchField, input);
                Add(EditorStyles.popup, MarkedField(p, false));
                Add(EditorStyles.toggle, MarkedField(p, true));
                var picker = skin.FindStyle("ObjectFieldButton");
                if (picker != null) Add(picker, PickerButton(p));
                Add(EditorStyles.foldoutHeader, ListHeader(p));
                // The editor places its two-point rail at the top of the thumb's hit area.
                var track = new GUIStyle { border = new RectOffset(3, 3, 0, 0), overflow = new RectOffset(0, 0, -7, 7) };
                var rail = Patch(p.SelectedBorder, p.SelectedBorder, radius: 5f);
                State(track.normal, rail, p.Text);
                State(track.hover, rail, p.Text);
                State(track.active, rail, p.Text);
                Add(skin.horizontalSlider, track);
                Add(skin.horizontalSliderThumb, Current.Thumb);
            }

            private void Add(GUIStyle target, GUIStyle themed)
            {
                foreach (var entry in fields)
                    if (entry.target == target) return;
                fields.Add((target, new GUIStyle(target), themed));
            }

            internal EditorFieldPaint Begin()
            {
                if (depth++ != 0) return this;
                foreach (var field in fields) CopyPaint(field.target, field.themed);
                return this;
            }

            public void Dispose()
            {
                if (--depth != 0) return;
                foreach (var field in fields) CopyPaint(field.target, field.original);
            }

            private static void CopyPaint(GUIStyle target, GUIStyle source)
            {
                target.name = source.name;
                target.border = source.border;
                target.overflow = source.overflow;
                target.normal = source.normal;
                target.hover = source.hover;
                target.active = source.active;
                target.focused = source.focused;
                target.onNormal = source.onNormal;
                target.onHover = source.onHover;
                target.onActive = source.onActive;
                target.onFocused = source.onFocused;
            }
        }

        private static GUIStyle ListHeader(Palette p)
        {
            // Unity includes the disclosure arrow in the header background.
            Texture2D Header(bool open, Color fill)
            {
                const int size = 18;
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int along = open ? 17 - y : x;
                    int across = open ? x : y;
                    bool arrow = along >= 7 && along <= 10 && Mathf.Abs(across - 8) <= 10 - along;
                    pixels[y * size + x] = arrow ? p.Muted : fill;
                }
                return ControlTexture(size, pixels);
            }
            var style = new GUIStyle { border = new RectOffset(16, 0, 0, 0) };
            State(style.normal, Header(false, p.Bar), p.Text);
            State(style.onNormal, Header(true, p.Bar), p.Text);
            State(style.hover, Header(false, p.Hover), p.Text);
            State(style.onHover, Header(true, p.Hover), p.Text);
            return style;
        }

        private static GUIStyle PickerButton(Palette p)
        {
            const int size = 18;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2(x - 8.5f, y - 8.5f).magnitude;
                float ink = Mathf.Clamp01(Mathf.Max(1.9f - r, 1.15f - Mathf.Abs(r - 4.8f)));
                pixels[y * size + x] = Color.Lerp(Color.clear, p.Muted, ink);
            }
            var style = new GUIStyle();
            State(style.normal, ControlTexture(size, pixels), p.Text);
            return style;
        }

        // The check occupies a fixed left slice. A popup stretches only before its caret.
        private static GUIStyle MarkedField(Palette p, bool toggle)
        {
            var style = new GUIStyle
            {
                border = toggle ? new RectOffset(16, 0, 16, 0) : new RectOffset(4, 14, 4, 4),
                overflow = toggle ? new RectOffset(0, 0, -1, 0) : new RectOffset()
            };
            Texture2D Mark(Color fill, Color outline, bool check = false)
            {
                int size = toggle ? 17 : 19;
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var pt = new Vector2(x + .5f, y + .5f);
                    float half = toggle ? 7f : size * .5f;
                    var d = pt - Vector2.one * (toggle ? 8f : half);
                    var edge = new Vector2(Mathf.Abs(d.x), Mathf.Abs(d.y)) - Vector2.one * (half - 3);
                    float distance = Vector2.Max(edge, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(edge.x, edge.y), 0f) - 3;
                    var color = Color.Lerp(outline, fill, Mathf.Clamp01(-distance - .5f));
                    color.a *= Mathf.Clamp01(.5f - distance);
                    if (check)
                    {
                        var bend = new Vector2(7, 5);
                        float stroke = Mathf.Min(Stroke(pt, new Vector2(4, 8), bend), Stroke(pt, bend, new Vector2(12, 11)));
                        color = Color.Lerp(color, p.Ink, Mathf.Clamp01(1.4f - stroke));
                    }
                    else if (!toggle && y >= 8 && y <= 10 && Mathf.Abs(x - 11) <= y - 7)
                        color = p.Muted;
                    pixels[y * size + x] = color;
                }
                return ControlTexture(size, pixels);
            }

            var normal = Mark(p.Well, toggle ? p.SelectedBorder : p.Border);
            var focus = Mark(p.Well, p.Accent);
            var on = toggle ? Mark(p.Accent, p.Accent, true) : normal;
            var onFocus = toggle ? Mark(p.Accent, p.Text, true) : focus;
            State(style.normal, normal, p.Text);
            State(style.hover, focus, p.Text);
            State(style.active, focus, p.Text);
            State(style.focused, focus, p.Text);
            State(style.onNormal, on, p.Text);
            State(style.onHover, onFocus, p.Text);
            State(style.onActive, onFocus, p.Text);
            State(style.onFocused, onFocus, p.Text);
            return style;
        }

        private static float Stroke(Vector2 point, Vector2 a, Vector2 b)
        {
            var line = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, line) / line.sqrMagnitude);
            return (point - a - line * t).magnitude;
        }
    }
}
