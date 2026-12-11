using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum SkillNumberOutput { NodeValue, LastDamage, TargetCount, BuffStacks }
    [Serializable] public sealed class SkillDataLink
    {
        public string From, To, Output, Input;
    }
    [Serializable] public sealed class SkillDataProjection
    {
        public string NodeId, BuffKey;
        [Min(0)] public float TargetRadius;
        public SkillNumberOutput Number;
    }
    internal sealed class SkillDataValue
    {
        public int[] Targets;
        public float Value;
    }
    public sealed partial class WorkbenchGraph
    {
        public List<SkillDataLink> DataLinks = new List<SkillDataLink>();
        public List<SkillDataProjection> Projections = new List<SkillDataProjection>();
        internal bool ValidateDataLinks(out string error, out string nodeId)
        {
            var occupied = new HashSet<(string,string)>();
            foreach (var e in DataLinks ?? Enumerable.Empty<SkillDataLink>())
            {
                if (e==null || Kind!=WorkbenchGraphKind.SkillFlow || FindNode(e.From)==null || FindNode(e.To)==null ||
                    e.From==e.To || e.Output!=e.Input || (e.Input!="targets" && e.Input!="value") || !occupied.Add((e.To,e.Input)))
                { nodeId = FindNode(e?.To)?.Id ?? FindNode(e?.From)?.Id; error="数据线必须连接不同节点的同类型端口，每个输入只接受一条线。"; return false; }
            }
            nodeId = null; error=null; return true;
        }
    }
    public sealed partial class SkillAtom
    {
        internal SkillAtom WithValue(float value)
        {
            var copy=(SkillAtom)MemberwiseClone();
            copy.Value=value;
            return copy;
        }
    }
    public sealed partial class PracticeGame
    {
        private static bool ReadPort(WorkbenchGraph graph,string node,string port,SkillRun run,out SkillDataValue data)
        {
            data=null;
            var link=graph.DataLinks?.Find(e=>e!=null && e.To==node && e.Input==port);
            if(link==null) return false;
            run.Data.TryGetValue(link.From,out data);
            return true;
        }
        private static int ReadGraphTarget(WorkbenchGraph graph,WorkbenchGraphNode node,SkillRun run,int fallback)
        {
            if(!ReadPort(graph,node.Id,"targets",run,out var data)) return fallback;
            return data?.Targets?.Length>0 ? data.Targets[0] : NoSkillTarget;
        }
        private void ExecuteGraphRule(WorkbenchGraph graph,WorkbenchGraphNode node,SkillRule rule,SkillRun run,SkillCast cast,int target,float time)
        {
            var targets=ReadPort(graph,node.Id,"targets",run,out var set) ? set?.Targets??Array.Empty<int>() : new[]{target};
            bool input=ReadPort(graph,node.Id,"value",run,out var number);
            if(input && number==null)
            {
                RecordGraphStep(graph,node.Id,SkillTargetLabel(target),"输入数值的节点在本次分支尚未执行",time);
                run.Data.Remove(node.Id);
                return;
            }
            foreach(int recipient in targets) ExecuteSkillAtoms(rule,run,cast,recipient,time,input ? (float?)number.Value : null);
            CaptureGraphOutput(graph,node,run,cast,target,time,targets);
        }
        private void CaptureGraphOutput(WorkbenchGraph graph,WorkbenchGraphNode node,SkillRun run,SkillCast cast,int target,float time,int[] input=null)
        {
            if(graph.DataLinks==null || !graph.DataLinks.Exists(e=>e!=null && e.From==node.Id)) return;
            var p=graph.Projections?.Find(v=>v!=null && v.NodeId==node.Id);
            var targets=input ?? (target==NoSkillTarget ? Array.Empty<int>() : new[]{target});
            if(p!=null && p.TargetRadius>0 && SkillTargetPosition(target==NoSkillTarget?CasterSkillTarget:target,out var center))
            {
                var found=new List<int>();
                if(!MonstersEnabled && SkillTargetPosition(DummySkillTarget,out var dummyPoint) && Vector3.Distance(dummyPoint,center)<=p.TargetRadius) found.Add(DummySkillTarget);
                if(MonstersEnabled && Encounter!=null) for(int i=0;i<Encounter.Count;i++)
                    if(Encounter[i].Alive && SkillTargetPosition(i,out var point) && Vector3.Distance(point,center)<=p.TargetRadius) found.Add(i);
                targets=found.ToArray();
            }
            float value=node.Value;
            if(p?.Number==SkillNumberOutput.TargetCount) value=targets.Length;
            if(p?.Number==SkillNumberOutput.BuffStacks) value=SkillStacks(target,p.BuffKey);
            if(p?.Number==SkillNumberOutput.LastDamage)
            {
                value=0;
                for(int i=skillReceipts.Count-1;i>=0;i--)
                {
                    var receipt=skillReceipts[i];
                    if(cast!=null && receipt.CastId==cast.Id && receipt.Target==SkillTargetLabel(target))
                    {value=receipt.Applied;break;}
                }
            }
            run.Data[node.Id]=new SkillDataValue{Targets=targets,Value=value};
        }
    }
}
