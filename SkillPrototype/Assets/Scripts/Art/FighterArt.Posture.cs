using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal PostureState Life;
        internal Vector3 BodyPoint(BodyContact point)
        {
            var root=human ? HumanJoint(0):body;
            switch (point)
            {
                case BodyContact.LeftKnee:return human ? HumanJoint(12).position:leftLeg.KneePosition;
                case BodyContact.RightKnee:return human ? HumanJoint(14).position:rightLeg.KneePosition;
                case BodyContact.LeftElbow:return human ? HumanJoint(10).position:leftArm.ElbowPosition;
                case BodyContact.RightElbow:return human ? HumanJoint(8).position:rightArm.ElbowPosition;
                case BodyContact.Head:return human ? human.GetBoneTransform(HumanBodyBones.Head).position:head.position;
                case BodyContact.Back:return root.position+root.rotation*new Vector3(0,.30f,-.20f);
                case BodyContact.Chest:return root.position+root.rotation*new Vector3(0,.30f,.20f);
                default:return root.position;
            }
        }

        // Project a bent chain onto the support plane without stretching either segment.
        static Vector3 SupportedJoint(Vector3 start,Vector3 target,float length,Vector3 fallback)
        {
            float y=Mathf.Clamp(target.y-start.y,-length,length);
            var flat=Vector3.ProjectOnPlane(target-start,Vector3.up);
            if (flat.sqrMagnitude<.0001f) flat=fallback;
            return start+Vector3.up*y+flat.normalized*Mathf.Sqrt(Mathf.Max(0,length*length-y*y));
        }

        // Swing the unloaded knee outward. A vertical thigh has no horizontal pole, so
        // solving this contact by normalizing its floor projection would flip at mid-stride.
        void KneelingStride(PostureState state,Transform root,CharacterBodyProfile rig,ref PosturePose sample)
        {
            float raise=float.NegativeInfinity;
            Vector3 left=default,right=default;
            for(int i=0;i<2;i++)
            {
                int side=i==0?-1:1;
                var origin=human ? HumanJoint(i==0?11:13).position :
                    root.position+root.rotation*new Vector3(side*rig.HipWidth*.5f,-.055f,0);
                float thigh=i==0?rig.LeftThigh:rig.RightThigh;
                float phase=Mathf.Repeat(state.Cycle+i*.5f,1);
                float z=(phase<.5f?.25f-phase:phase-.75f)*rig.LegLength*1.15f*state.Speed;
                float swing=phase<.5f?0:Mathf.Sin((phase-.5f)*Mathf.PI*2)*state.Speed;
                float x=side*thigh*(.09f+.40f*swing);
                var offset=transform.right*x+transform.forward*z;
                float drop=Mathf.Sqrt(Mathf.Max(0,thigh*thigh-offset.sqrMagnitude));
                var knee=origin+offset-Vector3.up*drop;
                float plane=transform.position.y+(fit?.Knee??.09f);
                raise=Mathf.Max(raise,plane-knee.y);
                if (i==0) left=knee; else right=knee;
            }
            root.position+=Vector3.up*raise;
            void Place(ref PosturePose.Chain foot,Vector3 knee,float shin)
            {
                var joint=transform.InverseTransformPoint(knee+Vector3.up*raise);
                foot.Tip.z=joint.z-shin;
                foot.Tip.x=joint.x;
                foot.Joint=joint;
            }
            Place(ref sample.Left,left,rig.LeftShin);
            Place(ref sample.Right,right,rig.RightShin);
        }

        void SolvePosture(PostureState s)
        {
            var r=BodyProfile;
            float w=s.Weight;
            PosturePose Adapt(CharacterPosture pose)
            {
                var target=PosturePose.Sample(pose,s,r);
                if (fit!=null) FitChains(ref target,pose,s,r);
                return target;
            }
            var sample=Adapt(s.Pose);
            if (s.Phase==PostureTransition.Change)
                sample=PosturePose.Blend(Adapt(s.Previous),sample,Mathf.SmoothStep(0,1,s.Progress));
            else if (s.Pose.Lie() && s.Phase!=PostureTransition.Hold)
            {
                var bridge=s.Pose==CharacterPosture.Prone ? CharacterPosture.Crawl:CharacterPosture.Recline;
                sample=PosturePose.Blend(Adapt(bridge),sample,Mathf.SmoothStep(0,1,(w-.30f)/.70f));
            }
            bool climbing=s.Target.Climb && s.Phase==PostureTransition.Enter;
            float push=climbing ? Mathf.SmoothStep(0,1,s.Progress/.22f)*(1-Mathf.SmoothStep(0,1,(s.Progress-.40f)/.22f)):0;
            var root=human ? HumanJoint(0):body;
            Quaternion basis=transform.rotation;
            var position=transform.TransformPoint(sample.Hip);
            var orientation=basis*sample.Rotation;
            if (human) orientation*=hipsBind;
            if (push>0)
            {
                position=Vector3.Lerp(position,transform.position+Vector3.up*(r.HipHeight*.38f),push);
                orientation=Quaternion.AngleAxis(56*push,transform.right)*orientation;
                w=Mathf.Max(w,push);
            }
            var hipTarget=contacts.Goals[4];
            if (hipTarget.Weight>0)
            {
                position=Vector3.Lerp(position,hipTarget.Point,hipTarget.Weight);
                orientation=Quaternion.Slerp(orientation,hipTarget.Rotation*(human?hipsBind:Quaternion.identity),hipTarget.Weight);
            }
            var pelvis=Vector3.Lerp(root.position,position,w);
            bool seatTransfer=fit!=null && s.Pose.Seat() && (s.Phase==PostureTransition.Enter || s.Phase==PostureTransition.Exit);
            float seated=1;
            if (seatTransfer && hipTarget.Weight<=0)
            {
                // The swept collision root rises before crossing an edge. The body should ease
                // between the actual hip heights, without taking a standing pose atop the seat.
                bool leaving=s.Phase==PostureTransition.Exit;
                float progress=leaving ? 1-s.Progress:s.Progress;
                float floor=leaving ? s.Exit.y:s.Start.y;
                float rise=s.Target.Position.y-floor;
                bool tall=rise>r.HipHeight;
                seated=tall ? Mathf.SmoothStep(0,1,(progress-.08f)/.57f) : Mathf.SmoothStep(0,1,(progress-.38f)/.62f);
                float arc=tall ? Mathf.Sin(seated*Mathf.PI)*r.LegLength*.33f:0;
                pelvis.y=floor+Mathf.Lerp(r.HipHeight,rise+sample.Hip.y,seated)+arc;
            }
            root.SetPositionAndRotation(pelvis,Quaternion.Slerp(root.rotation,orientation,w));
            if (fit!=null && fit.Tail) RestOnHip(s,w);
            var gaze=human ? HumanJoint(1):neck;
            if (gaze)
            {
                var look=Quaternion.Slerp(Quaternion.identity,Quaternion.Euler(sample.Head),w);
                if (human)
                {
                    var frame=root.rotation*Quaternion.Inverse(hipsBind);
                    if (fit!=null && fit.Twisted)
                        frame=fit.Spine.rotation*Quaternion.Inverse(fit.SpineRest)*Quaternion.Inverse(hipsBind);
                    gaze.rotation=frame*look*Quaternion.Inverse(frame)*gaze.rotation;
                }
                else gaze.localRotation*=look;
            }
            if (fit!=null && hipTarget.Weight<=0 && !climbing)
            {
                float follow=s.Phase==PostureTransition.Change ? s.Progress:w;
                FitRestSurface(s,root,Mathf.SmoothStep(0,1,(follow-.45f)/.55f));
            }
            bool stride=s.Pose==CharacterPosture.Kneel && s.Holding && hipTarget.Weight<=0 &&
                contacts.Goals[5].Weight<=0 && contacts.Goals[6].Weight<=0;
            if (stride) KneelingStride(s,root,r,ref sample);
            if (!human) head.localRotation=Quaternion.Slerp(head.localRotation,Quaternion.identity,w);
            for(int k=9;k<12;k++)
            {
                var goal=contacts.Goals[k];
                if (goal.Weight<=0) continue;
                Vector3 from=BodyPoint((BodyContact)(k-4))-root.position;
                Vector3 to=goal.Point-root.position;
                if (to.sqrMagnitude>.0001f)
                    root.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(from,to),goal.Weight*w)*root.rotation;
                if (goal.Body) root.position+=Vector3.ClampMagnitude(goal.Point-BodyPoint((BodyContact)(k-4)),r.PelvisTravel)*goal.Weight*w;
            }
            for(int i=0;i<4;i++)
            {
                bool foot=i<2,left=(i&1)==0;
                int first=foot ? left?11:13 : left?9:7;
                int tip=foot ? i+4:left?3:2;
                float upper=foot ? left?r.LeftThigh:r.RightThigh : left?r.LeftUpperArm:r.RightUpperArm;
                float lower=foot ? left?r.LeftShin:r.RightShin : left?r.LeftForearm:r.RightForearm;
                var leg=left?leftLeg:rightLeg;
                var arm=left?leftArm:rightArm;
                Vector3 anchor=human ? HumanJoint(first).position :
                    root.position+root.rotation*new Vector3((left?-1:1)*(foot?r.HipWidth:r.ShoulderWidth)*.5f,foot?-.055f:.38f,0);
                var chain=sample.Get(i);
                var point=transform.TransformPoint(chain.Tip);
                var angle=basis*chain.Rotation;
                var middle=transform.TransformPoint(chain.Joint);
                float pin=chain.Pin;
                var manual=contacts.Goals[i];
                var joint=contacts.Goals[i+5];
                if (joint.Weight>0)
                {
                    middle=Vector3.Lerp(pin>0?middle:BodyPoint((BodyContact)(i+1)),joint.Point,joint.Weight);
                    pin=Mathf.Max(pin,joint.Weight);
                }
                if (!foot && climbing)
                {
                    var edge=s.Target.Position+s.Target.Normal*Mathf.Min(s.Target.Depth*.45f,r.LeftThigh*.56f);
                    var side=Vector3.Cross(Vector3.up,s.Target.Normal);
                    var palm=edge+side*(left?-1:1)*r.ShoulderWidth*.42f+Vector3.up*(fit!=null?fit.Palm+.004f:.06f);
                    float release=Mathf.SmoothStep(0,1,(s.Progress-.38f)/.25f);
                    point=Vector3.Lerp(palm,point,release);
                    angle=Quaternion.Slerp(basis*Quaternion.Euler(90,0,0),angle,release);
                }
                if (foot && seatTransfer)
                {
                    var floor=s.Phase==PostureTransition.Exit ? s.Exit.y:s.Start.y;
                    point.y=Mathf.Lerp(floor+r.SoleDepth,s.Target.Position.y+chain.Tip.y,seated);
                }
                if (foot && fit!=null && s.Pose==CharacterPosture.Straddle && !s.Holding)
                {
                    float side=Vector3.Dot(s.Target.Facing*Vector3.right*(left?-1:1),s.Target.Normal);
                    bool reverse=s.Phase==PostureTransition.Change && s.Previous==s.Pose;
                    if (side<0 || reverse)
                    {
                        float t=s.Phase==PostureTransition.Exit ? 1-s.Progress:s.Progress;
                        float lift=reverse ? Mathf.Sin(t*Mathf.PI) :
                            Mathf.SmoothStep(0,1,(t-.38f)/.27f)*(1-Mathf.SmoothStep(0,1,(t-.75f)/.25f));
                        point.y=Mathf.Lerp(point.y,s.Target.Position.y+r.SoleDepth+.08f,lift);
                        point+=basis*Vector3.forward*(lift*r.LegLength*.45f);
                    }
                }
                if (manual.Weight>0)
                {
                    angle=Quaternion.Slerp(angle,manual.Rotation,manual.Weight);
                    point=Vector3.Lerp(point,manual.Point+angle*(foot?Vector3.up*r.SoleDepth:-r.PalmOffset),manual.Weight);
                }
                var original=EndpointRotation((Limb)i);
                var end=Endpoint((Limb)i)+original*(foot?Vector3.up*r.SoleDepth:-r.PalmOffset);
                var blend=!foot && climbing ? Mathf.Min(1,w*4):foot && seatTransfer ? Mathf.Min(1,w*2):w;
                point=Vector3.Lerp(end,point,blend);
                angle=Quaternion.Slerp(original,angle,blend);
                var pole=manual.Pole.sqrMagnitude>.001f ? manual.Pole:basis*chain.Pole;
                if (human)
                {
                    upper=Vector3.Distance(anchor,HumanJoint(first+1).position);
                    lower=Vector3.Distance(HumanJoint(first+1).position,HumanJoint(tip).position);
                }
                CharacterIK.SolveLimb(anchor,anchor+pole,point,upper,lower,transform.forward,out var bend,out var actual);
                if (pin>0)
                {
                    if (foot && joint.Weight<=0 && (s.Pose==CharacterPosture.Crawl || s.Pose==CharacterPosture.Prone))
                        middle+=transform.right*((left?-1:1)*upper*.20f);
                    Vector3 supported=stride && foot ? middle :
                        SupportedJoint(anchor,middle,upper,foot?transform.forward:transform.right*(left?-1:1));
                    var direction=Vector3.Slerp((bend-anchor).normalized,(supported-anchor).normalized,pin*w);
                    if (direction.sqrMagnitude>.00001f) bend=anchor+direction.normalized*upper;
                    var extension=SupportedJoint(bend,point,lower,foot?-transform.forward:transform.forward)-bend;
                    direction=Vector3.Slerp((actual-bend).normalized,extension.normalized,pin*w);
                    actual=bend+(direction.sqrMagnitude>.00001f?direction.normalized:transform.forward)*lower;
                }
                if (human)
                {
                    var a=HumanJoint(first);var b=HumanJoint(first+1);var e=HumanJoint(tip);
                    a.rotation=Quaternion.FromToRotation(b.position-anchor,bend-anchor)*a.rotation;
                    b.rotation=Quaternion.FromToRotation(e.position-b.position,actual-b.position)*b.rotation;
                    e.rotation=angle*bindAxis[i];
                }
                else if (foot) leg.Follow(anchor,bend,actual,angle,r.SoleDepth);
                else arm.Follow(anchor,bend,actual,angle);
            }
            for (int i=0;i<contacts.Goals.Length;i++)
                if (contacts.Goals[i].Weight>0) contacts.Error[i]=Vector3.Distance(Endpoint((Limb)i),contacts.Goals[i].Point);
        }
        Quaternion hipsBind;
    }
}
