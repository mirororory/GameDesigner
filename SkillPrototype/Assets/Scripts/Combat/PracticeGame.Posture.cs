using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        internal readonly PostureState Rest=new PostureState();
        public CharacterPosture Posture => Rest.Pose;
        public PostureTransition PosturePhase => Rest.Phase;
        public string PostureHint { get; private set; }
        readonly PostureSettings fallbackRest=new PostureSettings();
        PostureSettings RestSettings => Presentation ? Presentation.Rest ?? fallbackRest : fallbackRest;
        readonly CombatBody[] restBodies=new CombatBody[Postures.Names.Length];
        CombatBody RestBody()
        {
            int i=(int)Posture;
            var rig=fighterArt.BodyProfile;
            float h=Posture.Height(rig), r=Mathf.Max(.14f,rig.HeadDiameter*.5f);
            ref var body=ref restBodies[i];
            if (body.Enabled && Mathf.Approximately(body.Height,h) && Mathf.Approximately(body.Radius,r)) return body;
            body=CombatBody.Create(r,h);
            if (Posture.Lie() && Posture!=CharacterPosture.Recline || Posture==CharacterPosture.Crawl)
            {
                float sign=Posture==CharacterPosture.Prone || Posture==CharacterPosture.Crawl ? 1:-1;
                var shape=body.Hurtboxes[0];
                shape.Euler=new Vector3(90,0,0);
                shape.Height=rig.Height;
                shape.Center=new Vector3(0,h*.5f,sign*(rig.Height*.5f-rig.HipHeight));
                body.Hurtboxes[0]=shape;
            }
            return body;
        }
        bool CanRest => environment && !IsAirborne && !Vaulting && !IsRolling && !IsStunned && !IsCasting &&
            !IsCharging && !JumpHoldActive && DashFlash01<=0 && !IsPosePreview && PlayerHealth>0 &&
            SelectedGun==GunKind.None && !MagicActive && ActionState==FighterAction.Free && !workbenchAutomatic;

        bool FindRest(CharacterPosture pose,out PostureTarget target)
        {
            target=default;
            if (!CanRest) return false;
            var rig=fighterArt.BodyProfile;
            if (Rest.OnSurface && Rest.Active)
            {
                var old=Rest.Target;
                if (old.Support && pose==CharacterPosture.Straddle && pose==Posture)
                {
                    target=old;
                    target.LocalYaw*=Quaternion.AngleAxis(180,Vector3.up);
                    target.Climb=false;
                    return environment.BodySpace(target.Position,target.Facing,pose,rig);
                }
                if (old.Support && (Posture.Seat() && pose.Seat() || Posture.Lean() && pose.Lean()))
                    return environment.RestSurface(Rest.Exit,-old.Normal,rig,RestSettings,pose,false,out target,out _) && target.Id==old.Id;
                if (old.Support && Posture.Lie() && pose.Lie())
                {
                    target=old;
                    return environment.BodySpace(old.Position,old.Facing,pose,rig);
                }
                return false;
            }
            if (pose.Seat() || pose.Lean() || pose.Lie())
            {
                if (environment.RestSurface(fighter.position,fighter.forward,rig,RestSettings,pose,false,out target,out _)) return true;
                if (!pose.Lie()) return false;
            }
            return environment.RestFloor(fighter.position,fighter.rotation,pose,rig,out target);
        }
        public bool TryPosture(CharacterPosture pose)
        {
            if (pose==CharacterPosture.Stand) return ExitRest();
            if (Rest.Active && !Rest.Holding || !FindRest(pose,out var target))
            {
                PostureHint="没有足够的支撑或净空";
                return false;
            }
            return EnterRest(pose,target);
        }

        bool EnterRest(CharacterPosture pose,PostureTarget target,bool low=false)
        {
            if (Rest.Active && Rest.Pose==pose && pose!=CharacterPosture.Straddle) return true;
            bool elevated=pose.Seat() || pose.Lean() || pose.Lie() && target.Height>.05f;
            if (elevated && !ClearTransfer(fighter.position,target.Position,pose)) return false;
            if (!Rest.Active)
            {
                Rest.ExitSupport=carrier;
                Rest.ExitLocal=carrier ? carrier.InverseTransformPoint(fighter.position):fighter.position;
            }
            Rest.Previous=Rest.Pose;
            Rest.Phase=Rest.Active ? PostureTransition.Change:PostureTransition.Enter;
            Rest.Start=fighter.position;
            Rest.StartYaw=fighter.rotation;
            Rest.Time=Rest.Cycle=Rest.Speed=0;
            Rest.Target=target; Rest.Pose=pose;
            Rest.Duration=Postures.Duration(pose,target.Climb);
            Rest.AutomaticLow=low;
            Rest.OnSurface=elevated;
            Rest.SmallMotions=RestSettings.SmallMotions;
            PostureHint=null;
            Stance=PlayerStance.Standing;
            StopPlanarMotor();
            ClearBufferedInput();
            fighterArt.ResetContacts();
            if (elevated) { carrier=null; inheritedMotion=carrierVelocity=Vector3.zero; SupportSurface=null; }
            return true;
        }

        bool ClearTransfer(Vector3 start,Vector3 end,CharacterPosture pose)
        {
            var rig=fighterArt.BodyProfile;
            float r=rig.HeadDiameter*.5f,h=pose.Height(rig);
            var high=start; high.y=Mathf.Max(start.y,end.y)+.035f;
            var far=end; far.y=high.y;
            bool Clear(Vector3 a,Vector3 b) =>
                (environment.MoveCapsule(a,b-a,r,h,false,false,false,out _)-b).sqrMagnitude<.0005f;
            return Clear(start,high) && Clear(high,far) && Clear(far,end);
        }
        bool ExitRest()
        {
            if (!Rest.Active || Rest.Phase==PostureTransition.Exit || !environment) return false;
            var goal=Rest.OnSurface ? Rest.Exit:fighter.position;
            PlayerStandingSize(out float r,out float h);
            bool Safe(Vector3 p) => environment.CanOccupy(p,r,h) && environment.GroundForCapsule(p,r,out var g,PlayerLimits) &&
                Mathf.Abs(g.point.y-p.y)<.13f && ClearTransfer(fighter.position,p,Posture);
            if (!Safe(goal))
            {
                if (!Rest.OnSurface) {PostureHint="头顶空间不足"; return false;}
                var side=Vector3.Cross(Vector3.up,Rest.Target.Normal)*(r*2);
                if (Safe(goal+side)) goal+=side;
                else if (Safe(goal-side)) goal-=side;
                else {PostureHint="起身位置被挡住"; return false;}
            }
            Rest.ExitLocal=Rest.ExitSupport ? Rest.ExitSupport.InverseTransformPoint(goal):goal;
            Rest.Start=fighter.position; Rest.StartYaw=fighter.rotation;
            Rest.ExitWeight=Rest.Weight;
            Rest.Phase=PostureTransition.Exit;
            Rest.Time=Rest.Speed=0;
            Rest.Duration=Postures.Duration(Posture,false)*Mathf.Max(.25f,Rest.ExitWeight);
            PostureHint=null;
            return true;
        }
        void PlayerStandingSize(out float r,out float h)
        {
            var body=BodyFor(PlayerStance.Standing);
            r=body.Enabled ? body.Radius:environment.PlayerRadius;
            h=body.Enabled ? body.Height:environment.PlayerHeight;
        }
        void StopRest()
        {
            Rest.Clear(RestSettings.ExitCooldown);
            PostureHint=null;
            fighterArt.ResetContacts();
            carrier=null;
            StopPlanarMotor();
        }

        void DetectRest(float dt,Vector3 move,bool sprint)
        {
            Rest.Cooldown=Mathf.Max(0,Rest.Cooldown-dt);
            if (!Exploring || !CanRest || Stance!=PlayerStance.Standing || sprint || Rest.Cooldown>0 || RestWheelOpen)
            {
                Rest.Candidate=null; Rest.Dwell=Rest.ApproachTime=0; PostureHint=null; return;
            }
            var settings=RestSettings;
            bool pushing=move.sqrMagnitude>.09f;
            var rig=fighterArt.BodyProfile;
            if (pushing && settings.AutoClearance)
            {
                var look=Quaternion.LookRotation(move);
                Vector3 p=fighter.position+move.normalized*.42f;
                PlayerStandingSize(out var radius,out var height);
                if (!environment.CanOccupy(p,radius,height) && environment.Probe(p+Vector3.up*.09f,Vector3.up,height,out var head)
                    && head.normal.y<-.8f && environment.Probe(p+Vector3.up*.1f,Vector3.down,.25f,out var floor) && floor.normal.y>.95f)
                {
                    Rest.ClearanceTime+=dt;
                    if (Rest.ClearanceTime>.18f)
                    {
                        if (environment.CanOccupy(p,CrouchBody.Radius,CrouchBody.Height))
                        {
                            Stance=PlayerStance.Crouching; Rest.AutomaticLow=true;
                        }
                        else
                        {
                            var low=environment.BodySpace(fighter.position,look,CharacterPosture.Crawl,rig) ?
                                CharacterPosture.Crawl:CharacterPosture.Prone;
                            if (environment.RestFloor(fighter.position,look,low,rig,out var goal))
                                EnterRest(low,goal,true);
                        }
                    }
                    return;
                }
            }
            Rest.ClearanceTime=0;
            if (!settings.AutoRest) return;
            if (pushing)
            {
                Rest.Dwell=0; PostureHint=null;
                Rest.ApproachTime=WorldVelocity.magnitude<=MotionSettings.WalkSpeed+.1f ? 1.7f:0;
                return;
            }
            Rest.ApproachTime=Mathf.Max(0,Rest.ApproachTime-dt);
            if (Rest.ApproachTime<=0 || WorldVelocity.magnitude>settings.StopSpeed)
            { Rest.Dwell=0; PostureHint=null; return; }
            if (!environment.RestSurface(fighter.position,fighter.forward,rig,settings,CharacterPosture.Stand,true,out var target,out var pose))
            { Rest.Candidate=null; Rest.Dwell=0; PostureHint=null; return; }
            if (target.Id!=Rest.Candidate) { Rest.Candidate=target.Id; Rest.Dwell=0; }
            Rest.Dwell+=dt;
            PostureHint="停留 · "+Postures.Names[(int)pose];
            if (Rest.Dwell>=(pose.Lean()?settings.LeanDelay:settings.SitDelay))
            {
                Rest.ApproachTime=0;
                EnterRest(pose,target);
            }
        }

        bool RestoreClearance(float dt,Vector3 move)
        {
            PlayerStandingSize(out float radius,out float height);
            var forward=move.sqrMagnitude>.01f ? move.normalized:fighter.forward;
            if (environment.CanOccupy(fighter.position,radius,height) &&
                environment.CanOccupy(fighter.position+forward*.4f,radius,height))
                Rest.FreeTime+=dt;
            else Rest.FreeTime=0;
            if (Rest.FreeTime<.17f) return false;
            Rest.FreeTime=0; Rest.AutomaticLow=false;
            if (Rest.Active) return ExitRest();
            Stance=PlayerStance.Standing;
            return true;
        }

        bool AdvancePosture(float dt,Vector3 move,bool sprint)
        {
            if (RestWheelOpen && !CanRest) CloseRestWheel();
            if (!Rest.Active)
            {
                if (Rest.AutomaticLow && environment) RestoreClearance(dt,move);
                else DetectRest(dt,move,sprint);
                if (!Rest.Active) return false;
            }
            if (!CanRest || !Rest.Target.Support || !Rest.Target.Support.gameObject.activeInHierarchy ||
                !Rest.Target.Support.TryGetComponent<Collider>(out var collider) || !collider.enabled)
            {
                StopRest(); CloseRestWheel(); return false;
            }
            if (Rest.AutomaticLow && Rest.Holding) RestoreClearance(dt,move);
            bool moving=move.sqrMagnitude>.03f;
            if (!Posture.Mobile() && moving && Rest.Phase!=PostureTransition.Exit) ExitRest();
            Rest.Time+=dt;
            if (!Rest.Holding)
            {
                float t=Rest.Progress;
                bool exit=Rest.Phase==PostureTransition.Exit;
                if (Rest.OnSurface)
                {
                    var point=Rest.TransferPosition();
                    if (!environment.BodySpace(point,Rest.Target.Facing,Posture,fighterArt.BodyProfile))
                    {
                        StopRest(); return true;
                    }
                    fighter.position=point;
                }
                if (!exit) fighter.rotation=Rest.TransferRotation();
                if (t>=1)
                {
                    if (exit) {StopRest();return true;}
                    Rest.Phase=PostureTransition.Hold;
                }
                return true;
            }
            if (Rest.OnSurface)
            {
                var p=Rest.Target.Position;
                if (!environment.BodySpace(p,Rest.Target.Facing,Posture,fighterArt.BodyProfile))
                { StopRest(); return true; }
                fighter.SetPositionAndRotation(p,Rest.Target.Facing);
                environmentBase=p.y;
                return true;
            }
            if (Posture.Mobile())
            {
                var yaw=moving ? Quaternion.RotateTowards(fighter.rotation,Quaternion.LookRotation(move),dt*170) : fighter.rotation;
                float speed=Posture==CharacterPosture.Prone ? .28f : Posture==CharacterPosture.Crawl ? .38f : .32f;
                var delta=Vector3.ClampMagnitude(move,1)*MotionSettings.WalkSpeed*speed*dt;
                var start=fighter.position;
                if (environment.BodySpace(start+delta,yaw,Posture,fighterArt.BodyProfile))
                {
                    fighter.rotation=yaw;
                    var b=RestBody();
                    fighter.position=environment.MoveCapsule(start,delta,b.Radius,b.Height,true,true,true,out _,PlayerLimits);
                }
                float distance=Vector3.Distance(start,fighter.position);
                Rest.Cycle+=distance/Mathf.Max(.1f,fighterArt.BodyProfile.LegLength*1.15f);
                Rest.Speed=Mathf.MoveTowards(Rest.Speed,distance>.00001f?1:0,dt*10);
            }
            return true;
        }
    }
}
