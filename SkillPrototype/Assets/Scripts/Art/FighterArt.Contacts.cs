using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        readonly CharacterContacts contacts=new CharacterContacts();
        CharacterBodyProfile measured=CharacterBodyProfile.Default;
        CharacterTraversal climb;
        bool explore, freeLimbs;
        float lean;
        CombatPresentation contactProfile;
        internal CharacterBodyProfile PreviewRig;
        public CharacterBodyProfile BodyProfile => PreviewRig.Valid ? PreviewRig : contactProfile && contactProfile.OverrideBody && contactProfile.BodyProfile.Valid
            ? contactProfile.BodyProfile : measured;
        internal bool HandsAvailable => freeLimbs && explore;
        internal float ContactError(Limb limb) => contacts.Error[(int)limb];
        internal ContactGoal Goal(Limb limb) => contacts.Goals[(int)limb];
        internal void ResetContacts() => contacts.Reset();
        internal void SetContacts(CharacterTraversal traversal, bool exploring, bool free, float tilt, CombatPresentation settings)
        {
            climb=traversal; explore=exploring; freeLimbs=free;
            lean=tilt; contactProfile=settings;
        }
        internal LevelElement[] ContactSurfaces;
        // Contact rotations are expressed in the character frame, independent of the imported joint axes.
        readonly Quaternion[] bindAxis = new Quaternion[4];
        Quaternion HandFrame(int i)
        {
            var joint=HumanJoint(i==2?3:2);
            var elbow=HumanJoint(i==2?10:8);
            var middle=human.GetBoneTransform(i==2?HumanBodyBones.LeftMiddleProximal:HumanBodyBones.RightMiddleProximal);
            var fingers=middle ? middle.position-joint.position : joint.position-elbow.position;
            var normal=Vector3.ProjectOnPlane(-transform.up,fingers);
            return normal.sqrMagnitude>.001f && fingers.sqrMagnitude>.000001f
                ? Quaternion.LookRotation(normal,fingers):transform.rotation;
        }

        void CalibrateEndpoints()
        {
            if (!human) return;
            hipsBind=Quaternion.Inverse(transform.rotation)*HumanJoint(0).rotation;
            for (int i=0;i<4;i++)
            {
                var joint=HumanJoint(i<2 ? i+4 : i==2 ? 3:2);
                bindAxis[i]=joint ? Quaternion.Inverse(transform.rotation)*joint.rotation : Quaternion.identity;
                if (fit!=null && i>=2 && joint)
                {
                    // Contact frame: +Z into the support, +Y along the fingers.
                    bindAxis[i]=Quaternion.Inverse(HandFrame(i))*joint.rotation;
                }
            }
        }

        internal Quaternion EndpointRotation(Limb limb)
        {
            int i=(int)limb;
            if (i>=4) return transform.rotation;
            if (human) return HumanJoint(i<2?i+4:i==2?3:2).rotation*Quaternion.Inverse(bindAxis[i]);
            return i<2 ? (i==0?leftLeg:rightLeg).Foot.rotation : (i==2?leftArm:rightArm).Hand.rotation;
        }
        internal Vector3 LimbOrigin(Limb limb)
        {
            if ((int)limb>=4) return BodyPoint(BodyContact.Pelvis);
            bool left=((int)limb&1)==0, foot=(int)limb<2;
            if (human) return HumanJoint(foot ? left?11:13 : left?9:7).position;
            return foot ? (left?leftLeg:rightLeg).HipPosition : (left?leftArm:rightArm).ShoulderPosition;
        }

        internal Vector3 Endpoint(Limb limb)
        {
            int i=(int)limb;
            if (i>=4) return BodyPoint((BodyContact)(i-4));
            var joint=HumanJoint(i<2 ? i+4 : i==2 ? 3 : 2);
            if (joint) return joint.position+EndpointRotation(limb)*(i<2 ? Vector3.down*BodyProfile.SoleDepth : BodyProfile.PalmOffset);
            if (i<2) return (i==0 ? leftLeg:rightLeg).SolePosition;
            var hand=(i==2 ? leftArm:rightArm).Hand;
            return hand.position+hand.rotation*BodyProfile.PalmOffset;
        }

        readonly PostureState proneGait=new PostureState{Pose=CharacterPosture.Prone,Phase=PostureTransition.Hold};
        void SolveContacts(GaitSample gait, float dt, bool attacking)
        {
            var world=Environment as PracticeEnvironment;
            bool vault=climb?.Active==true;
            bool feet=world && freeLimbs && !airborne && !vault && !attacking && groundRollWeight<=0;
            bool hands=feet && HandsAvailable;
            var rig=BodyProfile;
            var root=human ? HumanJoint(0) : body;
            contacts.Sample(VisualSequence,VisualTime,transform,world,ContactSurfaces);
            if (!root || stunned || downed>0 || gunEquipped || groundRollWeight>0 || TrajectoryDiagnostics.Active)
            {
                ResetContacts();
                return;
            }
            if (Life?.Active==true && !attacking) { SolvePosture(Life); return; }
            if (Stance==PlayerStance.Prone && !attacking)
            {
                proneGait.Speed=gait.Moving; proneGait.Cycle=groundCycle; proneGait.Time+=dt;
                SolvePosture(proneGait);
                return;
            }
            var goals=contacts.Goals;
            Vector3 velocity=transform.TransformDirection(new Vector3(localMotionVelocity.x,0,localMotionVelocity.y));
            float lower=0;
            for (int i=0;i<2;i++)
            {
                Vector3 hip=LimbOrigin((Limb)i);
                if (feet && goals[i].Weight==0)
                {
                    bool support=gait.Moving<.02f || (i==0 ? gait.LeftSupport:gait.RightSupport);
                    if (contacts.Feet[i].Step(world,support,Endpoint((Limb)i),hip,transform.rotation,velocity,rig,
                        out var target,out var rotation))
                        goals[i]=new ContactGoal{Point=target,Rotation=rotation,Weight=1,Body=true};
                }
                else contacts.Feet[i]=default;
                if (goals[i].Weight>0 && goals[i].Body)
                {
                    Vector3 offset=goals[i].Point+goals[i].Rotation*Vector3.up*rig.SoleDepth-hip;
                    float reach=i==0 ? rig.LeftThigh+rig.LeftShin : rig.RightThigh+rig.RightShin;
                    float vertical=Mathf.Sqrt(Mathf.Max(0,reach*reach*.99f-offset.x*offset.x-offset.z*offset.z));
                    lower=Mathf.Min(lower,(offset.y+vertical)*goals[i].Weight);
                }
                Vector3 shoulder=LimbOrigin((Limb)(i+2));
                if (hands && goals[i+2].Weight==0)
                    contacts.Wall(i,gait.Moving>.1f ? world:null,shoulder,transform.right*(i==0?-1:1),transform.forward,
                        i==0 ? rig.LeftArm:rig.RightArm,dt);
                else contacts.WallWeight[i]=0;
            }
            lower=Mathf.Clamp(lower,-rig.PelvisTravel,0);
            contacts.Pelvis=dt<=0 || !feet ? lower : Mathf.MoveTowards(contacts.Pelvis,lower,dt*3);
            Vector3 shift=Vector3.up*contacts.Pelvis;
            Quaternion tilt=Quaternion.identity;
            if (vault)
            {
                float p=climb.Phase;
                float tuck=Mathf.SmoothStep(0,1,p/.32f)*(1-Mathf.SmoothStep(0,1,(p-.58f)/.36f));
                tilt=Quaternion.AngleAxis(56*tuck,transform.right);
                float clear=fit!=null ? Mathf.SmoothStep(0,1,(p-.47f)/.13f):0;
                shift+=Vector3.down*(rig.HipHeight*(.56f-.53f*clear)*tuck);
                for (int i=0;i<2;i++)
                {
                    float reach=Mathf.SmoothStep(0,1,p/.13f)*(1-Mathf.SmoothStep(0,1,(p-.43f-i*.04f)/.15f));
                    goals[i+2]=new ContactGoal{Point=(i==0 ? climb.Left:climb.Right)+Vector3.up*(fit!=null?.003f:.025f),
                        Rotation=transform.rotation*Quaternion.Euler(90,0,0),Weight=reach};
                    goals[i]=new ContactGoal{Point=transform.TransformPoint(new Vector3((i==0?-1:1)*rig.HipWidth*.5f,
                        rig.LegLength*(.22f+.03f*clear),rig.LegLength*(-.32f+.34f*clear))),
                        Rotation=transform.rotation*Quaternion.Euler(35-26*clear,0,0),Weight=tuck};
                }
            }
            else if (feet)
            {
                float amount=Mathf.Clamp(-localMotionAcceleration.x*.32f,-lean,lean);
                tilt=Quaternion.AngleAxis(amount,transform.forward);
            }
            Vector3 basePoint=root.position;
            if (vault && fit!=null)
            {
                // Find a torso offset reachable by both wrists before solving the individual elbows.
                // Keep the motor on its collision-checked path and release the visual offset with the hands.
                var supportShift=Vector3.zero;
                for(int pass=0;pass<3;pass++)
                    for(int i=0;i<2;i++)
                    {
                        var g=goals[i+2];
                        if (g.Weight<=0) continue;
                        var shoulder=basePoint+shift+tilt*(LimbOrigin((Limb)(i+2))-basePoint);
                        var arm=g.Point-g.Rotation*rig.PalmOffset-shoulder-supportShift;
                        float reach=(i==0?rig.LeftArm:rig.RightArm)*.994f;
                        if (arm.sqrMagnitude>reach*reach)
                            supportShift+=arm.normalized*((arm.magnitude-reach)*g.Weight);
                    }
                shift+=Vector3.ClampMagnitude(supportShift,rig.Height*.19f)*Mathf.Max(goals[2].Weight,goals[3].Weight);
            }
            if (!vault && !attacking)
                for (int i=0;i<2;i++)
                {
                    var g=goals[i+2];
                    if (!g.Body || g.Weight<=0) continue;
                    var shoulder=LimbOrigin((Limb)(i+2));
                    Vector3 diff=g.Point-shoulder-shift;
                    float reach=i==0 ? rig.LeftArm : rig.RightArm;
                    shift+=diff.normalized*(Mathf.Clamp(diff.magnitude-reach,0,rig.PelvisTravel)*g.Weight);
                }
            root.position+=shift;
            root.rotation=tilt*root.rotation;
            for (int i=0;i<4;i++)
            {
                var goal=goals[i];
                bool foot=i<2, left=i%2==0;
                bool swing=!foot && HandsAvailable && !attacking && !vault && !secondJumpPose && !playingClip;
                if (!swing && goal.Weight<=0 && (human || (shift==Vector3.zero && tilt==Quaternion.identity))) continue;
                if (!foot && attacking && (!left || (equipment && equipment.UseSupportHand))) continue;
                var leg=left ? leftLeg:rightLeg;
                var arm=left ? leftArm:rightArm;
                int first=foot ? (left?11:13) : (left?9:7);
                int end=foot ? i+4 : left?3:2;
                var tip=human ? HumanJoint(end) : foot ? leg.Foot : arm.Hand;
                if (!tip) continue;
                Vector3 pole=goal.Pole;
                if (pole.sqrMagnitude<.00001f)
                {
                    pole=foot?rig.KneePole:rig.ElbowPole;
                    if (!foot && left) pole.x*=-1;
                    pole=transform.TransformDirection(pole);
                }
                Quaternion rest=EndpointRotation((Limb)i);
                Quaternion rot=goal.Weight>0 ? Quaternion.Slerp(rest,goal.Rotation,goal.Weight) : human ? rest : tilt*rest;
                Vector3 wanted=goal.Point+rot*(foot ? Vector3.up*rig.SoleDepth : -rig.PalmOffset);
                Vector3 current=tip.position+(!human && foot ? tip.up*rig.SoleDepth : Vector3.zero);
                if (swing)
                {
                    // Counter-swing from the shoulder. Blend the wall target over the free hand.
                    float side=left ? -1 : 1;
                    float cycle=Mathf.Cos(groundCycle*2*Mathf.PI)*gait.Moving*side;
                    float length=left ? rig.LeftArm:rig.RightArm;
                    var origin=human ? HumanJoint(first).position : basePoint+shift+tilt*(arm.ShoulderPosition-basePoint);
                    var local=new Vector3(side*(.16f+.43f*gait.Tuck),-.86f+.24f*gait.Tuck+.10f*gait.Run,
                        .06f+cycle*(.34f+.19f*gait.Run)+.17f*gait.Run);
                    current=origin+transform.TransformDirection(local)*length;
                    if (fit!=null)
                        current.y=Mathf.Max(current.y,transform.position.y+length*.29f);
                    var relaxed=transform.rotation*Quaternion.Euler(0,0,-side*80);
                    if (fit!=null)
                        relaxed=transform.rotation*Quaternion.LookRotation(Vector3.left*side,local.normalized);
                    rot=goal.Weight>0 ? Quaternion.Slerp(relaxed,goal.Rotation,goal.Weight) : relaxed;
                }
                Vector3 point=Vector3.Lerp(current,wanted,goal.Weight);
                if (human)
                {
                    var hint=pole*.28f;
                    if (foot && vault && fit!=null)
                    {
                        // The tilted source pose can put the old knee behind the ankle during takeoff.
                        // Keep a forward, slightly outward knee pole through the entire tuck.
                        var ahead=transform.forward+transform.right*(left?-.30f:.30f);
                        var desired=HumanJoint(first).position+ahead*rig.LegLength;
                        hint=Vector3.Lerp(hint,desired-HumanJoint(first+1).position,goal.Weight);
                    }
                    FollowHumanLimb(first,first+1,end,point,rot*bindAxis[i],hint);
                }
                else
                {
                    Vector3 from=basePoint+shift+tilt*((foot ? leg.HipPosition : arm.ShoulderPosition)-basePoint);
                    if (!swing && goal.Weight==0) point=basePoint+shift+tilt*(current-basePoint);
                    float upper=foot ? left?rig.LeftThigh:rig.RightThigh : left?rig.LeftUpperArm:rig.RightUpperArm;
                    float lowerLength=foot ? left?rig.LeftShin:rig.RightShin : left?rig.LeftForearm:rig.RightForearm;
                    CharacterIK.SolveLimb(from,from+pole,point,upper,lowerLength,transform.forward,out var joint,out var actual);
                    if (foot) leg.Follow(from,joint,actual,rot,rig.SoleDepth);
                    else arm.Follow(from,joint,actual,rot);
                }
                if (goal.Weight>0) contacts.Error[i]=Vector3.Distance(Endpoint((Limb)i),goal.Point);
            }
        }
    }
}
