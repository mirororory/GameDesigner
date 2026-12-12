using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchDataLinkGUI
    {
        internal static void Draw(WorkbenchGraph graph,string selectedNodeId)
        {
            if(!graph || graph.Kind!=WorkbenchGraphKind.SkillFlow || graph.FindNode(selectedNodeId)==null) return;
            var nodes=graph.Nodes.Where(n=>n.Id!=selectedNodeId).ToArray();
            string[] labels=new[]{"未连接"}.Concat(nodes.Select(n=>string.IsNullOrEmpty(n.Title)?n.Id:n.Title+" · "+n.Id)).ToArray();
            GUILayout.Label("数据端口",EditorStyles.miniBoldLabel);
            foreach(string port in new[]{"targets","value"})
            {
                var link=graph.DataLinks.Find(e=>e.To==selectedNodeId && e.Input==port);
                int current=link==null ? 0 : System.Array.FindIndex(nodes,n=>n.Id==link.From)+1;
                int next=WorkbenchChrome.Popup(port=="targets"?"输入目标集合":"输入数值", current, labels);
                if(next==current) continue;
                Undo.RecordObject(graph,"修改数据连线");
                if(link!=null) graph.DataLinks.Remove(link);
                if(next>0) graph.DataLinks.Add(new SkillDataLink{From=nodes[next-1].Id,To=selectedNodeId,Input=port,Output=port});
                WorkbenchDocumentStore.Notify();
            }
            var projection=graph.Projections.Find(p=>p.NodeId==selectedNodeId);
            EditorGUI.BeginChangeCheck();
            var number=(SkillNumberOutput)WorkbenchChrome.EnumPopup("输出数值",projection?.Number??SkillNumberOutput.NodeValue);
            float radius=Mathf.Max(0,EditorGUILayout.DelayedFloatField("输出目标半径（米）",projection?.TargetRadius??0, WorkbenchChrome.Number));
            string key=number==SkillNumberOutput.BuffStacks ? EditorGUILayout.DelayedTextField("状态键",projection?.BuffKey??"", WorkbenchChrome.Field) : "";
            if(EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(graph,"修改节点数据输出");
                if(projection==null) graph.Projections.Add(projection=new SkillDataProjection{NodeId=selectedNodeId});
                projection.Number=number; projection.TargetRadius=radius; projection.BuffKey=key; WorkbenchDocumentStore.Notify();
            }
        }
    }
}
