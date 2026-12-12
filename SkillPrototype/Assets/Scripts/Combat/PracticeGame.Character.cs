using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        readonly CharacterTraversal traversal = new CharacterTraversal();
        readonly CharacterCamera view = new CharacterCamera();
        bool requestedExploration;
        public bool Exploring { get; private set; }
        public bool Vaulting => traversal.Active;
        public string TraversalStatus => traversal.Status;
        CharacterPlatform[] platforms = Array.Empty<CharacterPlatform>();
        double platformClock;
        Vector3 supportNormal, localSupport, carrierVelocity, inheritedMotion;
        Transform carrier;
        Quaternion carrierRotation;
        ArenaArtParts courseArt;

        public void SetExploration(bool enabled)
        {
            requestedExploration=enabled;
            if (IsAirborne || traversal.Active || IsRolling || Exploring==enabled) return;
            Exploring=enabled;
            if (enabled && fighter) view.Angles=new Vector2(fighter.eulerAngles.y,18);
            if (fighterArt)
            {
                fighterArt.ResetContacts();
                ConfigureContacts();
            }
        }
        internal bool UpdateExplorationView(Camera camera, float dt) =>
            view.Update(camera, Exploring && !IsPosePreview, fighter, environment, Tuning, dt, Rest.Active ? Mathf.Lerp(1.05f,Posture.Height(fighterArt.BodyProfile)*.62f,Rest.Weight):1.05f);

        void ResetCharacterMotion()
        {
            traversal.Reset();
            Rest.Clear(); CloseRestWheel(); PostureHint=null;
            graceLeft=0;
            walkedOff=canCutJump=releasedBuffer=false;
            carrier=null; carrierVelocity=inheritedMotion=supportNormal=Vector3.zero;
            platformClock=0;
            SamplePlatforms();
            fighterArt?.ResetContacts();
            view.Angles=new Vector2(levelSpawnYaw,18);
        }
        void SamplePlatforms()
        {
            if (platforms.Length==0) return;
            foreach (var p in platforms) if (p && p.isActiveAndEnabled) p.Sample(platformClock);
            Physics.SyncTransforms();
        }
        void SetSupport(RaycastHit surface)
        {
            supportNormal=surface.normal;
            inheritedMotion=Vector3.zero;
            var next=surface.collider.transform;
            if (carrier!=next) carrierVelocity=Vector3.zero;
            carrier=next;
            carrierRotation=carrier.rotation;
            localSupport=carrier.InverseTransformPoint(fighter.position);
        }
        void DetachPlatform()
        {
            inheritedMotion=carrierVelocity;
            carrier=null; carrierVelocity=supportNormal=Vector3.zero;
        }
        void LaunchFromPlatform(ref float height)
        {
            if (carrier) DetachPlatform();
            float vertical=Mathf.Sqrt(2*flight.RiseGravity*height)+inheritedMotion.y;
            height=Mathf.Max(.01f,vertical*vertical/(2*flight.RiseGravity));
            inheritedMotion.y=0;
        }

        void BeginCharacterSlice(float dt, Vector3 move)
        {
            SetExploration(requestedExploration);
            graceLeft=Mathf.Max(0,graceLeft-dt);
            if (traversal.Active && (IsStunned || IsCasting || IsRolling || !environment)) traversal.Reset();
            if (Exploring && !Rest.Active && !traversal.Active && !IsStunned && !IsCasting && !IsRolling &&
                SelectedGun==GunKind.None && !MagicActive && move.sqrMagnitude>.001f)
                fighter.rotation=Quaternion.RotateTowards(fighter.rotation,Quaternion.LookRotation(move),Tuning.TurnRate*dt);
            if (!environment) return;
            platformClock+=dt;
            SamplePlatforms();
            if (traversal.Active || Rest.OnSurface) return;
            // A steep plane cannot be our carrier. Keep sliding while the capsule is falling along it.
            if ((!IsAirborne || environmentFall) && environment.Probe(fighter.position+Vector3.up*.4f,Vector3.down,.62f,out var ground)
                && !PlayerLimits.Walkable(ground.normal) && ground.normal.y>.05f)
            {
                PlayerCapsule(out float radius,out float height);
                if (ground.point.y>fighter.position.y)
                {
                    fighter.position=environment.ResolveOverlap(fighter.position,radius,height,out _);
                    if (environmentFall) environmentY=fighter.position.y;
                }
                Move(Vector3.ProjectOnPlane(ground.normal,Vector3.up)*dt*3);
            }
            if (IsAirborne)
            {
                if (inheritedMotion.sqrMagnitude>0) Move(Ground(inheritedMotion)*dt);
                return;
            }
            if (carrier && carrier.gameObject.activeInHierarchy)
            {
                Vector3 delta=carrier.TransformPoint(localSupport)-fighter.position;
                if (delta.sqrMagnitude>1e-12f)
                {
                    var old=fighter.position;
                    fighter.position=MoveOnEnvironment(old,delta,false,"平台");
                    carrierVelocity=(fighter.position-old)/dt;
                }
                else carrierVelocity=Vector3.zero;
                float yaw=Mathf.DeltaAngle(carrierRotation.eulerAngles.y,carrier.eulerAngles.y);
                fighter.rotation=Quaternion.AngleAxis(yaw,Vector3.up)*fighter.rotation;
            }
        }

        bool TryVault(Vector3 move)
        {
            if (!Exploring || !environment || IsCharging || MagicActive || SelectedGun!=GunKind.None ||
                DashFlash01>0 || ActionState!=FighterAction.Free || !fighterArt.HandsAvailable) return false;
            PlayerCapsule(out float r,out float h);
            var rig=fighterArt.BodyProfile;
            if (!traversal.Plan(environment,fighter.position,Ground(move),r,Mathf.Max(h,rig.Height),rig,Tuning.VaultRatio,PlayerLimits)) return false;
            fighter.rotation=Quaternion.LookRotation(traversal.Forward);
            StopPlanarMotor();
            DetachPlatform(); inheritedMotion=Vector3.zero;
            ClearBufferedInput();
            return true;
        }
        void AdvanceVault(float dt)
        {
            PlayerCapsule(out float r,out float h);
            if (traversal.Advance(dt,environment,fighter,r,Mathf.Max(h,fighterArt.BodyProfile.Height)) && !traversal.Active)
                landingRemaining=LandingDuration;
        }
        void ConfigureContacts()
        {
            bool free=ActionState==FighterAction.Free && SelectedGun==GunKind.None && !MagicActive &&
                Stance==PlayerStance.Standing && DashFlash01<=0 && !IsStunned && PlayerHealth>0;
            fighterArt.Life=Rest;
            fighterArt.SetContacts(traversal,Exploring,free,Exploring ? Tuning.Lean : Tuning.CombatLean,Presentation);
        }
    }
}
