using System;
using UnityEngine;

namespace BladeLab
{
    internal enum EnemyDecisionKind { Enter, Condition, Skipped, Interrupted, Applied, Transition }
    internal enum EnemyBreakpointTrigger { NodeEntry, ConditionChanged, StateTransition }

    [Serializable]
    internal struct EnemyDecision
    {
        public string Trial, Spawn, Label, Graph, Revision, Node, NodeLabel, Detail, Operator;
        public int Generation, Step, Order;
        public float Left, Right, Seconds;
        public bool Result;
        public EnemyDecisionKind Kind;
        public Vector3 Position;
        public SlimePhase Phase;
        public int Health;

        internal string Actor => $"{Label} / 第 {Generation} 次生成";
        internal string Description => Kind != EnemyDecisionKind.Condition ? Detail : string.IsNullOrEmpty(Operator)
            ? $"{Detail} · {(Result ? "成立" : "失败")}"
            : $"{Detail} · {Left:0.00} {Operator} {Right:0.00} · {(Result ? "成立" : "失败")}";
    }

    public sealed partial class SlimeAgent
    {
        private float? trialRetreatRange;
        internal string SpawnId => authoredSpawn?.Id ?? $"practice-enemy-{Id}";
        internal string SpawnLabel => authoredSpawn?.DisplayName ?? DisplayName;
        internal int SpawnGeneration { get; set; }
        internal Func<bool> DecisionSubscribed;
        internal Action<WorkbenchGraph, EnemyDecision> DecisionTrace;

        internal void ApplyTrialRetreatRange(float? value)
        {
            trialRetreatRange = value;
            reevaluateBehavior = value.HasValue;
        }

        private bool reevaluateBehavior;
        private bool TracingDecision => DecisionSubscribed?.Invoke() == true;

        private void TraceDecision(WorkbenchGraph graph, WorkbenchGraphNode node, EnemyDecisionKind kind,
            string detail, bool result = false, string operation = null, float left = 0f, float right = 0f)
        {
            DecisionTrace?.Invoke(graph, new EnemyDecision
            {
                Kind = kind, Node = node?.Id, NodeLabel = node?.Title ?? node?.Key, Detail = detail, Result = result,
                Operator = operation, Left = left, Right = right, Phase = Phase, Health = Health,
                Position = Position, Generation = SpawnGeneration, Spawn = SpawnId, Label = SpawnLabel
            });
        }

        private bool EvaluateDecisionCondition(WorkbenchGraph graph, WorkbenchGraphNode node,
            WorkbenchGraphCondition condition, float distance, bool result, float threshold = 0f)
        {
            if (!TracingDecision) return result;
            string operation = null;
            float left = distance, right = threshold;
            switch (condition)
            {
                case WorkbenchGraphCondition.TooClose: operation = "<"; right = RetreatRange; break;
                case WorkbenchGraphCondition.Detected: operation = "≤"; right = Tuning.DetectionRange; break;
                case WorkbenchGraphCondition.NotDetected: operation = ">"; right = Tuning.DetectionRange; break;
                case WorkbenchGraphCondition.InAttackRange: operation = "≤"; right = Tuning.AttackRange; break;
                case WorkbenchGraphCondition.OutOfAttackRange: operation = ">"; right = Tuning.AttackRange; break;
                case WorkbenchGraphCondition.Elapsed: operation = "≥"; left = logicStateElapsed + .00001f; break;
                case WorkbenchGraphCondition.IsHopper: operation = "="; left = (int)Kind; right = (int)SlimeKind.Hopper; break;
                case WorkbenchGraphCondition.IsSpitter: operation = "="; left = (int)Kind; right = (int)SlimeKind.Spitter; break;
            }
            TraceDecision(graph, node, EnemyDecisionKind.Condition, condition.ToString(), result, operation, left, right);
            return result;
        }
    }
}
