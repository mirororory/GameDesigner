using System.Collections.Generic;
using UnityEngine;

namespace BladeLab.Editor
{
    static class MagicAlphaOutline
    {
        // Follow the largest opaque island on a bounded sample. Never change source import settings.
        public static Vector2[] Trace(Texture2D source)
        {
            const int n=96;
            var prior=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(n,n);
            var read=new Texture2D(n,n,TextureFormat.RGBA32,false);
            Color32[] pixels;
            try
            {
                Graphics.Blit(source,rt);RenderTexture.active=rt;
                read.ReadPixels(new Rect(0,0,n,n),0,0);pixels=read.GetPixels32();
            }
            finally{RenderTexture.active=prior;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(read);}
            bool Solid(int x,int y)=>x>=0 && x<n && y>=0 && y<n && pixels[y*n+x].a>38;
            var edges=new Dictionary<Vector2Int,Vector2Int>();
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                if(!Solid(x,y))continue;
                if(!Solid(x,y-1))edges[new(x,y)]=new(x+1,y);
                if(!Solid(x+1,y))edges[new(x+1,y)]=new(x+1,y+1);
                if(!Solid(x,y+1))edges[new(x+1,y+1)]=new(x,y+1);
                if(!Solid(x-1,y))edges[new(x,y+1)]=new(x,y);
            }
            var best=new List<Vector2>();float area=0;
            while(edges.Count>0)
            {
                var iter=edges.GetEnumerator();iter.MoveNext();var start=iter.Current.Key;var p=start;
                var path=new List<Vector2>();float sum=0;
                while(edges.TryGetValue(p,out var next))
                {
                    edges.Remove(p);path.Add((Vector2)p*(2f/n)-Vector2.one);
                    sum+=p.x*next.y-p.y*next.x;p=next;
                    if(p==start)break;
                }
                if(p==start && sum>area){best=path;area=sum;}
            }
            while(best.Count>3)
            {
                float min=float.PositiveInfinity;int drop=0;
                for(int i=0;i<best.Count;i++)
                {
                    var a=best[(i+best.Count-1)%best.Count];var b=best[i];var c=best[(i+1)%best.Count];
                    float cost=Mathf.Abs((b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x));
                    if(cost<min){min=cost;drop=i;}
                }
                if(min>.001f && best.Count<=64)break;
                best.RemoveAt(drop);
            }
            return best.ToArray();
        }
    }
}
