using System;
using UnityEngine;

namespace BladeLab
{
    public enum CharacterPosture
    {
        Stand, Sit, SideSit, Straddle, BraceSit, CrossLeg, KneesUp, HugKnees,
        LeanBack, LeanShoulder, LeanHand, Rail, Elbows, Desk,
        Supine, LeftSide, RightSide, Prone, Recline,
        HalfKneel, Kneel, KneelSit, Crawl
    }

    public enum PostureTransition { Free, Enter, Change, Hold, Exit }
    public enum SurfaceUse { Auto, Seat, Bench, Sofa, Ledge, Wall, Rail, Table, Bed, Disabled }

    [Serializable]
    public struct InteractionSurface
    {
        public SurfaceUse Use;
        public bool ManualOnly;
        public float BackHeight, BackAngle, ArmHeight, FootRest;
        public Vector3 Offset;
        public bool Furniture => Use==SurfaceUse.Seat || Use==SurfaceUse.Bench || Use==SurfaceUse.Sofa;
    }

    [Serializable]
    public sealed class PostureSettings
    {
        [Min(.1f)] public float SitDelay=.65f, LeanDelay=1f, ExitCooldown=1.25f;
        [Range(.2f,.8f)] public float WheelDelay=.35f;
        [Range(.2f,1.5f)] public float Approach=.86f;
        [Range(.1f,3)] public float StopSpeed=.18f;
        [Range(10,80)] public float Angle=40;
        public bool AutoRest=true, AutoClearance=true, SmallMotions=true;
    }

    public enum BodyContact { Pelvis, LeftKnee, RightKnee, LeftElbow, RightElbow, Back, Chest, Head }

    internal static class Postures
    {
        internal static readonly string[] Names={"起身","正坐","侧坐","跨坐","侧撑坐","盘腿坐","屈膝坐","抱膝坐",
            "背靠","肩靠","手撑墙","撑栏杆","搭桌沿","伏案","仰躺","左侧躺","右侧躺","俯卧","半躺","单膝跪","双膝跪","跪坐","四肢爬行"};
        internal static readonly string[] Keys=Array.ConvertAll((CharacterPosture[])Enum.GetValues(typeof(CharacterPosture)),p=>"Life."+p);
        internal static bool Seat(this CharacterPosture p)=>p>=CharacterPosture.Sit && p<=CharacterPosture.BraceSit;
        internal static bool Lean(this CharacterPosture p)=>p>=CharacterPosture.LeanBack && p<=CharacterPosture.Desk;
        internal static bool Lie(this CharacterPosture p)=>p>=CharacterPosture.Supine && p<=CharacterPosture.Recline;
        internal static bool Mobile(this CharacterPosture p)=>p==CharacterPosture.Kneel || p==CharacterPosture.Crawl || p==CharacterPosture.Prone;
        internal static float Height(this CharacterPosture p,CharacterBodyProfile r)
        {
            if (p==CharacterPosture.Stand) return r.Height;
            float h=p.Lean() ? r.Height : p==CharacterPosture.Crawl ? .51f*r.Height :
                p==CharacterPosture.Recline ? .6f*r.Height : p.Lie() ? .38f*r.Height :
                p==CharacterPosture.Kneel || p==CharacterPosture.HalfKneel ? r.Height-.42f*r.LegLength :
                r.Height-r.HipHeight+.19f*r.LegLength;
            return Mathf.Max(h,r.HeadDiameter+.08f);
        }
        internal static float Duration(CharacterPosture p,bool climb) =>
            climb ? .95f : p.Lie() ? .84f : p.Lean() ? .36f : p.Mobile() ? .48f : .62f;
    }

    internal struct PostureTarget
    {
        internal Transform Support;
        internal string Id;
        internal InteractionSurface Surface;
        internal Vector3 Local, Normal;
        internal Quaternion LocalYaw;
        internal float Height, Depth, Width;
        internal bool Climb;
        internal Vector3 Position => Support ? Support.TransformPoint(Local) : Local;
        internal Quaternion Facing => Support ? Support.rotation*LocalYaw : LocalYaw;
        internal void Set(Transform support, Vector3 point, Quaternion yaw)
        {
            Support=support;
            Local=support ? support.InverseTransformPoint(point) : point;
            LocalYaw=support ? Quaternion.Inverse(support.rotation)*yaw : yaw;
        }
    }

    internal sealed class PostureState
    {
        internal CharacterPosture Pose, Previous;
        internal PostureTransition Phase;
        internal PostureTarget Target;
        internal Vector3 Start, ExitLocal;
        internal Quaternion StartYaw;
        internal Transform ExitSupport;
        internal float Time, Duration, Cycle, Speed, Cooldown, Dwell, ApproachTime, ClearanceTime, FreeTime, ExitWeight=1;
        internal bool AutomaticLow, SmallMotions=true, OnSurface;
        internal string Candidate;
        internal Vector3 Exit => ExitSupport ? ExitSupport.TransformPoint(ExitLocal) : ExitLocal;
        internal float Progress => Duration>0 ? Mathf.Clamp01(Time/Duration) : 1;
        internal bool Active => Phase!=PostureTransition.Free;
        internal bool Holding => Phase==PostureTransition.Hold;
        internal float Weight => Phase==PostureTransition.Exit ? ExitWeight*(1-Mathf.SmoothStep(0,1,Progress)) :
            Phase==PostureTransition.Enter ? Mathf.SmoothStep(0,1,Progress) : Active?1:0;
        // Lift before crossing a seat edge. On the way out, clear the edge before lowering.
        internal Vector3 TransferPosition()
        {
            bool exit=Phase==PostureTransition.Exit;
            Vector3 dest=exit ? Exit:Target.Position;
            float y=Mathf.Max(Start.y,dest.y),t=Progress;
            var point=Vector3.Lerp(Start,dest,Mathf.SmoothStep(0,1,exit ? t/.58f:(t-.4f)/.6f));
            point.y=exit ? Mathf.Lerp(y,dest.y,Mathf.SmoothStep(0,1,(t-.58f)/.42f)):
                Mathf.Lerp(Start.y,y,Mathf.SmoothStep(0,1,t/.4f));
            return point;
        }

        internal Quaternion TransferRotation()
        {
            float turn=Target.Climb ? (Progress-.40f)/.52f:Progress;
            return Quaternion.Slerp(StartYaw,Target.Facing,Mathf.SmoothStep(0,1,turn));
        }

        internal void Clear(float cooldown=0)
        {
            ExitWeight=1;
            Phase=PostureTransition.Free;
            Pose=Previous=CharacterPosture.Stand;
            Target=default; ExitSupport=null; OnSurface=AutomaticLow=false;
            Candidate=null;
            Time=Cycle=Speed=Dwell=ApproachTime=ClearanceTime=FreeTime=0;
            Cooldown=cooldown;
        }
    }
}
