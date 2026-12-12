using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed class EnemyVariantWindow : EditorWindow
    {
        private enum Policy { Share, Copy, Replace }

        private sealed class Reference
        {
            internal string Owner, Path, Label;
        }

        private sealed class Row
        {
            internal Object Source, Replacement;
            internal Type Type;
            internal Policy Policy;
            internal bool Broken;
            internal readonly List<Reference> References = new List<Reference>();
        }

        private EnemyArchetype source;
        private EnemyArchetype oldPrototype, completedVariant;
        private bool showBatch;
        private readonly HashSet<string> batchSelection = new HashSet<string>(StringComparer.Ordinal);
        private LevelLayout bindingLayout;
        private string spawnId, bindingLabel, targetPath, displayName, error;
        private Action<EnemyArchetype> onBind;
        private Vector2 scroll;
        private readonly List<Row> rows = new List<Row>();

        internal static void Open(EnemyArchetype source, Action<EnemyArchetype> bind, string bindingLabel,
            LevelLayout bindingLayout = null, string spawnId = null)
        {
            EnemyVariantWindow window = GetWindow<EnemyVariantWindow>(true, "创建敌人变体");
            if (EnemyVariantTransaction.instance.Active != null)
            {
                window.Show();
                return;
            }
            window.source = WorkbenchDocumentStore.Edit(source);
            window.completedVariant = null;
            window.showBatch = false;
            window.batchSelection.Clear();
            window.bindingLayout = WorkbenchDocumentStore.Source(bindingLayout);
            window.spawnId = spawnId;
            window.onBind = bind;
            window.bindingLabel = bindingLabel;
            window.displayName = window.source.Label + "变体";
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(WorkbenchDocumentStore.Source(source)));
            window.targetPath = AssetDatabase.GenerateUniqueAssetPath(folder.Replace('\\', '/') + "/" + source.name + " Variant.asset");
            window.error = null;
            window.minSize = new Vector2(480f, 400f);
            window.RefreshRows();
            window.Show();
        }

        [MenuItem("Tools/Blade Lab/恢复敌人变体创建", true)]
        private static bool CanRecover() => EnemyVariantTransaction.instance.Active != null;

        [MenuItem("Tools/Blade Lab/恢复敌人变体创建")]
        private static void Recover() => GetWindow<EnemyVariantWindow>(true, "创建敌人变体").Show();

        private void RefreshRows()
        {
            rows.Clear();
            string root = EnemyVariantTransaction.Id(WorkbenchDocumentStore.Source(source));
            var data = new SerializedObject(source);
            Add(root, data, "ModelPrefab", "模型", typeof(GameObject));
            Add(root, data, "WeaponSet", "装备集", typeof(WeaponActionSet));
            Add(root, data, "AttackAction", "攻击动作", typeof(SlashDefinition));
            Add(root, data, "AttackClip", "攻击动画", typeof(AnimationClip));
            Add(root, data, "ProjectilePrefab", "弹体", typeof(GameObject));
            Add(root, data, "Behavior", "行为树", typeof(WorkbenchGraph));
            Add(root, data, "Logic", "状态机", typeof(WorkbenchGraph));
            if (!source.WeaponSet) return;
            WeaponActionSet weapon = source.WeaponSet;
            string owner = EnemyVariantTransaction.Id(weapon);
            using var weaponData = new SerializedObject(WorkbenchDocumentStore.Edit(weapon));
            Add(owner, weaponData, "Model", "装备模型", typeof(GameObject));
            Add(owner, weaponData, "ArrowPrefab", "装备弹体", typeof(GameObject));
            SerializedProperty actions = weaponData.FindProperty("Actions");
            for (int i = 0; i < actions.arraySize; i++)
            {
                SerializedProperty action = actions.GetArrayElementAtIndex(i);
                var slot = (SwordMove)action.FindPropertyRelative("InputSlot").enumValueIndex;
                Add(owner, weaponData, action.propertyPath + ".Action", "装备动作槽 " + slot, typeof(SlashDefinition));
            }
        }

        private void Add(string owner, SerializedObject data, string relative, string label, Type type)
        {
            SerializedProperty property = data.FindProperty(relative);
            Object reference = property.objectReferenceValue;
            Row row = reference ? rows.Find(item => item.Source == reference) : null;
            if (row == null)
            {
                row = new Row { Source = reference, Type = type, Broken = !reference && property.objectReferenceInstanceIDValue != 0 };
                rows.Add(row);
            }
            row.References.Add(new Reference { Owner = owner, Path = relative, Label = label });
        }

        private bool CopyWeapon => source.WeaponSet && rows.Any(row => row.Source == source.WeaponSet && row.Policy == Policy.Copy);

        private void OnGUI()
        {
            using var menuScope = new WorkbenchMenu.Scope(this);
            var transaction = EnemyVariantTransaction.instance;
            if (transaction.Active != null)
            {
                EditorGUILayout.HelpBox("检测到未完成的变体创建。继续会验证并连接本次资产。清理会保留其他对象正在引用的资产。", MessageType.Warning);
                foreach (var file in transaction.Active.Copies)
                    EditorGUILayout.LabelField(file.Path, string.IsNullOrEmpty(file.CreatedGuid) ? "待创建" : "已创建");
                if (GUILayout.Button("继续创建")) Execute(Commit);
                if (GUILayout.Button("清理可删除的副本")) Execute(() => error = transaction.Clean());
            }
            else if (completedVariant)
                DrawBatch();
            else if (source)
            {
                DrawPlan();
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
        }

        private void DrawPlan()
        {
            string sourceId = EnemyVariantTransaction.Id(WorkbenchDocumentStore.Source(source));
            displayName = EditorGUILayout.TextField("新原型名称", displayName);
            targetPath = EditorGUILayout.TextField("新原型路径", targetPath);
            EditorGUILayout.LabelField("应用范围", bindingLabel ?? "仅创建原型资产");
            EditorGUILayout.HelpBox("沿用会保留共享引用。复制后编辑会生成独立副本。同一资源的多个引用会指向同一个副本。", MessageType.Info);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (Row row in rows)
            {
                bool editable = CopyWeapon || row.References.Any(reference => reference.Owner == sourceId);
                using var scope = new EditorGUI.DisabledScope(!editable);
                EditorGUILayout.LabelField(string.Join(" / ", row.References.Select(reference => reference.Label)),
                    row.Type.Name, EditorStyles.boldLabel);
                if (row.Source) EditorGUILayout.SelectableLabel(AssetDatabase.GetAssetPath(row.Source), GUILayout.Height(17));
                else EditorGUILayout.LabelField(row.Broken ? "引用已断开" : "当前为空");
                row.Policy = (Policy)WorkbenchChrome.Popup((int)row.Policy, new[] { "沿用", "复制后编辑", "替换" });
                if (row.Policy == Policy.Replace)
                    row.Replacement = EditorGUILayout.ObjectField("替换资产", row.Replacement, row.Type, false);
                if (row.Policy == Policy.Copy && row.Source)
                    EditorGUILayout.LabelField("写入 " + CopyPath(row.Source), EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndScrollView();
            try
            {
                var plan = CreatePlan(sourceId);
                if (GUILayout.Button("创建并应用变体"))
                    Execute(() => { EnemyVariantTransaction.instance.Begin(plan); Commit(); });
            }
            catch (InvalidOperationException invalid)
            {
                EditorGUILayout.HelpBox(invalid.Message, MessageType.Info);
            }
        }

        private string CopyPath(Object asset)
        {
            string suffix = AssetDatabase.IsMainAsset(asset) ? Path.GetExtension(AssetDatabase.GetAssetPath(asset)) : ".anim";
            string name = asset.name;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            string sourceName = Path.GetFileNameWithoutExtension(targetPath);
            return (Path.GetDirectoryName(targetPath) ?? "").Replace('\\', '/') + "/" + sourceName + "_" + name + suffix;
        }

        private EnemyVariantJob CreatePlan(string sourceId)
        {
            if (string.IsNullOrWhiteSpace(displayName)) throw new InvalidOperationException("输入新原型名称。");
            var job = new EnemyVariantJob
            {
                DisplayName = displayName.Trim(), Layout = EnemyVariantTransaction.Id(bindingLayout), SpawnId = spawnId
            };
            job.Copies.Add(new EnemyVariantCopy { Original = sourceId, Path = targetPath });
            foreach (Row row in rows)
            {
                Reference[] refs = row.References.Where(reference => reference.Owner == sourceId || CopyWeapon).ToArray();
                if (refs.Length == 0) continue;
                if (row.Broken && row.Policy != Policy.Replace)
                    throw new InvalidOperationException("请替换已断开的引用：" + refs[0].Label);
                if (row.Policy == Policy.Share) continue;
                if (row.Policy == Policy.Copy && (!row.Source || !AssetDatabase.IsMainAsset(row.Source) && !(row.Source is AnimationClip)))
                    throw new InvalidOperationException("请使用可独立复制的资产，或为 " + refs[0].Label + " 选择替换资源。");
                if (row.Policy == Policy.Replace && !row.Replacement)
                    throw new InvalidOperationException("请选择 " + refs[0].Label + " 的替换资源。");
                string dependencyId = EnemyVariantTransaction.Id(row.Source);
                if (row.Policy == Policy.Copy)
                    job.Copies.Add(new EnemyVariantCopy { Original = dependencyId, Path = CopyPath(row.Source) });
                foreach (Reference reference in refs)
                    job.References.Add(new EnemyVariantReference
                    {
                        Owner = reference.Owner, Property = reference.Path, Original = dependencyId,
                        Replacement = row.Policy == Policy.Copy ? null : EnemyVariantTransaction.Id(row.Replacement)
                    });
            }
            EnemyVariantTransaction.ValidatePlan(job);
            return job;
        }

        private void Execute(Action action)
        {
            error = null;
            try
            {
                action();
                if (!completedVariant && EnemyVariantTransaction.instance.Active == null && string.IsNullOrEmpty(error)) Close();
            }
            catch (Exception failure) { error = failure.Message; }
        }

        private void Commit()
        {
            var transaction = EnemyVariantTransaction.instance;
            oldPrototype = EnemyVariantTransaction.Resolve(transaction.Active.Copies[0].Original) as EnemyArchetype;
            completedVariant = transaction.Complete(onBind);
        }

        private void DrawBatch()
        {
            EditorGUILayout.LabelField("已创建 " + completedVariant.Label, EditorStyles.boldLabel);
            showBatch = EditorGUILayout.Foldout(showBatch, "选择其他出生点批量改绑", true);
            if (showBatch)
            {
                var candidates = new List<(string Key, LevelLayout Layout, LevelElement Element, bool Locked)>();
                foreach (string guid in AssetDatabase.FindAssets("t:LevelLayout"))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<LevelLayout>(AssetDatabase.GUIDToAssetPath(guid));
                    LevelLayout current = WorkbenchDocumentStore.ExistingDraft(asset) ?? asset;
                    foreach (LevelElement e in current.Data?.Elements ?? Array.Empty<LevelElement>())
                    {
                        if (e.Kind != LevelElementKind.EnemySpawn || e.Enemy != oldPrototype) continue;
                        int locked = EditorPrefs.GetInt("BladeLab.Level." + guid + ".locked", 0);
                        candidates.Add((guid + "/" + e.Id, asset, e, (locked & (1 << (int)e.WorkLayer)) != 0));
                    }
                }
                scroll = EditorGUILayout.BeginScrollView(scroll);
                foreach (var candidate in candidates)
                {
                    using var disabled = new EditorGUI.DisabledScope(candidate.Locked);
                    string label = candidate.Layout.name + " / " + candidate.Element.DisplayName +
                        (candidate.Locked ? " · 已锁定" : "");
                    if (EditorGUILayout.ToggleLeft(label, !candidate.Locked && batchSelection.Contains(candidate.Key)))
                        batchSelection.Add(candidate.Key);
                    else batchSelection.Remove(candidate.Key);
                }
                if (candidates.Count == 0) EditorGUILayout.LabelField("没有其他出生点引用源原型。");
                EditorGUILayout.EndScrollView();
                var selected = candidates.Where(candidate => !candidate.Locked && batchSelection.Contains(candidate.Key)).ToArray();
                using (new EditorGUI.DisabledScope(selected.Length == 0))
                    if (GUILayout.Button("提交批量改绑 · " + selected.Length))
                        Execute(() => BindBatch(selected.Select(candidate => (candidate.Layout, candidate.Element.Id))));
            }
            if (GUILayout.Button("完成")) Close();
        }

        private void BindBatch(IEnumerable<(LevelLayout Layout, string Id)> selected)
        {
            var changes = new Dictionary<LevelLayout, LevelLayoutData>();
            foreach (var group in selected.GroupBy(item => item.Layout))
            {
                LevelLayout draft = WorkbenchDocumentStore.Edit(group.Key);
                LevelLayoutData next = draft.Data.Copy();
                foreach (var target in group)
                {
                    int index = Array.FindIndex(next.Elements, e => e.Id == target.Id && e.Enemy == oldPrototype);
                    if (index < 0) throw new InvalidOperationException("改绑范围已改变，请重新核对。");
                    next.Elements[index].Enemy = completedVariant;
                    next.Elements[index].EnemyKind = completedVariant.Kind;
                }
                changes.Add(draft, next);
            }
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            foreach (var pair in changes)
            {
                Undo.RecordObject(pair.Key, "批量绑定敌人变体");
                pair.Key.Data = pair.Value;
                EditorUtility.SetDirty(pair.Key);
            }
            Undo.CollapseUndoOperations(undo);
            WorkbenchDocumentStore.Persist();
            WorkbenchDocumentStore.Notify();
            SceneView.RepaintAll();
            batchSelection.Clear();
            showBatch = false;
        }
    }
}
