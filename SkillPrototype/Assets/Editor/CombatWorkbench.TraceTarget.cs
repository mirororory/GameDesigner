namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        internal void SetTraceTarget(WorkbenchTrialRecord record)
        {
            if(record.TargetId!="玩家") target=record.TargetLocal;
            status=$"记录目标 {record.TargetId} · HP {record.TargetHealth} · {record.TargetState} · {record.Statuses}";
        }
    }
}
