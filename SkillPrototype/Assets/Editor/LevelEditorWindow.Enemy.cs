using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        private string selectedActorShape;
        private bool showEnemyCollision;

        private void DrawEnemySpawn(ref LevelElement spawn)
        {
            EditorGUILayout.LabelField("正在编辑：此出生点", EditorStyles.boldLabel);
            spawn.Enemy = (EnemyArchetype)EditorGUILayout.ObjectField("敌人原型", spawn.Enemy, typeof(EnemyArchetype), false);
            var archetype = WorkbenchDocumentStore.ExistingDraft(spawn.Enemy) ?? spawn.Enemy;
            if (!archetype)
                spawn.EnemyKind = (SlimeKind)WorkbenchChrome.Popup("默认敌人", (int)spawn.EnemyKind, new[] { "冲撞怪", "吐球怪" });
            if ((archetype ? archetype.Kind : spawn.EnemyKind) == SlimeKind.Spitter && archetype && (archetype.Behavior || archetype.Logic))
            {
                float attackRange = archetype.Tuning?.AttackRange ?? 0f;
                float inherited = EnemyArchetype.ResolveRetreatRange(attackRange, archetype);
                bool useOverride = EditorGUILayout.Toggle("仅此出生点覆盖后跳距离", spawn.OverrideRetreatRange);
                if (useOverride && !spawn.OverrideRetreatRange) spawn.RetreatRange = inherited;
                spawn.OverrideRetreatRange = useOverride;
                if (useOverride)
                    spawn.RetreatRange = EditorGUILayout.FloatField("后跳距离 / 米", spawn.RetreatRange, WorkbenchChrome.Number);
                else
                    EditorGUILayout.LabelField("后跳距离 / 米", archetype.OverrideRetreatRange ? $"原型 {inherited:0.00}" : $"射程 {attackRange:0.00} × 0.58 = {inherited:0.00}");
            }
            DrawEnemyCollision(ref spawn, archetype);
            if (!archetype) return;
            var source = spawn.Enemy;
            string spawnId = spawn.Id;
            Action<EnemyArchetype> bind = variant =>
            {
                var active = Array.Find(Elements, element => element.Id == spawnId);
                if (active.Id != spawnId || active.Enemy != source) throw new InvalidOperationException("出生点的原型绑定已经改变。");
                active.Enemy = variant;
                Replace(active);
                RepaintPanel();
            };
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("编辑原型 · 查看使用位置", WorkbenchChrome.Standard)) EnemyArchetypeWindow.Open(source, bind, spawn.DisplayName, layoutSource, spawnId);
                if (GUILayout.Button("创建变体", WorkbenchChrome.Standard)) EnemyVariantWindow.Open(source, bind, spawn.DisplayName, layoutSource, spawnId);
            }
            if (archetype.Behavior && GUILayout.Button("打开敌人行为树", WorkbenchChrome.Standard)) CombatWorkbench.OpenStateGraph(archetype.Behavior);
            if (archetype.Logic && GUILayout.Button("打开敌人状态机", WorkbenchChrome.Standard)) CombatWorkbench.OpenStateGraph(archetype.Logic);
            var attack = archetype.AttackAction ? archetype.AttackAction : archetype.WeaponSet ? archetype.WeaponSet.For(archetype.AttackSlot) : null;
            if (attack && GUILayout.Button("打开攻击动作与碰撞体", WorkbenchChrome.Standard))
                CombatWorkbench.OpenCollisionAction(attack, archetype.WeaponSet);
        }

        private void DrawEnemyCollision(ref LevelElement spawn, EnemyArchetype archetype)
        {
            showEnemyCollision = EditorGUILayout.Foldout(showEnemyCollision, "移动胶囊与受击形状", true, WorkbenchChrome.Foldout);
            if (!showEnemyCollision) return;
            float radius = archetype && archetype.Tuning != null ? archetype.Tuning.BodyRadius
                : SlimeTuning.Default(spawn.EnemyKind).BodyRadius;
            var inherited = archetype ? archetype.Collision : default;
            bool hasPrototype = inherited.Enabled;
            if (!hasPrototype)
            {
                var baseSpawn = spawn;
                baseSpawn.OverrideCollision = false;
                baseSpawn.Enemy = null;
                inherited = baseSpawn.GetActorCollision(radius, Mathf.Max(1f, 2f * radius));
            }
            bool useOverride = EditorGUILayout.Toggle("仅此出生点覆盖", spawn.OverrideCollision);
            if (useOverride && !spawn.OverrideCollision)
                spawn.ActorCollision = inherited.Copy();
            spawn.OverrideCollision = useOverride;
            if (useOverride)
            {
                var body = (spawn.ActorCollision.Enabled ? spawn.ActorCollision : inherited).Copy();
                body.Enabled = true;
                if (CombatShapeAuthoring.DrawBody(ref body, ref selectedActorShape, CombatShapeAuthoring.EnemyAnchors(archetype)))
                {
                    spawn.ActorCollision = body;
                    GUI.changed = true;
                }
            }
            else
            {
                EditorGUILayout.LabelField(hasPrototype ? "使用原型碰撞" : "使用默认碰撞",
                    $"{inherited.Radius:0.00} m 半径 · {inherited.Height:0.00} m 总高");
            }
        }

        internal void LocateEnemySpawn(string id)
        {
            if (!Array.Exists(Elements, item => item.Id == id)) return;
            selectedId = id;
            RepaintPanel();
            SceneView.RepaintAll();
        }
    }
}
