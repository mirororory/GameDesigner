using UnityEngine;

namespace BladeLab
{
    internal enum FootPhase { Support, Push, Swing, Approach, Touch }

    internal struct CharacterGait
    {
        internal FootPhase Phase;
        internal Transform Surface;
        internal Vector3 LocalPoint;
        internal Quaternion LocalRotation;
        internal bool Wait;
        public bool Locked => Surface && Phase == FootPhase.Support;
        public Vector3 Point => Surface.TransformPoint(LocalPoint);
        public void Release()
        {
            Surface=null;
            Phase=FootPhase.Push;
        }

        public bool Step(PracticeEnvironment world, bool support, Vector3 sole, Vector3 hip, Quaternion rotation,
            Vector3 velocity, CharacterBodyProfile rig, out Vector3 point, out Quaternion angle)
        {
            point=sole; angle=rotation;
            if (!support)
            {
                Wait=false;
                Surface=null;
                Phase=Phase==FootPhase.Support ? FootPhase.Push : FootPhase.Swing;
            }
            if (Locked)
            {
                if (Surface.gameObject.activeInHierarchy && (Point+Vector3.up*rig.SoleDepth-hip).magnitude < rig.LegLength*1.04f
                    && Vector3.ProjectOnPlane(sole-Point,Vector3.up).magnitude < rig.LegLength*.63f)
                {
                    point=Point; angle=Surface.rotation*LocalRotation;
                    return true;
                }
                Wait=true;
                Release();
            }
            Vector3 forward=Vector3.ProjectOnPlane(rotation*Vector3.forward,Vector3.up).normalized;
            var sample=sole;
            if (!support) sample+=Vector3.ClampMagnitude(velocity*.055f,rig.FootLength*.7f);
            if (!CharacterSensors.Foot(world,sample,forward,rig.FootLength,out var ground,out var normal)) return false;
            if (!support)
            {
                float clearance=Mathf.Max(.012f,rig.SoleDepth*.23f);
                if (ground.point.y+clearance<=sole.y) return false;
                Phase=FootPhase.Approach;
                point.y=ground.point.y+clearance;
                return true;
            }
            Phase=FootPhase.Touch;
            point=ground.point;
            Vector3 up=Vector3.RotateTowards(Vector3.up,normal,rig.AnkleLimit*Mathf.Deg2Rad,0);
            angle=Quaternion.LookRotation(Vector3.ProjectOnPlane(forward,up),up);
            if (!Wait)
            {
                Surface=ground.collider.transform;
                LocalPoint=Surface.InverseTransformPoint(point);
                LocalRotation=Quaternion.Inverse(Surface.rotation)*angle;
                Phase=FootPhase.Support;
            }
            return true;
        }
    }

    internal struct ContactGoal
    {
        public Vector3 Point, Pole;
        public Quaternion Rotation;
        public float Weight;
        public bool Body;
        public int Priority;
    }

    internal sealed class CharacterContacts
    {
        internal readonly CharacterGait[] Feet = new CharacterGait[2];
        internal readonly ContactGoal[] Goals = new ContactGoal[12];
        internal readonly float[] Error = new float[12];
        internal readonly float[] WallWeight = new float[2];
        internal readonly Vector3[] WallPoint = new Vector3[2], WallNormal = new Vector3[2];
        internal float Pelvis;
        internal void Reset()
        {
            Feet[0]=Feet[1]=default;
            WallWeight[0]=WallWeight[1]=Pelvis=0;
            System.Array.Clear(Goals,0,Goals.Length);
            System.Array.Clear(Error,0,Error.Length);
        }

        internal void Sample(ActionVisuals visuals, float time, Transform actor, PracticeEnvironment world, LevelElement[] surfaces)
        {
            System.Array.Clear(Goals,0,Goals.Length);
            System.Array.Clear(Error,0,Error.Length);
            if (visuals?.Contacts==null) return;
            int frame=ActionVisuals.Frame(time);
            foreach (var track in visuals.Contacts)
            {
                int i=(int)track.Limb;
                float weight=track.Weight(frame);
                if (weight<=0 || i<0 || i>=Goals.Length || Goals[i].Weight>0 && track.Priority<Goals[i].Priority) continue;
                Transform anchor = track.Space==ContactSpace.Actor ? actor :
                    track.Space==ContactSpace.Support && world ? world.FindSupport(track.SupportId) : null;
                if (track.Space==ContactSpace.Support && !anchor)
                {
                    Error[i]=float.PositiveInfinity;
                    if (surfaces!=null) foreach (var el in surfaces)
                    {
                        if (el.Id!=track.SupportId || !el.IsSolid) continue;
                        Goals[i]=new ContactGoal { Point=el.Centre+el.Orientation*Vector3.Scale(el.Size,track.Point),
                            Rotation=el.Orientation*Quaternion.Euler(track.Euler), Pole=el.Orientation*track.Pole,
                            Weight=weight, Priority=track.Priority, Body=track.AllowBody };
                        Error[i]=0;
                        break;
                    }
                    continue;
                }
                Goals[i]=new ContactGoal
                {
                    Point=anchor ? anchor.TransformPoint(track.Point) : track.Point,
                    Rotation=(anchor ? anchor.rotation : Quaternion.identity)*Quaternion.Euler(track.Euler),
                    Pole=anchor ? anchor.TransformDirection(track.Pole) : track.Pole,
                    Weight=weight, Priority=track.Priority, Body=track.AllowBody
                };
            }
        }

        internal void Wall(int i, PracticeEnvironment world, Vector3 shoulder, Vector3 side, Vector3 forward, float length, float dt)
        {
            RaycastHit hit=default;
            bool found=world && world.Probe(shoulder+forward*.11f,side,length*.85f,out hit) && Vector3.Dot(hit.normal,-side)>.82f;
            if (found) { WallPoint[i]=hit.point+hit.normal*.012f; WallNormal[i]=hit.normal; }
            WallWeight[i]=Mathf.MoveTowards(WallWeight[i],found?1:0,dt*9);
            if (WallWeight[i]>0)
                Goals[i+2]=new ContactGoal{Point=WallPoint[i],Rotation=Quaternion.LookRotation(-WallNormal[i],Vector3.up),Weight=WallWeight[i]};
        }
    }
}
