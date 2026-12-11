using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BladeLab
{
    internal sealed class WorkbenchGraphRuntime
    {
        internal readonly WorkbenchGraph Asset;
        private readonly Action<WorkbenchGraph, string, string> trace;
        private readonly Dictionary<string, WorkbenchGraphNode> nodes;
        private readonly Dictionary<string, WorkbenchGraphEdge[]> routes;
        private string nodeId;
        private float elapsed;
        internal float BlendDuration { get; private set; }

        internal WorkbenchGraphRuntime(WorkbenchGraph graph, Action<WorkbenchGraph, string, string> trace)
        {
            Asset = graph;
            this.trace = trace;
            nodes = graph.Nodes.ToDictionary(node => node.Id);
            routes = nodes.Keys.ToDictionary(id => id, id => graph.Outgoing(id).OrderByDescending(edge => edge.Interrupt).ToArray());
        }

        internal void Reset()
        {
            nodeId = null;
            elapsed = 0f;
            BlendDuration = 0f;
        }

        internal void Enter(string id)
        {
            if (nodeId == id) return;
            nodeId = id;
            elapsed = 0f;
            if (id != null) trace?.Invoke(Asset, id, "进入");
        }

        internal WorkbenchGraphNode State
        {
            get
            {
                if (nodeId == null) Enter(Asset.EntryNode);
                return nodeId != null && nodes.TryGetValue(nodeId, out var node) ? node : null;
            }
        }

        internal float Elapsed => elapsed;

        internal WorkbenchGraphNode Transition(Func<WorkbenchGraphEdge, float, bool> test, float dt, out bool changed,
            bool allowSelf = false)
        {
            changed = false;
            var current = State;
            elapsed += dt;
            if (current == null) return null;
            foreach (var edge in routes[current.Id])
            {
                if (!allowSelf && edge.To == current.Id || !test(edge, elapsed)) continue;
                changed = true;
                BlendDuration = edge.BlendSeconds;
                trace?.Invoke(Asset, current.Id, $"满足 {edge.Condition} → {edge.To}");
                if (edge.To == nodeId) elapsed = 0f;
                Enter(edge.To);
                return State;
            }
            return current;
        }

        internal WorkbenchGraphNode EvaluateTree(Func<WorkbenchGraphNode, bool> condition,
            Func<WorkbenchGraphNode, bool> canRun, Action<WorkbenchGraphNode, bool> visit = null)
        {
            Visit(nodes[Asset.EntryNode], condition, canRun, visit, out var selectedTask);
            return selectedTask;
        }

        private bool Visit(WorkbenchGraphNode node, Func<WorkbenchGraphNode, bool> condition,
            Func<WorkbenchGraphNode, bool> canRun, Action<WorkbenchGraphNode, bool> visit, out WorkbenchGraphNode selectedTask)
        {
            visit?.Invoke(node, true);
            selectedTask = null;
            bool result;
            if (node.Kind == WorkbenchGraphNodeKind.Condition) result = condition(node);
            else if (node.Kind == WorkbenchGraphNodeKind.Task)
            {
                result = canRun(node);
                if (result) selectedTask = node;
            }
            else
            {
                bool sequence = node.Kind == WorkbenchGraphNodeKind.Sequence;
                result = sequence;
                var children = routes[node.Id];
                for (int i = 0; i < children.Length; i++)
                {
                    result = Visit(nodes[children[i].To], condition, canRun, visit, out var childTask);
                    if (childTask != null) selectedTask = childTask;
                    if (result == sequence) continue;
                    if (visit != null)
                        for (int j = i + 1; j < children.Length; j++) MarkSkipped(nodes[children[j].To], visit);
                    break;
                }
            }
            if (!result) selectedTask = null;
            trace?.Invoke(Asset, node.Id, result ? "成功" : "失败");
            return result;
        }

        private void MarkSkipped(WorkbenchGraphNode node, Action<WorkbenchGraphNode, bool> visit)
        {
            visit(node, false);
            foreach (var edge in routes[node.Id]) MarkSkipped(nodes[edge.To], visit);
        }

        internal void TraceTask(WorkbenchGraphNode node, string detail)
        {
            if (node != null) trace?.Invoke(Asset, node.Id, detail);
        }

        internal static bool IsSlimeCondition(string key) => key is "Detected" or "NotDetected" or
            "InAttackRange" or "OutOfAttackRange" or "IsHopper" or "IsSpitter" or "TooClose";

        internal static bool IsSlimeTask(string key) => key is "Idle" or "Approach" or "Attack" or "Guard" or "Patrol" or "Retreat";
    }
}
