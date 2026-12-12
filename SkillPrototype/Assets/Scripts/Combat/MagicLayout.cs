using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    // Cartesian coordinates in a unit disc. Alternating wedges reflect across their shared edge.
    public static class MagicLayout
    {
        public static Vector2[] Crown(int sides)
        {
            int ticks=sides*3;
            var marks=new Vector2[3*ticks];
            for(int i=0;i<ticks;i++)
            {
                float a=360f*i/ticks;
                marks[3*i]=Rotate(Vector2.up*.94f,a-1.7f);
                marks[3*i+1]=Rotate(Vector2.up*(i%3==0?.86f:.91f),a);
                marks[3*i+2]=Rotate(Vector2.up*.94f,a+1.7f);
            }
            return marks;
        }
        public static Vector2 Rotate(Vector2 p, float degrees)
        {
            float t = degrees * Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t);
            return new Vector2(c*p.x-s*p.y, s*p.x+c*p.y);
        }
        public static Vector2 Copy(Vector2 p, int i, int n, bool inverse=false)
        {
            if (i==0) return p;
            if ((i&1)==0) return Rotate(p,(inverse?-360f:360f)*i/n);
            return Rotate(new Vector2(p.x,-p.y),360f*(i+1)/n + 180f);
        }
        public static Vector2[] Polygon(RunePlacement g, int i, int n)
        {
            var a = g.Rune.Outline;
            var result = new Vector2[a.Length];
            for (int j=0;j<a.Length;j++) result[j]=Copy(g.Position+Rotate(a[j]*g.Rune.Radius,g.Angle),i,n);
            return result;
        }
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static float Dist(Vector2 p,Vector2 a,Vector2 b)
        {
            Vector2 ab=b-a;
            return (p-a-ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/Mathf.Max(ab.sqrMagnitude,1e-12f))).sqrMagnitude;
        }
        static bool Touch(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            if (Dist(a,c,d)<1e-9f || Dist(b,c,d)<1e-9f || Dist(c,a,b)<1e-9f || Dist(d,a,b)<1e-9f) return true;
            return Cross(b-a,c-a)*Cross(b-a,d-a)<0 && Cross(d-c,a-c)*Cross(d-c,b-c)<0;
        }
        public static bool Contains(Vector2[] a,Vector2 p)
        {
            bool inside=false;
            for(int i=0,j=a.Length-1;i<a.Length;j=i++)
                if((a[i].y>p.y)!=(a[j].y>p.y) && p.x < (a[j].x-a[i].x)*(p.y-a[i].y)/(a[j].y-a[i].y)+a[i].x)
                    inside=!inside;
            return inside;
        }
        static bool Edges(Vector2[] a,Vector2[] b)
        {
            for(int i=0;i<a.Length;i++)
                for(int j=0;j<b.Length;j++)
                    if(Touch(a[i],a[(i+1)%a.Length],b[j],b[(j+1)%b.Length])) return true;
            return false;
        }
        public static bool Simple(Vector2[] p)
        {
            if(p==null || p.Length<3) return false;
            float area=0;
            for(int i=0;i<p.Length;i++)
            {
                var x=p[i];var y=p[(i+1)%p.Length];
                if((x-y).sqrMagnitude<1e-9f) return false;
                area+=Cross(x,y);
                for(int j=i+2;j<p.Length;j++)
                    if((j+1)%p.Length!=i && Touch(x,y,p[j],p[(j+1)%p.Length])) return false;
            }
            return float.IsFinite(area) && Mathf.Abs(area)>.00001f;
        }
        static bool Overlap(Vector2[] a,Vector2[] b)=>Contains(a,b[0]) || Contains(b,a[0]) || Edges(a,b);
        public static string Check(MagicCircleDefinition circle, MagicOrder order, RunePlacement[] groups,
            Func<RuneDefinition,int> stock=null)
        {
            if(!circle || !circle.Faction) return "请选择阵底和阵营";
            int n=(int)order;
            if(!Enum.IsDefined(typeof(MagicOrder),order)) return "对称数无效";
            if(circle.Inner>=circle.Outer || circle.Boundary.Length>0 && !Simple(circle.Boundary) ||
                circle.Blocked.Length>0 && !Simple(circle.Blocked)) return "阵底边界无效";
            var shapes=new List<Vector2[]>();
            var used=new HashSet<RuneDefinition>();
            foreach(var g in groups)
            {
                var r=g.Rune;
                if(!r || !Simple(r.Outline) || !float.IsFinite(g.Angle) || !float.IsFinite(g.Position.sqrMagnitude)) return "符文或轮廓无效";
                string msg=r.Label+" · ";
                if(r.Kind==RuneClass.专属 && r.Faction!=circle.Faction) return msg+"阵营不符";
                if(stock!=null && stock(r)<n) return msg+"库存不足";
                foreach(var u in used)
                    if(Array.IndexOf(r.Excludes,u)>=0 || Array.IndexOf(u.Excludes,r)>=0) return msg+"与"+u.Label+"互斥";
                if(!used.Add(r)) return msg+"已摆放";
                for(int i=0;i<n;i++)
                {
                    var p=Polygon(g,i,n);
                    if(circle.Inner>0 && Contains(p,Vector2.zero)) return msg+"覆盖阵心";
                    for(int j=0;j<p.Length;j++)
                        if(p[j].magnitude>circle.Outer || Dist(Vector2.zero,p[j],p[(j+1)%p.Length])<circle.Inner*circle.Inner)
                            return msg+"超出可用环带";
                    if(circle.Boundary.Length>0 && (!Contains(circle.Boundary,p[0]) || Edges(p,circle.Boundary)) ||
                        circle.Blocked.Length>0 && Overlap(p,circle.Blocked)) return msg+"越界";
                    foreach(var other in shapes) if(Overlap(p,other)) return msg+"轮廓重叠";
                    shapes.Add(p);
                }
            }
            return null;
        }
    }
}
