using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed class EnemyArchetypeWindow : EditorWindow
    {
        [SerializeField] private EnemyArchetype source;
        [SerializeField] private LevelLayout bindingLayout;
        [SerializeField] private string spawnId;
        private Action<EnemyArchetype> bind;
        private string bindingLabel, status;
        private Vector2 scroll;
        private bool showUses;
        private bool showCollision;
        private bool showProjectileCollision;
        private string selectedHurtShape;

        internal static void Open(EnemyArchetype source, Action<EnemyArchetype> bind = null, string bindingLabel = null,
            LevelLayout bindingLayout = null, string spawnId = null)
        {
            var window = GetWindow<EnemyArchetypeWindow>("敌人原型");
            window.source = source;
            window.bind = bind;
            window.bindingLabel = bindingLabel;
            window.bindingLayout = bindingLayout;
            window.spawnId = spawnId;
            window.status = null;
            window.minSize = new Vector2(380f, 360f);
            window.Show();
        }

        [UnityEditor.Callbacks.OnOpenAsset]
        private static bool OpenAsset(int instanceId, int line)
        {
            if (!(EditorUtility.InstanceIDToObject(instanceId) is EnemyArchetype enemy)) return false;
            if (!WorkbenchAssetCatalog.IsUsable(enemy)) return true;
            Open(enemy);
            return true;
        }

        private void OnGUI()
        {
            using var menuScope = new WorkbenchMenu.Scope(this);
            if (!source) return;
            var draft = WorkbenchDocumentStore.Edit(source);
            var fields = new SerializedObject(draft);
            fields.Update();
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            EditorGUILayout.LabelField("正在编辑原型 · " + draft.Label, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(WorkbenchDocumentStore.IsDirty(source) ? "草稿未保存" : "草稿与项目版本一致");
            DrawUses();
            EditorGUILayout.Space();
            DrawField(fields, "DisplayName", "名称");
            DrawField(fields, "Kind", "敌人类型");
            DrawField(fields, "MagicFaction", "魔法阵营");
            DrawField(fields, "MagicSkill", "自动施放法术");
            if(fields.FindProperty("MagicSkill").objectReferenceValue)
            {
                DrawField(fields, "MagicHold", "引导时间");
                DrawField(fields, "MagicInterval", "施放间隔");
            }
            DrawField(fields, "Behavior", "行为树");
            DrawField(fields, "Logic", "逻辑状态机");
            var tuning = fields.FindProperty("Tuning");
            EditorGUILayout.LabelField("感知", EditorStyles.boldLabel);
            DrawField(tuning, "DetectionRange", "发现距离 / 米");
            if (draft.Kind == SlimeKind.Spitter && (draft.Behavior || draft.Logic))
            {
                var absolute = fields.FindProperty("OverrideRetreatRange");
                bool wasAbsolute = absolute.boolValue;
                var threshold = fields.FindProperty("RetreatRange");
                WorkbenchChrome.PropertyField(absolute, new GUIContent("使用绝对后跳距离"));
                if (absolute.boolValue && !wasAbsolute) threshold.floatValue = draft.EffectiveRetreatRange;
                if (absolute.boolValue) WorkbenchChrome.PropertyField(threshold, new GUIContent("后跳距离 / 米"));
                else EditorGUILayout.LabelField("后跳距离 / 米", $"射程 {draft.Tuning?.AttackRange:0.00} × 0.58 = {draft.EffectiveRetreatRange:0.00}");
            }
            EditorGUILayout.LabelField("移动", EditorStyles.boldLabel);
            DrawField(tuning, "Speed", "移动速度");
            DrawField(tuning, "HopDistance", "跳跃距离 / 米");
            DrawField(tuning, "HopDuration", "跳跃时间 / 秒");
            DrawField(tuning, "HopHeight", "跳跃高度 / 米");
            EditorGUILayout.LabelField("攻击", EditorStyles.boldLabel);
            DrawField(tuning, "Health", "生命");
            DrawField(tuning, "Damage", "伤害");
            DrawField(tuning, "AttackRange", "攻击距离 / 米");
            DrawField(tuning, "Telegraph", "预警时间 / 秒");
            DrawField(tuning, "Recovery", "恢复时间 / 秒");
            DrawField(fields, "WeaponSet", "武器与动作集");
            if (fields.FindProperty("WeaponSet")?.objectReferenceValue) DrawField(fields, "AttackSlot", "武器动作槽");
            DrawField(fields, "AttackAction", "攻击动作覆盖");
            if (draft.Kind == SlimeKind.Spitter) DrawField(fields, "ProjectilePrefab", "弹体外观覆盖");
            EditorGUILayout.LabelField("表现", EditorStyles.boldLabel);
            DrawField(fields, "ModelPrefab", "模型");
            if (fields.FindProperty("ModelPrefab")?.objectReferenceValue) DrawField(fields, "AttackClip", "模型攻击动画");
            if (fields.FindProperty("WeaponSet")?.objectReferenceValue || fields.FindProperty("AttackAction")?.objectReferenceValue)
                EditorGUILayout.HelpBox("绑定动作后，攻击预警、恢复与伤害优先使用动作参数。图节点指定的时长优先。", MessageType.Info);
            DrawField(fields, "BodyColor", "底色");
            DrawField(fields, "WarningColor", "预警颜色");
            DrawField(fields, "VisualScale", "外观缩放");
            if (fields.ApplyModifiedProperties()) { WorkbenchDocumentStore.Notify(); status = null; }
            DrawCollision(draft);
            if (draft.Kind == SlimeKind.Spitter) DrawProjectileCollision(draft);
            if (draft.Behavior && GUILayout.Button("打开行为树", WorkbenchChrome.Standard)) CombatWorkbench.OpenStateGraph(draft.Behavior);
            if (draft.Logic && GUILayout.Button("打开逻辑状态机", WorkbenchChrome.Standard)) CombatWorkbench.OpenStateGraph(draft.Logic);
            var attack = draft.AttackAction ? draft.AttackAction : draft.WeaponSet ? draft.WeaponSet.For(draft.AttackSlot) : null;
            if (attack && GUILayout.Button("打开攻击动作与碰撞体", WorkbenchChrome.Standard))
                CombatWorkbench.OpenCollisionAction(attack, draft.WeaponSet);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("保存原型", WorkbenchChrome.Standard))
                        status = draft.Validate(out string error) && WorkbenchDocumentStore.SaveDocument(source, out error) ? "原型已保存。" : error;
                if (GUILayout.Button("创建变体", WorkbenchChrome.Standard)) EnemyVariantWindow.Open(source, bind, bindingLabel, bindingLayout, spawnId);
            }
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
        }

        private void DrawCollision(EnemyArchetype draft)
        {
            showCollision = EditorGUILayout.Foldout(showCollision, "移动胶囊与受击形状", true, WorkbenchChrome.Foldout);
            if (!showCollision) return;
            bool enabled = draft.Collision.Enabled;
            bool nextEnabled = EditorGUILayout.Toggle("配置原型碰撞", enabled);
            float radius = draft.Tuning?.BodyRadius ?? .48f;
            if (!nextEnabled && !enabled)
            {
                EditorGUILayout.LabelField("使用默认碰撞", $"{radius:0.00} m 半径");
                return;
            }
            var body = draft.Collision.Radius > 0f ? draft.Collision.Copy()
                : CombatBody.Create(radius, Mathf.Max(1f, radius * 2f));
            body.Enabled = nextEnabled;
            bool edited = nextEnabled && CombatShapeAuthoring.DrawBody(ref body, ref selectedHurtShape,
                CombatShapeAuthoring.EnemyAnchors(draft));
            if (!edited && nextEnabled == enabled) return;
            Undo.RecordObject(draft, "编辑原型碰撞");
            draft.Collision = body;
            WorkbenchDocumentStore.Notify();
            status = null;
            SceneView.RepaintAll();
        }

        private void DrawProjectileCollision(EnemyArchetype draft)
        {
            showProjectileCollision = EditorGUILayout.Foldout(showProjectileCollision, "弹体碰撞", true, WorkbenchChrome.Foldout);
            if (!showProjectileCollision) return;
            var shape = draft.ProjectileCollision;
            if (!CombatShapeAuthoring.DrawProjectile(ref shape, draft.Tuning?.ProjectileRadius ?? .16f, "敌人弹体")) return;
            Undo.RecordObject(draft, "编辑敌人弹体形状");
            draft.ProjectileCollision = shape;
            WorkbenchDocumentStore.Notify();
            status = null;
        }

        private void DrawUses()
        {
            showUses = EditorGUILayout.Foldout(showUses, "查看使用位置", true, WorkbenchChrome.Foldout);
            if (!showUses) return;
            bool found = false;
            foreach (var guid in AssetDatabase.FindAssets("t:LevelLayout"))
            {
                var layout = AssetDatabase.LoadAssetAtPath<LevelLayout>(AssetDatabase.GUIDToAssetPath(guid));
                if (!layout) continue;
                var current = WorkbenchDocumentStore.ExistingDraft(layout) ?? layout;
                foreach (var spawn in current.Data?.Elements ?? Array.Empty<LevelElement>())
                {
                    if (spawn.Kind != LevelElementKind.EnemySpawn || spawn.Enemy != source) continue;
                    found = true;
                    if (GUILayout.Button($"{layout.name} / {spawn.DisplayName}", WorkbenchChrome.Small))
                        CombatWorkbench.OpenLevel(layout).LocateEnemySpawn(spawn.Id);
                }
            }
            if (!found) EditorGUILayout.LabelField("已知关卡中没有引用。", EditorStyles.miniLabel);
        }

        private void DrawField(SerializedObject fields, string key, string label)
        {
            var property = fields.FindProperty(key);
            if (property == null) return;
            bool assetField = property.propertyType == SerializedPropertyType.ObjectReference;
            var previous = assetField ? property.objectReferenceValue : null;
            WorkbenchChrome.PropertyField(property, new GUIContent(label));
            if (!assetField) return;
            if (property.objectReferenceValue && !WorkbenchAssetCatalog.IsUsable(property.objectReferenceValue))
            {
                property.objectReferenceValue = previous;
                status = "请先在资产管理器中手动入库，或还原已回收的资产。";
            }
            WorkbenchAssetManagerWindow.RejectExternalDrop(GUILayoutUtility.GetLastRect(), () => status = "请先在资产管理器中手动入库。");
        }

        private static void DrawField(SerializedProperty fields, string key, string label)
        {
            var property = fields?.FindPropertyRelative(key);
            if (property != null) WorkbenchChrome.PropertyField(property, new GUIContent(label));
        }
    }
}
