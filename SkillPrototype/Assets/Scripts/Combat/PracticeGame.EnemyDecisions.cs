using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const int DecisionCapacity = 2048;
        private readonly Queue<EnemyDecision> enemyDecisions = new Queue<EnemyDecision>(DecisionCapacity);
        private readonly Dictionary<string, float> pendingRetreat = new Dictionary<string, float>();
        private readonly Dictionary<string, float> appliedRetreat = new Dictionary<string, float>();
        private readonly List<EnemyDecision> thresholdApplications = new List<EnemyDecision>();
        private int decisionStep, decisionOrder, decisionCount;
        private string trialRun;
        internal string MonitoredSpawn;
        internal int MonitoredGeneration;
        internal int MonitorStep { get; private set; }
        private int watchAfterStep;
        internal string BreakGraph, BreakNode;
        internal EnemyBreakpointTrigger BreakTrigger;
        private readonly Dictionary<string, bool> breakConditions = new Dictionary<string, bool>();
        internal EnemyDecision? BreakHit { get; private set; }
        private bool decisionPausePending;
        internal IEnumerable<EnemyDecision> EnemyDecisions => enemyDecisions;
        internal IReadOnlyList<EnemyDecision> ThresholdApplications => thresholdApplications;
        internal EnemyDecision? FirstDroppedDecision { get; private set; }
        internal readonly Dictionary<WorkbenchGraph, string> TrialGraphRevisions = new Dictionary<WorkbenchGraph, string>();

        private void ResetEnemyDecisions()
        {
            trialRun = Guid.NewGuid().ToString("N");
            decisionStep = decisionOrder = decisionCount = 0;
            enemyDecisions.Clear();
            pendingRetreat.Clear();
            appliedRetreat.Clear();
            thresholdApplications.Clear();
            BreakHit = FirstDroppedDecision = null;
            breakConditions.Clear();
            decisionPausePending = false;
            MonitorStep = watchAfterStep = 0;
            if (ReplayingControls)
            {
                MonitoredSpawn = LastTake.MonitoredSpawn;
                MonitoredGeneration = LastTake.MonitoredGeneration;
                MonitorStep = LastTake.MonitorStep;
                watchAfterStep = MonitorStep;
            }
            if (Encounter == null) return;
            for (int i = 0; i < Encounter.Count; i++)
            {
                Encounter[i].SpawnGeneration = 0;
                Encounter[i].ApplyTrialRetreatRange(null);
            }
        }

        internal void MonitorEnemy(string spawn, int generation)
        {
            MonitoredSpawn = spawn;
            MonitoredGeneration = generation;
            MonitorStep = watchAfterStep = decisionStep + 1;
            BreakHit = null;
            breakConditions.Clear();
        }

        internal void SetDecisionBreakpoint(string graph, string node, EnemyBreakpointTrigger trigger)
        {
            BreakGraph = graph;
            BreakNode = node;
            BreakTrigger = trigger;
            breakConditions.Clear();
            BreakHit = null;
        }

        private bool Watching(SlimeAgent slime) => workbenchTrial != null && decisionStep >= watchAfterStep && slime.SpawnId == MonitoredSpawn &&
            slime.SpawnGeneration == MonitoredGeneration;

        internal bool QueueTrialRetreat(string spawn, float value)
        {
            if (workbenchTrial == null || !EnemyArchetype.ValidRetreatRange(value) || Encounter == null) return false;
            for (int i = 0; i < Encounter.Count; i++)
            {
                if (Encounter[i].SpawnId != spawn) continue;
                pendingRetreat[spawn] = value;
                return true;
            }
            return false;
        }

        private void BeginEnemyDecisionStep()
        {
            if (workbenchTrial == null) return;
            decisionStep++;
            decisionOrder = 0;
            if (Encounter == null) return;
            if (ReplayingControls && LastTake.Applications != null)
                foreach (var application in LastTake.Applications)
                    if (application.Step == decisionStep) pendingRetreat[application.Spawn] = application.Right;
            if (pendingRetreat.Count == 0) return;
            for (int i = 0; i < Encounter.Count; i++)
            {
                var slime = Encounter[i];
                if (!pendingRetreat.TryGetValue(slime.SpawnId, out float range)) continue;
                float previous = slime.RetreatRange;
                slime.ApplyTrialRetreatRange(range);
                appliedRetreat[slime.SpawnId] = range;
                var change = new EnemyDecision
                {
                    Spawn = slime.SpawnId, Label = slime.SpawnLabel, Generation = slime.SpawnGeneration,
                    Kind = EnemyDecisionKind.Applied, Left = previous, Right = range,
                    Detail = $"后跳距离 {previous:0.00} → {range:0.00} 米", Phase = slime.Phase,
                    Position = slime.Position, Health = slime.Health
                };
                change = StampDecision(null, change);
                thresholdApplications.Add(change);
                AppendDecision(change);
            }
            pendingRetreat.Clear();
        }

        internal bool RetreatApplicationPending(string spawn) => pendingRetreat.ContainsKey(spawn);
        internal bool RetreatApplicationActive(string spawn) => appliedRetreat.ContainsKey(spawn);

        private EnemyDecision StampDecision(WorkbenchGraph graph, EnemyDecision entry)
        {
            entry.Graph = graph && TrialGraphIds.TryGetValue(graph, out var id) ? id : null;
            entry.Revision = graph && TrialGraphRevisions.TryGetValue(graph, out var revision) ? revision : TrialDraftRevision;
            entry.Trial = trialRun;
            entry.Step = decisionStep;
            entry.Order = ++decisionOrder;
            entry.Seconds = workbenchClock;
            return entry;
        }

        private void RecordEnemyDecision(WorkbenchGraph graph, EnemyDecision entry)
        {
            entry = StampDecision(graph, entry);
            AppendDecision(entry);
            if (string.IsNullOrEmpty(BreakNode) || entry.Node != BreakNode || entry.Graph != BreakGraph ||
                !MatchesDecisionBreakpoint(entry) || decisionPausePending) return;
            BreakHit = entry;
            decisionPausePending = true;
        }

        private bool MatchesDecisionBreakpoint(EnemyDecision entry)
        {
            if (BreakTrigger == EnemyBreakpointTrigger.NodeEntry) return entry.Kind == EnemyDecisionKind.Enter;
            if (BreakTrigger == EnemyBreakpointTrigger.StateTransition) return entry.Kind == EnemyDecisionKind.Transition;
            if (entry.Kind != EnemyDecisionKind.Condition) return false;
            string key = entry.Detail;
            bool changed = breakConditions.TryGetValue(key, out bool before) && before != entry.Result;
            breakConditions[key] = entry.Result;
            return changed;
        }

        private void AppendDecision(EnemyDecision entry)
        {
            if (enemyDecisions.Count == DecisionCapacity) FirstDroppedDecision = enemyDecisions.Dequeue();
            enemyDecisions.Enqueue(entry);
            decisionCount++;
        }

        private void PauseAfterDecisionFrame()
        {
            if (!decisionPausePending) return;
            decisionPausePending = false;
            Paused = true;
        }

        internal void StepToNextEnemyDecision()
        {
            if (string.IsNullOrEmpty(MonitoredSpawn)) return;
            int start = decisionCount;
            Paused = true;
            for (int i = 0; i < 180 && start == decisionCount && !ReplayCompleted; i++) StepEnemySimulation();
        }
    }
}
