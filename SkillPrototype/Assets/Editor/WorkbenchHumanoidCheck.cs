using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchHumanoidCheck
    {
        internal static GameObject Create(string folder, bool includeIndexFingers = false)
        {
            var root = new GameObject("HumanFixture");
            try
            {
                var bones = new List<HumanBone>();
                Transform Bone(HumanBodyBones id, Transform parent, Vector3 offset)
                {
                    var t = new GameObject(id.ToString()).transform;
                    t.SetParent(parent,false); t.localPosition = offset;
                    bones.Add(new HumanBone { boneName = t.name, humanName = HumanTrait.BoneName[(int)id],
                        limit = new HumanLimit { useDefaultValues = true } });
                    return t;
                }
                var hips = Bone(HumanBodyBones.Hips, root.transform, Vector3.up);
                var spine = Bone(HumanBodyBones.Spine, hips, Vector3.up * .2f);
                var chest = Bone(HumanBodyBones.Chest, spine, Vector3.up * .18f);
                var neck = Bone(HumanBodyBones.Neck, chest, Vector3.up * .2f);
                Bone(HumanBodyBones.Head, neck, Vector3.up * .14f);
                void Side(bool left)
                {
                    float side = left ? -1 : 1;
                    var shoulder = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder, chest, new Vector3(side * .1f,.15f,0));
                    var upper = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, shoulder, Vector3.right * side * .14f);
                    var lower = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, upper, Vector3.right * side * .28f);
                    var hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, lower, Vector3.right * side * .24f);
                    if (includeIndexFingers)
                    {
                        var proximal = Bone(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal, hand, new Vector3(side * .09f, 0f, .027f));
                        var intermediate = Bone(left ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate, proximal, Vector3.right * side * .034f);
                        Bone(left ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal, intermediate, Vector3.right * side * .023f);
                    }
                    var thigh = Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, hips, Vector3.right * side * .12f);
                    var shin = Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, thigh, Vector3.down * .44f);
                    Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, shin, new Vector3(0,-.42f,.04f));
                }
                Side(true); Side(false);
                var desc = new HumanDescription { human = bones.ToArray(), skeleton = root.GetComponentsInChildren<Transform>().Select(t =>
                    new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                    upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f, armStretch = .05f, legStretch = .05f };
                var avatar = AvatarBuilder.BuildHumanAvatar(root,desc);
                if (!avatar.isValid || !avatar.isHuman) throw new System.InvalidOperationException("测试人形骨架绑定失败");
                AssetDatabase.CreateAsset(avatar,folder+"/FixtureAvatar.asset");
                root.AddComponent<Animator>().avatar = avatar;
                return PrefabUtility.SaveAsPrefabAsset(root,folder+"/FixtureHuman.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
