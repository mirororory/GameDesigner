using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public struct CharacterBodyProfile
    {
        public float Height, HeadDiameter, HipHeight, ShoulderWidth, HipWidth, SoleDepth, FootLength;
        public float LeftUpperArm, LeftForearm, RightUpperArm, RightForearm;
        public float LeftThigh, LeftShin, RightThigh, RightShin;
        public float AnkleLimit, PelvisTravel;
        public Vector3 PalmOffset, KneePole, ElbowPole;
        public float LeftArm => LeftUpperArm+LeftForearm;
        public float RightArm => RightUpperArm+RightForearm;
        public float LegLength => Mathf.Min(LeftThigh+LeftShin,RightThigh+RightShin);
        static bool Positive(float value) => value > .001f && value < 100f;
        public bool Valid => Height>.2f && Positive(Height) && Positive(HeadDiameter) && Positive(HipHeight)
            && Positive(LeftUpperArm) && Positive(RightUpperArm) && Positive(LeftForearm) && Positive(RightForearm)
            && Positive(LeftThigh) && Positive(RightThigh) && Positive(LeftShin) && Positive(RightShin)
            && Positive(ShoulderWidth) && Positive(HipWidth) && Positive(FootLength) && SoleDepth>=0 && SoleDepth<LegLength
            && AnkleLimit>=0 && AnkleLimit<=90 && PelvisTravel>=0 && PelvisTravel<LegLength
            && PalmOffset.sqrMagnitude<100 && KneePole.sqrMagnitude<100 && ElbowPole.sqrMagnitude<100;
        public static CharacterBodyProfile Default => new CharacterBodyProfile
        {
            Height=1.7f, HeadDiameter=.56f, HipHeight=.565f, ShoulderWidth=.55f, HipWidth=.29f,
            LeftUpperArm=.34f, LeftForearm=.34f, RightUpperArm=.34f, RightForearm=.34f,
            LeftThigh=.284f, LeftShin=.284f, RightThigh=.284f, RightShin=.284f,
            SoleDepth=.12f, FootLength=.31f, AnkleLimit=42, PelvisTravel=.14f,
            KneePole=Vector3.forward, ElbowPole=new Vector3(.4f,-1,-.2f)
        };

        public static CharacterBodyProfile Measure(Animator avatar, Transform root)
        {
            if (!avatar || !avatar.avatar || !avatar.avatar.isValid || !avatar.isHuman) return Default;
            Transform Bone(HumanBodyBones id) => avatar.GetBoneTransform(id);
            float D(HumanBodyBones x, HumanBodyBones y) => Bone(x) && Bone(y) ? Vector3.Distance(Bone(x).position,Bone(y).position) : 0;
            var p=Default;
            p.LeftUpperArm=D(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
            p.LeftForearm=D(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            p.RightUpperArm=D(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
            p.RightForearm=D(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            p.LeftThigh=D(HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg);
            p.LeftShin=D(HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot);
            p.RightThigh=D(HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg);
            p.RightShin=D(HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot);
            p.ShoulderWidth=D(HumanBodyBones.RightUpperArm,HumanBodyBones.LeftUpperArm);
            p.HipWidth=D(HumanBodyBones.RightUpperLeg,HumanBodyBones.LeftUpperLeg);
            if (!p.Valid) return Default;
            float Y(HumanBodyBones bone) => Vector3.Dot(Bone(bone).position-root.position,root.up);
            p.HipHeight=Y(HumanBodyBones.Hips);
            p.SoleDepth=Mathf.Clamp(Y(HumanBodyBones.LeftFoot),.01f,p.LegLength*.32f);
            p.HeadDiameter=Mathf.Max(.15f,D(HumanBodyBones.Head,HumanBodyBones.Hips)*.83f);
            p.Height=Y(HumanBodyBones.Head)+p.HeadDiameter*.68f;
            p.FootLength=Mathf.Max(p.LegLength*.31f,D(HumanBodyBones.LeftFoot,HumanBodyBones.LeftToes)*1.45f);
            p.PelvisTravel=p.LegLength*.24f;
            return p.Valid ? p : Default;
        }
    }

    public enum Limb { LeftFoot, RightFoot, LeftHand, RightHand, Pelvis, LeftKnee, RightKnee, LeftElbow, RightElbow, Back, Chest, Head }
    public enum ContactSpace { Actor, World, Support }
    [Serializable]
    public sealed class LimbContactTrack
    {
        public string Id=Guid.NewGuid().ToString("N"), SupportId;
        public Limb Limb;
        public ContactSpace Space;
        public int First, End=24, FadeIn=3, FadeOut=3;
        public Vector3 Point, Euler, Normal=Vector3.up, Pole;
        public bool AllowBody=true;
        public bool OverrideWeight;
        public float Strength=1;
        public int Priority;
        public float Weight(int frame)
        {
            if (frame<First || frame>=End) return 0;
            return (OverrideWeight?Mathf.Clamp01(Strength):1)*Mathf.SmoothStep(0,1,Mathf.Min(1, Mathf.Min((frame-First+1f)/Mathf.Max(1,FadeIn), (End-frame)*1f/Mathf.Max(1,FadeOut))));
        }
        internal LimbContactTrack Draft() => (LimbContactTrack)MemberwiseClone();
        public LimbContactTrack Copy(bool mirror)
        {
            var item=(LimbContactTrack)MemberwiseClone();
            item.Id=Guid.NewGuid().ToString("N");
            if (mirror)
            {
                if ((int)Limb<4) item.Limb=(Limb)((int)Limb^1);
                else if ((int)Limb>=5 && (int)Limb<=8) item.Limb=(Limb)((((int)Limb-5)^1)+5);
                item.Point.x*=-1; item.Normal.x*=-1; item.Pole.x*=-1;
                item.Euler.y*=-1; item.Euler.z*=-1;
            }
            return item;
        }
    }
}
