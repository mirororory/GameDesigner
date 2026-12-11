using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [Serializable] private sealed class RecoveryData
        {
            public string Data, Presentation, Source, PresentationSource, Title, Timestamp, DefinitionPath, ResourceBase;
            public int Action;
            public bool PendingPose;
            public RigAdjustment Pose;
            public float PoseTime;
        }
        private string RecoveryPath => Path.Combine(Application.dataPath, "../Library/CombatWorkbenchDraft.json");
        private RecoveryData recovery;
        private bool recoveryChecked;
        private bool HasWorkspaceDraft => poseDirty || WorkbenchDocumentStore.Dirty ||
            draft && presentation && (CoreSettingsChanged() || EditorJsonUtility.ToJson(presentation) != CleanPresentationJson() ||
                actionDrafts.Any(pair => pair.Key && pair.Value && !SameSettings(pair.Key.Settings, pair.Value.Data.Get(pair.Key.Template))));

        private bool CoreSettingsChanged()
        {
            var current = CoreSettings();
            var project = CopyData(original);
            var source = WorkbenchDraft.Presentation;
            var equipment = source ? source.SwordEquipment : null;
            if (equipment)
                foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
                {
                    var mapped = equipment.For(move);
                    if (mapped) project.Set(move, mapped.Settings);
                }
            return JsonUtility.ToJson(current) != JsonUtility.ToJson(project);
        }
        private void ReadRecovery()
        {
            if (recoveryChecked) return;
            recoveryChecked = true;
            if (!File.Exists(RecoveryPath)) return;
            try { recovery = JsonUtility.FromJson<RecoveryData>(File.ReadAllText(RecoveryPath)); }
            catch (Exception error) { status = "草稿读取失败 · " + error.Message; }
        }
        private void StoreRecovery()
        {
            if (recovery != null || !draft || !presentation) return;
            string data = JsonUtility.ToJson(draft.Data), visual = EditorJsonUtility.ToJson(presentation);
            if (!poseDirty && !CoreSettingsChanged() && visual == CleanPresentationJson())
            {
                if (File.Exists(RecoveryPath)) File.Delete(RecoveryPath);
                return;
            }
            var snapshot = new RecoveryData { Data = data, Presentation = visual, Source = baseData, PresentationSource = basePresentation,
                Title = resourceAction ? resourceAction.name : Labels[action], Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                DefinitionPath = AssetDatabase.GetAssetPath(resourceAction), ResourceBase = JsonUtility.ToJson(new SettingsEnvelope { Settings = resourceBase }),
                Action = action, PendingPose = poseDirty, Pose = poseDraft, PoseTime = poseDraftTime };
            string temp = RecoveryPath + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(snapshot));
            if (File.Exists(RecoveryPath)) File.Replace(temp, RecoveryPath, null);
            else File.Move(temp, RecoveryPath);
        }
        private string cleanVisualJson;
        private string CleanPresentationJson()
        {
            if (cleanVisualJson != null) return cleanVisualJson;
            var clean = WorkbenchDraft.Presentation ? Instantiate(WorkbenchDraft.Presentation) : CreateInstance<CombatPresentation>();
            clean.hideFlags = presentation.hideFlags;
            clean.name = presentation.name;
            cleanVisualJson = EditorJsonUtility.ToJson(clean);
            DestroyImmediate(clean);
            return cleanVisualJson;
        }
        private void DrawRecovery()
        {
            ReadRecovery();
            if (recovery == null) return;
            string description = recovery.Title + " · " + recovery.Timestamp + (recovery.PendingPose ? " · 含未记录姿势" : " · 含动作或表现修改");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (FloatRecoveryContentWidth >= 136f)
                    GUILayout.Label(new GUIContent(FloatRecoveryContentWidth < 230f ? "草稿" : description, description), WorkbenchChrome.Hint,
                        GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
                else GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("恢复", "恢复草稿 · " + description), WorkbenchChrome.Secondary, GUILayout.Width(42)))
                {
                    if (PracticeSettingsData.TryRead(recovery.Data, out var restored))
                    {
                        LeaveResourceAction();
                        draft.Data = restored;
                        EditorJsonUtility.FromJsonOverwrite(recovery.Presentation, presentation);
                        baseData = recovery.Source; basePresentation = recovery.PresentationSource;
                        action = Mathf.Clamp(recovery.Action, 0, Actions.Length-1);
                        resourceAction = AssetDatabase.LoadAssetAtPath<SlashDefinition>(recovery.DefinitionPath ?? "");
                        if (!string.IsNullOrEmpty(recovery.ResourceBase)) resourceBase = JsonUtility.FromJson<SettingsEnvelope>(recovery.ResourceBase).Settings;
                        RestoreActionDraftWorkspace();
                        baseline = false; poseDirty = recovery.PendingPose; poseDraft = recovery.Pose; poseDraftTime = seconds = recovery.PoseTime;
                        UpdateResourceReference(); LoadSequenceWorkspace(); status = "草稿已恢复";
                    }
                    recovery = null;
                }
                if (GUILayout.Button(new GUIContent("忽略", "忽略草稿 · " + description), WorkbenchChrome.Button, GUILayout.Width(42)))
                { recovery = null; File.Delete(RecoveryPath); }
            }
        }
        private void ReviewSave()
        {
            if (!ResolvePoseDraft() || !SyncResourceDrafts(true)) return;
            var data = CoreSettings();
            if (!PracticeSettingsData.TryRead(JsonUtility.ToJson(data), out _))
            {
                status = "请检查招式时长、伤害与移动参数。";
                return;
            }
            var changed = new List<string>();
            var shared = CopyData(data);
            var effectiveEquipment = presentation.SwordEquipment ?
                WorkbenchDocumentStore.ExistingDraft(presentation.SwordEquipment) ?? presentation.SwordEquipment : null;
            foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
            {
                var definition = effectiveEquipment ? effectiveEquipment.For(move) : null;
                var reference = definition ? definition.Settings : original.Get(move);
                if (!SameSettings(reference, data.Get(move)) && !WorkbenchDocumentStore.IsDirty(definition)) changed.Add(definition ? definition.name : SwordMoves.Label(move));
                shared.Set(move, original.Get(move));
            }
            if (EditorJsonUtility.ToJson(presentation) != CleanPresentationJson()) changed.Add("共享战斗表现（角色、附件、动作绑定或特效）");
            if (JsonUtility.ToJson(shared) != baseData) changed.Add("战斗库中已更改的移动或枪械参数");
            bool saveAction = changed.Count > 0;
            bool saveDocuments = WorkbenchDocumentStore.Dirty;
            if (!saveAction && !saveDocuments) { status = "所有草稿已保存"; return; }
            if (saveDocuments && !WorkbenchDocumentStore.ValidateAll(out string validationError))
            {
                status = validationError;
                return;
            }
            foreach (var source in WorkbenchDocumentStore.DirtySources())
            {
                if (!source) continue;
                changed.Add(AssetDatabase.GetAssetPath(source));
                if (source is SlashDefinition or SkillDefinition or WorkbenchGraph or WeaponActionSet)
                    foreach (var owner in ReferencingAssets(source))
                        changed.Add("  使用位置 · " + AssetDatabase.GetAssetPath(owner));
            }
            if (!EditorUtility.DisplayDialog("保存到项目", string.Join("\n", changed), "保存", "返回编辑")) return;
            var originals = new Dictionary<UnityEngine.Object,string>();
            void Capture(UnityEngine.Object asset)
            {
                if (asset && EditorUtility.IsPersistent(asset) && !originals.ContainsKey(asset))
                    originals.Add(asset,EditorJsonUtility.ToJson(asset));
            }
            if (saveAction)
            {
                var lib=WorkbenchDraft.Library;
                Capture(lib); Capture(WorkbenchDraft.Presentation); Capture(presentation.SwordEquipment);
                if (lib && lib.swords!=null) foreach(var sword in lib.swords) Capture(sword);
                if(presentation.SwordEquipment)
                    foreach(SwordMove move in Enum.GetValues(typeof(SwordMove))) Capture(effectiveEquipment.For(move));
            }
            foreach(var asset in WorkbenchDocumentStore.DirtySources()) Capture(asset);
            string dataBefore=baseData, presentationBefore=basePresentation;
            try
            {
                if (saveAction && !Save()) throw new InvalidOperationException(status);
                if (saveDocuments && !WorkbenchDocumentStore.SaveAll(out string error)) throw new InvalidOperationException(error);
            }
            catch(Exception failure)
            {
                var issues=new List<string>();
                foreach(var pair in originals)
                {
                    try
                    {
                        if(EditorJsonUtility.ToJson(pair.Key)==pair.Value) continue;
                        EditorJsonUtility.FromJsonOverwrite(pair.Value,pair.Key);
                        EditorUtility.SetDirty(pair.Key); AssetDatabase.SaveAssetIfDirty(pair.Key);
                    }
                    catch(Exception restoreError){issues.Add(pair.Key.name+"："+restoreError.Message);}
                }
                baseData=dataBefore; basePresentation=presentationBefore;
                status=issues.Count==0 ? "草稿已保留："+failure.Message : "恢复这些资产时失败："+string.Join("，",issues);
                return;
            }
            RefreshSavedSources();
            status = "已保存到项目";
        }
    }
}
