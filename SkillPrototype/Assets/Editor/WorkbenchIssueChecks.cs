using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchIssueChecks
    {
        public static void Run()
        {
            var weapon = ScriptableObject.CreateInstance<WeaponActionSet>();
            var level = ScriptableObject.CreateInstance<LevelLayout>();
            var graph = ScriptableObject.CreateInstance<WorkbenchGraph>();
            var projectile = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Settings/WorkbenchArmory/羽箭.prefab");
            try
            {
                Require(projectile,"读取实际箭矢预制体");
                weapon.ArrowSlots = new[] { SwordMove.Horizontal };
                string revision = WorkbenchIssues.Revision(weapon);
                Require(WorkbenchIssues.Check(weapon).Any(i=>i.Rule=="weapon.arrow" && !i.Warning),"定位缺弹体");
                weapon.ArrowPrefab=projectile;
                Require(WorkbenchIssues.Revision(weapon)!=revision && WorkbenchIssues.Check(weapon).All(i=>i.Rule!="weapon.arrow"),"替换后清除且旧建议过期");
                level.Data=LevelEditorWindow.StarterLayout();
                int index=Array.FindIndex(level.Data.Elements,e=>e.Kind==LevelElementKind.EnemySpawn);
                level.Data.Elements[index].EncounterId="missing-encounter";
                Require(WorkbenchIssues.Check(level).Any(i=>i.Item==level.Data.Elements[index].Id && !i.Warning),"定位遭遇元素");
                graph.Kind=WorkbenchGraphKind.BehaviorTree;
                graph.EntryNode="root";
                graph.Nodes.Add(new WorkbenchGraphNode{Id="root",Kind=WorkbenchGraphNodeKind.Selector});
                graph.Edges.Add(new WorkbenchGraphEdge{From="root",To="missing"});
                Require(WorkbenchIssues.Check(graph).Any(i=>i.Item=="root"),"定位失效图边");
                var room=AssetDatabase.LoadAssetAtPath<LevelLayout>("Assets/Settings/Levels/三敌训练室.asset");
                Require(room && WorkbenchIssues.Closure(room).OfType<EnemyArchetype>().Count()==3,"关卡依赖展开");
                Debug.Log("WORKBENCH ISSUE CHECKS PASSED");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(graph);
                UnityEngine.Object.DestroyImmediate(level);
                UnityEngine.Object.DestroyImmediate(weapon);
            }
        }
        private static void Require(bool condition,string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
    }
}

