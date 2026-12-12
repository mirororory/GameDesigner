using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        int spellModuleTab=-1;
        SpellActorKind spellSubject;
        float spellX,spellPitch=30,spellZoom=1;
        bool spellLoop,spellGuides=true;
        Action<Vector3> moveSpellPoint;
        Vector3 spellHandleStart,spellScreenX,spellScreenY;
        Vector2 spellMouse;
        int spellUndo;

        void DrawSpellSlots(SpellDefinition spell)
        {
            using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var role=(SpellActorKind)EditorGUILayout.EnumPopup(spellSubject,EditorStyles.toolbarPopup,GUILayout.Width(74));
                if(role!=spellSubject){spellSubject=role;magicCursor=0;DisposeMagicPreview();}
                spellGuides=GUILayout.Toggle(spellGuides,"辅助线",EditorStyles.toolbarButton);
                if(GUILayout.Button("俯视",EditorStyles.toolbarButton)){magicYaw=0;spellPitch=86;magicClose=false;}
                if(GUILayout.Button("复位",EditorStyles.toolbarButton)){magicYaw=0;spellPitch=30;spellZoom=1;magicClose=false;}
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{magicCursor:0.00} s   {Mathf.RoundToInt(magicCursor*60)} 帧",EditorStyles.miniLabel);
            }
            int tab=GUILayout.Toolbar(spellModuleTab+1,new[]{"属性","施法","生成","运动","判定","表现"})-1;
            if(tab!=spellModuleTab){spellModuleTab=tab;magicInspectorScroll=Vector2.zero;}
        }

        void DrawModuleInspector(SpellDefinition spell)
        {
            int slot=spellModuleTab;
            var module=spell.Modules.Modules[slot];
            var type=SpellModuleCatalog.Slots[slot];
            void Assign(ScriptableObject value)=>MagicChange(spell,"装配法术模块",()=>
            {
                if(value)spell.Modules.Set((SpellModuleDefinition)value);
                else spell.Modules.Clear(slot);
            });
            EditorGUILayout.LabelField(SpellModuleCatalog.Titles[slot]+"模块",EditorStyles.boldLabel);
            var chosen=EditorGUILayout.ObjectField(module,type,false) as SpellModuleDefinition;
            if(chosen!=module)Assign(chosen);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(MagicButton("新建并绑定"))MagicCreate(type,null,Assign);
                if(module && MagicButton("独立副本"))MagicCreate(module.GetType(),module,Assign);
                if(module && MagicButton("查引用"))FindUsage(module);
            }
            if(!module){EditorGUILayout.HelpBox("使用默认值，可从项目拖入模块。",MessageType.Info);return;}
            EditorGUILayout.LabelField("编辑共享模块会影响所有引用它的法术",EditorStyles.miniLabel);
            using var scroll=new EditorGUILayout.ScrollViewScope(magicInspectorScroll);
            magicInspectorScroll=scroll.scrollPosition;
            var draft=WorkbenchDocumentStore.Edit(module);
            using var so=new SerializedObject(draft);
            var p=so.GetIterator();
            bool children=true;
            while(p.NextVisible(children))
            {
                children=false;
                if(p.propertyPath!="m_Script")EditorGUILayout.PropertyField(p,true);
            }
            if(so.ApplyModifiedProperties())WorkbenchDocumentStore.Notify();
            if(draft.Check() is string error)EditorGUILayout.HelpBox(error,MessageType.Warning);
        }

        void SpellHandles(SpellDefinition s,Rect rect)
        {
            var e=Event.current;
            int id=GUIUtility.GetControlID("SpellHandles".GetHashCode(),FocusType.Passive);
            if(GUIUtility.hotControl==id && moveSpellPoint!=null)
            {
                if(e.type==EventType.MouseDrag)
                {
                    Vector2 delta=e.mousePosition-spellMouse;
                    moveSpellPoint(spellHandleStart+spellScreenX*delta.x+spellScreenY*delta.y);
                    e.Use();Repaint();
                }
                else if(e.rawType==EventType.MouseUp)
                {
                    moveSpellPoint=null;GUIUtility.hotControl=0;Undo.CollapseUndoOperations(spellUndo);e.Use();
                }
                return;
            }
            if(rect.Contains(e.mousePosition))
            {
                if(e.type==EventType.MouseDrag && e.button==1)
                {
                    magicYaw+=e.delta.x*.55f;spellPitch=Mathf.Clamp(spellPitch+e.delta.y*.4f,6,87);e.Use();Repaint();
                }
                if(e.type==EventType.ScrollWheel)
                {
                    spellZoom=Mathf.Clamp(spellZoom*Mathf.Exp(e.delta.y*.09f),.22f,4);e.Use();Repaint();
                }
                SpellDrop(s,magicCursor);
            }
            if(!spellGuides || magicClose || magicPreview?.Stats==null || e.type is not (EventType.Repaint or EventType.MouseDown))return;
            var cam=magicPreview.Camera;
            var stats=magicPreview.Stats;
            var r=stats.Recipe;
            bool player=spellSubject==SpellActorKind.玩家;
            var anchor=magicPreview.target;
            Vector3 feet=player?Vector3.zero:anchor,target=player?anchor:Vector3.zero;
            var tip=player?magicPreview.Tip:feet+Vector3.up*(spellSubject==SpellActorKind.机关?.3f:1.35f);
            if(tip==Vector3.zero)tip=feet+Vector3.up*1.5f;
            var motion=s.Modules.Motion?WorkbenchDocumentStore.Edit(s.Modules.Motion):null;
            var emission=s.Modules.Emission?WorkbenchDocumentStore.Edit(s.Modules.Emission):null;
            Vector2 Map(Vector3 v)
            {
                var uv=cam.WorldToViewportPoint(v);
                return new Vector2(rect.width*uv.x,rect.height*(1-uv.y));
            }
            GUI.BeginClip(rect);
            try
            {
                void Line(Color color,int n,Func<float,Vector3> sample)
                {
                    if(e.type!=EventType.Repaint)return;
                    var points=new Vector3[n+1];
                    for(int i=0;i<=n;i++)points[i]=Map(sample(i/(float)n));
                    var old=Handles.color;Handles.color=color;Handles.DrawAAPolyLine(1.6f,points);Handles.color=old;
                }
                void Circle(Vector3 center,float radius,Color color)=>Line(color,64,t=>center+Quaternion.AngleAxis(360*t,Vector3.up)*Vector3.right*radius);
                void Point(Vector3 world,string name,Color color,Action<Vector3> move,bool vertical=false)
                {
                    Vector2 p=Map(world);
                    if(e.type==EventType.Repaint)
                    {
                        if(name=="落点")spellTargetForCheck=GUIUtility.GUIToScreenPoint(p)-guiOrigin;
                        Ring(p,5,color,16);EditorGUI.DrawRect(new Rect(p.x-2,p.y-2,4,4),color);
                        GUI.Label(new Rect(p.x+7,p.y-10,108,20),name,EditorStyles.whiteMiniLabel);
                    }
                    if(e.type!=EventType.MouseDown || e.button!=0 || Vector2.Distance(e.mousePosition,p)>10)return;
                    Vector3 screenX=cam.transform.right*(2*cam.orthographicSize*cam.aspect/rect.width);
                    Vector3 screenY=-cam.transform.up*(2*cam.orthographicSize/rect.height);
                    Vector3 Ground(Vector3 d)=>d-cam.transform.forward*(d.y/cam.transform.forward.y);
                    spellScreenX=vertical?Vector3.zero:Ground(screenX);
                    spellScreenY=vertical?-Vector3.up*screenY.magnitude/Mathf.Max(.15f,cam.transform.up.y):Ground(screenY);
                    moveSpellPoint=move;spellMouse=e.mousePosition;spellHandleStart=world;magicPlay=false;
                    Undo.IncrementCurrentGroup();spellUndo=Undo.GetCurrentGroup();GUIUtility.hotControl=id;e.Use();
                }
                var route=SpellRouting.Route(stats,feet,tip,target,Vector2.zero,magicHold,v=>new Vector3(v.x,0,v.z));
                bool orbit=r.Path is SpellTrajectory.环绕 or SpellTrajectory.旋转扩散;
                if(motion && r.Path==SpellTrajectory.自由曲线)
                    for(int i=0;i<motion.Curve.Length;i++)
                    {
                        int k=i;
                        Point(route.From+route.Facing*motion.Curve[k],"P"+k,MagicGold,
                            p=>MagicChange(motion,"调整路径",()=>motion.Curve[k]=Quaternion.Inverse(route.Facing)*(p-route.From)),e.shift);
                    }
                if(emission && r.Pattern==SpellPattern.自定点)
                    for(int i=0;i<emission.Points.Length;i++)
                    {
                        int k=i;
                        Vector2 v=emission.Points[k];var center=r.Origin is SpellOrigin.杖尖 or SpellOrigin.施法者?route.From:target;
                        Point(center+route.Facing*new Vector3(v.x,0,v.y)*stats.Area,"点 "+(i+1),MagicGold,p=>
                        {
                            var local=Quaternion.Inverse(route.Facing)*(p-center)/stats.Area;
                            MagicChange(emission,"调整生成位置",()=>emission.Points[k]=new Vector2(local.x,local.z));
                        });
                    }
                Point(anchor,player?"落点":"施法位置",MagicBlue,p=>
                {
                    p=Vector3.ClampMagnitude(p,s.Range);spellX=p.x;magicDistance=p.z;
                    DisposeMagicPreview();
                });
                if(orbit && motion)
                {
                    Circle(route.Center,r.Orbit,MagicBlue);Circle(route.Center,r.Orbit+r.Expansion,MagicGold);
                    Point(route.Center+Vector3.right*r.Orbit,"环绕",MagicBlue,p=>MagicChange(motion,"环绕半径",()=>motion.Orbit=(p-route.Center).magnitude));
                    if(r.Path==SpellTrajectory.旋转扩散)
                        Point(route.Center-Vector3.right*(r.Orbit+r.Expansion),"扩展",MagicGold,p=>MagicChange(motion,"扩展距离",()=>motion.Expansion=Mathf.Max(0,(p-route.Center).magnitude-r.Orbit)));
                }
                else
                {
                    float factor=s.Area/stats.Area;
                    Circle(target,stats.Area,MagicBlue);
                    Point(target+Vector3.forward*stats.Area,"范围",MagicBlue,p=>MagicChange(s,"调整落区",()=>s.Area=Mathf.Max(.1f,(p-target).magnitude*factor)));
                    if(r.Path==SpellTrajectory.上升 || r.Origin==SpellOrigin.上空)
                        Point(target+Vector3.up*s.Height,"高度",MagicGold,p=>MagicChange(s,"调整高度",()=>s.Height=Mathf.Max(.1f,p.y)),true);
                    if(r.Path==SpellTrajectory.抛物线 && motion)
                        Point(route.At(.5f),"弧高",MagicGold,p=>MagicChange(motion,"调整弧高",()=>motion.ArcHeight=p.y-(route.From.y+route.To.y)*.5f),true);
                }
                int paid=r.Input==SpellInputMode.按住释放?Mathf.Min(stats.Limit,Mathf.FloorToInt((magicHold+.00005f)/stats.Interval)):1;
                int count=r.Count(Mathf.Max(1,paid));
                var random=new System.Random(magicPreview.PlacementSeed);
                for(int i=0;i<Mathf.Min(24,count);i++)
                {
                    var path=SpellRouting.Route(stats,feet,tip,target,r.Offset(i,count,(float)random.NextDouble()),magicHold,v=>new Vector3(v.x,0,v.z));
                    Line(new Color(.4f,.92f,1,.46f),36,path.At);
                }
            }
            finally{GUI.EndClip();}
        }
    }
}
