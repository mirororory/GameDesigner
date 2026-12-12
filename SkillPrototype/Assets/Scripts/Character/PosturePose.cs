using UnityEngine;

namespace BladeLab
{
    // In character space, the origin is on the supporting plane below the pelvis.
    internal struct PosturePose
    {
        internal Vector3 Hip, Head;
        internal Quaternion Rotation;
        internal struct Chain
        {
            public Vector3 Tip, Pole, Joint;
            public Quaternion Rotation;
            public float Pin;
            public static Chain Blend(Chain a,Chain b,float t) => new Chain {
                Tip=Vector3.Lerp(a.Tip,b.Tip,t), Pole=Vector3.Lerp(a.Pole,b.Pole,t),
                Joint=Vector3.Lerp(a.Joint,b.Joint,t), Rotation=Quaternion.Slerp(a.Rotation,b.Rotation,t),
                Pin=Mathf.Lerp(a.Pin,b.Pin,t) };
        }
        internal Chain Left, Right, LeftHand, RightHand;
        internal Chain Get(int i)=>i==0?Left:i==1?Right:i==2?LeftHand:RightHand;
        internal static PosturePose Blend(PosturePose a,PosturePose b,float t)
        {
            a.Hip=Vector3.Lerp(a.Hip,b.Hip,t);
            a.Head=Vector3.Lerp(a.Head,b.Head,t);
            a.Rotation=Quaternion.Slerp(a.Rotation,b.Rotation,t);
            a.Left=Chain.Blend(a.Left,b.Left,t); a.Right=Chain.Blend(a.Right,b.Right,t);
            a.LeftHand=Chain.Blend(a.LeftHand,b.LeftHand,t); a.RightHand=Chain.Blend(a.RightHand,b.RightHand,t);
            return a;
        }

        internal static PosturePose Sample(CharacterPosture p,PostureState state,CharacterBodyProfile r)
        {
            float leg=r.LegLength, hip=r.HipWidth*.5f, shoulder=r.ShoulderWidth*.5f;
            var seat=state.Target.Surface;
            float t=state.Time, phase=state.Cycle, moving=state.Speed;
            float breathe=state.SmallMotions ? Mathf.Sin(t*2.35f):0;
            float shift=state.SmallMotions ? Mathf.Sin(t*.83f):0;
            float turn=Mathf.Sin(phase*2*Mathf.PI)*moving;
            float y=.23f*leg, z=0, pitch=4, roll=0, twist=0, headYaw=0;
            switch(p)
            {
                case CharacterPosture.Sit: pitch=seat.BackHeight>0 ? -Mathf.Clamp(seat.BackAngle,0,18):4;break;
                case CharacterPosture.SideSit: twist=-19;roll=-6;break;
                case CharacterPosture.BraceSit: pitch=-16;roll=shift*5;break;
                case CharacterPosture.Straddle: pitch=12;break;
                case CharacterPosture.CrossLeg: pitch=6;break;
                case CharacterPosture.KneesUp: pitch=-12;break;
                case CharacterPosture.HugKnees: pitch=12;break;
                case CharacterPosture.LeanBack: y=r.HipHeight*.91f;pitch=-9;z=.1f;break;
                case CharacterPosture.LeanShoulder: y=r.HipHeight*.94f;roll=-8;break;
                case CharacterPosture.LeanHand: y=r.HipHeight*.98f;pitch=8;break;
                case CharacterPosture.Rail:
                case CharacterPosture.Elbows:
                case CharacterPosture.Desk:
                    y=Mathf.Min(r.HipHeight,state.Target.Height*.66f);
                    pitch=p==CharacterPosture.Desk?58:22; z=-.09f;break;
                case CharacterPosture.Supine: pitch=-90;y=r.HeadDiameter*.54f;break;
                case CharacterPosture.LeftSide:
                case CharacterPosture.RightSide: pitch=-90;twist=p==CharacterPosture.LeftSide?90:-90;y=r.HeadDiameter*.6f;break;
                case CharacterPosture.Recline: pitch=-47;y=leg*.28f;break;
                case CharacterPosture.Prone: pitch=88;y=r.HeadDiameter*.5f;headYaw=54-42*moving;break;
                case CharacterPosture.Crawl: pitch=66;y=leg*.62f;break;
                case CharacterPosture.HalfKneel:
                case CharacterPosture.Kneel: y=leg*.625f;pitch=7;break;
                case CharacterPosture.KneelSit: y=leg*.395f;z=-leg*.17f;pitch=8;break;
            }
            var result=new PosturePose
            {
                Hip=new Vector3(hip*(shift*.07f+.16f*turn),y,z),
                Rotation=Quaternion.Euler(pitch+breathe*.7f,0,roll)*Quaternion.Euler(0,twist+turn*6,0),
                Head=new Vector3(-pitch*(p.Lie()?.18f:.52f),headYaw+shift*4,-roll*.72f)
            };
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                float a=Mathf.Repeat(phase+i*.5f,1);
                // During stance the contact moves back by exactly the distance the body travelled.
                float stride=(a<.5f ? .25f-a:a-.75f)*leg*1.15f*moving;
                float lift=a>.5f ? Mathf.Sin((a-.5f)*Mathf.PI*2)*moving*.085f:0;
                var foot=new Chain {Tip=new Vector3(side*hip,r.SoleDepth,leg*.53f),Pole=Vector3.forward,Rotation=Quaternion.identity};
                var hand=new Chain {Tip=new Vector3(shoulder*side*.82f,y+.16f,leg*.38f),
                    Pole=new Vector3(side,-1,-.3f),Rotation=Quaternion.Euler(90,0,0)};
                if (p.Seat())
                {
                    float down=state.Target.Height-seat.FootRest;
                    bool suspended=down>Mathf.Sqrt(leg*leg*.76f)-y+r.SoleDepth+.045f || state.Target.Height<.05f;
                    float swing=suspended && state.SmallMotions ? Mathf.Sin(t*2.9f+3.14f*i)*leg*.09f:0;
                    float heel=suspended ? y-r.LeftShin*.95f : -down+r.SoleDepth;
                    foot.Tip=new Vector3(side*hip,heel,leg*.48f+swing);
                    if (p==CharacterPosture.SideSit) foot.Tip.x-=leg*.36f;
                    if (p==CharacterPosture.Straddle)
                    {
                        foot.Tip=new Vector3(side*(state.Target.Depth*.5f+.13f),heel,.04f+swing);
                        foot.Pole=new Vector3(side,.2f,.45f);
                        hand.Tip=new Vector3(side*.09f,.085f,.28f);
                    }
                    else if (p==CharacterPosture.BraceSit || p==CharacterPosture.SideSit && i==1)
                        hand.Tip=new Vector3(side*shoulder,.085f,-.15f);
                    else if (seat.ArmHeight>.01f)
                        hand.Tip=new Vector3(side*shoulder,seat.ArmHeight+.07f,.10f);
                    foot.Rotation=Quaternion.Euler(suspended?14:0,side*9,0);
                }
                else if (p.Lean())
                {
                    foot.Tip.z=.08f+i*.13f;
                    if (p==CharacterPosture.LeanBack || p==CharacterPosture.LeanShoulder)
                        hand.Tip=new Vector3(side*(shoulder+.055f),y-.075f,.08f);
                    else if (p==CharacterPosture.LeanHand)
                        hand.Tip=new Vector3(side*shoulder,i==1?y+.46f:y-.07f,i==1?r.LeftArm*.81f-.055f:.08f);
                    else
                    {
                        hand.Tip=new Vector3(side*shoulder*.78f,state.Target.Height+.079f,.43f);
                        if (p!=CharacterPosture.Rail)
                        {
                            hand.Joint=new Vector3(side*shoulder,state.Target.Height+.075f,.28f);
                            hand.Pin=1;
                            hand.Tip.z=.60f;
                            if (p==CharacterPosture.Desk) hand.Tip.x=-side*.035f;
                        }
                    }
                }
                else if (p==CharacterPosture.Prone || p==CharacterPosture.Crawl)
                {
                    bool low=p==CharacterPosture.Prone;
                    foot.Pin=1;
                    foot.Joint=new Vector3(side*(hip+.045f),.089f+lift,(low?-.19f:-.045f)+stride);
                    foot.Tip=new Vector3(side*hip,.1f+lift,foot.Joint.z-.30f);
                    foot.Rotation=Quaternion.Euler(78,0,0);
                    hand.Pole=new Vector3(side,-.1f,-.58f);
                    hand.Tip=new Vector3(side*shoulder,.082f+(a<.5f?Mathf.Sin(a*Mathf.PI*2)*moving*.10f:0),
                        (low?.83f:.60f)-stride);
                    if (low)
                    {
                        hand.Pin=1;
                        hand.Joint=new Vector3(side*(shoulder+.11f),hand.Tip.y,.51f-stride);
                    }
                }
                else if (p.Lie())
                {
                    bool lateral=p==CharacterPosture.LeftSide || p==CharacterPosture.RightSide;
                    float sideSign=p==CharacterPosture.LeftSide ? -1:1;
                    float stacked=side*sideSign;
                    foot.Tip=new Vector3(lateral?.14f:side*hip,.135f+(lateral && stacked<0?.23f:0),leg*.87f);
                    foot.Pole=lateral ? Vector3.right*sideSign:Vector3.up;
                    foot.Rotation=Quaternion.Euler(-75,0,0);
                    hand.Tip=new Vector3(side*(shoulder+.13f),.10f,.05f);
                    if (p==CharacterPosture.Recline) hand.Tip.z=-.39f;
                    else if (lateral) hand.Tip=stacked>0 ? new Vector3(.14f,.11f,-.78f):new Vector3(.36f,.24f,-.19f);
                }
                else if (p==CharacterPosture.HalfKneel || p==CharacterPosture.Kneel || p==CharacterPosture.KneelSit)
                {
                    if (p!=CharacterPosture.HalfKneel || i==1)
                    {
                        foot.Pin=1; foot.Joint=new Vector3(side*hip,.09f+lift,(p==CharacterPosture.KneelSit?.14f:0)+stride);
                        foot.Tip=new Vector3(side*hip,.09f+lift,foot.Joint.z-.29f);
                        foot.Rotation=Quaternion.Euler(82,0,0);
                    }
                    hand.Tip+=new Vector3(0,-.07f,-stride);
                }
                else
                {
                    bool cross=p==CharacterPosture.CrossLeg;
                    foot.Tip=new Vector3((cross?-.65f:1)*side*hip,r.SoleDepth,cross?.19f:.30f);
                    foot.Pole=cross ? new Vector3(side,.24f,0):Vector3.up;
                    if (p==CharacterPosture.HugKnees) hand.Tip=new Vector3(side*.045f,.37f,.37f);
                    if (p==CharacterPosture.KneesUp) hand.Tip=new Vector3(side*shoulder,.085f,-.115f);
                }
                if (i==0) {result.Left=foot;result.LeftHand=hand;}
                else {result.Right=foot;result.RightHand=hand;}
            }
            return result;
        }
    }
}
