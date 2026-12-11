using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class SlimeAgent
    {
        private WorkbenchGraphRuntime behaviorGraph, logicGraph;
        private float logicStateElapsed;
        private bool holdingGraphState;
        private int behaviorSignals = -1;
        private Vector3 patrolCenter, patrolDirection;
        private int nextPatrolSide;
        internal float RetreatRange => trialRetreatRange ?? EnemyArchetype.ResolveRetreatRange(Tuning.AttackRange, Archetype, authoredSpawn);
        private WorkbenchGraphNode activeBehaviorTask;
        internal float PhaseElapsed => phaseElapsed;

        internal void SetGraphs(WorkbenchGraph behavior, WorkbenchGraph logic,
            Action<WorkbenchGraph, string, string> trace)
        {
            EndBehaviorTask("取消");
            behaviorSignals = -1;
            behaviorGraph = behavior && behavior.Kind == WorkbenchGraphKind.BehaviorTree && behavior.Validate(out _)
                ? new WorkbenchGraphRuntime(behavior, trace) : null;
            logicGraph = logic && logic.Kind == WorkbenchGraphKind.LogicStateMachine && logic.Validate(out _)
                ? new WorkbenchGraphRuntime(logic, (graph, id, detail) =>
                {
                    trace?.Invoke(graph, id, detail);
                    if (TracingDecision && detail == "进入")
                        TraceDecision(graph, graph.FindNode(id), EnemyDecisionKind.Enter, "进入状态");
                    else if (TracingDecision)
                        TraceDecision(graph, graph.FindNode(id), EnemyDecisionKind.Transition, detail);
                }) : null;
        }

        internal void InitializeAuthoredGraphState(Vector3 target)
        {
            if (Alive && Phase == SlimePhase.Idle) ResetGraphState(target);
        }

        private void ResetGraphState(Vector3 target)
        {
            EndBehaviorTask("取消");
            behaviorSignals = -1;
            if (logicGraph == null) return;
            logicGraph.Reset();
            BeginGraphState(logicGraph.State, target, true);
        }

        private void ResetPatrol()
        {
            patrolCenter = root.position;
            patrolDirection = root.right;
            nextPatrolSide = 1;
        }

        private bool GraphOwnsPhase() => logicGraph != null &&
            Enum.TryParse(logicGraph.State?.Key, out SlimePhase phase) && phase == Phase;

        private void EndBehaviorTask(string reason)
        {
            behaviorGraph?.TraceTask(activeBehaviorTask, reason);
            activeBehaviorTask = null;
        }

        private void EnterHardInterrupt(SlimePhase phase, float duration)
        {
            if (TracingDecision)
                TraceDecision(behaviorGraph?.Asset ?? logicGraph?.Asset, activeBehaviorTask,
                    EnemyDecisionKind.Interrupted, phase == SlimePhase.Dead ? "击败，取消当前任务" : "受击硬直，取消当前任务");
            EndBehaviorTask("取消");
            behaviorSignals = -1;
            var signal = phase == SlimePhase.Dead ? WorkbenchGraphCondition.Defeated : WorkbenchGraphCondition.Stunned;
            if (logicGraph != null)
            {
                var next = logicGraph.Transition((edge, _) => edge.Interrupt && edge.Condition == signal &&
                    logicGraph.Asset.FindNode(edge.To)?.Key == phase.ToString(), 0f, out bool changed, true);
                if (changed)
                {
                    logicStateElapsed = 0f;
                    if (next.Value > 0f) duration = next.Value;
                }
            }
            Enter(phase, duration);
        }

        private void ReactToBehaviorSignals(Vector3 target, List<SlimeShot> launches)
        {
            if (!Alive || Phase == SlimePhase.Stagger || behaviorGraph == null && logicGraph == null) return;
            float distance = SlimeMotion.Ground(target - root.position).magnitude;
            int signals = (distance <= Tuning.DetectionRange ? 1 : 0) |
                          (distance <= Tuning.AttackRange ? 2 : 0) |
                          (distance < RetreatRange ? 4 : 0);
            if (Phase == SlimePhase.Guard && distance <= Tuning.DetectionRange)
                Face(SlimeMotion.Ground(target - root.position));
            bool changed = reevaluateBehavior || behaviorSignals >= 0 && behaviorSignals != signals;
            reevaluateBehavior = false;
            behaviorSignals = signals;
            if (GraphOwnsPhase())
            {
                TransitionGraph(target, 0f, launches, true, changed);
                return;
            }
            if (!changed || behaviorGraph == null ||
                Phase is not (SlimePhase.Idle or SlimePhase.Approach or SlimePhase.Telegraph or SlimePhase.Guard or SlimePhase.Patrol or SlimePhase.Retreat)) return;
            var task = ChooseBehavior(target, distance);
            if (task == activeBehaviorTask) return;
            if (TracingDecision && activeBehaviorTask != null)
                TraceDecision(behaviorGraph.Asset, activeBehaviorTask, EnemyDecisionKind.Interrupted, "感知条件变化，重新选择优先分支");
            EndBehaviorTask("取消");
            HopHeight = 0f;
            RunBehaviorTask(task, target, distance);
        }

        private bool TransitionGraph(Vector3 target, float timeOffset, List<SlimeShot> launches,
            bool early = false, bool signalsChanged = false)
        {
            if (!GraphOwnsPhase() || Phase == SlimePhase.Dead) return false;
            float distance = SlimeMotion.Ground(target - root.position).magnitude;
            WorkbenchGraphNode decision = null;
            bool decided = false;
            WorkbenchGraphCondition? usedCondition = null;
            var next = logicGraph.Transition((edge, _) =>
            {
                if (early && !edge.Interrupt && edge.Condition != WorkbenchGraphCondition.Elapsed &&
                    !(signalsChanged && edge.Condition == WorkbenchGraphCondition.BehaviorDecision &&
                      Phase is SlimePhase.Idle or SlimePhase.Approach or SlimePhase.Guard or SlimePhase.Patrol or SlimePhase.Retreat)) return false;
                if (edge.Condition != WorkbenchGraphCondition.BehaviorDecision)
                {
                    bool matched = edge.Condition == WorkbenchGraphCondition.Elapsed
                        ? logicStateElapsed + .00001f >= edge.Threshold
                        : SlimeCondition(edge.Condition, distance);
                    EvaluateDecisionCondition(logicGraph.Asset, logicGraph.State, edge.Condition, distance, matched, edge.Threshold);
                    if (matched) usedCondition = edge.Condition;
                    return matched;
                }
                if (behaviorGraph == null) return false;
                if (!decided)
                {
                    decision = ChooseBehavior(target, distance);
                    decided = true;
                }
                return TaskPhase(decision).ToString() == logicGraph.Asset.FindNode(edge.To)?.Key &&
                       (!early || edge.To != logicGraph.State.Id);
            }, 0f, out bool changed, !early);
            if (!changed)
            {
                if (early || Phase == SlimePhase.Stagger) return false;
                holdingGraphState = true;
                phaseDuration = phaseElapsed + .05f;
                return true;
            }

            if ((!early || usedCondition == WorkbenchGraphCondition.Elapsed) && Phase == SlimePhase.Telegraph && Kind == SlimeKind.Spitter &&
                next.Key == nameof(SlimePhase.Recover))
                LaunchOrb(timeOffset, launches);
            EndBehaviorTask(early ? "取消" : "完成");
            var acceptedTask = decided && TaskPhase(decision).ToString() == next.Key ? decision : null;
            if (acceptedTask != null) StartBehaviorTask(acceptedTask);
            HopHeight = 0f;
            BeginGraphState(next, target, false, acceptedTask?.Value ?? 0f);
            return true;
        }

        private void BeginGraphState(WorkbenchGraphNode node, Vector3 target, bool reset, float taskDuration = 0f)
        {
            logicStateElapsed = 0f;
            if (!Enum.TryParse(node?.Key, out SlimePhase phase)) return;
            float duration = node.Value > 0f ? node.Value : taskDuration;
            Vector3 offset = SlimeMotion.Ground(target - root.position);
            float distance = offset.magnitude;
            Vector3 forward = distance > .0001f ? offset / distance : root.forward;
            switch (phase)
            {
                case SlimePhase.Guard:
                case SlimePhase.Patrol:
                case SlimePhase.Retreat:
                    BeginBehaviorMovement(phase, forward, duration);
                    break;
                case SlimePhase.Approach:
                    if (!TryApproach(forward, distance, duration))
                        Enter(SlimePhase.Approach, duration > 0f ? duration : Tuning.HopDuration);
                    break;
                case SlimePhase.Telegraph:
                    BeginTelegraph(forward, distance, duration);
                    break;
                case SlimePhase.Lunge:
                    if (Phase != SlimePhase.Telegraph) BeginTelegraph(forward, distance);
                    lungeContacted = false;
                    Enter(phase, duration > 0f ? duration : Mathf.Max(.11f, AttackLength / Mathf.Max(.15f, Tuning.Speed)));
                    break;
                case SlimePhase.Recover:
                    Enter(phase, duration > 0f ? duration : AttackRecovery);
                    break;
                default:
                    Enter(phase, duration > 0f ? duration : reset && phase == SlimePhase.Idle ? Tuning.InitialWait : .16f);
                    break;
            }
        }

        private bool RunBehaviorGraph(Vector3 target, float distance)
        {
            if (behaviorGraph == null) return false;
            EndBehaviorTask("完成");
            RunBehaviorTask(ChooseBehavior(target, distance), target, distance);
            return true;
        }

        private WorkbenchGraphNode ChooseBehavior(Vector3 target, float distance)
        {
            Vector3 offset = SlimeMotion.Ground(target - root.position);
            Vector3 forward = distance > .0001f ? offset / distance : root.forward;
            return behaviorGraph.EvaluateTree(node => Enum.TryParse(node.Key, out WorkbenchGraphCondition condition) &&
                EvaluateDecisionCondition(behaviorGraph.Asset, node, condition, distance, SlimeCondition(condition, distance)), node =>
                {
                    if (node.Key == "Retreat")
                        return (WalkTo(root.position, root.position - forward * Tuning.HopDistance) - root.position).sqrMagnitude > .015f;
                    if (node.Key != "Approach") return true;
                    float hop = Mathf.Min(Tuning.HopDistance, Mathf.Max(0f, distance - Tuning.AttackRange + .42f));
                    return (WalkTo(root.position, root.position + forward * hop) - root.position).sqrMagnitude > .015f;
                }, TracingDecision ? (node, entered) => TraceDecision(behaviorGraph.Asset, node,
                    entered ? EnemyDecisionKind.Enter : EnemyDecisionKind.Skipped,
                    entered ? "进入节点" : "分支短路 · 未求值") : null);
        }

        private static SlimePhase TaskPhase(WorkbenchGraphNode node) => node?.Key switch
        {
            "Approach" => SlimePhase.Approach,
            "Attack" => SlimePhase.Telegraph,
            "Guard" => SlimePhase.Guard,
            "Patrol" => SlimePhase.Patrol,
            "Retreat" => SlimePhase.Retreat,
            _ => SlimePhase.Idle
        };

        private void StartBehaviorTask(WorkbenchGraphNode task)
        {
            activeBehaviorTask = task;
            behaviorGraph.TraceTask(task, "运行");
        }

        private void RunBehaviorTask(WorkbenchGraphNode task, Vector3 target, float distance)
        {
            Vector3 forward = distance > .0001f ? SlimeMotion.Ground(target - root.position) / distance : root.forward;
            float duration = task?.Value ?? 0f;
            StartBehaviorTask(task);
            var phase = TaskPhase(task);
            switch (phase)
            {
                case SlimePhase.Guard:
                case SlimePhase.Patrol:
                case SlimePhase.Retreat:
                    BeginBehaviorMovement(phase, forward, duration);
                    return;
                case SlimePhase.Approach:
                    if (TryApproach(forward, distance, duration)) return;
                    break;
                case SlimePhase.Telegraph:
                    BeginTelegraph(forward, distance, duration);
                    return;
            }
            Enter(SlimePhase.Idle, duration > 0f ? duration : .16f);
        }

        private void BeginBehaviorMovement(SlimePhase phase, Vector3 towardPlayer, float duration)
        {
            if (phase == SlimePhase.Guard)
            {
                Face(towardPlayer);
                Enter(phase, duration > 0f ? duration : .22f);
                return;
            }

            motionStart = root.position;
            Vector3 destination;
            if (phase == SlimePhase.Patrol)
            {
                destination = patrolCenter + patrolDirection * (Tuning.HopDistance * nextPatrolSide);
                nextPatrolSide = -nextPatrolSide;
            }
            else destination = motionStart - towardPlayer * Tuning.HopDistance;
            motionEnd = WalkTo(motionStart, destination);
            Face(phase == SlimePhase.Retreat ? towardPlayer : motionEnd - motionStart);
            Enter(phase, duration > 0f ? duration : Tuning.HopDuration);
        }

        private bool SlimeCondition(WorkbenchGraphCondition condition, float distance) => condition switch
        {
            WorkbenchGraphCondition.Always => true,
            WorkbenchGraphCondition.Detected => distance <= Tuning.DetectionRange,
            WorkbenchGraphCondition.NotDetected => distance > Tuning.DetectionRange,
            WorkbenchGraphCondition.InAttackRange => distance <= Tuning.AttackRange,
            WorkbenchGraphCondition.TooClose => distance < RetreatRange,
            WorkbenchGraphCondition.OutOfAttackRange => distance > Tuning.AttackRange,
            WorkbenchGraphCondition.IsHopper => Kind == SlimeKind.Hopper,
            WorkbenchGraphCondition.IsSpitter => Kind == SlimeKind.Spitter,
            WorkbenchGraphCondition.Healthy => Phase != SlimePhase.Stagger || phaseElapsed >= phaseDuration,
            _ => false
        };
    }
}
