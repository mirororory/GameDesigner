using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        [Serializable] private sealed class CaseQueue
        {
            public string[] Cases,OldBindings;
            public int Index;
            public string Settings,Presentation,Report;
        }
        private const string BatchKey=Session+"CaseQueue";
        private static readonly string[] Slots={"Skill","BehaviorTree","LogicStateMachine","AnimationStateMachine","SeedStatus"};
        private static string GuidOf(UnityEngine.Object asset)=>asset?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)):"";
        private static void DrawCases(string settings,CombatPresentation presentation)
        {
            var filter=Selected<ScriptableObject>("CaseFilter");
            var choice=(ScriptableObject)EditorGUILayout.ObjectField("用例引用筛选",filter,typeof(ScriptableObject),false);
            if(choice!=filter)SelectDocument("CaseFilter",choice);
            if(GUILayout.Button(choice?"运行引用此资产的试招用例":"运行项目技能试招用例", WorkbenchChrome.Standard))
            {
                string dependency=AssetDatabase.GetAssetPath(choice);
                var ids=AssetDatabase.FindAssets("t:WorkbenchSkillCase").Where(id=>!choice ||
                    AssetDatabase.GetDependencies(AssetDatabase.GUIDToAssetPath(id),true).Contains(dependency)).ToArray();
                if(ids.Length==0){problem="没有匹配的用例。";return;}
                Array.Sort(ids,StringComparer.Ordinal);
                var q=new CaseQueue{Cases=ids,Settings=settings,Presentation=EditorJsonUtility.ToJson(presentation),
                    OldBindings=Slots.Select(s=>SessionState.GetString(Session+s,"")).ToArray(),Report=""};
                StartCase(q);
            }
            string result=SessionState.GetString(Session+"CaseReport","");
            if(result.Length>0)EditorGUILayout.HelpBox(result,MessageType.Info);
        }
        private static WorkbenchSkillCase LoadCase(CaseQueue q)=>AssetDatabase.LoadAssetAtPath<WorkbenchSkillCase>(AssetDatabase.GUIDToAssetPath(q.Cases[q.Index]));
        private static void EndQueue(CaseQueue q)
        {
            for(int i=0;i<Slots.Length;i++)SessionState.SetString(Session+Slots[i],q.OldBindings[i]);
            SessionState.EraseString(BatchKey);SessionState.SetString(Session+"CaseReport",q.Report);
        }
        private static void StartCase(CaseQueue q)
        {
            var c=LoadCase(q);
            if(!c || !c.Skill){q.Report+="用例或技能引用丢失。";EndQueue(q);return;}
            var frames=(c.ExtraAttackFrames??Array.Empty<int>()).Where(f=>f>=0).Distinct().OrderBy(f=>f).ToArray();
            SelectDocument("Skill",c.Skill);SelectDocument("BehaviorTree",c.Behavior);SelectDocument("LogicStateMachine",c.Logic);
            SelectDocument("AnimationStateMachine",c.Animation);SelectDocument("SeedStatus",c.StartingStatus);
            SessionState.SetString(BatchKey,JsonUtility.ToJson(q));
            var req=new WorkbenchTrialRequest{Action=c.Skill.EntryMove.ToString(),Distance=c.Distance,SettingsJson=q.Settings,
                PresentationJson=q.Presentation,InitialStamina=PracticeGame.MaxStamina,ExtraFrames=frames,StatusGuid=GuidOf(c.StartingStatus),
                SeedTarget=c.StatusTarget,SeedStacks=c.StartingStacks};
            Launch(req,AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath),true);
            if(!IsActive){q.Report+="启动失败："+problem;EndQueue(q);}
        }
        private static void TickCase()
        {
            if(!game)return;
            string json=SessionState.GetString(BatchKey,"");
            if(json.Length==0)return;
            var q=JsonUtility.FromJson<CaseQueue>(json);var c=LoadCase(q);
            if(!c || game.WorkbenchTime*60>=c.DurationFrames){SessionState.SetBool(Session+"CaseFinished",true);Stop();}
        }
        private static void AdvanceCase()
        {
            string json=SessionState.GetString(BatchKey,"");if(json.Length==0)return;
            var q=JsonUtility.FromJson<CaseQueue>(json);var c=LoadCase(q);var records=ReadRecords();
            string guid=c && c.Skill?GuidOf(c.Skill.Flow):"";
            int n=records.Count(r=>r.GraphGuid==guid && r.NodeId==c?.ExpectedNode);
            bool finished=SessionState.GetBool(Session+"CaseFinished",false);
            q.Report+=(c?c.name:"已移除")+"："+(!finished?"中止":c && n==c.NodeVisits?"通过":"不符")+"，节点次数 "+n+"\n";
            SessionState.SetBool(Session+"CaseFinished",false);
            if(!finished || ++q.Index>=q.Cases.Length){EndQueue(q);return;}
            EditorApplication.delayCall+=()=>StartCase(q);
        }
    }
}
