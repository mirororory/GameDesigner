using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        int magicGroup=-1,magicCopy,magicVertex=-1;
        RuneDefinition magicPending;
        bool magicDrag,magicGrab,magicInfiniteStock;
        readonly Dictionary<RuneDefinition,int> magicStock=new();
        int Stock(RuneDefinition r)=>magicInfiniteStock?999:magicStock.TryGetValue(r,out int n)?n:3;
        static readonly Color MagicGold=new Color(1,.78f,.34f);
        static readonly Color MagicBlue=new Color(.37f,.87f,1);
        static Vector2 MapMagic(Vector2 center,float scale,Vector2 v)=>center+new Vector2(v.x,-v.y)*scale;
        static void MagicStroke(Vector2 center,float scale,Vector2[] points,Color color,float width=1.7f)
        {
            if(Event.current.type!=EventType.Repaint || points==null || points.Length<2)return;
            var lines=new Vector3[points.Length+1];
            for(int j=0;j<points.Length;j++)lines[j]=MapMagic(center,scale,points[j]);
            lines[points.Length]=lines[0];
            var old=Handles.color;Handles.color=color;Handles.DrawAAPolyLine(width,lines);Handles.color=old;
        }
        static void Ring(Vector2 c,float r,Color color,int count=96,int step=1)
        {
            if(Event.current.type!=EventType.Repaint)return;
            var p=new Vector2[count];
            for(int i=0;i<count;i++)p[i]=MagicLayout.Rotate(Vector2.up,i*360f/count);
            if(step==1)MagicStroke(c,r,p,color);
            else for(int i=0;i<count;i++)MagicStroke(c,r,new[]{p[i],p[(i+step)%count]},color,1.2f);
        }
        static void TextureOnDisc(Vector2 c,Vector2 half,float angle,Texture image,Color tint,Rect? uv=null)
        {
            if(!image || Event.current.type!=EventType.Repaint)return;
            var matrix=GUI.matrix;var old=GUI.color;GUI.color=tint;
            GUIUtility.RotateAroundPivot(-angle,c);
            GUI.DrawTextureWithTexCoords(new Rect(c-half,half*2),image,uv??new Rect(0,0,1,1));
            GUI.color=old;GUI.matrix=matrix;
        }
        static void MagicChange(ScriptableObject draft,string label,Action apply)
        {
            Undo.RecordObject(draft,label);apply();WorkbenchDocumentStore.Notify();
        }
        void DrawMagicCenter(float width,float height)
        {
            if(!magicSource)
            {
                EditorGUILayout.HelpBox("从左侧新建内容，或点击「补齐示例」加载火球术与火球雨。",MessageType.Info);return;
            }
            var d=WorkbenchDocumentStore.Edit(magicSource);
            if(d is StaffDefinition or StaffLoadout or GemDefinition or StaffPoseProfile or StaffWearProfile){DrawStaffCenter(d,height);return;}
            if(d is SpellModuleDefinition module)
            {
                GUILayout.Label(module.Label,EditorStyles.boldLabel);
                GUILayout.Label("选择需要装配此模块的法术。替换仅写入草稿，保存前可撤销。",EditorStyles.wordWrappedLabel);
                magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
                foreach(var target in MagicList(typeof(SpellDefinition)).Cast<SpellDefinition>())
                    if(MagicButton("装配至 "+target.Label))
                    {
                        var selected=WorkbenchDocumentStore.Edit(target);
                        MagicChange(selected,"替换法术模块",()=>selected.Modules.Set((SpellModuleDefinition)magicSource));
                        SelectMagic(target);break;
                    }
                EditorGUILayout.EndScrollView();
                return;
            }
            if(d is MagicAffinityTable table){DrawMagicTable(table);return;}
            if(d is RuneDefinition rune){DrawRuneShape(rune,height);return;}
            var spell=d as SpellDefinition;
            var build=spell && spell.Build?WorkbenchDocumentStore.Edit(spell.Build):d as MagicCircleBuild;
            var circle=build && build.Circle?WorkbenchDocumentStore.Edit(build.Circle):d as MagicCircleDefinition;
            var style=circle && circle.Style?WorkbenchDocumentStore.Edit(circle.Style):d as MagicCircleStyle;
            if(!spell && !build && !circle && !style){DrawMagicSummary(d);return;}
            if(build && !spell)
            {
                int selected=Array.IndexOf(Enum.GetValues(typeof(MagicOrder)).Cast<MagicOrder>().ToArray(),build.Order);
                int next=GUILayout.Toolbar(selected,new[]{"自由","对半","四分","八分","十六分"});
                if(next!=selected && next>=0)ChangeMagicOrder(build,circle,(MagicOrder)(1<<next));
            }
            if(spell && !magicDiagram)DrawSpellSlots(spell);
            float size=Mathf.Max(92,Mathf.Min(width-6,height*(spell?.44f:build?.56f:.78f)));
            var rect=GUILayoutUtility.GetRect(8,size,GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect,new Color(.035f,.061f,.092f));
            if(spell && !magicDiagram)
            {
                DrawMagicPreview(spell,rect);
                SpellHandles(spell,rect);
                MagicTransport(spell);
                magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
                DrawTimeline(spell);
                DrawSpellTools(spell);
                EditorGUILayout.EndScrollView();
                return;
            }
            float radius=size*.46f;var c=rect.center;
            Color color=circle && circle.Faction?WorkbenchDocumentStore.Edit(circle.Faction).Primary:MagicBlue;
            if(!style || style.DrawBase)
            {
                Ring(c,radius,color);Ring(c,radius*.94f,MagicGold);Ring(c,radius*(circle?circle.Inner:.18f),MagicGold);
                Ring(c,radius*.88f,color*.74f,style?style.Sides:6,style?style.Step:2);
                Ring(c,radius*.16f,MagicGold,style?style.Sides:6);
                if(Event.current.type==EventType.Repaint)
                    MagicStroke(c,radius,MagicLayout.Crown(style?style.Sides:6),MagicGold,1.15f);
            }
            if(style)foreach(var layer in style.Layers)
            {
                if(layer==null || !layer.Visible)continue;
                float t=(float)(EditorApplication.timeSinceStartup%3600);
                Color tint=layer.Tint*(layer.Glow*(1+.2f*Mathf.Sin(t*layer.Pulse*Mathf.PI*2)));tint.a=layer.Tint.a;
                Texture tex=layer.Texture;Rect uv=new Rect(0,0,1,1);
                if(layer.Sprite)
                {
                    tex=layer.Sprite.texture;var dim=new Vector2(tex.width,tex.height);
                    uv=new Rect(layer.Sprite.rect.position/dim,layer.Sprite.rect.size/dim);
                }
                else if(!tex && layer.Material)tex=layer.Material.mainTexture;
                TextureOnDisc(MapMagic(c,radius,layer.Offset),layer.Size*radius,layer.Angle+t*layer.Speed,tex,tint,uv);
                if(layer.Speed!=0 || layer.Pulse>0)Repaint();
            }
            if(circle)
            {
                MagicStroke(c,radius,circle.Boundary,MagicBlue);
                MagicStroke(c,radius,circle.Blocked,Color.red);
            }
            if(build)DrawPlacements(build,circle,rect,radius,!spell);
            if(spell)MagicTransport(spell);
            magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
            if(spell)DrawSpellTools(spell);
            else if(build)DrawStock(build,circle);
            else if(circle)EditorGUILayout.HelpBox("归一化半径为 1，中心为 (0, 0)。蓝线是边界，红线是禁区。",MessageType.Info);
            EditorGUILayout.EndScrollView();
        }
        void ChangeMagicOrder(MagicCircleBuild b,MagicCircleDefinition c,MagicOrder order)
        {
            var keep=new List<RunePlacement>();var removed=new List<string>();
            foreach(var g in b.Groups)
            {
                keep.Add(g);
                var why=MagicLayout.Check(c,order,keep.ToArray(),Stock);
                if(why!=null){keep.RemoveAt(keep.Count-1);removed.Add(why);}
            }
            if(b.Groups.Length>0 && !EditorUtility.DisplayDialog("切换为"+order,
                $"每组占用 {(int)order} 枚，保留 {keep.Count} 组，返还 {removed.Count} 组\n"+string.Join("\n",removed),"应用","取消"))return;
            MagicChange(b,"更改整阵对称",()=>{b.Groups=keep.ToArray();b.Order=order;});
            magicPending=null;magicGroup=-1;magicDrag=false;
        }
        void DrawStock(MagicCircleBuild b,MagicCircleDefinition c)
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                magicInfiniteStock=GUILayout.Toggle(magicInfiniteStock,"无限库存");
                if(MagicButton("随机库存"))foreach(var a in MagicList(typeof(RuneDefinition)))magicStock[(RuneDefinition)a]=UnityEngine.Random.Range(0,21);
                if(MagicButton("模拟背包"))magicSimulate=!magicSimulate;
            }
            int n=(int)b.Order;
            var error=MagicLayout.Check(c,b.Order,b.Groups,Stock);
            GUILayout.Label(error??$"{b.Groups.Length} 组 · 占用 {b.Groups.Length*n} 枚 · 默认 ×{n}");
            if(magicGroup>=0 && magicGroup<b.Groups.Length)
            {
                var g=b.Groups[magicGroup];
                if(g.Rune && MagicButton($"移除 {g.Rune.Label}  ·  返还 {n} 枚"))RemoveGroup(b,magicGroup);
            }
            foreach(RuneDefinition r in MagicList(typeof(RuneDefinition)))
            {
                if(!r || r.Kind==RuneClass.专属 && (!c || c.Faction!=r.Faction))continue;
                bool used=b.Groups.Any(g=>g.Rune==r);
                if(magicSimulate)
                {
                    magicStock[r]=Mathf.Clamp(EditorGUILayout.IntField(r.Label,magicStock.TryGetValue(r,out int m)?m:3),used?n:0,999);
                    continue;
                }
                if(used || Stock(r)<n)continue;
                var row=GUILayoutUtility.GetRect(20,26,GUILayout.ExpandWidth(true));
                if(GUI.Button(row,(magicPending==r?"◆ ":"")+r.Label+"    "+r.Kind+"     "+Stock(r)+" 枚",WorkbenchChrome.Standard))
                {magicPending=r;magicGroup=-1;}
                if(Event.current.type==EventType.MouseDrag && row.Contains(Event.current.mousePosition))
                {
                    DragAndDrop.PrepareStartDrag();DragAndDrop.objectReferences=new UnityEngine.Object[]{r};
                    DragAndDrop.StartDrag(r.Label);Event.current.Use();
                }
            }
        }
        void RemoveGroup(MagicCircleBuild b,int index)
        {
            MagicChange(b,"移除符文组",()=>b.Groups=b.Groups.Where((_,i)=>i!=index).ToArray());
            magicGroup=-1;magicDrag=false;
        }
        void DrawPlacements(MagicCircleBuild b,MagicCircleDefinition c,Rect rect,float radius,bool edit)
        {
            var e=Event.current;int n=(int)b.Order;
            var center=rect.center;var mouse=e.mousePosition;
            var pos=(mouse-center)/radius;pos.y=-pos.y;
            bool over=edit && rect.Contains(mouse);
            bool drop=over && e.type is EventType.DragUpdated or EventType.DragPerform;
            if(drop && DragAndDrop.objectReferences.FirstOrDefault() is RuneDefinition rune)
            {
                magicPending=rune;magicGroup=-1;DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
            }
            int hit=-1,copy=0;
            void Paint(RunePlacement g,int i,Color tint)
            {
                var shape=MagicLayout.Polygon(g,i,n);
                if(g.Rune.Icon)
                {
                    var axis=MagicLayout.Copy(MagicLayout.Rotate(Vector2.right,g.Angle),i,n);
                    TextureOnDisc(MapMagic(center,radius,MagicLayout.Copy(g.Position,i,n)),Vector2.one*radius*g.Rune.Radius,
                        Mathf.Atan2(axis.y,axis.x)*Mathf.Rad2Deg,g.Rune.Icon,g.Rune.Tint,(i&1)==0?new Rect(0,0,1,1):new Rect(0,1,1,-1));
                }
                MagicStroke(center,radius,shape,tint,2);
            }
            for(int j=0;j<b.Groups.Length;j++)
            {
                var g=b.Groups[j];if(!g.Rune)continue;
                for(int i=0;i<n;i++)
                {
                    Paint(g,i,j==magicGroup?MagicBlue:MagicGold*g.Rune.Tint);
                    if(over && MagicLayout.Contains(MagicLayout.Polygon(g,i,n),pos)){hit=j;copy=i;}
                }
            }
            if(!edit)return;
            if(over && e.type==EventType.MouseDown && !magicPending)
            {
                if(e.button==1 && hit>=0)RemoveGroup(b,hit);
                else if(e.button==0){magicGroup=hit;magicCopy=copy;magicDrag=false;magicGrab=hit>=0;}
                e.Use();
            }
            if(magicGrab && e.type==EventType.MouseDrag)magicDrag=true;
            if(over && e.type==EventType.ScrollWheel && hit>=0)
            {
                var test=b.Groups.ToArray();test[hit].Angle+=e.delta.y*3*((copy&1)==0?1:-1);
                magicMessage=MagicLayout.Check(c,b.Order,test,Stock);
                if(magicMessage==null)MagicChange(b,"旋转符文",()=>b.Groups=test);
                e.Use();
            }
            if(over && (magicPending || magicDrag && magicGroup>=0 && magicGroup<b.Groups.Length))
            {
                var test=b.Groups.ToList();
                if(magicPending)test.Add(new RunePlacement{Rune=magicPending});
                int index=magicPending?test.Count-1:magicGroup;
                var g=test[index];g.Position=MagicLayout.Copy(pos,magicPending?0:magicCopy,n,true);test[index]=g;
                string error=MagicLayout.Check(c,b.Order,test.ToArray(),Stock);
                for(int i=0;i<n;i++)Paint(g,i,error==null?Color.green:Color.red);
                if(drop || e.type==EventType.MouseDrag || e.type==EventType.MouseMove)Repaint();
                if(drop && e.type==EventType.DragPerform || magicPending && e.type==EventType.MouseDown || magicDrag && e.type==EventType.MouseUp)
                {
                    if(drop)DragAndDrop.AcceptDrag();
                    if(e.button!=1 && error==null)
                    {
                        MagicChange(b,"摆放符文组",()=>b.Groups=test.ToArray());
                        magicGroup=index;
                    }
                    magicMessage=error;magicPending=null;magicDrag=false;e.Use();
                }
                else if(drop || e.type==EventType.MouseDrag)e.Use();
            }
            if(e.rawType==EventType.MouseUp)magicGrab=magicDrag=false;
        }
    }
}
