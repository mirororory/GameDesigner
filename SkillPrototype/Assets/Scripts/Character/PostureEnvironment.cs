using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeEnvironment
    {
        Collider[] nearby = new Collider[24], postureOverlaps = new Collider[16];

        internal bool BodySpace(Vector3 feet, Quaternion yaw, CharacterPosture pose, CharacterBodyProfile rig)
        {
            float radius=Mathf.Max(.14f,rig.HeadDiameter*.5f), h=pose.Height(rig);
            Vector3 bottom=feet+Vector3.up*(radius+Skin), top=feet+Vector3.up*(h-radius+Skin);
            if (pose.Lie() && pose!=CharacterPosture.Recline || pose==CharacterPosture.Crawl)
            {
                Vector3 line=yaw*Vector3.forward;
                if (pose==CharacterPosture.Supine || pose==CharacterPosture.LeftSide || pose==CharacterPosture.RightSide) line=-line;
                Vector3 hip=bottom;
                bottom=hip-line*Mathf.Max(.05f,rig.LegLength-radius*.55f);
                top+=line*Mathf.Max(.1f,rig.Height-rig.HipHeight-radius);
            }
            int count;
            while ((count=Physics.OverlapCapsuleNonAlloc(bottom,top,radius,postureOverlaps,ObstacleLayers,
                        QueryTriggerInteraction.Ignore))==postureOverlaps.Length)
                System.Array.Resize(ref postureOverlaps,postureOverlaps.Length*2);
            for (int i=0;i<count;i++)
                if (Matches(postureOverlaps[i],LevelCollisionChannel.Movement,out _)) return false;
            return true;
        }

        internal bool RestFloor(Vector3 root,Quaternion yaw,CharacterPosture pose,CharacterBodyProfile rig,out PostureTarget target)
        {
            target=default;
            if (!Probe(root+Vector3.up*.12f,Vector3.down,.26f,out var hit) || hit.normal.y<.97f ||
                !BodySpace(hit.point,yaw,pose,rig)) return false;
            if (pose.Lie() || pose==CharacterPosture.Crawl)
            {
                float span=rig.Height*.4f;
                for(int i=-1;i<=1;i+=2)
                {
                    var p=hit.point+yaw*Vector3.forward*(span*i);
                    if (!Probe(p+Vector3.up*.15f,Vector3.down,.28f,out var other) || other.normal.y<.97f ||
                        Mathf.Abs(other.point.y-hit.point.y)>.1f) return false;
                }
            }
            target.Set(hit.collider.transform,hit.point,yaw);
            target.Id=SupportId(hit.collider);
            return true;
        }

        // Find a usable face in the support's local coordinates. Its +Z side is the front of a marked chair.
        internal bool RestSurface(Vector3 root,Vector3 forward,CharacterBodyProfile rig,PostureSettings settings,
            CharacterPosture request,bool automatic,out PostureTarget target,out CharacterPosture chosen)
        {
            float best=float.MaxValue;
            target=default; chosen=CharacterPosture.Stand;
            int count;
            while ((count=Physics.OverlapSphereNonAlloc(root+Vector3.up*rig.HipHeight,settings.Approach+rig.HipHeight,
                        nearby,ObstacleLayers|GroundLayers,QueryTriggerInteraction.Ignore))==nearby.Length)
                System.Array.Resize(ref nearby,nearby.Length*2);
            for (int i=0;i<count;i++)
            {
                if (!(nearby[i] is BoxCollider box) || !Matches(box,LevelCollisionChannel.Movement,out string id)) continue;
                var info=blockers!=null && blockers.TryGetValue(box,out var block) ? block.Interaction : default;
                if (info.Use==SurfaceUse.Disabled || automatic && info.ManualOnly) continue;
                Transform tr=box.transform;
                if (tr.up.y<.995f) continue;
                Vector3 center=tr.TransformPoint(box.center), size=Vector3.Scale(box.size,tr.lossyScale);
                Vector3 local=Quaternion.Inverse(tr.rotation)*(root-center);
                float level=center.y+size.y*.5f-root.y;
                bool onTop=Mathf.Abs(level)<.065f && Mathf.Abs(local.x)<=size.x*.5f && Mathf.Abs(local.z)<=size.z*.5f;
                if (onTop && (automatic || info.Use!=SurfaceUse.Ledge && info.Use!=SurfaceUse.Wall && info.Use!=SurfaceUse.Auto)) continue;
                bool xFace=!info.Furniture && (onTop ? size.x<size.z : Mathf.Abs(local.x)-size.x*.5f>Mathf.Abs(local.z)-size.z*.5f);
                float width=xFace ? size.z:size.x, depth=xFace ? size.x:size.z;
                Vector3 normal=xFace ? tr.right:tr.forward;
                if (!info.Furniture) normal*=Mathf.Sign(Vector3.Dot(root-center,normal));
                Vector3 tangent=Vector3.Cross(Vector3.up,normal);
                float span=Vector3.Dot(root-center,tangent);
                if (width<rig.HipWidth*1.2f || Mathf.Abs(span)>width*.5f+.06f) continue;
                float gap=Vector3.Dot(root-center,normal)-depth*.5f;
                if (!onTop && (gap<-.02f || gap>settings.Approach || level<.15f || center.y-size.y*.5f>root.y+rig.Height*.68f)) continue;
                float facing=Vector3.Dot(forward,-normal);
                if (!onTop && (automatic ? facing<Mathf.Cos(settings.Angle*Mathf.Deg2Rad) : facing<-.1f)) continue;
                bool table=info.Use==SurfaceUse.Table, rail=info.Use==SurfaceUse.Rail;
                bool high=level>rig.Height*.65f;
                bool wall=info.Use==SurfaceUse.Wall || high;
                CharacterPosture pose=request;
                if (pose==CharacterPosture.Stand)
                {
                    pose=table ? CharacterPosture.Elbows : rail ? CharacterPosture.Rail :
                        wall ? CharacterPosture.LeanBack : CharacterPosture.Sit;
                }
                if (pose.Lean() && (onTop || info.Furniture || level<rig.HipHeight || info.Use==SurfaceUse.Bed)) continue;
                if (pose.Seat() && (table || rail || high || depth<Mathf.Max(.19f,rig.HipWidth*.72f))) continue;
                if (pose==CharacterPosture.Straddle && (depth>rig.LegLength*.8f || width<rig.LegLength*1.3f || info.BackHeight>0)) continue;
                if (pose==CharacterPosture.SideSit && width<rig.HipWidth*2) continue;
                if (pose.Lie() && info.Use!=SurfaceUse.Bed && info.Use!=SurfaceUse.Sofa) continue;
                if (pose==CharacterPosture.Desk && !table || pose==CharacterPosture.Rail && !rail ||
                    pose==CharacterPosture.Elbows && !rail && !table) continue;
                if (pose.Lean() && !table && !rail && level<rig.Height*.52f) continue;
                if (pose.Lean() && (rail || table) && (level>rig.Height*.73f || level<rig.Height*.39f)) continue;
                if (onTop && depth*.5f-Mathf.Abs(Vector3.Dot(root-center,normal))>settings.Approach) continue;
                var edge=center+normal*(depth*.5f)+tangent*Mathf.Clamp(span,-(width-rig.HipWidth)*.5f,(width-rig.HipWidth)*.5f);
                edge.y=root.y+level;
                var point=edge-normal*Mathf.Min(depth*.45f,rig.LeftThigh*.56f);
                Vector3 face=normal;
                bool climb=level>rig.HipHeight*1.14f && !pose.Lean();
                if (pose==CharacterPosture.Straddle || pose.Lie())
                {
                    point=center+Vector3.up*(size.y*.5f);
                    face=tangent*Mathf.Sign(Vector3.Dot(forward,tangent));
                    if (pose==CharacterPosture.Straddle)
                        point+=tangent*Mathf.Clamp(span,-width*.5f+rig.LegLength*.6f,width*.5f-rig.LegLength*.6f);
                    else if (width<rig.Height || depth<rig.ShoulderWidth || high) continue;
                }
                if (pose.Lean())
                {
                    point=edge-Vector3.up*level+normal*(pose==CharacterPosture.LeanHand ? rig.LeftArm*.81f : rig.HeadDiameter*.55f);
                    face=pose==CharacterPosture.LeanShoulder ? tangent : pose==CharacterPosture.LeanBack ? normal:-normal;
                    if (!Probe(point+Vector3.up*.14f,Vector3.down,.30f,out var floor) || floor.normal.y<.97f) continue;
                    point.y=floor.point.y;
                }
                point+=tr.rotation*info.Offset;
                if (!pose.Lean())
                {
                    var inside=Quaternion.Inverse(tr.rotation)*(point-center);
                    if (Mathf.Abs(inside.x)>size.x*.5f-.04f || Mathf.Abs(inside.z)>size.z*.5f-.04f ||
                        Mathf.Abs(inside.y-size.y*.5f)>.12f) continue;
                }
                Quaternion yaw=Quaternion.LookRotation(face);
                if (!BodySpace(point,yaw,pose,rig) || Vector3.ProjectOnPlane(point-root,Vector3.up).magnitude>settings.Approach+rig.LegLength) continue;
                if (climb && (gap>Mathf.Min(rig.LeftArm,rig.RightArm)*.92f || width<rig.ShoulderWidth)) continue;
                if (!onTop && Probe(root+Vector3.up*.32f,-normal,Mathf.Max(0,gap-.025f),out var barrier) && barrier.collider!=box) continue;
                if (onTop && !Probe(edge+normal*.35f+Vector3.up*.04f,Vector3.down,rig.Height*1.65f,out _)) continue;
                float score=Mathf.Abs(gap)+.45f*(1-facing)+(info.Use==SurfaceUse.Auto ? .20f:0);
                if (score>best || score==best && string.CompareOrdinal(id,target.Id)>=0) continue;
                target=new PostureTarget{Id=id,Surface=info,Height=level,Width=width,Depth=depth,Climb=climb,Normal=normal};
                target.Set(tr,point,yaw);
                chosen=pose; best=score;
            }
            return chosen!=CharacterPosture.Stand;
        }
    }
}
