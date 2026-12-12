using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class SpellArt
    {
        readonly Transform root, disc;
        readonly SpellStats stats;
        readonly ArenaArtParts parts = new();
        readonly Material ink,fire,core,glow,volume;
        readonly List<(VisualAttachment asset,WorkbenchEffectInstance view)> tracks=new();
        float lastTime=-1;
        readonly List<(Transform transform,MagicLayer layer,Material mat)> layers=new();
        readonly List<Object> owned=new();
        readonly Mesh plane;
        public SpellArt(Transform parent,SpellStats spell)
        {
            root=ArenaArtParts.Pivot(parent,"法术表现",Vector3.zero);
            disc=ArenaArtParts.Pivot(root,"阵图",Vector3.zero);
            stats=spell;
            ink=parts.RibbonMaterial();fire=parts.RibbonMaterial();core=parts.RibbonMaterial();
            glow=new Material(Resources.Load<Shader>("SpellGlow")){color=stats.Spell.Flame};
            owned.Add(glow);
            fire.color=stats.Spell.Flame;core.color=new Color(1,.91f,.52f);
            volume=parts.Surface("法术材质",stats.Spell.Flame,.28f);
            foreach(var layer in stats.Spell.Score.Layers.Objects)
                if(layer.EffectEnabled && (layer.Model || layer.BuiltinEffect!=BuiltinWorkbenchEffect.None))
                    tracks.Add((layer,new WorkbenchEffectInstance(root,layer.Name,layer.Model,layer.BuiltinEffect)));
            var b=stats.Build;
            var c=b?b.Circle:null;
            var style=c?c.Style:null;
            var color=c && c.Faction?c.Faction.Primary:fire.color;
            var accent=c && c.Faction?c.Faction.Accent:core.color;
            plane=new Mesh{vertices=new[]{new Vector3(-1,0,-1),new Vector3(1,0,-1),new Vector3(1,0,1),new Vector3(-1,0,1)},
                uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up},triangles=new[]{0,2,1,0,3,2}};
            owned.Add(plane);
            if(!style || style.DrawBase)
            {
                Outline(96,1,1,color,.013f);Outline(96,.94f,1,accent,.006f);Outline(64,c?c.Inner:.21f,1,accent,.011f);
                Outline(style?style.Sides:6,.88f,style?style.Step:2,color,.008f);
                Outline(style?style.Sides:6,.16f,1,accent,.01f);
                Line(MagicLayout.Crown(style?style.Sides:6),accent,.006f);
            }
            if(style) foreach(var layer in style.Layers)
                if(layer!=null && layer.Visible && (layer.Texture || layer.Sprite || layer.Material)) Layer(layer);
            if(b) foreach(var g in b.Groups)
            {
                if(!g.Rune) continue;
                for(int i=0;i<(int)b.Order;i++)
                {
                    var p=MagicLayout.Polygon(g,i,(int)b.Order);
                    if(!g.Rune.Icon) Line(p,accent*g.Rune.Tint,.012f);
                    else
                    {
                        var v=MagicLayout.Copy(MagicLayout.Rotate(Vector2.right,g.Angle),i,(int)b.Order);
                        Layer(new MagicLayer{Texture=g.Rune.Icon,Tint=g.Rune.Tint,Offset=MagicLayout.Copy(g.Position,i,(int)b.Order),
                            Angle=Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg, Size=new Vector2(1,(i&1)==0?1:-1)*g.Rune.Radius});
                    }
                }
            }
            disc.gameObject.SetActive(false);
        }
        void Layer(MagicLayer item)
        {
            var child=ArenaArtParts.Child(disc,"图层");
            child.transform.localPosition=new Vector3(item.Offset.x,.002f*layers.Count,item.Offset.y);
            child.transform.localScale=new Vector3(item.Size.x,1,item.Size.y);
            var mat=new Material(item.Material?item.Material:ink);owned.Add(mat);
            if(item.Sprite)
            {
                mat.mainTexture=item.Sprite.texture;
                var r=item.Sprite.rect;var dim=new Vector2(item.Sprite.texture.width,item.Sprite.texture.height);
                mat.mainTextureScale=r.size/dim;mat.mainTextureOffset=r.position/dim;
            }
            else if(item.Texture) mat.mainTexture=item.Texture;
            child.AddComponent<MeshFilter>().sharedMesh=plane;
            var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.sortingOrder=layers.Count;
            layers.Add((child.transform,item,mat));
        }
        void Outline(int count,float radius,int step,Color color,float width)
        {
            var p=new Vector2[count];
            for(int i=0;i<count;i++)p[i]=MagicLayout.Rotate(Vector2.up*radius,i*360f/count);
            if(step==1){Line(p,color,width);return;}
            for(int i=0;i<count;i++)Line(new[]{p[i],p[(i+step)%count]},color,width);
        }
        void Line(Vector2[] p,Color color,float width)
        {
            var line=ArenaArtParts.Child(disc,"阵纹").AddComponent<LineRenderer>();
            line.sharedMaterial=ink;line.useWorldSpace=false;line.numCornerVertices=2;line.loop=p.Length>2;
            line.startColor=line.endColor=color;line.widthMultiplier=width*(stats.Recipe.Disc==SpellDisc.杖尖?2.3f:4.8f);line.positionCount=p.Length;
            for(int j=0;j<p.Length;j++)line.SetPosition(j,new Vector3(p[j].x,0,p[j].y));
        }
        internal void Draw(SpellCastRuntime cast,Vector3 tip,Vector3 feet)
        {
            var s=cast.Stats.Spell;
            float clock=cast.MediaTime;
            if(clock<lastTime)lastTime=-1;
            var anchor=cast.Stats.Recipe.Disc;
            disc.gameObject.SetActive(cast.Busy && s.Score.Disc.Contains(cast.Clock));
            foreach(var (asset,view) in tracks)
            {
                int frame=ActionVisuals.Frame(clock);
                if(clock<0 || !asset.Visible(frame)){view.Root.SetActive(false);continue;}
                float start=asset.Windows.Find(w=>w.Contains(frame))?.First/60f??0;
                var tr=view.Root.transform;
                tr.position=(asset.Socket==VisualSocket.Ground?cast.Target:asset.Socket==VisualSocket.Body?feet:tip)+asset.LocalOrigin;
                tr.rotation=Quaternion.Euler(asset.Euler);tr.localScale=asset.Scale;
                view.Sample(new WorkbenchEffectSample(clock-start,asset.EffectDuration,clock,1,false,true,0,clock));
            }
            if(clock<0){lastTime=-1;return;}
            foreach(var clip in s.Score.Layers.Clips)
                if(clip.Sound && Application.isPlaying && clip.First/60f>lastTime && clip.First/60f<=clock)
                    AudioSource.PlayClipAtPoint(clip.Sound,tip);
            lastTime=clock;
            if(!cast.Busy)return;
            disc.position=anchor==SpellDisc.杖尖?tip:(anchor==SpellDisc.脚下?feet:cast.Target)+Vector3.up*.055f;
            disc.rotation=anchor==SpellDisc.杖尖?Quaternion.FromToRotation(Vector3.up,(cast.Target-tip).normalized):Quaternion.identity;
            float t=cast.Held;
            float scale=cast.Stage==SpellStage.举杖?Mathf.SmoothStep(0,1,cast.Time/cast.Stats.Raise):
                cast.Stage==SpellStage.收招?Mathf.SmoothStep(1,0,cast.Time/cast.Stats.Recover):1;
            disc.localScale=Vector3.one*((anchor==SpellDisc.杖尖?.42f:cast.Stats.Area)*scale);
            foreach(var (tr,l,mat) in layers)
            {
                tr.localRotation=Quaternion.Euler(0,-l.Angle-t*l.Speed,0);
                var tint=l.Tint*(l.Glow*(1+.2f*Mathf.Sin(t*l.Pulse*Mathf.PI*2)));
                tint.a=l.Tint.a;mat.color=tint;
            }
        }
        internal SpellUnitView CreateUnit()=>new(root,stats,parts,stats.Recipe.Form is SpellForm.生长路径 or SpellForm.尖锥?volume:fire,core,Orb);
        Transform Orb()
        {
            var o=ArenaArtParts.Pivot(root,"凝聚火球",Vector3.zero);
            parts.Round(o,"火焰",Vector3.zero,Vector3.one,fire);
            var halo=ArenaArtParts.Child(o,"光晕");
            halo.transform.localScale=Vector3.one*2.35f;
            halo.AddComponent<MeshFilter>().sharedMesh=plane;
            halo.AddComponent<MeshRenderer>().sharedMaterial=glow;
            for(int i=0;i<3;i++)
            {
                var ember=parts.Round(o,"流焰",Vector3.zero,new Vector3(.19f,1.17f,.19f),core);
                ember.transform.localRotation=Quaternion.Euler(0,120*i,42);
            }
            return o;
        }
        public void Dispose()
        {
            ArenaArtParts.DestroyOwned(root.gameObject);
            foreach(var item in owned)ArenaArtParts.DestroyOwned(item);
            parts.Release();
        }
    }
}
