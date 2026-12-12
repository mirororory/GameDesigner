using UnityEngine;

namespace BladeLab
{
    internal sealed class CharacterTraversal
    {
        internal bool Active { get; private set; }
        internal float Time { get; private set; }
        internal const float Duration = .72f;
        internal float Phase => Mathf.Clamp01(Time / Duration);
        internal string Status { get; private set; }
        internal Vector3 Left, Right, Forward;
        internal Collider Wall;
        Vector3 start, end, high, far, wallPosition;
        Quaternion wallRotation;

        internal bool Plan(PracticeEnvironment world, Vector3 root, Vector3 input, float r, float h,
            CharacterBodyProfile rig, float ratio, PracticeEnvironment.GroundLimits limits)
        {
            Status = null;
            if (input.sqrMagnitude < .25f) return false;
            Vector3 dir = input.normalized;
            if (!world.Probe(root+Vector3.up*(limits.Step+.025f),dir,r+.42f,out var face) ||
                Vector3.Dot(dir,-face.normal)<.84f || Mathf.Abs(face.normal.y)>.1f) return false;
            Wall = face.collider;
            if (Wall.attachedRigidbody || Wall.GetComponentInParent<CharacterPlatform>()) return Fail("支撑面正在移动");
            Forward = Vector3.ProjectOnPlane(-face.normal,Vector3.up).normalized;
            float cap = Mathf.Min(h,rig.Height)*ratio;
            Vector3 up = Vector3.up;
            Vector3 front = face.point + up*(root.y-face.point.y);
            if (!world.Probe(front+Forward*.04f+up*(cap+.08f),-up,cap,out var top) ||
                top.collider!=Wall || !limits.Walkable(top.normal) || top.point.y-root.y>cap ||
                top.point.y-root.y<=limits.Step) return Fail("障碍高度不合适");
            Vector3 side = Vector3.Cross(up,Forward)*rig.ShoulderWidth*.44f;
            bool Palm(Vector3 p, out RaycastHit hit) =>
                world.Probe(p+up*.1f,-up,.18f,out hit) && hit.collider==Wall && hit.normal.y>.94f;
            if (!Palm(top.point-side,out var left) || !Palm(top.point+side,out var right))
                return Fail("缺少双手支撑面");
            Left=left.point; Right=right.point;
            float gap = Vector3.Dot(front-root,Forward);
            float arm = Mathf.Min(rig.LeftArm,rig.RightArm);
            if (gap>arm*.91f || gap<r-.02f) return Fail("双手距离超限");
            if (!world.Probe(front+Forward*.86f+up*(top.point.y-root.y-.06f),-Forward,.87f,out var back) ||
                back.collider!=Wall) return Fail("墙体过厚");
            var landing = back.point + Forward*(r+.22f);
            if (!world.Probe(landing+up*.2f,-up,cap+.55f,out var floor) || !limits.Walkable(floor.normal) ||
                floor.collider==Wall || Mathf.Abs(floor.point.y-root.y)>.32f)
                return Fail("落脚空间不足");
            start=root; end=floor.point;
            float y = top.point.y + .055f;
            high=start+up*(y-start.y);
            far=end+up*(y-end.y);
            // Check each straight segment, including the head envelope. Never teleport through the lip.
            Vector3 p = start;
            foreach (Vector3 q in new[]{high,far,end})
            {
                var reached = world.MoveCapsule(p,q-p,r,h,false,false,false,out _);
                if ((reached-q).sqrMagnitude>.0005f || !world.CanOccupy(q,r,h)) return Fail("头顶或路径空间不足");
                p=q;
            }
            Time=0; Active=true; Status="双手翻越";
            wallPosition=Wall.transform.position;
            wallRotation=Wall.transform.rotation;
            return true;
        }

        bool Fail(string status) { Status=status; Active=false; return false; }
        internal void Reset() { Active=false; Time=0; Status=null; Wall=null; }
        internal bool Advance(float dt, PracticeEnvironment world, Transform actor, float r, float h)
        {
            if (!Wall || !Wall.enabled || !Wall.gameObject.activeInHierarchy ||
                Wall.transform.position!=wallPosition || Wall.transform.rotation!=wallRotation)
                return Fail("支撑面变化");
            Time=Mathf.Min(Duration,Time+dt);
            float p=Phase;
            Vector3 target = p<.38f ? Vector3.Lerp(start,high,Mathf.SmoothStep(0,1,(p-.1f)/.28f))
                : p<.74f ? Vector3.Lerp(high,far,Mathf.SmoothStep(0,1,(p-.38f)/.36f))
                : Vector3.Lerp(far,end,Mathf.SmoothStep(0,1,(p-.74f)/.26f));
            Vector3 reached=world.MoveCapsule(actor.position,target-actor.position,r,h,false,false,false,out _);
            actor.position=reached;
            if ((reached-target).sqrMagnitude>.0005f) return Fail("翻越中断");
            Active=p<1;
            if (!Active) Status="已翻越";
            return true;
        }
    }
}
