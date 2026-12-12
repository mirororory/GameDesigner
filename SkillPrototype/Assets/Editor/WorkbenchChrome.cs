using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchChrome
    {
        internal const float ControlHeight = 22f;
        internal const float BarHeight = 25f;
        private const int Inset = 6;
        private const int PixelsPerPoint = 1;

        internal static Rect ScreenBounds(Rect local)
        {
            var min = GUIUtility.GUIToScreenPoint(local.min);
            var max = GUIUtility.GUIToScreenPoint(local.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static readonly Palette Dark = new Palette(
            0x191f28, 0x1e252e, 0x222b36, 0x33404d, 0xe7eff8, 0xaebdcd,
            0x9bd3fa, 0x142939, 0x2b4156, 0x557592, 0x344354, 0x342a33, 0xffbac1);
        private static readonly Palette Light = new Palette(
            0xe4eaf1, 0xf3f6fa, 0xeaf0f7, 0xb4c1ce, 0x182a3b, 0x3f5469,
            0x24628d, 0xffffff, 0xd1e4f5, 0x4f779a, 0xdce8f4, 0xffe8e8, 0x881d34);

        private static Styles darkStyles, lightStyles;
        private static Palette Colors => EditorGUIUtility.isProSkin ? Dark : Light;
        private static Styles Current => EditorGUIUtility.isProSkin
            ? darkStyles ??= new Styles(Dark)
            : lightStyles ??= new Styles(Light);

        internal static Color Surface => Colors.Panel;
        internal static Color Recess => Colors.Well;
        internal static Color BarColor => Colors.Bar;
        internal static Color Divider => Colors.Border;
        internal static Color Accent => Colors.Accent;
        internal static Color Text => Colors.Text;
        internal static Color MenuSurface => EditorGUIUtility.isProSkin ? (Color)new Color32(37, 47, 59, 255) : Color.white;
        internal static Color MenuHover => Colors.Hover;
        internal static Color MenuSelected => Colors.Selected;
        internal static Color MenuMuted => Colors.Muted;
        internal static Color MenuDanger => Colors.DangerText;
        internal static GUIStyle Bar => Current.Bar;
        internal static GUIStyle Button => Current.Button;
        internal static GUIStyle Primary => Current.Primary;
        internal static GUIStyle Secondary => Current.Secondary;
        internal static GUIStyle Toggle => Current.Toggle;
        internal static GUIStyle Tab => Current.Tab;
        internal static GUIStyle Row => Current.Row;
        internal static GUIStyle Standard => Current.Standard;
        internal static GUIStyle Small => Current.Small;
        internal static GUIStyle Compact => Current.Compact;
        internal static GUIStyle Card => Current.Card;
        internal static GUIStyle Panel => Current.Panel;
        internal static GUIStyle Hint => Current.Hint;
        internal static GUIStyle BarLabel => Current.BarLabel;
        internal static GUIStyle TabTitle => Current.TabTitle;
        internal static GUIStyle ShortTitle => Current.ShortTitle;
        internal static GUIStyle FrameNumber => Current.FrameNumber;
        internal static GUIStyle Danger => Current.Danger;
        internal static GUIStyle Field => Current.Field;
        internal static GUIStyle Number => Current.Number;
        internal static GUIStyle TextArea => Current.TextArea;
        internal static GUIStyle Foldout => Current.Foldout(Colors.Text);

        internal static void Paint(Rect rect, Color color)
        {
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(rect, color);
        }

        private const int TabRadius = 8;

        // Use the same GUIStyle rasterization and vertical bounds for both layers.
        // DrawRect can round the bottom edge differently at fractional display scales.
        internal static void PaintTabRail(Rect rect) =>
            Current.TabRail.Draw(rect, GUIContent.none, false, false, false, false);

        internal static void PaintActiveTab(Rect rect)
        {
            rect.xMin -= TabRadius;
            rect.xMax += TabRadius;
            Current.ActiveTab.Draw(rect, GUIContent.none, false, false, false, false);
        }

        internal static void PaintFloatingSurface(Rect rect, bool focused)
        {
            if (Event.current.type != EventType.Repaint) return;
            Current.FloatShadow.Draw(new Rect(rect.x - 2f, rect.y + 4f, rect.width + 4f, rect.height + 1f),
                GUIContent.none, false, false, false, false);
            var skin = focused ? Current.FloatFocus : Current.FloatSurface;
            skin.Draw(rect, GUIContent.none, false, false, false, false);
        }

        internal static void Separate()
        {
            var rect = GUILayoutUtility.GetRect(GUIContent.none, BarLabel, GUILayout.Width(5f));
            Paint(new Rect(rect.center.x, rect.y + 5f, 1f, rect.height - 10f), Divider);
        }

        internal static int Segments(int selected, string[] labels, GUIStyle style)
        {
            using var group = new GUILayout.HorizontalScope();
            int next = selected;
            for (int i = 0; i < labels.Length; i++)
                if (GUILayout.Toggle(i == selected, labels[i], style) && i != selected)
                    next = i;
            return next;
        }

        internal static int Popup(int selected, string[] labels, params GUILayoutOption[] options)
        {
            var style = Current.Popup;
            string label = selected >= 0 && selected < labels.Length ? labels[selected] : string.Empty;
            var rect = GUILayoutUtility.GetRect(new GUIContent(label), style, options);
            return WorkbenchMenu.Pick(rect, selected, labels, Current.Popup);
        }

        internal static int Popup(string label, int selected, string[] labels, params GUILayoutOption[] options)
        {
            var rect = EditorGUILayout.GetControlRect(true, ControlHeight, Current.Popup, options);
            rect = EditorGUI.PrefixLabel(rect, new GUIContent(label));
            return WorkbenchMenu.Pick(rect, selected, labels, Current.Popup);
        }

        internal static string Search(string value, string hint, string controlName, params GUILayoutOption[] options)
        {
            var rect = EditorGUILayout.GetControlRect(false, ControlHeight, Field, options);
            GUI.SetNextControlName(controlName);
            string next = EditorGUI.TextField(rect, value, Field);
            if (string.IsNullOrEmpty(next) && GUI.GetNameOfFocusedControl() != controlName)
                GUI.Label(new Rect(rect.x + 6, rect.y, rect.width - 12, rect.height), hint, Hint);
            return next;
        }

        internal static float Slider(float value, float min, float max, params GUILayoutOption[] options)
            => GUILayout.HorizontalSlider(value, min, max, Current.Slider, Current.Thumb, options);

        internal static bool DropDown(Rect rect, GUIContent content)
        {
            bool open = GUI.Button(rect, content, Current.Popup);
            PaintCaret(rect);
            if (open) WorkbenchMenu.AnchorNextMenu(rect);
            return open;
        }

        internal static Rect DropDownRect(GUIContent content, params GUILayoutOption[] options)
            => GUILayoutUtility.GetRect(content, Current.Popup, options);

        internal static void PaintCaret(Rect rect)
        {
            var color = Colors.Muted;
            if (!GUI.enabled) color.a *= .5f;
            float x = rect.xMax - 11f, y = Mathf.Floor(rect.center.y - 1f);
            Paint(new Rect(x, y, 7f, 1f), color);
            Paint(new Rect(x + 1f, y + 1f, 5f, 1f), color);
            Paint(new Rect(x + 2f, y + 2f, 3f, 1f), color);
        }

        private readonly struct Palette
        {
            internal readonly Color Well, Panel, Bar, Border, Text, Muted, Accent, Ink, Selected, SelectedBorder, Hover, Danger, DangerText;

            internal Palette(uint well, uint panel, uint bar, uint border, uint text, uint muted,
                uint accent, uint ink, uint selected, uint selectedBorder, uint hover, uint danger, uint dangerText)
            {
                Well = Hex(well); Panel = Hex(panel); Bar = Hex(bar); Border = Hex(border);
                Text = Hex(text); Muted = Hex(muted); Accent = Hex(accent); Ink = Hex(ink);
                Selected = Hex(selected); SelectedBorder = Hex(selectedBorder);
                Hover = Hex(hover); Danger = Hex(danger); DangerText = Hex(dangerText);
            }

            private static Color Hex(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        private sealed class Styles
        {
            internal readonly GUIStyle Bar, Button, Primary, Secondary, Toggle, Tab, Row, Danger, Field, Popup;
            internal readonly GUIStyle Standard, Small, Compact, Card, Panel, Hint, Number, TextArea, Slider, Thumb;
            internal readonly GUIStyle FloatSurface, FloatFocus, FloatShadow;
            internal readonly GUIStyle TabTitle, ShortTitle, BarLabel, FrameNumber, ActiveTab, TabRail;
            private GUIStyle foldout;

            internal Styles(Palette p)
            {
                var hover = Patch(p.Hover, p.Border);
                var active = Patch(p.Selected, p.SelectedBorder);
                var focus = Patch(p.Hover, p.Accent);
                var selectedFocus = Patch(p.Selected, p.Accent);
                var selectedTab = Patch(p.Hover, p.Hover, radius: 5f);
                var ghost = Control(null, p.Text);
                State(ghost.hover, hover, p.Text);
                State(ghost.active, active, p.Text);
                State(ghost.focused, focus, p.Text);
                State(ghost.onNormal, active, p.Text);
                State(ghost.onHover, selectedFocus, p.Text);
                State(ghost.onActive, selectedFocus, p.Text);
                State(ghost.onFocused, selectedFocus, p.Text);

                Button = ghost;
                Secondary = WithSurface(ghost, Patch(p.Hover, p.SelectedBorder), p.Text);
                Toggle = WithSurface(ghost, Patch(p.Panel, p.Border), p.Text);
                Tab = new GUIStyle(ghost);
                Tab.name = "BladeLabTab";
                State(Tab.onNormal, selectedTab, p.Text);
                State(Tab.onHover, selectedTab, p.Text);
                State(Tab.onFocused, selectedTab, p.Text);
                State(Tab.onActive, selectedTab, p.Text);
                Row = new GUIStyle(ghost) { alignment = TextAnchor.MiddleLeft, stretchWidth = true, clipping = TextClipping.Clip };
                Danger = WithSurface(ghost, Patch(p.Danger, p.DangerText), p.DangerText);
                State(Danger.hover, Patch(Color.Lerp(p.Danger, p.DangerText, .14f), p.DangerText), p.DangerText);
                Primary = WithSurface(ghost, Patch(p.Accent, p.Accent), p.Ink);
                Primary.fontStyle = FontStyle.Bold;
                State(Primary.hover, Patch(Color.Lerp(p.Accent, p.Ink, .15f), p.Accent), p.Ink);
                State(Primary.active, Patch(Color.Lerp(p.Accent, p.Ink, .24f), p.Accent), p.Ink);
                State(Primary.focused, Patch(p.Accent, p.Ink), p.Ink);
                Standard = new GUIStyle(Secondary) { stretchWidth = true };
                Small = new GUIStyle(Toggle) { fixedHeight = 18f, fontSize = 11, stretchWidth = true };
                Compact = new GUIStyle(ghost) { fixedHeight = 19f };
                Card = new GUIStyle(Toggle) { fixedHeight = 0f, stretchWidth = true, padding = new RectOffset(8, 8, 6, 6) };
                Panel = new GUIStyle(Card);
                State(Panel.normal, Patch(p.Panel, p.Border, radius: 0f), p.Text);
                FloatSurface = new GUIStyle { border = Insets() };
                State(FloatSurface.normal, Patch(p.Panel, p.Border, radius: 6f), p.Text);
                FloatFocus = new GUIStyle(FloatSurface);
                State(FloatFocus.normal, Patch(p.Panel, p.SelectedBorder, radius: 6f), p.Text);
                FloatShadow = new GUIStyle(FloatSurface);
                var shadow = new Color(0f, 0f, 0f, .16f);
                State(FloatShadow.normal, Patch(shadow, shadow, radius: 6f), p.Text);
                Hint = new GUIStyle { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, fontSize = 11 };
                Hint.normal.textColor = p.Muted;
                BarLabel = new GUIStyle(Hint) { fixedHeight = ControlHeight, margin = new RectOffset(1, 1, 1, 1) };
                TabTitle = new GUIStyle(Hint) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                TabTitle.normal.textColor = p.Text;
                ShortTitle = new GUIStyle(TabTitle) { fontSize = 11 };
                ActiveTab = new GUIStyle
                {
                    border = new RectOffset(2 * TabRadius, 2 * TabRadius, TabRadius, TabRadius + 1)
                };
                var tabFill = Color.Lerp(p.Bar, p.Text, .075f);
                ActiveTab.normal.background = TabSilhouette(tabFill, 1);
                ActiveTab.normal.scaledBackgrounds = new[] { TabSilhouette(tabFill, 2) };
                var rail = ControlTexture(2, new[] { tabFill, tabFill, p.Well, p.Well });
                rail.filterMode = FilterMode.Point;
                TabRail = new GUIStyle { border = new RectOffset(0, 0, 0, 1) };
                TabRail.normal.background = rail;
                Slider = new GUIStyle { fixedHeight = 14f, stretchWidth = true, border = Insets(), margin = new RectOffset(3, 3, 4, 4) };
                State(Slider.normal, Patch(p.Well, p.Border, radius: 2f, verticalInset: 4f), p.Text);
                Thumb = new GUIStyle { fixedWidth = 13f, fixedHeight = 14f, border = Insets() };
                State(Thumb.normal, Patch(p.Accent, p.Accent), p.Ink);
                State(Thumb.hover, Patch(Color.Lerp(p.Accent, p.Text, .25f), p.Accent), p.Ink);
                State(Thumb.active, Patch(p.Accent, p.SelectedBorder), p.Ink);

                Bar = new GUIStyle
                {
                    padding = new RectOffset(4, 4, 1, 1),
                    margin = new RectOffset(),
                    stretchWidth = true
                };
                State(Bar.normal, Patch(p.Bar, p.Bar, radius: 0f), p.Text);
                Field = new GUIStyle
                {
                    fixedHeight = ControlHeight, border = Insets(), padding = new RectOffset(6, 6, 2, 2),
                    fontSize = 12, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, stretchWidth = true
                };
                State(Field.normal, Patch(p.Well, p.Border), p.Text);
                State(Field.hover, Patch(p.Well, p.SelectedBorder), p.Text);
                State(Field.focused, Patch(p.Well, p.Accent), p.Text);
                Number = new GUIStyle(Field) { fixedHeight = 18f, padding = new RectOffset(5, 5, 1, 1) };
                FrameNumber = new GUIStyle(Field) { alignment = TextAnchor.MiddleCenter, margin = BarLabel.margin, padding = new RectOffset(3, 3, 0, 0) };
                TextArea = new GUIStyle(Field) { fixedHeight = 0f, alignment = TextAnchor.UpperLeft, wordWrap = true };
                Popup = WithSurface(ghost, Patch(p.Well, p.Border), p.Text);
                Popup.alignment = TextAnchor.MiddleLeft;
                Popup.padding.right = 17;
                Popup.clipping = TextClipping.Clip;
            }

            internal GUIStyle Foldout(Color textColor)
            {
                if (foldout != null) return foldout;
                foldout = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
                foldout.normal.textColor = foldout.onNormal.textColor = textColor;
                return foldout;
            }

            private static GUIStyle Control(Texture2D background, Color text)
            {
                var style = new GUIStyle
                {
                    fixedHeight = ControlHeight, margin = new RectOffset(1, 1, 1, 1), padding = new RectOffset(6, 6, 0, 0),
                    border = Insets(), stretchWidth = false, alignment = TextAnchor.MiddleCenter, fontSize = 12
                };
                State(style.normal, background, text);
                return style;
            }

            private static GUIStyle WithSurface(GUIStyle source, Texture2D texture, Color text)
            {
                var style = new GUIStyle(source);
                State(style.normal, texture, text);
                return style;
            }
        }

        private static RectOffset Insets() => new RectOffset(Inset, Inset, Inset, Inset);

        private static void State(GUIStyleState state, Texture2D texture, Color text)
        {
            state.background = texture;
            state.scaledBackgrounds = System.Array.Empty<Texture2D>();
            state.textColor = text;
        }

        // Mirror the two sides in one nine-sliced mask. The lower arc is tangent
        // to the one-point rule, which remains visible through transparent pixels.
        private static Texture2D TabSilhouette(Color fill, int scale)
        {
            int radius = TabRadius * scale;
            int size = (4 * TabRadius + 1) * scale;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float side = Mathf.Min(x, size - 1 - x) + .5f;
                float top = size - y - .5f, bottom = y + .5f - scale;
                float inside = side - radius;
                if (top < radius && side < 2 * radius)
                    inside = radius - new Vector2(side - 2 * radius, top - radius).magnitude;
                else if (bottom < radius)
                    inside = new Vector2(side, bottom - radius).magnitude - radius;
                fill.a = Mathf.Clamp01(inside + .5f);
                pixels[y * size + x] = fill;
            }
            return ControlTexture(size, pixels);
        }

        private static Texture2D Patch(Color fill, Color border, float radius = 4f, float verticalInset = 0f)
        {
            int size = (2 * Inset + 1) * PixelsPerPoint;
            var pixels = new Color[size * size];
            float half = size * .5f;
            float r = radius * PixelsPerPoint;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var edge = new Vector2(Mathf.Abs(x + .5f - half) - half + r,
                    Mathf.Abs(y + .5f - half) - half + r + verticalInset * PixelsPerPoint);
                float distance = Vector2.Max(edge, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(edge.x, edge.y), 0f) - r;
                var color = Color.Lerp(border, fill, Mathf.Clamp01(-distance - PixelsPerPoint + .5f));
                color.a *= Mathf.Clamp01(.5f - distance);
                pixels[y * size + x] = color;
            }
            return ControlTexture(size, pixels);
        }

        private static Texture2D ControlTexture(int size, Color[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                name = "Blade Lab control"
            };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
