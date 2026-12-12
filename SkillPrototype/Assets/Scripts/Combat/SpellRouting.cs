using UnityEngine;

namespace BladeLab
{
    public static class SpellRouting
    {
        // Preview, telegraph and simulation sample the same local placement and trajectory.
        public static SpellRoute Route(SpellStats stats,Vector3 caster,Vector3 tip,Vector3 target,
            Vector2 offset,float held,System.Func<Vector3,Vector3> floor)
        {
            var r=stats.Recipe;
            var s=stats.Spell;
            Vector3 direction=Vector3.ProjectOnPlane(target-caster,Vector3.up);
            Quaternion facing=direction.sqrMagnitude<.0001f?Quaternion.identity:Quaternion.LookRotation(direction);
            Vector3 radial=facing*new Vector3(offset.x,0,offset.y);
            Vector3 ground=floor(target+radial*stats.Area);
            Vector3 origin=r.Origin switch
            {
                SpellOrigin.施法者=>caster+Vector3.up*r.Altitude,
                SpellOrigin.落点=>ground,
                SpellOrigin.上空=>ground+Vector3.up*s.Height,
                SpellOrigin.地下=>ground-Vector3.up*r.Depth,
                _=>tip
            };
            bool source=r.Origin is SpellOrigin.施法者 or SpellOrigin.杖尖;
            var from=source?origin+radial*stats.Area:origin;
            if(r.Pattern==SpellPattern.扇形 && source)from=origin;
            Vector3 to=r.Path switch
            {
                SpellTrajectory.上升=>from+Vector3.up*(s.Height+(r.Origin==SpellOrigin.地下?r.Depth:0)),
                SpellTrajectory.下降=>r.Origin==SpellOrigin.上空?ground:floor(from),
                SpellTrajectory.静止=>from,
                _=>source?ground:from+facing*Vector3.forward*stats.Area
            };
            if(r.Pattern==SpellPattern.扇形 && source && r.Path is SpellTrajectory.直线 or SpellTrajectory.抛物线)
                to=from+radial.normalized*direction.magnitude;
            var route=new SpellRoute{Recipe=r,From=from,To=to,Center=origin,Facing=facing,
                Radial=Quaternion.AngleAxis(r.Spin*held,Vector3.up)*(radial.sqrMagnitude>.0001f?radial.normalized:facing*Vector3.forward)};
            float distance=Vector3.Distance(from,to);
            if(r.Path is SpellTrajectory.环绕 or SpellTrajectory.旋转扩散)distance=r.Expansion;
            if(r.Path==SpellTrajectory.自由曲线)
            {
                distance=0;
                for(int i=1;i<r.Curve.Length;i++)distance+=Vector3.Distance(r.Curve[i-1],r.Curve[i]);
            }
            route.Duration=s.Score.Travel.Length>0?s.Score.Travel.Length:Mathf.Max(.025f,distance/stats.Speed);
            return route;
        }
    }
}
