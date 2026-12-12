using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private SlashDefinition resourceAction;
        [SerializeField] private SlashSettings resourceBase;
        private WorkbenchDraft coreDraft;
        private readonly Dictionary<SlashDefinition, WorkbenchDraft> actionDrafts = new Dictionary<SlashDefinition, WorkbenchDraft>();
        private void DrawResourceActions()
        {
            if (!Sword) return;
            EditorGUILayout.Space(8);
            GUILayout.Label("动作资产", EditorStyles.miniBoldLabel);
            var choice = (SlashDefinition)EditorGUILayout.ObjectField(resourceAction, typeof(SlashDefinition), false);
            if (choice != resourceAction && ResolvePoseDraft())
            {
                if (choice) SelectResourceAction(choice);
                else { RecordNavigation(); LeaveResourceAction(); }
            }
            if (resourceAction) GUILayout.Label(resourceAction.name, EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("新建 / 复制动作", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true)))
            {
                var menu = new WorkbenchMenu();
                for (int i = 0; i <= 4; i++)
                {
                    int template = i;
                    menu.AddItem(new GUIContent(SwordMoves.Label((SwordMove)i) + "模板"), false, () => CreateResourceAction(template));
                }
                AddArcExampleMenu(menu);
                menu.ShowAsContext();
            }
            if (presentation.SwordEquipment && GUILayout.Button("为当前武器创建变体", WorkbenchChrome.Button, GUILayout.ExpandWidth(true))) CreateResourceAction(action, true);
            if (GUILayout.Button("装备与动作集", WorkbenchChrome.Button, GUILayout.ExpandWidth(true)))
                OpenEquipmentSettings();
        }

        private void OpenEquipmentSettings()
        {
            config = 7;
            OpenFloatingPage(1);
        }

        private void SelectResourceAction(SlashDefinition definition)
        {
            var library = WorkbenchDraft.Library;
            int existing = library ? Array.IndexOf(library.swords, definition) : -1;
            if (existing >= 0)
            {
                FocusAction(Actions[existing], seconds);
                return;
            }
            if (resourceAction == definition) { SwitchPage(0); return; }
            RecordNavigation();
            if (!LeaveResourceAction()) return;
            action = (int)definition.Template;
            SwitchPage(0, remember: false);
            seconds = 0; viewLength = 0; selectedItems.Clear();
            hasSelected = false;
            rememberedTimelineMark = null;
            resourceBase = draft.Data.Get((SwordMove)action);
            resourceAction = definition;
            if (!actionDrafts.TryGetValue(definition, out var variant) || !variant)
            {
                variant = CreateActionDraft();
                variant.Data = CopyData(coreDraft.Data);
                variant.Data.Set((SwordMove)action, CopySettings(WorkbenchDocumentStore.Edit(definition).Settings));
                actionDrafts[definition] = variant;
            }
            else
            {
                var settings = variant.Data.Get((SwordMove)action);
                variant.Data = CopyData(coreDraft.Data);
                variant.Data.Set((SwordMove)action, settings);
            }
            draft = variant;
            LoadSequenceWorkspace(restoreCursor: true);
            if (definition.OpeningVisuals != null)
            {
                baseline = false;
                RestoreOpeningVisuals(definition, presentation);
                trajectoryExpanded = true;
                compactPage = 0;
                focusWorkspace = false;
            }
            UpdateResourceReference();
        }
        private void UpdateResourceReference()
        {
            referenceView.Data = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(original));
            if (resourceAction) referenceView.Data.Set((SwordMove)action, resourceAction.Settings);
        }
        [Serializable] private sealed class SettingsEnvelope { public SlashSettings Settings; }
        private static PracticeSettingsData CopyData(PracticeSettingsData settings) =>
            JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(settings));
        private static SlashSettings CopySettings(SlashSettings settings) =>
            JsonUtility.FromJson<SettingsEnvelope>(JsonUtility.ToJson(new SettingsEnvelope { Settings = settings })).Settings;
        private static bool SameSettings(SlashSettings first, SlashSettings second) =>
            JsonUtility.ToJson(new SettingsEnvelope { Settings = first }) == JsonUtility.ToJson(new SettingsEnvelope { Settings = second });

        private static WorkbenchDraft CreateActionDraft()
        {
            var instance = CreateInstance<WorkbenchDraft>();
            instance.hideFlags = HideFlags.HideAndDontSave & ~HideFlags.NotEditable;
            return instance;
        }

        private void RestoreActionDraftWorkspace()
        {
            coreDraft = draft;
            if (!resourceAction) return;
            coreDraft = CreateActionDraft();
            coreDraft.Data = CopyData(draft.Data);
            coreDraft.Data.Set((SwordMove)action, CopySettings(resourceBase));
            if (actionDrafts.TryGetValue(resourceAction, out var previous) && previous && previous != draft)
                DestroyImmediate(previous);
            actionDrafts[resourceAction] = draft;
        }

        private PracticeSettingsData CoreSettings()
        {
            if (!resourceAction || !coreDraft || coreDraft == draft) return draft.Data;
            var settings = CopyData(draft.Data);
            settings.Set((SwordMove)action, CopySettings(coreDraft.Data.Get((SwordMove)action)));
            return settings;
        }

        private bool SyncResourceDrafts(bool validate)
        {
            foreach (var pair in actionDrafts)
            {
                if (!pair.Key || !pair.Value) continue;
                if (validate && !PracticeSettingsData.TryRead(JsonUtility.ToJson(pair.Value.Data), out _))
                {
                    status = "请检查动作草稿中招式时长、伤害与移动参数 · " + pair.Key.name;
                    return false;
                }
                var version = WorkbenchDocumentStore.Edit(pair.Key);
                var settings = pair.Value.Data.Get(pair.Key.Template);
                if (SameSettings(version.Settings, settings)) continue;
                version.SetAuthoredSettings(CopySettings(settings));
            }
            return true;
        }

        private void DisposeActionDrafts()
        {
            foreach (var variant in actionDrafts.Values)
                if (variant && variant != draft) DestroyImmediate(variant);
            actionDrafts.Clear();
            if (coreDraft && coreDraft != draft) DestroyImmediate(coreDraft);
            coreDraft = null;
        }

        private bool LeaveResourceAction()
        {
            if (!resourceAction) return true;
            SaveSequenceWorkspace();
            if (draft != coreDraft)
            {
                coreDraft.Data = CoreSettings();
                draft = coreDraft;
            }
            SyncResourceDrafts(false);
            resourceAction = null;
            selectedObjectId = null;
            selectedItems.Clear();
            rememberedTimelineMark = null;
            hasSelected = false;
            LoadSequenceWorkspace(restoreCursor: true);
            UpdateResourceReference();
            return true;
        }
        private void CreateResourceAction(int template, bool bind = false, bool arcExample = false)
        {
            if (!ResolvePoseDraft()) return;
            string path = arcExample ? ArcExamplePath((SwordMove)template)
                : EditorUtility.SaveFilePanelInProject("新建动作", "新动作", "asset", "选择动作资产保存位置");
            if (string.IsNullOrEmpty(path)) return;
            var bindingTarget = bind ? presentation.SwordEquipment : null;
            if (bindingTarget)
            {
                var affected = ReferencingAssets(bindingTarget).Select(AssetDatabase.GetAssetPath).ToList();
                if (References(presentation, bindingTarget)) affected.Insert(0, AssetDatabase.GetAssetPath(WorkbenchDraft.Presentation));
                affected.Insert(0, AssetDatabase.GetAssetPath(bindingTarget));
                if (!EditorUtility.DisplayDialog("绑定动作变体",
                    $"{bindingTarget.name} 的「{SwordMoves.Label((SwordMove)template)}」输入将引用新动作。\n使用位置\n{string.Join("\n", affected.Distinct())}",
                    "复制并绑定", "取消")) return;
            }
            var source = draft.Data.Get((SwordMove)template);
            var baseVisuals = presentation.FindVisuals(string.IsNullOrEmpty(source.VisualKey) ? Actions[template] : source.VisualKey);
            source = JsonUtility.FromJson<SettingsEnvelope>(JsonUtility.ToJson(new SettingsEnvelope { Settings = source })).Settings;
            if (!LeaveResourceAction()) return;
            var definition = CreateInstance<SlashDefinition>();
            definition.Template = (SwordMove)template;
            source.VisualKey = Guid.NewGuid().ToString("N");
            definition.SetAuthoredSettings(source);
            AssetDatabase.CreateAsset(definition, AssetDatabase.GenerateUniqueAssetPath(path));
            SelectResourceAction(definition);
            if (baseVisuals != null)
            {
                Undo.RecordObject(presentation, "复制动作表现");
                var clone = JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(baseVisuals));
                clone.Key = source.VisualKey; presentation.VisualActions.Add(clone);
            }
            if (arcExample) FillArcExample(definition);
            if (bindingTarget)
            {
                var equipment = WorkbenchDocumentStore.Edit(bindingTarget);
                Undo.RecordObject(equipment, "绑定武器动作变体");
                int index = Array.FindIndex(equipment.Actions, a => a.InputSlot == (SwordMove)template);
                if (index < 0) { index = equipment.Actions.Length; Array.Resize(ref equipment.Actions, index+1); }
                equipment.Actions[index] = new WeaponActionBinding { InputSlot = (SwordMove)template, Action = definition };
                WorkbenchDocumentStore.Notify();
            }
        }
        private void CreateWeaponSet()
        {
            string path = EditorUtility.SaveFilePanelInProject("新建武器动作集", "新武器动作集", "asset", "保存模型挂点与动作映射");
            if (string.IsNullOrEmpty(path) || !ResolvePoseDraft() || !LeaveResourceAction()) return;
            var set = CreateInstance<WeaponActionSet>();
            set.Actions = new WeaponActionBinding[5];
            for (int i = 0; i < set.Actions.Length; i++) set.Actions[i] = new WeaponActionBinding { InputSlot = (SwordMove)i };
            AssetDatabase.CreateAsset(set, AssetDatabase.GenerateUniqueAssetPath(path));
            AddAsset(set, VisualSocket.RightHand, seconds, false);
            OpenEquipmentSettings();
            Selection.activeObject = set;
        }
        private void DrawEquipment()
        {
            var next = (WeaponActionSet)EditorGUILayout.ObjectField("当前武器", presentation.SwordEquipment, typeof(WeaponActionSet), false);
            if (next != presentation.SwordEquipment) EquipWeaponSet(next);
            if (GUILayout.Button("新建武器动作集", WorkbenchChrome.Standard)) CreateWeaponSet();
            next = presentation.SwordEquipment;
            if (!next) { EditorGUILayout.HelpBox("选择一个武器动作集后，可以为横斩、竖劈、刺击等输入指定专属动作，并挂载自己的模型。", MessageType.Info); return; }
            var working = WorkbenchDocumentStore.Edit(next);
            using var editor = new SerializedObject(working);
            foreach (string key in new[] { "Model", "LocalPosition", "LocalEuler", "LocalScale", "UseSupportHand", "SupportHand", "ArrowPrefab", "ArrowSlots", "ArrowHalfWidth", "Actions" })
                WorkbenchChrome.PropertyField(editor.FindProperty(key), new GUIContent(key switch
                {
                    "Model" => "武器模型",
                    "LocalPosition" => "握点偏移 (m)",
                    "LocalEuler" => "握点旋转 (°)",
                    "LocalScale" => "模型缩放",
                    "UseSupportHand" => "使用支撑手",
                    "SupportHand" => "模型局部支撑手点",
                    "ArrowPrefab" => "箭矢 Prefab",
                    "ArrowSlots" => "发射箭矢的输入槽",
                    "ArrowHalfWidth" => "箭矢碰撞半宽 (m)",
                    _ => "动作映射"
                }), true);
            if (editor.ApplyModifiedProperties()) WorkbenchDocumentStore.Notify();
            if (working.ArrowPrefab) DrawProjectileShape(next, saveButton: false);
            foreach (var binding in working.Actions)
                if (binding != null && binding.Action && working.For(binding.InputSlot) != binding.Action)
                    EditorGUILayout.HelpBox(binding.Action.name + " 的模板不匹配 " + SwordMoves.Label(binding.InputSlot) + " 输入槽，请选择同类模板。", MessageType.Warning);
            if (GUILayout.Button("应用动作映射到草稿", WorkbenchChrome.Standard)) EquipWeaponSet(next);
            if (GUILayout.Button("查看共享使用位置", WorkbenchChrome.Standard)) FindUsage(next);
            if (GUILayout.Button("保存武器动作集", WorkbenchChrome.Standard) && !WorkbenchDocumentStore.SaveDocument(next, out string error)) status = error;
        }

        private void EquipWeaponSet(WeaponActionSet set)
        {
            if (!ResolvePoseDraft() || !LeaveResourceAction()) return;
            var working = set ? WorkbenchDocumentStore.Edit(set) : null;
            EditVisuals("切换武器动作集");
            Undo.RecordObject(draft, "应用武器动作映射");
            presentation.SwordEquipment = set;
            foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
            {
                var definition = working ? working.For(move) : null;
                var settingsSource = definition ? WorkbenchDocumentStore.Edit(definition) : null;
                draft.Data.Set(move, CopySettings(settingsSource ? settingsSource.Settings : original.Get(move)));
            }
            status = set ? "已装备 " + set.name : "已恢复默认武器";
            Repaint();
        }
    }
}
