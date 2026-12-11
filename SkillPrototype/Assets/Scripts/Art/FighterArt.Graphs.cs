using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private WorkbenchGraphRuntime animationGraph;
        private Func<SwordMove, SlashSettings> graphActionSettings;
        private Func<string, ActionVisuals> graphActionVisuals;
        private readonly List<Transform> animationClipTransforms = new List<Transform>();
        private readonly List<(Vector3 Position, Quaternion Rotation, Vector3 Scale)> clipRestorePose =
            new List<(Vector3, Quaternion, Vector3)>();
        private struct GraphPoseInput
        {
            internal float Elapsed, Windup, Recovery, WaveOffset, VisualTime;
            internal bool Attacking;
            internal SwordMove Move;
            internal SlashSettings Settings;
            internal ActionVisuals Visuals;
        }

        private struct GraphBlendSource
        {
            internal WorkbenchGraphNode State;
            internal GraphPoseInput Input;
            internal float Age, Weight;
        }

        private readonly List<GraphBlendSource> blendSources = new List<GraphBlendSource>();
        private readonly List<Transform> graphPoseTransforms = new List<Transform>();
        private readonly List<(Vector3 Position, Quaternion Rotation, Vector3 Scale)> graphBasePose =
            new List<(Vector3, Quaternion, Vector3)>();
        private readonly List<(Vector3 Position, Quaternion Rotation, Vector3 Scale)> graphSourcePose =
            new List<(Vector3, Quaternion, Vector3)>();
        private GraphPoseInput lastGraphInput;
        private bool hasGraphInput;
        private float blendTime, blendDuration, graphSampleAge;

        internal void SetAnimationGraph(WorkbenchGraph graph, Action<WorkbenchGraph, string, string> trace,
            Func<SwordMove, SlashSettings> settings, Func<string, ActionVisuals> visuals)
        {
            RestoreGraphBlend();
            RestoreBoneOffsets();
            RestoreAnimationGraphClip();
            animationGraph = graph && graph.Kind == WorkbenchGraphKind.AnimationStateMachine && graph.Validate(out _)
                ? new WorkbenchGraphRuntime(graph, trace) : null;
            graphActionSettings = animationGraph != null ? settings : null;
            graphActionVisuals = animationGraph != null ? visuals : null;
            ResetAnimationGraph();
        }

        internal void ResetAnimationGraph()
        {
            animationGraph?.Reset();
            RestoreGraphBlend();
            blendSources.Clear();
            hasGraphInput = false;
            blendTime = blendDuration = 0f;
        }

        private WorkbenchGraphNode UpdateAnimationGraph(float dt, bool attacking, float movement)
        {
            if (animationGraph == null) return null;
            blendTime += dt;

            var state = animationGraph.State;
            float outgoingAge = animationGraph.Elapsed + dt;
            float speed = state.Value > 0f ? state.Value : 1f;
            var next = animationGraph.Transition((edge, age) =>
            {
                float moveThreshold = edge.Threshold > 0f ? edge.Threshold : .05f;
                return edge.Condition switch
                {
                    WorkbenchGraphCondition.Always => true,
                    WorkbenchGraphCondition.Elapsed => age * speed >= edge.Threshold,
                    WorkbenchGraphCondition.Moving => movement > moveThreshold,
                    WorkbenchGraphCondition.Stationary => movement <= moveThreshold,
                    WorkbenchGraphCondition.Attacking => attacking,
                    WorkbenchGraphCondition.NotAttacking => !attacking,
                    WorkbenchGraphCondition.Airborne => airborne,
                    WorkbenchGraphCondition.Grounded => !airborne,
                    WorkbenchGraphCondition.Stunned => stunned,
                    WorkbenchGraphCondition.Healthy => !stunned,
                    _ => false
                };
            }, dt, out bool changed);
            if (changed)
            {
                float incomingWeight = BlendWeight;
                if (animationGraph.BlendDuration > 0f)
                {
                    for (int i = blendSources.Count - 1; i >= 0; i--)
                    {
                        var source = blendSources[i];
                        source.Weight *= 1f - incomingWeight;
                        if (source.Weight <= .0001f) blendSources.RemoveAt(i);
                        else blendSources[i] = source;
                    }
                    if (incomingWeight > .0001f)
                    {
                        var outgoingInput = lastGraphInput;
                        outgoingInput.Elapsed += dt;
                        outgoingInput.VisualTime += dt;
                        blendSources.Add(new GraphBlendSource
                        {
                            State = state, Input = outgoingInput, Age = outgoingAge,
                            Weight = incomingWeight
                        });
                    }
                }
                else blendSources.Clear();

                blendDuration = animationGraph.BlendDuration;
                blendTime = 0f;
            }
            else if (BlendWeight >= 1f) blendSources.Clear();
            return next;
        }

        private float BlendWeight => blendDuration > 0f
            ? Mathf.SmoothStep(0f, 1f, blendTime / blendDuration) : 1f;

        private void PoseAnimationGraph(float elapsed, float windup, float recovery, bool attacking, float move01, float dt,
            SwordMove move, float waveSweepOffset, SlashSettings authored)
        {
            RestoreGraphBlend();
            RestoreBoneOffsets();
            RestoreAnimationGraphClip();
            var input = new GraphPoseInput
            {
                Elapsed = elapsed, Windup = windup, Recovery = recovery, Attacking = attacking, Move = move,
                WaveOffset = waveSweepOffset, Settings = authored, Visuals = VisualSequence, VisualTime = VisualTime
            };
            if (!hasGraphInput) lastGraphInput = input;
            for (int i = 0; i < blendSources.Count; i++)
            {
                var source = blendSources[i];
                source.Age += dt;
                source.Input.Elapsed += dt;
                source.Input.VisualTime += dt;
                blendSources[i] = source;
            }
            var state = UpdateAnimationGraph(dt, attacking, move01);
            movementClock += dt;
            if (gunEquipped) TrackGunStepDirection();
            if (blendSources.Count > 0) SampleGraphBlendSources(dt);
            graphSampleAge = animationGraph?.Elapsed ?? 0f;
            PoseGraphInput(input, dt, state, true);
            lastGraphInput = input;
            hasGraphInput = state != null;
        }

        private void PoseGraphInput(GraphPoseInput input, float dt, WorkbenchGraphNode state, bool present)
        {
            var previousVisuals = VisualSequence;
            float previousVisualTime = VisualTime;
            VisualSequence = input.Visuals;
            VisualTime = input.VisualTime;
            try
            {
                PoseFrame(input.Elapsed, input.Windup, input.Recovery, input.Attacking, dt,
                    input.Move, input.WaveOffset, input.Settings, state, present);
            }
            finally
            {
                VisualSequence = previousVisuals;
                VisualTime = previousVisualTime;
            }
        }

        private void SampleGraphBlendSources(float dt)
        {
            graphSourcePose.Clear();
            GetComponentsInChildren(true, graphPoseTransforms);
            foreach (var part in graphPoseTransforms) graphBasePose.Add(ReadGraphTransform(part));

            float totalWeight = 0f;
            var leftPlant = gunLeftPlant;
            var rightPlant = gunRightPlant;
            foreach (var source in blendSources)
            {
                graphSampleAge = source.Age;
                var input = source.State.Key == "CurrentAction" || source.State.Clip ? source.Input : lastGraphInput;
                PoseGraphInput(input, dt, source.State, false);
                float weight = source.Weight / (totalWeight + source.Weight);
                for (int i = 0; i < graphPoseTransforms.Count; i++)
                {
                    var sample = ReadGraphTransform(graphPoseTransforms[i]);
                    if (totalWeight == 0f) graphSourcePose.Add(sample);
                    else graphSourcePose[i] = InterpolateGraphTransform(graphSourcePose[i], sample, weight);
                }
                totalWeight += source.Weight;
                RestoreBoneOffsets();
                RestoreAnimationGraphClip();
                RestoreGraphBlend(false);
                gunLeftPlant = leftPlant;
                gunRightPlant = rightPlant;
            }
            graphBasePose.Clear();
        }

        private float GraphAnimationTime(WorkbenchGraphNode state, float duration)
        {
            float speed = state.Value > 0f ? state.Value : 1f;
            float time = graphSampleAge * speed;
            return state.Clip && state.Clip.isLooping && duration > 0f ? Mathf.Repeat(time, duration) : Mathf.Min(time, duration);
        }

        private void SampleProceduralGraphClip(WorkbenchGraphNode state)
        {
            if (state == null || !state.Clip) return;
            GetComponentsInChildren(true, animationClipTransforms);
            foreach (var part in animationClipTransforms)
                clipRestorePose.Add((part.localPosition, part.localRotation, part.localScale));

            state.Clip.SampleAnimation(gameObject, GraphAnimationTime(state, state.Clip.length));
            // The motor owns the root even when imported clip assets contain a root track.
            int rootIndex = animationClipTransforms.IndexOf(transform);
            if (rootIndex >= 0) RestoreClipTransform(transform, clipRestorePose[rootIndex]);
        }

        private void BlendGraphPose()
        {
            if (graphSourcePose.Count == 0) return;
            float weight = BlendWeight;
            for (int i = 0; i < graphPoseTransforms.Count; i++)
            {
                var part = graphPoseTransforms[i];
                var target = ReadGraphTransform(part);
                graphBasePose.Add(target);
                if (part && part != transform)
                    RestoreClipTransform(part, InterpolateGraphTransform(graphSourcePose[i], target, weight));
            }
            graphSourcePose.Clear();
        }

        private void RestoreGraphBlend(bool clear = true)
        {
            for (int i = 0; i < graphBasePose.Count; i++)
                if (graphPoseTransforms[i] && graphPoseTransforms[i] != transform)
                    RestoreClipTransform(graphPoseTransforms[i], graphBasePose[i]);
            if (clear) graphBasePose.Clear();
        }

        private static (Vector3 Position, Quaternion Rotation, Vector3 Scale) ReadGraphTransform(Transform part) =>
            (part.localPosition, part.localRotation, part.localScale);

        private static (Vector3 Position, Quaternion Rotation, Vector3 Scale) InterpolateGraphTransform(
            (Vector3 Position, Quaternion Rotation, Vector3 Scale) from,
            (Vector3 Position, Quaternion Rotation, Vector3 Scale) to, float weight) =>
            (Vector3.Lerp(from.Position, to.Position, weight), Quaternion.Slerp(from.Rotation, to.Rotation, weight),
                Vector3.Lerp(from.Scale, to.Scale, weight));

        private void RestoreAnimationGraphClip()
        {
            // The root may already have moved through the motor since the last sample.
            for (int i = 0; i < clipRestorePose.Count; i++)
                if (animationClipTransforms[i] && animationClipTransforms[i] != transform)
                    RestoreClipTransform(animationClipTransforms[i], clipRestorePose[i]);
            clipRestorePose.Clear();
        }

        private static void RestoreClipTransform(Transform part,
            (Vector3 Position, Quaternion Rotation, Vector3 Scale) pose)
        {
            part.localPosition = pose.Position;
            part.localRotation = pose.Rotation;
            part.localScale = pose.Scale;
        }
    }
}
