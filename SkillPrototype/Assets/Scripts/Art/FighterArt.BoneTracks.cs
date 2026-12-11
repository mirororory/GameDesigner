using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal readonly struct PoseBone
        {
            internal readonly string Key, Name, DisplayPath, Parent;
            internal readonly Transform Joint;
            internal readonly int Depth;

            internal PoseBone(string key, string name, string parent, string displayPath, Transform joint, int depth)
            {
                Key = key; Name = name; Parent = parent; DisplayPath = displayPath; Joint = joint; Depth = depth;
            }
        }

        private List<PoseBone> poseBones;
        private readonly Dictionary<string, Transform> poseBoneByKey = new Dictionary<string, Transform>();
        private readonly Dictionary<Transform, (Vector3 position, Quaternion rotation)> originalBoneLocals =
            new Dictionary<Transform, (Vector3, Quaternion)>();

        internal IReadOnlyList<PoseBone> PoseBones
        {
            get
            {
                if (poseBones == null) BuildBoneTree();
                return poseBones;
            }
        }

        private void BuildBoneTree()
        {
            poseBones = new List<PoseBone>();
            poseBoneByKey.Clear();
            if (human)
            {
                var labels = new Dictionary<Transform, string>();
                var structure = new HashSet<Transform>();
                Transform model = characterInstance.transform;
                void Include(Transform bone)
                {
                    for (var ancestor = bone; ancestor && ancestor != model; ancestor = ancestor.parent)
                        if (!structure.Add(ancestor)) break;
                }
                for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    var semantic = (HumanBodyBones)i;
                    Transform bone = human.GetBoneTransform(semantic);
                    if (!bone) continue;
                    Include(bone);
                    labels[bone] = BoneLabel(semantic, bone.name);
                }
                foreach (var skin in characterInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    foreach (var bone in skin.bones)
                        if (bone && bone.IsChildOf(model)) Include(bone);

                string prefix = "avatar/" + Uri.EscapeDataString(characterSource.name);
                void Walk(Transform parent, string parentKey, string display, int depth)
                {
                    var counts = new Dictionary<string, int>();
                    foreach (Transform child in parent)
                    {
                        counts.TryGetValue(child.name, out int index);
                        counts[child.name] = index + 1;
                        if (!structure.Contains(child)) continue;
                        string key = parentKey + "/" + Uri.EscapeDataString(child.name) + "[" + index + "]";
                        string name = labels.TryGetValue(child, out string label) ? label : child.name;
                        string path = display.Length == 0 ? name : display + " / " + name;
                        Add(key, name, depth == 0 ? null : parentKey, path, child, depth);
                        Walk(child, key, path, depth + 1);
                    }
                }
                Walk(model, prefix, "", 0);
                return;
            }

            Add("procedural/body", "体干 / 骨盆", null, "体干 / 骨盆", body, 0);
            Add("procedural/neck", "颈", "procedural/body", "体干 / 骨盆 / 颈", neck, 1);
            Add("procedural/head", "头", "procedural/neck", "体干 / 骨盆 / 颈 / 头", head, 2);
            AddArm("right", "右", rightArm);
            AddArm("left", "左", leftArm);
            AddLeg("left", "左", leftLeg);
            AddLeg("right", "右", rightLeg);

            void AddArm(string side, string label, ArmRig arm)
            {
                Add("procedural/" + side + "UpperArm", label + "上臂", null, label + "上臂", arm.Upper, 0);
                Add("procedural/" + side + "Forearm", label + "前臂", null, label + "前臂", arm.Lower, 0);
                Add("procedural/" + side + "Hand", label + "手", null, label + "手", arm.Hand, 0);
            }
            void AddLeg(string side, string label, LegRig leg)
            {
                Add("procedural/" + side + "Thigh", label + "大腿", null, label + "大腿", leg.Thigh, 0);
                Add("procedural/" + side + "Shin", label + "小腿", null, label + "小腿", leg.Shin, 0);
                Add("procedural/" + side + "Foot", label + "脚", null, label + "脚", leg.Foot, 0);
            }
        }

        private static string BoneLabel(HumanBodyBones semantic, string name)
        {
            string english = semantic.ToString();
            string localized = semantic switch
            {
                HumanBodyBones.Hips => "骨盆",
                HumanBodyBones.Spine => "脊柱",
                HumanBodyBones.Chest => "胸",
                HumanBodyBones.UpperChest => "上胸",
                HumanBodyBones.Neck => "颈",
                HumanBodyBones.Head => "头",
                _ => ""
            };
            if (localized.Length == 0)
            {
                string side = english.StartsWith("Left", StringComparison.Ordinal) ? "左"
                    : english.StartsWith("Right", StringComparison.Ordinal) ? "右" : "";
                string part = english.Substring(side.Length == 0 ? 0 : side == "左" ? 4 : 5);
                localized = part switch
                {
                    "Shoulder" => "肩", "UpperArm" => "上臂", "LowerArm" => "前臂", "Hand" => "手",
                    "UpperLeg" => "大腿", "LowerLeg" => "小腿", "Foot" => "脚", "Toes" => "脚趾",
                    _ => ""
                };
                if (localized.Length == 0)
                {
                    string digit = part.StartsWith("Thumb", StringComparison.Ordinal) ? "拇指"
                        : part.StartsWith("Index", StringComparison.Ordinal) ? "食指"
                        : part.StartsWith("Middle", StringComparison.Ordinal) ? "中指"
                        : part.StartsWith("Ring", StringComparison.Ordinal) ? "无名指"
                        : part.StartsWith("Little", StringComparison.Ordinal) ? "小指" : "";
                    if (digit.Length > 0)
                        localized = digit + (part.EndsWith("Proximal", StringComparison.Ordinal) ? "近节"
                            : part.EndsWith("Intermediate", StringComparison.Ordinal) ? "中节" : "远节");
                }
                if (localized.Length > 0) localized = side + localized;
            }
            string source = english == name ? name : name + " · " + english;
            return localized.Length == 0 ? source : localized + " · " + source;
        }

        private void Add(string key, string name, string parent, string display, Transform joint, int depth)
        {
            if (!joint) return;
            poseBones.Add(new PoseBone(key, name, parent, display, joint, depth));
            poseBoneByKey.Add(key, joint);
        }

        private void RestoreBoneOffsets()
        {
            foreach (var item in originalBoneLocals)
            {
                if (!item.Key) continue;
                item.Key.localPosition = item.Value.position;
                item.Key.localRotation = item.Value.rotation;
            }
            originalBoneLocals.Clear();
        }

        private void ApplyBoneOffsets(ActionScore score, float elapsed, bool attacking)
        {
            var visualScore = VisualSequence?.Pose;
            var tracks = (attacking ? score ?? visualScore : visualScore)?.BoneTracks;
            if (tracks == null || tracks.Length == 0) return;
            if (poseBones == null) BuildBoneTree();
            foreach (var track in tracks)
            {
                if (track == null || string.IsNullOrEmpty(track.Path) || !poseBoneByKey.TryGetValue(track.Path, out var joint)
                    || !joint || !track.TrySample(attacking ? elapsed : VisualTime, out var position, out var rotation)) continue;
                RememberBoneLocals(joint);
                joint.localPosition += position;
                joint.localRotation *= rotation;
            }
        }

        private void RememberBoneLocals(Transform joint)
        {
            if (!originalBoneLocals.ContainsKey(joint))
                originalBoneLocals.Add(joint, (joint.localPosition, joint.localRotation));
        }
    }
}
