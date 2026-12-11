using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BladeLab
{
    public enum WorkbenchGraphKind { SkillFlow, BehaviorTree, LogicStateMachine, AnimationStateMachine }
    public enum WorkbenchGraphNodeKind
    {
        Entry, End, SkillAction, SkillCondition, Wait, Selector, Sequence, Condition, Task, State, AnimationState
    }
    public enum WorkbenchGraphCondition
    {
        Always, True, False, Elapsed, Detected, InAttackRange, IsHopper, IsSpitter,
        Moving, Stationary, Attacking, NotAttacking, Airborne, Grounded, Stunned, Healthy, NotDetected, OutOfAttackRange,
        BehaviorDecision, Defeated, TooClose
    }

    [Serializable]
    public sealed class WorkbenchGraphNode
    {
        public string Id, Title, Key;
        public WorkbenchGraphNodeKind Kind;
        public Vector2 Position;
        public float Value;
        public SwordMove Action;
        public AnimationClip Clip;
    }

    [Serializable]
    public sealed class WorkbenchGraphEdge
    {
        public string From, To;
        public WorkbenchGraphCondition Condition;
        public float Threshold;
        public float BlendSeconds;
        public int Priority;
        public bool Interrupt;
    }

    [CreateAssetMenu(menuName = "Blade Lab/工作台图", fileName = "WorkbenchGraph")]
    public sealed partial class WorkbenchGraph : ScriptableObject
    {
        public WorkbenchGraphKind Kind;
        public string EntryNode;
        public List<WorkbenchGraphNode> Nodes = new List<WorkbenchGraphNode>();
        public List<WorkbenchGraphEdge> Edges = new List<WorkbenchGraphEdge>();

        public WorkbenchGraphNode FindNode(string id) => Nodes?.Find(node => node != null && node.Id == id);

        public IEnumerable<WorkbenchGraphEdge> Outgoing(string from) =>
            Edges.Where(edge => edge != null && edge.From == from).OrderBy(edge => edge.Priority);

        public bool AllowsNode(WorkbenchGraphNodeKind kind) => Kind switch
        {
            WorkbenchGraphKind.SkillFlow => kind is WorkbenchGraphNodeKind.Entry or WorkbenchGraphNodeKind.End or
                WorkbenchGraphNodeKind.SkillAction or WorkbenchGraphNodeKind.SkillCondition or WorkbenchGraphNodeKind.Wait,
            WorkbenchGraphKind.BehaviorTree => kind is WorkbenchGraphNodeKind.Selector or WorkbenchGraphNodeKind.Sequence
                or WorkbenchGraphNodeKind.Condition or WorkbenchGraphNodeKind.Task,
            WorkbenchGraphKind.LogicStateMachine => kind == WorkbenchGraphNodeKind.State,
            WorkbenchGraphKind.AnimationStateMachine => kind == WorkbenchGraphNodeKind.AnimationState,
            _ => false
        };

        public bool AllowsCondition(WorkbenchGraphNodeKind kind, WorkbenchGraphCondition condition) => Kind switch
        {
            WorkbenchGraphKind.SkillFlow => kind == WorkbenchGraphNodeKind.SkillCondition
                ? condition is WorkbenchGraphCondition.True or WorkbenchGraphCondition.False
                : condition == WorkbenchGraphCondition.Always,
            WorkbenchGraphKind.BehaviorTree => condition == WorkbenchGraphCondition.Always,
            WorkbenchGraphKind.LogicStateMachine => condition is WorkbenchGraphCondition.Always or WorkbenchGraphCondition.Elapsed
                or WorkbenchGraphCondition.Detected or WorkbenchGraphCondition.NotDetected or WorkbenchGraphCondition.InAttackRange
                or WorkbenchGraphCondition.OutOfAttackRange or WorkbenchGraphCondition.IsHopper or WorkbenchGraphCondition.IsSpitter
                or WorkbenchGraphCondition.BehaviorDecision or WorkbenchGraphCondition.Stunned
                or WorkbenchGraphCondition.Defeated or WorkbenchGraphCondition.Healthy or WorkbenchGraphCondition.TooClose,
            WorkbenchGraphKind.AnimationStateMachine => condition is WorkbenchGraphCondition.Always or WorkbenchGraphCondition.Elapsed
                or WorkbenchGraphCondition.Moving or WorkbenchGraphCondition.Stationary or WorkbenchGraphCondition.Attacking
                or WorkbenchGraphCondition.NotAttacking or WorkbenchGraphCondition.Airborne or WorkbenchGraphCondition.Grounded
                or WorkbenchGraphCondition.Stunned or WorkbenchGraphCondition.Healthy,
            _ => false
        };

        public bool AllowsOutput(WorkbenchGraphNodeKind kind) =>
            kind is not WorkbenchGraphNodeKind.End and not WorkbenchGraphNodeKind.Condition and not WorkbenchGraphNodeKind.Task;

        public bool Validate(out string error) => Validate(out error, out _);

        public bool Validate(out string error, out string nodeId)
        {
            nodeId = null;
            if (Nodes == null || Edges == null || Nodes.Count == 0)
                return Fail("图至少需要一个节点。", out error);

            var nodes = new Dictionary<string, WorkbenchGraphNode>();
            foreach (var node in Nodes)
            {
                nodeId = node?.Id;
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || nodes.ContainsKey(node.Id))
                    return Fail("节点 ID 必须存在且唯一。", out error);
                nodes.Add(node.Id, node);
                if (!AllowsNode(node.Kind) || !Finite(node.Value) || node.Value < 0f ||
                    !Finite(node.Position.x) || !Finite(node.Position.y))
                    return Fail($"{Label(node)} 的类型、数值或位置无效。", out error);
                if (node.Kind == WorkbenchGraphNodeKind.State &&
                    (!Enum.TryParse(node.Key, out SlimePhase phase) || !Enum.IsDefined(typeof(SlimePhase), phase) ||
                     node.Key != phase.ToString()))
                    return Fail($"{Label(node)} 缺少有效的史莱姆状态。", out error);
                if (node.Kind == WorkbenchGraphNodeKind.Condition && !WorkbenchGraphRuntime.IsSlimeCondition(node.Key) ||
                    node.Kind == WorkbenchGraphNodeKind.Task && !WorkbenchGraphRuntime.IsSlimeTask(node.Key))
                    return Fail($"{Label(node)} 缺少有效的史莱姆条件或任务。", out error);
                if (node.Kind == WorkbenchGraphNodeKind.AnimationState && !node.Clip &&
                    node.Key != "Locomotion" && node.Key != "CurrentAction" && node.Key != "ProjectAction")
                    return Fail($"{Label(node)} 缺少有效的动作来源或动画片段。", out error);
                if ((node.Kind == WorkbenchGraphNodeKind.SkillAction || node.Kind == WorkbenchGraphNodeKind.AnimationState) &&
                    !Enum.IsDefined(typeof(SwordMove), node.Action))
                    return Fail($"{Label(node)} 的项目动作无效。", out error);
            }

            nodeId = FindNode(EntryNode)?.Id;
            if (string.IsNullOrEmpty(EntryNode) || !nodes.TryGetValue(EntryNode, out var entry) ||
                Kind == WorkbenchGraphKind.SkillFlow && entry.Kind != WorkbenchGraphNodeKind.Entry ||
                Kind == WorkbenchGraphKind.LogicStateMachine && entry.Key is
                    (nameof(SlimePhase.Dead) or nameof(SlimePhase.Stagger)))
                return Fail("请选择有效的入口节点。", out error);
            if (Kind == WorkbenchGraphKind.SkillFlow && Nodes.Count(node => node.Kind == WorkbenchGraphNodeKind.Entry) != 1)
                return Fail("技能流只允许一个入口。", out error);

            var outgoing = Nodes.ToDictionary(node => node.Id, node => new List<WorkbenchGraphEdge>());
            var incoming = Nodes.ToDictionary(node => node.Id, node => 0);
            foreach (var edge in Edges)
            {
                nodeId = FindNode(edge?.From)?.Id ?? FindNode(edge?.To)?.Id;
                if (edge == null || string.IsNullOrEmpty(edge.From) || string.IsNullOrEmpty(edge.To) ||
                    !nodes.TryGetValue(edge.From, out var source) || !nodes.ContainsKey(edge.To))
                    return Fail("连线引用了不存在的节点。", out error);
                if (!AllowsOutput(source.Kind) || !AllowsCondition(source.Kind, edge.Condition) ||
                    FindNode(edge.To).Kind == WorkbenchGraphNodeKind.Entry ||
                    Kind == WorkbenchGraphKind.LogicStateMachine &&
                    ((FindNode(edge.To).Key == nameof(SlimePhase.Dead) &&
                      (!edge.Interrupt || edge.Condition != WorkbenchGraphCondition.Defeated)) ||
                     (FindNode(edge.To).Key == nameof(SlimePhase.Stagger) &&
                      (!edge.Interrupt || edge.Condition != WorkbenchGraphCondition.Stunned))) ||
                    !Finite(edge.Threshold) || edge.Threshold < 0f || !Finite(edge.BlendSeconds) || edge.BlendSeconds < 0f)
                    return Fail($"{Label(source)} 的连线端口、条件或时间无效。", out error);
                if (outgoing[edge.From].Any(other => other.To == edge.To && other.Condition == edge.Condition))
                    return Fail($"{Label(source)} 存在重复连线。", out error);
                outgoing[edge.From].Add(edge);
                incoming[edge.To]++;
            }

            if (Kind is WorkbenchGraphKind.SkillFlow or WorkbenchGraphKind.BehaviorTree)
            {
                foreach (var node in Nodes)
                {
                    nodeId = node.Id;
                    var routes = outgoing[node.Id];
                    if (Kind == WorkbenchGraphKind.BehaviorTree &&
                        (incoming[node.Id] > 1 || AllowsOutput(node.Kind) && routes.Count == 0))
                        return Fail($"{Label(node)} 必须拥有唯一父节点，且组合节点至少拥有一个子节点。", out error);
                    if (Kind == WorkbenchGraphKind.SkillFlow && AllowsOutput(node.Kind) &&
                        (node.Kind == WorkbenchGraphNodeKind.SkillCondition
                            ? routes.Count != 2 || routes[0].Condition == routes[1].Condition
                            : routes.Count != 1))
                        return Fail($"{Label(node)} 的每个输出端口必须对应一条连线。", out error);
                }

                var pending = new Queue<string>(Nodes.Where(node => incoming[node.Id] == 0).Select(node => node.Id));
                int visited = 0;
                while (pending.Count > 0)
                {
                    visited++;
                    foreach (var edge in outgoing[pending.Dequeue()])
                        if (--incoming[edge.To] == 0) pending.Enqueue(edge.To);
                }
                if (visited != Nodes.Count)
                {
                    nodeId = Nodes.First(node => incoming[node.Id] > 0).Id;
                    return Fail("技能流与行为树不能形成环路。", out error);
                }
            }

            var reachable = new HashSet<string> { EntryNode };
            var frontier = new Queue<string>();
            frontier.Enqueue(EntryNode);
            while (frontier.Count > 0)
                foreach (var edge in outgoing[frontier.Dequeue()])
                    if (reachable.Add(edge.To)) frontier.Enqueue(edge.To);
            foreach (var node in Nodes)
                if (!reachable.Contains(node.Id))
                {
                    nodeId = node.Id;
                    return Fail($"{Label(node)} 无法从入口到达。", out error);
                }

            return ValidateDataLinks(out error, out nodeId);
        }

        private static string Label(WorkbenchGraphNode node) => string.IsNullOrEmpty(node.Title) ? node.Id : node.Title;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Fail(string message, out string error) { error = message; return false; }
    }
}
