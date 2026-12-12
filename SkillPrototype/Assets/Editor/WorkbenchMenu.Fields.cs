using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchChrome
    {
        internal static int IntPopup(string label, int value, string[] labels, int[] values)
        {
            int next = Popup(label, Array.IndexOf(values, value), labels);
            return next >= 0 && next < values.Length ? values[next] : value;
        }

        internal static T EnumPopup<T>(string label, T value) where T : struct, Enum
        {
            var values = (T[])Enum.GetValues(typeof(T));
            var labels = Array.ConvertAll(Enum.GetNames(typeof(T)), ObjectNames.NicifyVariableName);
            int next = Popup(label, Array.IndexOf(values, value), labels);
            return next >= 0 && next < values.Length ? values[next] : value;
        }

        internal static void PropertyField(SerializedProperty property, bool children) =>
            PropertyField(property, new GUIContent(property.displayName, property.tooltip), children);

        internal static void PropertyField(SerializedProperty property, GUIContent label, bool children = false)
        {
            if (property.propertyType != SerializedPropertyType.Enum || property.hasMultipleDifferentValues)
            {
                EditorGUILayout.PropertyField(property, label, children);
                return;
            }
            int index = property.enumValueIndex;
            var labels = property.enumDisplayNames;
            int next = label == GUIContent.none ? Popup(index, labels) : Popup(label.text, index, labels);
            if (next >= 0 && next != index) property.enumValueIndex = next;
        }
    }

    internal sealed partial class WorkbenchMenu
    {
        // Dispatch to the originating IMGUI control so change checks and serialized undo run in their usual pass.
        private const string ChoiceCommand = "BladeLab.MenuChoice";
        private static int choiceId, choiceIndex;
        private static EditorWindow choiceOwner;

        internal static int Pick(Rect rect, int selected, string[] labels, GUIStyle style)
        {
            if (!current) return EditorGUI.Popup(rect, selected, labels, style);
            int id = GUIUtility.GetControlID(ChoiceCommand.GetHashCode(), FocusType.Keyboard, rect);
            var e = Event.current;
            if (choiceOwner == current && id == choiceId && e.type == EventType.ExecuteCommand && e.commandName == ChoiceCommand)
            {
                e.Use();
                if (choiceIndex >= 0 && choiceIndex < labels.Length && choiceIndex != selected && GUI.enabled)
                {
                    selected = choiceIndex;
                    GUI.changed = true;
                }
            }

            var title = selected >= 0 && selected < labels.Length ? labels[selected] : "";
            bool keyboard = GUI.enabled && GUIUtility.keyboardControl == id && e.type == EventType.KeyDown &&
                (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.Space || e.keyCode == KeyCode.DownArrow);
            if (GUI.Button(rect, title, style) || keyboard)
            {
                if (keyboard) e.Use();
                GUIUtility.keyboardControl = id;
                var host = current;
                var menu = new WorkbenchMenu();
                for (int i = 0; i < labels.Length; i++)
                {
                    int index = i;
                    menu.Add(labels[i] ?? "", selected == i, () =>
                    {
                        if (!host) return;
                        choiceOwner = host;
                        choiceId = id;
                        choiceIndex = index;
                        try { host.SendEvent(EditorGUIUtility.CommandEvent(ChoiceCommand)); }
                        finally { choiceOwner = null; }
                    }, literal: true);
                }
                menu.DropDown(rect);
            }
            WorkbenchChrome.PaintCaret(rect);
            return selected;
        }
    }
}
