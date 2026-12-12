using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        StaffVisual wand;
        StaffRuntimeState displayedStaff;
        float staffClock,staffWeight,chargeWeight,staffPush,staffPhase;
        Vector3 staffPoint,staffDirection;
        internal Vector3 HandTarget,SupportTarget;
        internal float SupportWeight;

        void PrepareStaff(float dt,bool present)
        {
            if(!present)return;
            var state=Magic?.Staff;
            if(displayedStaff!=state)
            {
                wand?.Dispose();
                displayedStaff=state;
                wand=state==null?null:new StaffVisual(transform,state.Staff,state.Build);
                staffWeight=staffPush=chargeWeight=0;
                staffPoint=Vector3.zero;
            }
            if(wand==null)return;
            wand.Root.gameObject.SetActive(!gunEquipped);
            if(gunEquipped)return;
            var s=Magic.Stats.Spell;
            var seq=s.Sequence;
            var profile=state.Staff.Pose;
            staffClock+=dt;
            chargeWeight=Mathf.MoveTowards(chargeWeight,Magic.Infusing?1:0,dt*5);
            if(Magic.Busy)
            {
                staffWeight=Magic.Stage switch
                {
                    SpellStage.举杖=>Mathf.SmoothStep(0,1,Magic.Time/Magic.Stats.Raise),
                    SpellStage.收招=>Mathf.SmoothStep(1,0,Magic.Time/Magic.Stats.Recover),
                    _=>1
                };
                float launch=Magic.Stage==SpellStage.收招?1:Magic.Stage==SpellStage.释放?Mathf.Clamp01(Magic.Time/seq.Launch):0;
                staffPush=profile?profile.Swing.Evaluate(launch):Mathf.SmoothStep(0,1,launch);
                staffPhase=seq.Phase.Evaluate(Mathf.Repeat(Magic.Held/Mathf.Max(.01f,seq.Period),1))*Mathf.PI*2*(seq.Reverse?-1:1);
            }
            else staffWeight=Mathf.MoveTowards(staffWeight,0,dt*5);
            float fatigue=1-state.Condition;
            float lean=profile?profile.Lean*profile.Torso.Evaluate(staffWeight):staffWeight*.6f;
            float yaw=Mathf.Lerp(22+Mathf.Cos(staffPhase)*9,-26,staffPush);
            if(profile && profile.Hand==GripHand.左手)yaw=-yaw;
            body.localRotation*=Quaternion.Euler(lean*Mathf.Lerp(-12,Magic.Stats.Recipe.Lift?-20:24,staffPush)+fatigue*5+chargeWeight*8,
                yaw*lean,-Mathf.Sin(staffPhase)*6*lean);
            body.localPosition+=Vector3.forward*((staffPush-.4f)*lean*.11f);
        }

        void SolveStaffMotion(float dt,float moving,float stride)
        {
            if(wand==null || gunEquipped || Magic==null)return;
            var state=displayedStaff;var s=state.Staff;var p=s.Pose;
            var seq=Magic.Stats.Spell.Sequence;
            var grip=p?p.Grip:StaffGrip.单手正握;
            bool left=p && p.Hand==GripHand.左手;
            bool both=(int)grip>=4 && grip!=StaffGrip.驻地持杖;
            float side=left?-1:1;
            float transfer=p && p.Hand==GripHand.释放换手?staffPush*staffWeight:0;
            float x=Mathf.Cos(staffPhase),y=Mathf.Sin(staffPhase);
            var orbit=Quaternion.Euler(seq.Tilt)*new Vector3(x*seq.Radius.x,y*seq.Radius.y,0)*(p?p.Radius:1);
            float breath=Mathf.Sin(staffClock*2.4f)*.016f;
            Vector3 rest=new(.37f,.79f+breath,.21f);
            Vector3 axis=new(.28f,.68f,.68f);
            switch(p?p.Idle:StaffIdle.自然垂杖)
            {
                case StaffIdle.驻杖站立:rest=new(.46f,Mathf.Clamp(s.Grip*s.Length+.03f,.64f,1.38f),.32f);axis=Vector3.up;break;
                case StaffIdle.肩扛长杖:rest=new(.38f,1.23f,.32f);axis=new(.14f,.26f,-1);break;
                case StaffIdle.双手抱杖:rest=new(.22f,1,.45f);axis=new(-.85f,.55f,.09f);break;
            }
            if(grip==StaffGrip.单手反握)axis=new(.15f,-.81f,.57f);
            if(grip==StaffGrip.单手侧持)axis=new(.6f,.17f,.73f);
            if(grip==StaffGrip.单手高举 || grip==StaffGrip.双手高举)rest.y=1.33f;
            if(grip==StaffGrip.双手前持)axis=new(-.8f,.25f,.48f);
            if(grip==StaffGrip.双手斜持)axis=new(-.65f,.76f,.05f);
            if(grip==StaffGrip.驻地持杖){axis=Vector3.up;rest.y=Mathf.Clamp(s.Grip*s.Length,.62f,1.39f);}
            var carry=(p?p.Walk:StaffWalk.提杖) switch
            {
                StaffWalk.斜持=>new Vector3(-.73f,.54f,.18f),
                StaffWalk.拖后=>new Vector3(.18f,.38f,-.91f),
                _=>new Vector3(.1f,.78f,.55f)
            };
            axis=Vector3.Slerp(axis,carry,moving);
            rest+=new Vector3(0,.09f+stride*.035f,stride*.11f)*moving;
            float droop=state.Broken?1:Mathf.Max(1-state.Condition,Magic.Available<Magic.Stats.Cost?.6f:0);
            rest.y-=droop*.11f;
            axis=Vector3.Slerp(axis,new Vector3(.39f,-.35f,.77f),droop*.54f);
            rest=Vector3.Lerp(rest,new Vector3(.14f,1.05f,.46f),chargeWeight);
            axis=Vector3.Slerp(axis,new Vector3(-.49f,.9f,.06f),chargeWeight);
            Vector3 channel=seq.Center+orbit*.64f;
            Vector3 aim=Vector3.up+Vector3.forward*.38f+orbit*2.1f;
            switch(p?p.Loop:StaffLoop.手腕画圈)
            {
                case StaffLoop.头顶画圈: channel+=new Vector3(-.15f,.16f,-.1f);aim=new Vector3(orbit.x*3,1,orbit.z*3);break;
                case StaffLoop.侧面画圈:channel+=new Vector3(.23f,-.22f,-.1f);aim+=Vector3.right*.53f;break;
                case StaffLoop.双手旋杖:channel+=new Vector3(-.14f,-.27f,.12f);aim=new Vector3(-.66f+orbit.x*2,.5f+y*.55f,.45f+x*.25f);break;
                case StaffLoop.前方描绘:channel+=new Vector3(-.13f,-.26f,.16f);aim=Vector3.forward+orbit*2.75f;break;
            }
            if(grip==StaffGrip.双手抡转)aim+=new Vector3(.44f*x,.42f*y,0);
            if(both)
            {
                // Aim between the palms so that the far hand can travel up without folding across the face.
                channel+=new Vector3(-.16f,-.32f,.22f);
                aim+=new Vector3(-.38f,0,.31f);
            }
            var recipe=Magic.Stats.Recipe;
            var release=recipe.OverrideGesture?recipe.Gesture:recipe.Lift?(p?p.Rain:StaffRelease.向上挑起):(p?p.Bolt:StaffRelease.向前甩杖);
            (Vector3 end,Vector3 face)=release switch
            {
                StaffRelease.指向前方=>(new Vector3(.29f,1.26f,.67f),Vector3.forward),
                StaffRelease.快速点射=>(new Vector3(.38f,1.36f,.52f),new Vector3(0,.13f,1)),
                StaffRelease.双手前推=>(new Vector3(.21f,1.1f,.72f),new Vector3(-.44f,.22f,.86f)),
                StaffRelease.向上挑起=>(new Vector3(.26f,1.83f,.29f),new Vector3(-.18f,1,.15f)),
                StaffRelease.双手举天=>(new Vector3(.14f,1.62f,.32f),new Vector3(-.78f,.65f,.03f)),
                StaffRelease.向下顿杖=>(new Vector3(.36f,.68f,.42f),Vector3.up),
                StaffRelease.横向扫杖=>(new Vector3(-.14f,1.22f,.56f),new Vector3(-.78f,.17f,.62f)),
                _=>(new Vector3(.12f,1.11f,.82f),new Vector3(0,-.09f,1))
            };
            if(both && recipe.Lift)end+=new Vector3(-.12f,-.26f,.16f);
            Vector3 point=Vector3.Lerp(rest,Vector3.Lerp(channel,end,staffPush),staffWeight);
            point.x=(point.x-transfer*.36f)*side;
            point.y-=(s.Balance-s.Grip)*.12f*(1-staffWeight);
            axis=Vector3.Slerp(axis,Vector3.Slerp(aim,Quaternion.Euler(seq.ReleaseEuler)*face,staffPush),staffWeight).normalized;
            axis.x*=side;
            if(p){point+=p.Offset;axis=Quaternion.Euler(p.Tilt)*axis;}
            float slide=p?p.Slide.Evaluate(staffWeight):0;
            float offset=Mathf.Clamp(s.Length*s.Grip+slide,0,s.Length);
            var score=recipe.Spell.Score;
            var gesture=score.Gesture;
            if(Magic.Busy && gesture.Enabled && score.Staff.Contains(Magic.Clock) &&
                gesture.TrySampleProgress(Mathf.Clamp01((Magic.Clock-score.Staff.Start)/Mathf.Max(.01f,score.Staff.Length>0?score.Staff.Length:gesture.End-gesture.Start)),out var tip,out var orientation))
            {
                axis=orientation*Vector3.forward;
                point=tip-axis*(s.Length-offset);
            }
            float delta=Mathf.Clamp(s.Length*s.Support-offset,-.49f,.49f);
            // Angle the butt past the outside of the torso when pointing a long shaft forward.
            if(both && offset>.26f)
            {
                float cross=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.26f,.5f,offset));
                float forward=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.68f,axis.z));
                float clearance=cross*forward;
                point.x=Mathf.Lerp(point.x,side*.28f,clearance);
                axis.x=side*Mathf.Lerp(axis.x*side,Mathf.Min(-.57f,axis.x*side),clearance);
                axis.Normalize();
            }
            float blend=staffPoint==Vector3.zero || Magic.Stage==SpellStage.收招 && Magic.Time==0?1:
                1-Mathf.Exp(-dt*(Magic.Busy?48:16));
            staffPoint=Vector3.Lerp(staffPoint,point,blend);
            staffDirection=Vector3.Slerp(staffDirection,axis,blend).normalized;
            Vector3 pivot=transform.TransformPoint(staffPoint),dir=transform.TransformDirection(staffDirection);
            var rotation=Quaternion.FromToRotation(transform.forward,dir)*transform.rotation;
            if(groundRollWeight>.05f || downed>0 || Stance!=PlayerStance.Standing || stunned)
            {
                var hand=SocketTransform(left?VisualSocket.LeftHand:VisualSocket.RightHand);
                wand.Root.SetPositionAndRotation(hand.position-hand.forward*offset,hand.rotation);
                return;
            }
            float follow=both?(p?Mathf.Clamp01(p.Support.Evaluate(staffWeight)):1):chargeWeight;
            follow=Mathf.Max(follow,Mathf.SmoothStep(0,1,transfer*2.2f));
            float main=1-Mathf.SmoothStep(0,1,(transfer-.5f)*2);
            Vector3 Shift(bool l,Vector3 gripPosition)
            {
                Transform upper=human?HumanJoint(l?9:7):null;
                Vector3 shoulder=upper?upper.position:(l?leftArm:rightArm).ShoulderPosition;
                float length=.658f;
                if(upper && HumanJoint(l?10:8) is Transform lower && HumanJoint(l?3:2) is Transform hand)
                    length=(Vector3.Distance(upper.position,lower.position)+Vector3.Distance(hand.position,lower.position))*.97f;
                return shoulder+Vector3.ClampMagnitude(gripPosition-shoulder,length)-gripPosition;
            }
            // Project a shared rigid shaft onto both reachable spheres before solving either elbow.
            for(int i=0;i<5;i++)
            {
                if(follow>0)pivot+=Shift(!left,pivot+dir*delta)*follow;
                if(main>0)pivot+=Shift(left,pivot)*main;
            }
            wand.Root.SetPositionAndRotation(pivot-dir*offset,rotation);
            HandTarget=pivot;SupportTarget=pivot+dir*delta;SupportWeight=follow;
            void Reach(bool l,Vector3 target,float weight)
            {
                float sign=l?-1:1;
                var free=transform.TransformPoint(new Vector3(sign*.41f,.82f+.21f*staffWeight,.26f+.14f*staffWeight));
                var handRotation=Quaternion.Slerp(transform.rotation,rotation,weight);
                FollowTrajectoryArm(l,Vector3.Lerp(free,target,weight),handRotation,new Vector3(sign*.23f,-.32f,-.18f),Quaternion.identity);
            }
            Reach(left,pivot,main);Reach(!left,SupportTarget,follow);
            wand.Update(state,(p?p.Glow.Evaluate(staffWeight):staffWeight)+chargeWeight*(.6f+breath*24));
        }
    }
}
