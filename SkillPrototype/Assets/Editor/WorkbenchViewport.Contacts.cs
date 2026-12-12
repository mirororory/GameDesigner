using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        internal LimbContactTrack Contact;
        internal LevelElement[] Surfaces;
        internal string ContactReport;
        internal Object ContactOwner;
        int contactGroup;
        Plane contactPlane;
        internal CharacterBodyProfile PreviewProfile => fighter ? fighter.BodyProfile : CharacterBodyProfile.Default;
        internal void InitializeContact(LimbContactTrack t)
        {
            if (!fighter) return;
            t.Point=fighter.transform.InverseTransformPoint(fighter.Endpoint(t.Limb));
            t.Euler=(Quaternion.Inverse(fighter.transform.rotation)*fighter.EndpointRotation(t.Limb)).eulerAngles;
        }

        Matrix4x4 Frame(LimbContactTrack t, LevelElement[] surfaces)
        {
            if (t.Space==ContactSpace.Actor && fighter) return fighter.transform.localToWorldMatrix;
            if (t.Space==ContactSpace.Support && surfaces!=null)
                foreach (var el in surfaces) if (el.IsSolid && el.Id==t.SupportId) return Matrix4x4.TRS(el.Centre,el.Orientation,el.Size);
            return Matrix4x4.identity;
        }

        internal void ConvertContact(LimbContactTrack t,ContactSpace space,LevelElement[] surfaces)
        {
            var before=Frame(t,surfaces);
            t.Space=space;
            var after=Frame(t,surfaces);
            var rot=Quaternion.Inverse(after.rotation)*before.rotation;
            t.Point=after.inverse.MultiplyPoint3x4(before.MultiplyPoint3x4(t.Point));
            t.Euler=(rot*Quaternion.Euler(t.Euler)).eulerAngles;
            t.Pole=rot*t.Pole; t.Normal=rot*t.Normal;
        }

        bool SnapContact(Ray ray, LimbContactTrack t, out Vector3 point)
        {
            point=default;
            float nearest=float.MaxValue;
            if (Surfaces!=null)
                foreach(var el in Surfaces)
                {
                    if (!el.IsSolid || (el.EffectiveBlocking & LevelCollisionChannel.Movement)==0) continue;
                    var inv=Quaternion.Inverse(el.Orientation);
                    var local=new Ray(inv*(ray.origin-el.Centre),inv*ray.direction);
                    if (!new Bounds(Vector3.zero,el.Size).IntersectRay(local,out float d) || d>=nearest) continue;
                    Vector3 v=local.GetPoint(d);
                    var q=new Vector3(v.x/el.Size.x,v.y/el.Size.y,v.z/el.Size.z);
                    int axis=Mathf.Abs(q.x)>Mathf.Abs(q.y)?0:1;
                    if (Mathf.Abs(q.z)>Mathf.Abs(q[axis])) axis=2;
                    Vector3 n=default; n[axis]=Mathf.Sign(q[axis]);
                    nearest=d;
                    point=ray.GetPoint(d);
                    t.Space=ContactSpace.Support; t.SupportId=el.Id; t.Normal=n;
                    t.Euler=Quaternion.FromToRotation((int)t.Limb<2?Vector3.up:Vector3.back,n).eulerAngles;
                }
            if (nearest<float.MaxValue) return true;
            if (!new Plane(Vector3.up,0).Raycast(ray,out float ground)) return false;
            point=ray.GetPoint(ground);
            t.Space=ContactSpace.World; t.Normal=Vector3.up; t.Euler=Vector3.zero; t.SupportId=null;
            return true;
        }

        bool DrawContactHandle(Rect view)
        {
            if (Contact==null || !fighter || !ContactOwner) return false;
            var t=Contact;
            var world=Frame(t,Surfaces).MultiplyPoint3x4(t.Point);
            var screen=Project(view,world);
            float error=Vector3.Distance(fighter.Endpoint(t.Limb),world);
            bool missing=t.Space==ContactSpace.Support && (Surfaces==null || !System.Array.Exists(Surfaces,s=>s.Id==t.SupportId && s.IsSolid));
            Color color=missing || error>.08f ? new Color(1,.35f,.3f) : error>.02f ? Color.yellow : Color.green;
            int id=GUIUtility.GetControlID(623083,FocusType.Passive);
            var e=Event.current;
            ContactReport=missing?"找不到支撑物，请重新吸附":t.Weight(ActionVisuals.Frame(fighter.VisualTime))<=0?"当前帧在接触区间外":
                $"当前误差 {error*100:F1} cm"+(error>.08f?" · 检查骨长或动作占用":"");
            if (e.type==EventType.Repaint)
            {
                Handles.BeginGUI();
                Color old=Handles.color;
                var origin=fighter.LimbOrigin(t.Limb);
                var rig=fighter.BodyProfile;
                float reach=t.Limb switch
                {
                    Limb.LeftHand=>rig.LeftArm, Limb.RightHand=>rig.RightArm,
                    Limb.LeftFoot=>rig.LeftThigh+rig.LeftShin, _=>rig.RightThigh+rig.RightShin
                };
                Handles.color=new Color(.30f,.85f,1,.48f);
                var center=Project(view,origin);
                float radius=Vector2.Distance(center,Project(view,origin+renderer.camera.transform.right*reach));
                if ((int)t.Limb<4) Handles.DrawWireDisc(center,Vector3.forward,radius);
                Handles.DrawLine(center,Project(view,fighter.Endpoint(t.Limb)));
                Handles.color=color;
                Handles.DrawLine(Project(view,fighter.Endpoint(t.Limb)),screen);
                Handles.DrawLine(screen,Project(view,world+Frame(t,Surfaces).rotation*t.Normal*.16f));
                Handles.color=old; Handles.EndGUI();
                DrawHandle(screen,color,GUIUtility.hotControl==id,missing?"支撑丢失":$"{error*100:F1} cm");
            }
            if (e.type==EventType.MouseDown && e.button==0 && PointerVisible && view.Contains(e.mousePosition) &&
                Vector2.Distance(e.mousePosition,screen)<14)
            {
                GUIUtility.hotControl=id;
                contactPlane=new Plane(renderer.camera.transform.forward,world);
                Undo.IncrementCurrentGroup(); contactGroup=Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(ContactOwner,"拖动接触点");
                e.Use();
            }
            if (GUIUtility.hotControl!=id) return false;
            if (e.type==EventType.MouseDrag)
            {
                Ray ray=ScreenRay(view,e.mousePosition);
                if (contactPlane.Raycast(ray,out float distance))
                {
                    Vector3 point=ray.GetPoint(distance);
                    if (e.shift && SnapContact(ray,t,out var snapped)) point=snapped;
                    t.Point=Frame(t,Surfaces).inverse.MultiplyPoint3x4(point);
                    EditorUtility.SetDirty(ContactOwner); GUI.changed=true;
                }
                e.Use();
            }
            if (e.rawType==EventType.MouseUp) { GUIUtility.hotControl=0; Undo.CollapseUndoOperations(contactGroup); e.Use(); }
            return true;
        }
    }
}
