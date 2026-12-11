using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private static readonly string[] BoneInterpolations = { "平滑", "线性", "保持" };
        [SerializeField] private bool boneTreeExpanded;
        [SerializeField] private string boneSearch = "", selectedBoneKey;
        [SerializeField] private List<string> collapsedBones = new List<string>();
        private Vector2 boneTreeScroll;

        private ActionScore BoneScore => Sword ? ShownTrajectoryScore : Visuals?.Pose;
        private float BoneTime => Mathf.Max(0f, Mathf.Round((seconds - TrajectoryClockOffset) * 60f) / 60f);

        private void DrawBoneTree()
        {
            boneTreeExpanded = EditorGUILayout.Foldout(boneTreeExpanded, "实际骨骼与局部关键帧", true, WorkbenchChrome.Foldout);
            if (!boneTreeExpanded || viewport == null) return;
            var bones = viewport.PoseBones;
            if (bones.Count == 0) return;
            boneSearch = EditorGUILayout.TextField("搜索骨骼", boneSearch, WorkbenchChrome.Field);
            bool searching = !string.IsNullOrWhiteSpace(boneSearch);
            using (var scroll = new EditorGUILayout.ScrollViewScope(boneTreeScroll, GUILayout.Height(148)))
            {
                boneTreeScroll = scroll.scrollPosition;
                int skipDepth = int.MaxValue;
                for (int i = 0; i < bones.Count; i++)
                {
                    var bone = bones[i];
                    if (searching && bone.DisplayPath.IndexOf(boneSearch.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!searching && bone.Depth > skipDepth) continue;
                    skipDepth = int.MaxValue;
                    bool branch = i + 1 < bones.Count && bones[i + 1].Depth > bone.Depth;
                    bool opened = !collapsedBones.Contains(bone.Key);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(searching ? 0 : Mathf.Min(bone.Depth * 9, 54));
                        if (branch && !searching)
                        {
                            if (GUILayout.Button(opened ? "▾" : "▸", WorkbenchChrome.Small, GUILayout.Width(18)))
                            {
                                if (opened) collapsedBones.Add(bone.Key); else collapsedBones.Remove(bone.Key);
                                opened = !opened;
                            }
                            if (!opened) skipDepth = bone.Depth;
                        }
                        var label = new GUIContent(bone.Name, bone.DisplayPath);
                        if (GUILayout.Toggle(selectedBoneKey == bone.Key, label, WorkbenchChrome.Small))
                            selectedBoneKey = bone.Key;
                    }
                }
            }

            var selected = bones.FirstOrDefault(bone => bone.Key == selectedBoneKey);
            if (!selected.Joint) return;
            var track = BoneScore?.BoneTracks?.FirstOrDefault(t => t != null && t.Path == selected.Key);
            var keys = track?.Keys ?? Array.Empty<ActionBoneKey>();
            var key = keys.FirstOrDefault(k => k != null && Mathf.Abs(k.Time - BoneTime) < .0001f);
            Vector3 position = Vector3.zero, euler = Vector3.zero;
            if (key != null) { position = key.Position; euler = key.Euler; }
            else if (track != null && track.TrySample(BoneTime, out position, out var rotation)) euler = rotation.eulerAngles;
            EditorGUILayout.LabelField(selected.DisplayPath, EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(baseline))
            {
                using (var changes = new EditorGUI.ChangeCheckScope())
                {
                    position = EditorGUILayout.Vector3Field("局部位移 (m)", position);
                    euler = EditorGUILayout.Vector3Field("局部旋转 (°)", euler);
                    var interpolation = (PoseInterpolation)WorkbenchChrome.Popup("插值", (int)(key?.Interpolation ?? PoseInterpolation.Smooth), BoneInterpolations);
                    if (changes.changed) RecordBoneKey(selected.Key, position, euler, interpolation);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(key == null ? "记录此帧" : "重置此帧", WorkbenchChrome.Small))
                            RecordBoneKey(selected.Key, key == null ? position : Vector3.zero, key == null ? euler : Vector3.zero, interpolation);
                        using (new EditorGUI.DisabledScope(key == null))
                            if (GUILayout.Button("删除关键帧", WorkbenchChrome.Small) && key != null)
                                ChangeBoneTrack(selected.Key, "删除骨骼关键帧", value => value.Keys = keys.Where(k => k != key).ToArray());
                    }
                }
                if (keys.Length > 0)
                {
                    float previous = keys.Where(k => k != null && k.Time < BoneTime - .0001f).Select(k => k.Time).DefaultIfEmpty(-1f).Max();
                    float next = keys.Where(k => k != null && k.Time > BoneTime + .0001f).Select(k => k.Time).DefaultIfEmpty(-1f).Min();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(previous < 0f))
                            if (GUILayout.Button("上个关键帧", WorkbenchChrome.Small)) SeekBoneKey(previous);
                        using (new EditorGUI.DisabledScope(next < 0f))
                            if (GUILayout.Button("下个关键帧", WorkbenchChrome.Small)) SeekBoneKey(next);
                    }
                }
            }
        }

        private void SeekBoneKey(float time)
        {
            StopPlayback(); seconds = time + TrajectoryClockOffset; Repaint();
        }

        private void RecordBoneKey(string path, Vector3 position, Vector3 euler, PoseInterpolation interpolation)
        {
            var key = new ActionBoneKey { Time = BoneTime, Position = position, Euler = euler, Interpolation = interpolation };
            ChangeBoneTrack(path, "记录骨骼关键帧", track =>
            {
                track.Keys = (track.Keys ?? Array.Empty<ActionBoneKey>()).Where(k => k != null && Mathf.Abs(k.Time - key.Time) >= .0001f)
                    .Append(key).OrderBy(k => k.Time).ToArray();
            });
        }

        private void ChangeBoneTrack(string path, string label, Action<ActionBoneTrack> update)
        {
            baseline = false;
            StopPlayback();
            Undo.RecordObject(Sword ? (UnityEngine.Object)draft : presentation, label);
            var score = Sword ? EditableScore() : EnsureVisuals().Pose;
            var tracks = score.BoneTracks ?? Array.Empty<ActionBoneTrack>();
            var track = tracks.FirstOrDefault(t => t != null && t.Path == path);
            if (track == null)
            {
                track = new ActionBoneTrack { Path = path };
                score.BoneTracks = tracks.Append(track).ToArray();
            }
            update(track);
            Repaint();
        }
    }
}
