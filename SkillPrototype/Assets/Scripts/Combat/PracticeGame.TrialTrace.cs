using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private int trialSequence;
        internal int TrialSequence => trialSequence;
        internal SkillStatusDefinition TrialSeedStatus;
        internal void RecordWorkbenchSettlement(string target,string detail,float timelineSeconds,int castId)
        {
            if(workbenchTrial==null) return;
            RecordWorkbench(WorkbenchResult.Received,ActiveMove.ToString(),timelineSeconds,detail);
            int i=workbenchRecords.Count-1;
            var r=workbenchRecords[i]; r.Cast=castId; r.TargetId=target;
            SnapshotTarget(ref r); workbenchRecords[i]=r;
        }
        private void SnapshotTarget(ref WorkbenchTrialRecord record)
        {
            record.Stamina=Stamina; record.ActorHealth=PlayerHealth; record.ActorState=ActionState.ToString();
            int id=-2;
            if(record.TargetId=="木桩") id=-1;
            else if(record.TargetId=="玩家") id=-3;
            else if(record.TargetId!=null && record.TargetId.StartsWith("史莱姆 ",StringComparison.Ordinal) &&
                int.TryParse(record.TargetId.Substring(4),out int number)) id=number-1;
            if(id>=0 && Encounter!=null && id<Encounter.Count)
            {
                var enemy=Encounter[id]; record.TargetHealth=enemy.Health;
                record.TargetState=enemy.Phase.ToString(); record.TargetPosition=enemy.Position;
            }
            else if(id==-1 && dummy){record.TargetHealth=Health; record.TargetPosition=dummy.position;record.TargetState="木桩";}
            else if(id==-3 && fighter){record.TargetHealth=PlayerHealth;record.TargetPosition=fighter.position;record.TargetState=record.ActorState;}
            else return;
            record.HasActor=true;
            if(fighter){Vector3 p=fighter.InverseTransformPoint(record.TargetPosition);record.TargetLocal=new Vector2(p.x,p.z);}
            var states=new List<string>();
            foreach(var pair in skillBuffs)
                if(pair.Key.Item1==id && pair.Value.Stacks>0 && pair.Value.Expires>skillClock)
                    states.Add(pair.Key.Item2+" ×"+pair.Value.Stacks);
            states.Sort(StringComparer.Ordinal);
            record.Statuses=string.Join("、",states);
        }
        internal void StepToNextTrialEvent()
        {
            if(workbenchTrial==null) return;
            int start=trialSequence;
            Paused=true;
            for(int i=0;i<180 && start==trialSequence;i++) StepTrialInput();
        }
    }
}
