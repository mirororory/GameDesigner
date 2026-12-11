using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        private static string traceActor="", traceSearch="";
        private static int traceSequence=-1;
        private static bool compareTrace;
        private static void DrawSeedControls()
        {
            var status=Selected<SkillStatusDefinition>("SeedStatus");
            var next=(SkillStatusDefinition)EditorGUILayout.ObjectField("初始状态或免疫标签",status,typeof(SkillStatusDefinition),false);
            if(next!=status) SelectDocument("SeedStatus",next);
            if(!next)return;
            int target=SessionState.GetInt(Session+"SeedTarget",-1);
            int pick=EditorGUILayout.IntPopup("状态目标",target,new[]{"玩家","木桩","敌人 1","敌人 2","敌人 3"},new[]{-3,-1,0,1,2});
            SessionState.SetInt(Session+"SeedTarget",pick);
            int stacks=Mathf.Clamp(EditorGUILayout.IntField("初始层数",SessionState.GetInt(Session+"SeedStacks",1), WorkbenchChrome.Number),0,next.MaxStacks);
            SessionState.SetInt(Session+"SeedStacks",stacks);
        }
        internal static string[] TracePath(WorkbenchGraph source)
        {
            if(!source)return Array.Empty<string>();
            int last=game ? (traceSequence<0 ? int.MaxValue:traceSequence) : SessionState.GetInt(Session+"TraceCursor",-1);
            var asset=WorkbenchDocumentStore.Source(source);
            string guid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            var decisionPath = EnemyDecisionPath(guid);
            if (decisionPath.Length > 0) return decisionPath;
            if(last<0)return Array.Empty<string>();
            var records=game!=null?game.WorkbenchRecords:ReadRecords();
            string actor=game ? traceActor : SessionState.GetString(Session+"TraceActor","");
            return records.Where(r=>r.GraphGuid==guid && r.Sequence<=last && (string.IsNullOrEmpty(actor)||r.TargetId==actor))
                .Reverse().Take(16).Reverse().Select(r=>r.NodeId).ToArray();
        }
        private static string TraceLabel(WorkbenchTrialRecord r)=>$"{r.TrialSeconds:F3}s · {r.TargetId} {r.Detail}";
        private static void DrawTrace(IReadOnlyList<WorkbenchTrialRecord> records,Action<string,float> focus)
        {
            if(records.Count==0){GUILayout.Label("试招后可在这里按事件回看。",EditorStyles.miniLabel);return;}
            string[] actors=records.Select(r=>r.TargetId).Where(a=>!string.IsNullOrEmpty(a)).Distinct().ToArray();
            int old=Array.IndexOf(actors,traceActor)+1;
            int next=WorkbenchChrome.Popup("记录对象", old, new[]{"所有角色"}.Concat(actors).ToArray());
            traceActor=next==0?"":actors[next-1]; traceSearch=EditorGUILayout.TextField("查找事件或节点",traceSearch, WorkbenchChrome.Field);
            var rows=records.Where(r=>(traceActor=="" || r.TargetId==traceActor) &&
                (string.IsNullOrWhiteSpace(traceSearch) || ((r.Detail??"")+" "+r.NodeId+" "+r.Statuses+" "+r.Action).IndexOf(traceSearch,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
            if(rows.Length==0){GUILayout.Label("没有符合筛选的事件。");return;}
            int pos=Array.FindIndex(rows,r=>r.Sequence==traceSequence);
            if(pos<0) pos=rows.Length-1;
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button("上一事件", WorkbenchChrome.Standard,GUILayout.Width(70)))pos=Mathf.Max(0,pos-1);
                int current=EditorGUILayout.IntSlider(pos+1,1,rows.Length);
                pos=current-1;
                if(GUILayout.Button("下一事件", WorkbenchChrome.Standard,GUILayout.Width(70)))pos=Mathf.Min(rows.Length-1,pos+1);
                if(GUILayout.Button("最新", WorkbenchChrome.Standard,GUILayout.Width(44)))pos=rows.Length-1;
            }
            var item=rows[pos];
            traceSequence=game && pos==rows.Length-1 ? -1 : item.Sequence;
            EditorGUILayout.LabelField(TraceLabel(item),EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"施放 #{item.Cast}　{item.Action}　{ActionVisuals.Frame(item.TimelineSeconds)}f　{item.ActorState}　体力 {item.Stamina:0.#}　版本 {item.DraftRevision}",EditorStyles.wordWrappedMiniLabel);
            if(item.HasActor)EditorGUILayout.LabelField($"目标 {item.TargetState}　HP {item.TargetHealth}　状态 {item.Statuses}",EditorStyles.wordWrappedMiniLabel);
            if(!string.IsNullOrEmpty(item.NodeId))EditorGUILayout.SelectableLabel("节点 "+item.NodeId,EditorStyles.miniLabel,GUILayout.Height(16));
            if(GUILayout.Button(game?"结束试招并定位所选事件":"定位到对应帧与节点", WorkbenchChrome.Standard)) FocusRecord(item,focus);
            compareTrace=EditorGUILayout.Foldout(compareTrace,"比较上一次试招的执行路径",true, WorkbenchChrome.Foldout);
            if(!compareTrace)return;
            string saved=SessionState.GetString(Session+(game?"Results":"PreviousResults"),"");
            var other=saved.Length>0?JsonUtility.FromJson<SavedRecords>(saved)?.Entries:null;
            if(other==null || other.Length==0){GUILayout.Label("尚无上一轮记录。");return;}
            int n=Math.Min(other.Length,records.Count),i=0;
            for(;i<n;i++)
            {
                var a=other[i];var b=records[i];
                if(a.Action!=b.Action || a.NodeId!=b.NodeId || a.TargetId!=b.TargetId || a.Detail!=b.Detail ||
                    a.Result!=b.Result || a.TargetHealth!=b.TargetHealth || ActionVisuals.Frame(a.TimelineSeconds)!=ActionVisuals.Frame(b.TimelineSeconds)) break;
            }
            if(i==n && records.Count==other.Length){GUILayout.Label("当前保留的事件与动作帧一致。");return;}
            EditorGUILayout.HelpBox("首个差异 · 事件 "+(i+1)+"\n上次："+(i<other.Length?TraceLabel(other[i]):"结束")+"\n本次："+(i<records.Count?TraceLabel(records[i]):"结束"),MessageType.Info);
        }
    }
}
