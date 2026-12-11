using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchContentExamples
    {
        [MenuItem("Blade Lab/示例/创建统一工作台示例")]
        public static void Create()
        {
            WorkbenchArmory.Create();
            foreach (WorkbenchGraphKind kind in Enum.GetValues(typeof(WorkbenchGraphKind))) WorkbenchGraphExamples.Ensure(kind);
            string folder="Assets/Settings/WorkbenchGraphs/";
            foreach(bool combo in new[]{true,false})
            {
                string title=combo?"横斩命中接突刺":"三层印记引爆";
                string path=folder+title+".asset";
                var skill=AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
                if (!skill) skill=CombatWorkbench.WriteSkillExample(combo,path,title);
                string casePath=folder+title+"用例.asset";
                if(!AssetDatabase.LoadMainAssetAtPath(casePath))
                {
                    var take=ScriptableObject.CreateInstance<WorkbenchSkillCase>();
                    take.Skill=skill;take.ExtraAttackFrames=combo ? new[]{19} : new[]{66,132};
                    take.DurationFrames=combo?110:210;take.ExpectedNode=combo?"thrust":"burst";
                    AssetDatabase.CreateAsset(take,casePath);
                }
            }
            var room = AssetDatabase.LoadAssetAtPath<LevelLayout>("Assets/Settings/Levels/三敌训练室.asset");
            if (room && !AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelSceneAuthoring.ScenePath(room)))
                LevelSceneAuthoring.Generate(room);
            AssetDatabase.SaveAssets();
            Debug.Log("Blade Lab 工作台示例资产已就绪");
        }
    }
}
