using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        private static readonly string[] DefaultLayerNames = { "默认", "地形", "装饰", "交互", "敌人" };
        [SerializeField] private bool groupByEncounter;
        [SerializeField] private int soloLayer = -1;
        [SerializeField] private string soloLayout;
        [SerializeField] private string checkedLayout;
        [SerializeField] private List<string> checkedElements = new List<string>();

        private string LayoutGuid => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(layoutSource));
        private string LayerPreference(string key) => "BladeLab.Level." + LayoutGuid + "." + key;
        private int HiddenLayers => EditorPrefs.GetInt(LayerPreference("hidden"), 0);
        private int LockedLayers => EditorPrefs.GetInt(LayerPreference("locked"), 0);
        private static int LayerBit(LevelWorkLayer layer) => 1 << (int)layer;

        private bool IsLayerVisible(LevelWorkLayer layer) => soloLayer >= 0 && soloLayout == LayoutGuid
            ? soloLayer == (int)layer : (HiddenLayers & LayerBit(layer)) == 0;

        private bool CanEditElement(LevelElement element) => IsLayerVisible(element.WorkLayer) &&
            (LockedLayers & LayerBit(element.WorkLayer)) == 0;

        private string[] LayerNames()
        {
            string[] names = (string[])DefaultLayerNames.Clone();
            string[] savedNames = layout.Data?.LayerNames ?? Array.Empty<string>();
            for (int i = 0; i < names.Length && i < savedNames.Length; i++)
                if (!string.IsNullOrWhiteSpace(savedNames[i])) names[i] = savedNames[i];
            return names;
        }

        private void SelectElement(string id, bool addToSelection)
        {
            if (checkedLayout != LayoutGuid)
            {
                checkedLayout = LayoutGuid;
                checkedElements.Clear();
            }
            if (addToSelection)
            {
                if (!checkedElements.Remove(id)) checkedElements.Add(id);
            }
            selectedId = id;
            SceneView.RepaintAll();
        }

        private void DrawLayerAndEncounterList()
        {
            if (checkedLayout != LayoutGuid)
            {
                checkedLayout = LayoutGuid;
                checkedElements.Clear();
            }
            groupByEncounter = WorkbenchChrome.Segments(groupByEncounter ? 1 : 0, new[] { "按图层", "按遭遇" }, WorkbenchChrome.Toggle) == 1;
            if (groupByEncounter)
            {
                LevelElement[] encounters = Elements.Where(e => e.Kind == LevelElementKind.Encounter).ToArray();
                foreach (LevelElement encounter in encounters)
                    if (DrawGroupFoldout("encounter.id." + encounter.Id, encounter.DisplayName))
                        foreach (LevelElement e in Elements.Where(e => e.Id == encounter.Id || e.EncounterId == encounter.Id))
                            DrawElementRow(e);
                if (DrawGroupFoldout("encounter.none", "未关联"))
                    foreach (LevelElement e in Elements.Where(e => e.Kind != LevelElementKind.Encounter &&
                        !encounters.Any(encounter => encounter.Id == e.EncounterId)))
                        DrawElementRow(e);
                return;
            }

            string[] names = LayerNames();
            for (int i = 0; i < names.Length; i++)
            {
                LevelWorkLayer layer = (LevelWorkLayer)i;
                string key = "layer." + i;
                bool expanded;
                using (new EditorGUILayout.HorizontalScope())
                {
                    expanded = DrawGroupFoldout(key, names[i]);
                    bool visible = (HiddenLayers & LayerBit(layer)) == 0;
                    bool isLocked = (LockedLayers & LayerBit(layer)) != 0;
                    bool solo = soloLayout == LayoutGuid && soloLayer == i;
                    if (GUILayout.Button(visible ? "隐藏" : "显示", WorkbenchChrome.Small))
                        SetLayerBit("hidden", HiddenLayers, layer);
                    if (GUILayout.Button(isLocked ? "解锁" : "锁定", WorkbenchChrome.Small))
                        SetLayerBit("locked", LockedLayers, layer);
                    if (GUILayout.Button(solo ? "还原" : "独显", WorkbenchChrome.Small))
                    {
                        soloLayout = LayoutGuid;
                        soloLayer = solo ? -1 : i;
                        SceneView.RepaintAll();
                    }
                }
                if (!expanded) continue;
                string name = EditorGUILayout.DelayedTextField("图层名称", names[i], WorkbenchChrome.Field);
                if (!string.IsNullOrWhiteSpace(name) && name != names[i])
                {
                    var changed = layout.Data?.Copy() ?? new LevelLayoutData();
                    changed.LayerNames = (string[])names.Clone();
                    changed.LayerNames[i] = name.Trim();
                    WriteData(changed, "重命名工作图层");
                }
                foreach (LevelElement e in Elements.Where(e => e.WorkLayer == layer))
                    DrawElementRow(e);
            }
        }

        private bool DrawGroupFoldout(string key, string label)
        {
            string preference = LayerPreference(key);
            bool expanded = EditorPrefs.GetBool(preference, true);
            bool next = EditorGUILayout.Foldout(expanded, label, true, WorkbenchChrome.Foldout);
            if (expanded != next) EditorPrefs.SetBool(preference, next);
            return next;
        }

        private void SetLayerBit(string setting, int mask, LevelWorkLayer layer)
        {
            EditorPrefs.SetInt(LayerPreference(setting), mask ^ LayerBit(layer));
            SceneView.RepaintAll();
        }

        private void DrawElementRow(LevelElement element)
        {
            if (!IsLayerVisible(element.WorkLayer)) return;
            using var row = new EditorGUILayout.HorizontalScope();
            using var scope = new EditorGUI.DisabledScope(!CanEditElement(element));
            bool included = checkedElements.Contains(element.Id);
            if (EditorGUILayout.Toggle(included, GUILayout.Width(20)) != included)
                SelectElement(element.Id, true);
            string label = element.DisplayName + (CanEditElement(element) ? "" : " · 已锁定");
            if (GUILayout.Toggle(selectedId == element.Id, label, WorkbenchChrome.Small) && selectedId != element.Id)
                SelectElement(element.Id, false);
        }
    }
}
