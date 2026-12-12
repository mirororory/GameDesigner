using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        // Measured once in the neutral pose. Keep only the extremal points, never bake a mesh per frame.
        sealed class Silhouette
        {
            readonly Vector3[] hull=new Vector3[98];
            public void Measure(List<Vector3> points)
            {
                int index=0;
                for (int x=-2;x<=2;x++)
                for (int y=-2;y<=2;y++)
                for (int z=-2;z<=2;z++)
                {
                    if (Mathf.Abs(x)<2 && Mathf.Abs(y)<2 && Mathf.Abs(z)<2) continue;
                    Vector3 direction=new Vector3(x,y,z);
                    float best=float.NegativeInfinity;
                    foreach(var p in points)
                    {
                        float d=Vector3.Dot(p,direction);
                        if (d<=best) continue;
                        best=d;
                        hull[index]=p;
                    }
                    index++;
                }
            }

            public float Extent(Vector3 direction)
            {
                float best=0;
                foreach(var point in hull) best=Mathf.Max(best,Vector3.Dot(direction,point));
                return best;
            }
        }

        sealed class HumanoidFit
        {
            internal Transform Head;
            internal Quaternion HeadBind;
            internal readonly Silhouette Skull=new Silhouette();
            internal readonly Silhouette Shoe=new Silhouette();
            internal readonly Silhouette Torso=new Silhouette();
            internal float Knee, Palm, Seat, Back;
            internal bool Tail;
            internal Transform Spine;
            internal Quaternion SpineRest;
            internal bool Twisted;
        }
        HumanoidFit fit;

        void MeasureCharacter(bool normalize)
        {
            fit=null;
            measured=CharacterBodyProfile.Measure(human,transform);
            if (!human) return;
            var headBone=human.GetBoneTransform(HumanBodyBones.Head);
            if (!headBone || !HumanJoint(4) || !HumanJoint(12)) return;
            var points=new List<Vector3>();
            var regions=new List<int>();
            int Region(Transform bone)
            {
                if (!bone) return 0;
                if (bone.IsChildOf(headBone)) return 1;
                if (bone.IsChildOf(HumanJoint(4))) return 2;
                if (bone.IsChildOf(HumanJoint(3))) return 3;
                if (bone==HumanJoint(12)) return 4;
                if (bone==HumanJoint(0)) return 5;
                if (bone==human.GetBoneTransform(HumanBodyBones.Spine) ||
                    bone==human.GetBoneTransform(HumanBodyBones.Chest) ||
                    bone==human.GetBoneTransform(HumanBodyBones.UpperChest) ||
                    bone==human.GetBoneTransform(HumanBodyBones.LeftShoulder) ||
                    bone==human.GetBoneTransform(HumanBodyBones.RightShoulder)) return 6;
                return 0;
            }
            var mesh=new Mesh();
            try
            {
                var vertices=new List<Vector3>();
                foreach(var view in characterRenderers)
                {
                    if (!(view is SkinnedMeshRenderer skin) || !skin.enabled ||
                        !skin.gameObject.activeSelf || !skin.sharedMesh) continue;
                    skin.BakeMesh(mesh);
                    mesh.GetVertices(vertices);
                    // BakeMesh already includes the renderer scale, including the FBX unit conversion.
                    var toActor=transform.worldToLocalMatrix*Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
                    // Editor FBX assets expose weights even with player read/write disabled.
                    BoneWeight[] weights=null;
#if UNITY_EDITOR
                    weights=skin.sharedMesh.boneWeights;
#else
                    if (skin.sharedMesh.isReadable) weights=skin.sharedMesh.boneWeights;
#endif
                    int[] groups=System.Array.ConvertAll(skin.bones,Region);
                    for(int i=0;i<vertices.Count;i++)
                    {
                        points.Add(toActor.MultiplyPoint3x4(vertices[i]));
                        int bone=weights!=null && i<weights.Length ? weights[i].boneIndex0:-1;
                        regions.Add(bone>=0 && bone<groups.Length ? groups[bone]:-1);
                    }
                }
            }
            finally { ArenaArtParts.DestroyOwned(mesh); }
            if (points.Count==0) return;
            float bottom=float.PositiveInfinity,top=float.NegativeInfinity;
            foreach(var v in points) {bottom=Mathf.Min(bottom,v.y);top=Mathf.Max(top,v.y);}
            float height=top-bottom;
            if (height<.05f || height>100) return;
            float scale=1;
            if (normalize)
            {
                // Only resize the local fitting instance. Keep imported assets and game prefabs untouched.
                scale=CharacterBodyProfile.Default.Height/height;
                var model=characterInstance.transform;
                model.localScale*=scale;
                model.localPosition=(model.localPosition-Vector3.up*bottom)*scale;
                for(int i=0;i<points.Count;i++) points[i]=(points[i]-Vector3.up*bottom)*scale;
                measured=CharacterBodyProfile.Measure(human,transform);
            }
            var headPoint=transform.InverseTransformPoint(headBone.position);
            var ankle=transform.InverseTransformPoint(HumanJoint(4).position);
            var knee=transform.InverseTransformPoint(HumanJoint(12).position);
            float size=height*scale;
            var skull=new List<Vector3>();
            var shoe=new List<Vector3>();
            var torso=new List<Vector3>();
            var hand=transform.InverseTransformPoint(HumanJoint(3).position);
            var palmNormal=transform.InverseTransformDirection(HandFrame(2)*Vector3.forward);
            var pelvis=transform.InverseTransformPoint(HumanJoint(0).position);
            float kneeRadius=0,palm=0,back=0,shinRadius=0,seatDepth=0,tail=0;
            for(int i=0;i<points.Count;i++)
            {
                var v=points[i];
                int region=regions[i];
                if (region==1 || region<0 && v.y>headPoint.y-size*.035f && Mathf.Abs(v.x)<size*.20f)
                    skull.Add(v-headPoint);
                if (region==3) palm=Mathf.Max(palm,Vector3.Dot(palmNormal,v-hand));
                if (region==5 || region==6) torso.Add(v-pelvis);
                if (region==5)
                {
                    tail=Mathf.Max(tail,pelvis.z-v.z);
                    if (pelvis.z-v.z<size*.13f) seatDepth=Mathf.Max(seatDepth,pelvis.y-v.y);
                }
                if ((region==5 || region==6 || region<0 && Mathf.Abs(v.y-pelvis.y)<size*.055f)
                    && Mathf.Abs(v.x)<measured.HipWidth && pelvis.z-v.z<size*.16f)
                    back=Mathf.Max(back,pelvis.z-v.z);
                if (v.x>0) continue;
                if (region==4)
                {
                    var axis=ankle-knee;
                    float along=Mathf.Clamp01(Vector3.Dot(v-knee,axis)/axis.sqrMagnitude);
                    shinRadius=Mathf.Max(shinRadius,(v-knee-axis*along).magnitude);
                }
                if (region==2 || region<0 && v.y<=ankle.y+size*.035f) shoe.Add(v-ankle);
                if (Mathf.Abs(v.y-knee.y)<size*.033f && Mathf.Abs(v.x-knee.x)<size*.08f)
                    kneeRadius=Mathf.Max(kneeRadius,v.z-knee.z);
            }
            if (skull.Count==0 || shoe.Count==0) return;
            var f=new HumanoidFit{Head=headBone,HeadBind=Quaternion.Inverse(transform.rotation)*headBone.rotation};
            f.Skull.Measure(skull);
            f.Shoe.Measure(shoe);
            f.Torso.Measure(torso);
            var p=measured;
            p.Height=size;
            p.HeadDiameter=Mathf.Clamp(f.Skull.Extent(Vector3.left)+f.Skull.Extent(Vector3.right),size*.24f,size*.36f);
            p.SoleDepth=Mathf.Clamp(f.Shoe.Extent(Vector3.down),.01f,p.LegLength*.45f);
            p.FootLength=Mathf.Clamp(f.Shoe.Extent(Vector3.forward)+f.Shoe.Extent(Vector3.back),.08f,p.LegLength*.85f);
            if (!p.Valid) return;
            f.Knee=Mathf.Clamp(Mathf.Max(kneeRadius+.014f,shinRadius*.83f),.029f*size,.085f*size);
            f.Palm=Mathf.Clamp(palm>0?palm:.075f*p.LeftArm,.015f,.1f*size);
            f.Seat=Mathf.Clamp(p.HipHeight-knee.y-p.LeftThigh+Mathf.Min(f.Knee*1.32f,p.LeftThigh*.37f),.13f*p.LegLength,.12f*size);
            f.Seat=Mathf.Max(f.Seat,Mathf.Min(seatDepth,.135f*size));
            f.Back=Mathf.Clamp(back,.045f*size,.16f*size);
            f.Spine=human.GetBoneTransform(HumanBodyBones.Spine);
            f.Tail=tail>size*.2f && f.Spine;
            p.PalmOffset=Vector3.forward*f.Palm;
            fit=f;
            measured=p;
        }

        void FitChains(ref PosturePose target, CharacterPosture p, PostureState state, CharacterBodyProfile rig)
        {
            float leg=rig.LegLength,hip=rig.HipWidth*.5f,shoulder=rig.ShoulderWidth*.5f;
            bool sideLie=p==CharacterPosture.LeftSide || p==CharacterPosture.RightSide;
            bool flat=p==CharacterPosture.Supine || sideLie;
            bool low=p==CharacterPosture.Crawl || p==CharacterPosture.Prone;
            bool kneel=p==CharacterPosture.Kneel || p==CharacterPosture.KneelSit || p==CharacterPosture.HalfKneel;
            bool seated=p.Seat() || p>=CharacterPosture.CrossLeg && p<=CharacterPosture.HugKnees;
            if (seated) target.Hip.y=fit.Seat;
            if (fit.Tail && (p==CharacterPosture.KneesUp || p.Seat()))
                target.Rotation=Quaternion.AngleAxis(14,Vector3.right)*target.Rotation;
            if (p==CharacterPosture.Recline) target.Hip.y=Mathf.Max(target.Hip.y,fit.Seat*1.16f);
            if (kneel)
            {
                float rise=p==CharacterPosture.KneelSit?.49f:.94f;
                target.Hip.y=fit.Knee+rig.LeftThigh*rise+Mathf.Max(0,rig.HipHeight-rig.SoleDepth-leg);
            }
            if (sideLie)
                target.Rotation=Quaternion.Euler(-90,0,0)*Quaternion.Euler(0,p==CharacterPosture.LeftSide?-90:90,0);
            if (p==CharacterPosture.Prone) target.Hip.y=Mathf.Max(fit.Seat,rig.HeadDiameter*.3f);
            if (p==CharacterPosture.Supine) target.Hip.y=fit.Back+.009f;
            if (sideLie) target.Hip.y=Mathf.Clamp(hip+fit.Knee+.028f,.15f,.26f);
            if (fit.Tail && (p==CharacterPosture.Supine || p==CharacterPosture.Recline))
            {
                // A rigid extension of the pelvis cannot bend. Rest on one hip and turn the chest back.
                target.Hip.y=Mathf.Max(target.Hip.y,hip+fit.Knee+.03f);
                target.Rotation*=Quaternion.AngleAxis(-83,Vector3.up);
                target.Head.y+=38;
            }
            if (p==CharacterPosture.Desk) target.Hip.y=Mathf.Min(rig.HipHeight*.88f,state.Target.Height*.84f);
            for(int i=0;i<2;i++)
            {
                int side=i==0?-1:1;
                var foot=target.Get(i);
                var hand=target.Get(i+2);
                float shin=i==0?rig.LeftShin:rig.RightShin;
                float thigh=i==0?rig.LeftThigh:rig.RightThigh;
                float arm=i==0?rig.LeftArm:rig.RightArm;
                if (foot.Pin>0)
                {
                    // Knees carry weight, toes trail the shin, instep rolls onto the floor.
                    float lift=Mathf.Max(0,foot.Joint.y-.09f);
                    foot.Joint.y=fit.Knee+lift;
                    foot.Tip.z=foot.Joint.z-shin;
                    foot.Rotation=Quaternion.Euler(158,side*9,0);
                    foot.Tip.y=Mathf.Max(fit.Shoe.Extent(Quaternion.Inverse(foot.Rotation)*Vector3.down)+.013f,fit.Knee*.88f)+lift;
                }
                if (p.Seat())
                {
                    float down=state.Target.Height-state.Target.Surface.FootRest;
                    float kneeY=target.Hip.y-Mathf.Max(.02f,rig.HipHeight-leg-rig.SoleDepth);
                    bool hanging=down>shin+rig.SoleDepth-kneeY+thigh*.58f || state.Target.Height<.05f;
                    float swing=state.SmallMotions && hanging ? Mathf.Sin(state.Time*2.9f+Mathf.PI*i)*leg*.085f:0;
                    foot.Tip.y=hanging?kneeY-shin:rig.SoleDepth-down;
                    foot.Rotation=Quaternion.Euler(hanging?12:0,side*9,0);
                    if (p!=CharacterPosture.Straddle)
                    {
                        foot.Tip.z=thigh*.97f+swing;
                        if (p==CharacterPosture.SideSit) foot.Tip.z*=.87f;
                    }
                    if (p==CharacterPosture.Straddle || p==CharacterPosture.BraceSit || p==CharacterPosture.SideSit && i==1)
                        hand.Tip.y=fit.Palm+.012f;
                    else if (state.Target.Surface.ArmHeight>0)
                        hand.Tip.y=state.Target.Surface.ArmHeight+fit.Palm;
                    else
                    {
                        hand.Tip=new Vector3(side*hip,target.Hip.y+fit.Knee+.012f,thigh*.64f);
                        hand.Rotation=Quaternion.Euler(95,-side*18,0);
                        if (p==CharacterPosture.SideSit) hand.Tip.x-=leg*.18f;
                    }
                }
                else if (p.Lean())
                {
                    bool wall=p==CharacterPosture.LeanHand && i==1;
                    if (wall)
                    {
                        hand.Tip.y=rig.HipHeight+arm*.64f;
                        hand.Tip.z=rig.LeftArm*.81f-fit.Palm;
                        hand.Rotation=Quaternion.identity;
                    }
                    else if (p<=CharacterPosture.LeanHand)
                    {
                        hand.Rotation=Quaternion.LookRotation(Vector3.left*side,Vector3.down);
                        hand.Tip.y=target.Hip.y-.21f*arm;
                    }
                    else
                    {
                        hand.Tip.y=state.Target.Height+fit.Palm+.008f;
                        hand.Joint.y=state.Target.Height+fit.Knee*.82f;
                        hand.Tip.z=rig.HeadDiameter*.55f+(p==CharacterPosture.Rail?.045f:.20f);
                        hand.Rotation=Quaternion.Euler(90,-side*(p==CharacterPosture.Desk?62:14),0);
                    }
                }
                else if (low)
                {
                    float lift=Mathf.Max(0,hand.Tip.y-.082f);
                    hand.Tip.y=fit.Palm+lift+.005f;
                    hand.Tip.z+=(rig.Height-rig.HipHeight-1.13f)*.48f;
                    if (p==CharacterPosture.Crawl) hand.Tip.z-=.055f;
                    hand.Joint.y=fit.Knee*.8f+lift;
                    hand.Rotation=Quaternion.Euler(90,side*9,0);
                }
                else if (kneel || p==CharacterPosture.CrossLeg)
                {
                    hand.Tip.y=target.Hip.y+.055f;
                    hand.Tip.z=thigh*.59f+hand.Tip.z-leg*.38f;
                    hand.Tip.x=side*(hip+.04f);
                    hand.Rotation=Quaternion.Euler(104,-side*16,0);
                }
                else if (p==CharacterPosture.KneesUp || p==CharacterPosture.Recline || p==CharacterPosture.Supine)
                {
                    hand.Tip.y=fit.Palm+.009f;
                    hand.Rotation=Quaternion.Euler(90,side*50,0);
                    if (p==CharacterPosture.Supine)
                    {
                        hand.Pin=1;
                        hand.Joint=new Vector3(side*(shoulder+arm*.24f),fit.Knee*.85f,-arm*.34f);
                        hand.Tip.x=side*(shoulder+arm*.36f);
                    }
                }
                else if (p==CharacterPosture.HugKnees)
                {
                    hand.Tip=new Vector3(side*.034f,thigh+.025f,thigh*1.08f);
                    hand.Rotation=Quaternion.Euler(80,-side*75,0);
                }
                if (flat || p==CharacterPosture.Recline)
                {
                    float stack=0;
                    if (sideLie)
                    {
                        int facing=p==CharacterPosture.LeftSide?-1:1;
                        bool lower=side==facing;
                        stack=lower ? 0:hip*1.65f;
                        foot.Tip.x=facing*leg*(lower?.08f:.25f);
                        foot.Pole=Vector3.right*facing;
                        if (lower)
                        {
                            hand.Pin=1;
                            hand.Joint=new Vector3(facing*arm*.38f,fit.Knee*.86f,-arm*.75f);
                            hand.Tip=new Vector3(facing*arm*.42f,fit.Palm+.018f,-arm*1.23f);
                        }
                        else hand.Tip=new Vector3(facing*arm*.55f,fit.Palm+.018f,-arm*.25f);
                        hand.Pole=new Vector3(facing,.5f,.4f);
                        hand.Rotation=Quaternion.Euler(90,facing*(lower?150:52),0);
                    }
                    foot.Tip.y=fit.Shoe.Extent(Quaternion.Inverse(foot.Rotation)*Vector3.down)+.006f+stack;
                    foot.Tip.z=leg*(sideLie?.82f:.94f);
                }
                if (i==0) {target.Left=foot;target.LeftHand=hand;}
                else {target.Right=foot;target.RightHand=hand;}
            }
        }

        void RestOnHip(PostureState state,float weight)
        {
            float Twist(CharacterPosture p) => p==CharacterPosture.Supine || p==CharacterPosture.Recline ? 38:0;
            float angle=Twist(state.Pose);
            if (state.Phase==PostureTransition.Change)
                angle=Mathf.SmoothStep(Twist(state.Previous),angle,state.Progress);
            if (angle<=0) return;
            var spine=fit.Spine;
            fit.SpineRest=spine.localRotation;
            fit.Twisted=true;
            var up=HumanJoint(0).rotation*Quaternion.Inverse(hipsBind)*Vector3.up;
            spine.rotation=Quaternion.AngleAxis(angle*weight,up)*spine.rotation;
        }

        void FitRestSurface(PostureState state,Transform pelvis,float weight)
        {
            var p=state.Pose;
            FitHead(state,pelvis,weight);
            if (fit.Tail || (!p.Lie() && p!=CharacterPosture.Crawl && p!=CharacterPosture.KneesUp)) return;
            // A broad chest or short, round trunk may touch the floor before the head or hips.
            var down=hipsBind*(Quaternion.Inverse(pelvis.rotation)*Vector3.down);
            float lift=fit.Torso.Extent(down)+transform.position.y-pelvis.position.y;
            if (lift<=0) return;
            pelvis.position+=transform.up*(Mathf.Min(lift+.004f,.125f)*weight);
            FitHead(state,pelvis,weight);
            // When the shoulders are wider than the head, let the shoulder bear the final load.
            down=hipsBind*(Quaternion.Inverse(pelvis.rotation)*Vector3.down);
            float remaining=fit.Torso.Extent(down)+transform.position.y-pelvis.position.y;
            if (remaining>.01f) pelvis.position+=transform.up*(Mathf.Min(remaining,.065f)*weight);
        }

        // Head pivots are often near the chin. Rotate the whole torso around the hips instead
        // of translating the head or pulling a limb out of its socket.
        void FitHead(PostureState state,Transform pelvis,float weight)
        {
            var p=state.Pose;
            bool desk=p==CharacterPosture.Desk;
            bool crawl=p==CharacterPosture.Crawl;
            if (!desk && !crawl && (!p.Lie() || p==CharacterPosture.Recline)) return;
            float plane=transform.position.y+(desk ? state.Target.Height+.034f:.012f);
            var axis=transform.right;
            var offset=fit.Head.position-pelvis.position;
            float sign=Vector3.Dot(offset,transform.forward)>0 ? -1:1;
            var neutral=fit.HeadBind*Quaternion.Inverse(fit.Head.rotation);
            float Gap(float degrees)
            {
                var rotation=Quaternion.AngleAxis(degrees*sign,axis);
                var down=neutral*(Quaternion.Inverse(rotation)*Vector3.down);
                return pelvis.position.y+(rotation*offset).y-fit.Skull.Extent(down)-plane;
            }
            float gap=Gap(0);
            if (Mathf.Abs(gap)<.001f || crawl && gap>0) return;
            // Choose the smallest pitch that keeps the chin, hair and helmet above the support.
            float lo=gap<0?0:-30,hi=gap<0?38:0;
            for(int i=0;i<8;i++)
            {
                float mid=(lo+hi)*.5f;
                if (Gap(mid)<0) lo=mid; else hi=mid;
            }
            pelvis.rotation=Quaternion.AngleAxis(hi*sign*weight,axis)*pelvis.rotation;
        }
    }
}
