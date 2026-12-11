using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchGraphExamples
    {
        private const string Directory = "Assets/Settings/WorkbenchGraphs";

        internal static WorkbenchGraph Ensure(WorkbenchGraphKind kind)
        {
            string path = Directory + "/" + kind + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(path);
            if (existing) return existing;
            if (!AssetDatabase.IsValidFolder(Directory)) AssetDatabase.CreateFolder("Assets/Settings", "WorkbenchGraphs");
            var graph = Create(kind);
            AssetDatabase.CreateAsset(graph, path);
            AssetDatabase.SaveAssets();
            return graph;
        }

        internal static WorkbenchGraph Create(WorkbenchGraphKind kind)
        {
            var graph = ScriptableObject.CreateInstance<WorkbenchGraph>();
            graph.Kind = kind;
            switch (kind)
            {
                case WorkbenchGraphKind.SkillFlow:
                    Node(graph, "cast", "入口", WorkbenchGraphNodeKind.Entry, 0, 24);
                    Node(graph, "slash", "横斩", WorkbenchGraphNodeKind.SkillAction, 200, 24);
                    Node(graph, "wait", "延时", WorkbenchGraphNodeKind.Wait, 400, 24, value: .3f);
                    Node(graph, "thrust", "快刺", WorkbenchGraphNodeKind.SkillAction, 400, 130, action: SwordMove.Thrust);
                    Node(graph, "end", "结束", WorkbenchGraphNodeKind.End, 600, 130);
                    Edge(graph, "cast", "slash");
                    Edge(graph, "slash", "wait");
                    Edge(graph, "wait", "thrust");
                    Edge(graph, "thrust", "end");
                    break;

                case WorkbenchGraphKind.BehaviorTree:
                    Node(graph, "choose", "选择史莱姆行为", WorkbenchGraphNodeKind.Selector, 0, 135);
                    Node(graph, "approach", "发现后接近", WorkbenchGraphNodeKind.Sequence, 200, 12);
                    Node(graph, "attack", "发起攻击", WorkbenchGraphNodeKind.Sequence, 200, 245);
                    Node(graph, "idle", "原地等待", WorkbenchGraphNodeKind.Task, 200, 387, "Idle");
                    Node(graph, "detect", "目标在警戒距离内", WorkbenchGraphNodeKind.Condition, 418, 0, "Detected");
                    Node(graph, "far", "目标在攻击距离外", WorkbenchGraphNodeKind.Condition, 418, 76, "OutOfAttackRange");
                    Node(graph, "hop", "朝目标跳跃", WorkbenchGraphNodeKind.Task, 418, 152, "Approach");
                    Node(graph, "attack-detect", "确认目标", WorkbenchGraphNodeKind.Condition, 418, 228, "Detected");
                    Node(graph, "telegraph", "开始攻击预警", WorkbenchGraphNodeKind.Task, 418, 304, "Attack");
                    Edge(graph, "choose", "approach");
                    Edge(graph, "choose", "attack", priority: 1);
                    Edge(graph, "choose", "idle", priority: 2);
                    Edge(graph, "approach", "detect");
                    Edge(graph, "approach", "far", priority: 1);
                    Edge(graph, "approach", "hop", priority: 2);
                    Edge(graph, "attack", "attack-detect");
                    Edge(graph, "attack", "telegraph", priority: 1);
                    break;

                case WorkbenchGraphKind.LogicStateMachine:
                    Node(graph, "idle", "待机", WorkbenchGraphNodeKind.State, 0, 75, "Idle");
                    Node(graph, "approach", "接近", WorkbenchGraphNodeKind.State, 200, 0, "Approach");
                    Node(graph, "telegraph", "预警", WorkbenchGraphNodeKind.State, 400, 75, "Telegraph");
                    Node(graph, "lunge", "冲撞", WorkbenchGraphNodeKind.State, 400, 192, "Lunge");
                    Node(graph, "recover", "恢复", WorkbenchGraphNodeKind.State, 200, 225, "Recover");
                    foreach (string from in new[] { "idle", "approach", "recover" })
                    {
                        Edge(graph, from, "idle", WorkbenchGraphCondition.BehaviorDecision, 0);
                        Edge(graph, from, "approach", WorkbenchGraphCondition.BehaviorDecision, 1);
                        Edge(graph, from, "telegraph", WorkbenchGraphCondition.BehaviorDecision, 2);
                        Edge(graph, from, "idle", WorkbenchGraphCondition.NotDetected, 3);
                        Edge(graph, from, "telegraph", WorkbenchGraphCondition.InAttackRange, 4);
                        Edge(graph, from, "approach", WorkbenchGraphCondition.Always, 5);
                    }
                    Edge(graph, "telegraph", "lunge", WorkbenchGraphCondition.IsHopper);
                    Edge(graph, "telegraph", "recover", WorkbenchGraphCondition.IsSpitter, 1);
                    Edge(graph, "lunge", "recover");
                    Node(graph, "stagger", "受击硬直", WorkbenchGraphNodeKind.State, 610, 75, "Stagger");
                    Node(graph, "dead", "死亡", WorkbenchGraphNodeKind.State, 610, 192, "Dead");
                    foreach (string from in new[] { "idle", "approach", "telegraph", "lunge", "recover", "stagger" })
                    {
                        Edge(graph, from, "dead", WorkbenchGraphCondition.Defeated, 0, true);
                        Edge(graph, from, "stagger", WorkbenchGraphCondition.Stunned, 1, true);
                    }
                    Edge(graph, "stagger", "idle", WorkbenchGraphCondition.Healthy);
                    break;

                case WorkbenchGraphKind.AnimationStateMachine:
                    Node(graph, "locomotion", "待机与移动", WorkbenchGraphNodeKind.AnimationState, 0, 88, "Locomotion");
                    Node(graph, "cast", "播放当前动作", WorkbenchGraphNodeKind.AnimationState, 230, 0, "CurrentAction");
                    Node(graph, "air", "空中示范快刺", WorkbenchGraphNodeKind.AnimationState, 230, 185, "ProjectAction",
                        action: SwordMove.Thrust);
                    Node(graph, "clip", "站定围巾摆动", WorkbenchGraphNodeKind.AnimationState, 460, 88, "AnimationClip");
                    graph.FindNode("clip").Clip = EnsureSampleClip();
                    Edge(graph, "locomotion", "cast", WorkbenchGraphCondition.Attacking);
                    Edge(graph, "locomotion", "air", WorkbenchGraphCondition.Airborne, 1);
                    Edge(graph, "locomotion", "clip", WorkbenchGraphCondition.Stationary, 2);
                    Edge(graph, "cast", "locomotion", WorkbenchGraphCondition.NotAttacking);
                    Edge(graph, "air", "cast", WorkbenchGraphCondition.Attacking);
                    Edge(graph, "air", "locomotion", WorkbenchGraphCondition.Grounded, 1);
                    Edge(graph, "clip", "cast", WorkbenchGraphCondition.Attacking);
                    Edge(graph, "clip", "air", WorkbenchGraphCondition.Airborne, 1);
                    Edge(graph, "clip", "locomotion", WorkbenchGraphCondition.Moving, 2);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }

            graph.EntryNode = graph.Nodes[0].Id;
            return graph;
        }

        private static AnimationClip EnsureSampleClip()
        {
            string path = Directory + "/ScarfIdle.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip) return clip;
            if (!AssetDatabase.IsValidFolder(Directory)) AssetDatabase.CreateFolder("Assets/Settings", "WorkbenchGraphs");
            clip = new AnimationClip { name = "ScarfIdle", frameRate = 60f, wrapMode = WrapMode.Loop };
            var binding = EditorCurveBinding.FloatCurve("Body/Scarf tail", typeof(Transform), "localEulerAnglesRaw.z");
            AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(
                new Keyframe(0f, -14f), new Keyframe(.45f, 6f), new Keyframe(.9f, -14f)));
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static void Node(WorkbenchGraph graph, string id, string title, WorkbenchGraphNodeKind kind,
            float x, float y, string key = "", float value = 0f, SwordMove action = SwordMove.Horizontal)
        {
            graph.Nodes.Add(new WorkbenchGraphNode { Id = id, Title = title, Kind = kind, Key = key,
                Position = new Vector2(x, y), Value = value, Action = action });
        }

        private static void Edge(WorkbenchGraph graph, string from, string to,
            WorkbenchGraphCondition condition = WorkbenchGraphCondition.Always, int priority = 0, bool interrupt = false)
        {
            graph.Edges.Add(new WorkbenchGraphEdge { From = from, To = to, Condition = condition, Priority = priority, Interrupt = interrupt,
                BlendSeconds = graph.Kind == WorkbenchGraphKind.AnimationStateMachine ? .12f : 0f });
        }
    }
}
