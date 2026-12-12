using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    // Freeze the full draft graph once per edit. No changes to preview charge or test fits reach source assets.
    internal sealed class StaffPreview : IDisposable
    {
        readonly List<ScriptableObject> owned=new();
        readonly PreviewRenderUtility scene;
        readonly StaffVisual visual;
        internal readonly StaffLoadout Build;
        internal readonly StaffRuntimeState State;
        internal readonly string Error;
        internal readonly GemDefinition Candidate,SourceGem;
        internal readonly SpellDefinition Spell;
        public StaffPreview(ScriptableObject source,GemDefinition candidate,SpellDefinition spell)
        {
            var map=MagicDocuments.Capture(source,candidate,spell).Restore(owned);
            var copy=map[source];
            SourceGem=candidate;
            Candidate=candidate?(GemDefinition)map[candidate]:null;
            Spell=spell?(SpellDefinition)map[spell]:null;
            Build=copy as StaffLoadout;
            if(!Build)
            {
                Build=ScriptableObject.CreateInstance<StaffLoadout>();
                owned.Add(Build);Build.Staff=(StaffDefinition)copy;
            }
            Error=GemCompatibilityResolver.Validate(Build);
            if(Error!=null)return;
            State=new StaffRuntimeState(Build);
            scene=new PreviewRenderUtility();
            scene.lights[0].transform.rotation=Quaternion.Euler(40,-45,0);
            scene.lights[0].intensity=1.45f;
            scene.lights[1].transform.rotation=Quaternion.Euler(25,145,0);
            scene.lights[1].intensity=1;
            var camera=scene.camera;
            camera.orthographic=true;camera.nearClipPlane=.01f;camera.farClipPlane=50;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.036f,.063f,.087f);
            var root=EditorUtility.CreateGameObjectWithHideFlags("配装",HideFlags.HideAndDontSave);
            scene.AddSingleGO(root);
            visual=new StaffVisual(root.transform,Build.Staff,Build);
            visual.Root.localRotation=Quaternion.Euler(0,90,0);
            visual.Root.localPosition=Vector3.left*(Build.Staff.Length*.5f);
            visual.Update(State,.23f);
        }
        internal void Draw(Rect rect,float angle)
        {
            if(Event.current.type!=EventType.Repaint || rect.width<2 || rect.height<2 || visual==null)return;
            var camera=scene.camera;
            camera.orthographicSize=Build.Staff.Length*rect.height/(rect.width*1.56f);
            var rotation=Quaternion.Euler(angle,0,0);
            camera.transform.SetPositionAndRotation(rotation*Vector3.back*6,rotation);
            scene.BeginPreview(rect,GUIStyle.none);
            Texture t;
            try{scene.Render(false,false);}
            finally{t=scene.EndPreview();}
            GUI.DrawTexture(rect,t,ScaleMode.StretchToFill,false);
        }
        public void Dispose()
        {
            visual?.Dispose();scene?.Cleanup();
            foreach(var a in owned)if(a)UnityEngine.Object.DestroyImmediate(a);
        }
    }

    public sealed partial class CombatWorkbench
    {
        StaffPreview staffPreview;
        float staffOrbit=30;
        int staffDrag=-1,staffSlot;
        GemDefinition staffCandidate;
        bool staffAct;
        void DrawStaffCenter(ScriptableObject d,float height)
        {
            if(d is GemDefinition gem)
            {
                var band=GUILayoutUtility.GetRect(1,6,GUILayout.ExpandWidth(true));EditorGUI.DrawRect(band,gem.Color);
                GUILayout.Label($"{gem.Label}    {gem.Family} · {gem.Cut}    {gem.Size*1000:0} mm",EditorStyles.boldLabel);
                GUILayout.Label($"储能 {gem.Capacity:0.#}   注能 {gem.Rate:0.#}/秒   耐久 +{gem.Toughness:0.#}   减磨 {gem.Protection:P0}");
                GUILayout.Label($"稳定 +{gem.Stability:0.#}   回蓝 +{gem.Regen:0.#}/秒   重量 {gem.Mass:0.##} kg");
                GUILayout.Label($"威力 {gem.Bonus.Power:+0.#;-0.#;0}%    节能 {gem.Bonus.Economy:+0.#;-0.#;0}%    加速 {gem.Bonus.Channel:+0.#;-0.#;0}%");
                GUILayout.Label("选择配装进行试镶",EditorStyles.boldLabel);
                magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
                foreach(var b in MagicList(typeof(StaffLoadout)).Cast<StaffLoadout>())
                    if(MagicButton(b.Label)){staffCandidate=(GemDefinition)magicSource;staffAct=false;SelectMagic(b);break;}
                EditorGUILayout.EndScrollView();
                return;
            }
            var build=d as StaffLoadout;
            if(build)
            {
                int mode=GUILayout.Toolbar(staffAct?1:0,new[]{"镶嵌与耐久","持杖试演"});
                if(mode!=(staffAct?1:0)){staffAct=mode==1;DisposeMagicPreview();}
            }
            if(d is StaffPoseProfile or StaffWearProfile || build && staffAct)
            {
                if(!magicSpell)magicSpell=MagicList(typeof(SpellDefinition)).FirstOrDefault() as SpellDefinition;
                EditorGUI.BeginChangeCheck();
                magicSpell=(SpellDefinition)EditorGUILayout.ObjectField("预演法术",magicSpell,typeof(SpellDefinition),false);
                if(EditorGUI.EndChangeCheck()){DisposeMagicPreview();magicCursor=0;}
                if(!magicSpell)return;
                var spell=WorkbenchDocumentStore.Edit(magicSpell);
                var area=GUILayoutUtility.GetRect(1,Mathf.Max(110,height*.54f),GUILayout.ExpandWidth(true));
                DrawMagicPreview(spell,area);
                MagicTransport(spell);
                if(magicPreview?.Equipment is StaffRuntimeState tool)
                {
                    var stats=magicPreview.Stats;
                    GUILayout.Label($"{tool.Staff.Label}    {tool.Mass:0.##} kg    储能 {tool.Stored:0.#}    耐久 {tool.Remaining:0.##}");
                    GUILayout.Label($"起手 {stats.Raise:0.##} 秒    收招 {stats.Recover:0.##} 秒    每档磨损 {stats.StepWear*tool.WearFactor:0.###}");
                }
                else GUILayout.Label("请选择带法杖配装的法术");
                if(build && MagicButton("将配装绑定至「"+spell.Label+"」草稿"))
                {
                    MagicChange(spell,"绑定配装",()=>spell.Loadout=(StaffLoadout)magicSource);
                    SelectMagic(magicSpell);
                }
                return;
            }
            if(staffPreview!=null && staffPreview.SourceGem!=staffCandidate)
            {
                staffPreview.Dispose();staffPreview=null;
            }
            staffPreview??=new StaffPreview(magicSource,staffCandidate,build?magicSpell:null);
            var view=staffPreview;
            var s=build?view.Build.Staff:(StaffDefinition)d;
            if(view.Error!=null)EditorGUILayout.HelpBox(view.Error,MessageType.Warning);
            if(!s)return;
            GUILayout.Label($"{s.Label}   {s.Length:0.##} m   {s.Mass:0.##} kg   {s.Surface}   {s.Sockets.Length} 孔",EditorStyles.boldLabel);
            var rect=GUILayoutUtility.GetRect(1,Mathf.Clamp(height*.32f,120,280),GUILayout.ExpandWidth(true));
            view.Draw(rect,staffOrbit);
            if(view.Error==null)StaffHandles(rect,s,build);
            staffOrbit=EditorGUILayout.Slider("环绕视角",staffOrbit,-180,180);
            magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
            if(!build)
            {
                var staffSource=(StaffDefinition)magicSource;
                GUILayout.Label("拖动上方孔位及下方主握、副握、重心标记，右侧可调径向偏移。",EditorStyles.wordWrappedMiniLabel);
                if(MagicButton("＋ 添加镶嵌孔"))MagicChange(s,"添加镶嵌孔",()=>
                    s.Sockets=s.Sockets.Append(new StaffSocketDefinition{Along=.9f-.05f*(s.Sockets.Length%10),Priority=s.Sockets.Length}).ToArray());
                if(s.Pose && MagicButton("查看握姿 · "+s.Pose.Label))SelectMagic(s.Pose);
                if(MagicButton("创建此杖的配装"))MagicCreate(typeof(StaffLoadout),null,a=>
                {
                    var b=(StaffLoadout)a;b.Staff=staffSource;
                    b.Slots=new StaffSlot[s.Sockets.Length];EditorUtility.SetDirty(b);AssetDatabase.SaveAssetIfDirty(b);
                });
            }
            else DrawSockets(build,view);
            EditorGUILayout.EndScrollView();
        }
        void StaffHandles(Rect r,StaffDefinition s,StaffLoadout build)
        {
            var e=Event.current;
            float zero=r.x+r.width*.11f,span=r.width*.78f;
            void Handle(int id,float along,string label,bool top)
            {
                float x=zero+along*span,y=top?r.y+6+(id%2)*22:r.yMax-26-(id%2)*22;
                var mark=new Rect(x-19,y,38,20);
                var color=top && build && staffSlot==id-3?MagicGold:MagicBlue;
                EditorGUI.DrawRect(new Rect(x,Mathf.Min(y+10,r.center.y),1,Mathf.Abs(y+10-r.center.y)),color);
                EditorGUI.DrawRect(mark,color*.74f);
                GUI.Label(mark,label,new GUIStyle(EditorStyles.whiteMiniLabel){alignment=TextAnchor.MiddleCenter});
                if(top && build && mark.Contains(e.mousePosition) && e.type is EventType.DragUpdated or EventType.DragPerform &&
                    DragAndDrop.objectReferences.FirstOrDefault() is GemDefinition stone)
                {
                    DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
                    if(e.type==EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        staffSlot=id-3;staffCandidate=stone;
                        magicMessage="已选择试镶宝石，请核对适配结果后装入";
                    }
                    e.Use();
                }
                if(e.type==EventType.MouseDown && mark.Contains(e.mousePosition))
                {
                    if(!build)staffDrag=id;
                    else if(top)staffSlot=id-3;
                    e.Use();
                }
            }
            for(int i=0;i<s.Sockets.Length;i++)Handle(i+3,s.Sockets[i].Along,(i+1).ToString(),true);
            Handle(0,s.Grip,"主握",false);Handle(1,s.Balance,"重心",false);Handle(2,s.Support,"副握",false);
            if(e.type==EventType.MouseDrag && staffDrag>=0 && !build)
            {
                float t=Mathf.Clamp01((e.mousePosition.x-zero)/span);
                MagicChange(s,"移动杖身标记",()=>{
                    if(staffDrag==0)s.Grip=t;else if(staffDrag==1)s.Balance=t;else if(staffDrag==2)s.Support=t;
                    else if(staffDrag-3<s.Sockets.Length)s.Sockets[staffDrag-3].Along=t;
                });
                e.Use();
            }
            if(e.rawType==EventType.MouseUp)staffDrag=-1;
        }
        void DrawSockets(StaffLoadout b,StaffPreview preview)
        {
            var s=preview.Build.Staff;var state=preview.State;
            GUILayout.Label("点击孔位或拖入宝石试镶，储能石右侧数字为初始法力。",EditorStyles.wordWrappedMiniLabel);
            if(b.Slots.Length!=s.Sockets.Length && MagicButton("同步孔数（移除越界宝石）"))
                MagicChange(b,"同步孔数",()=>Array.Resize(ref b.Slots,s.Sockets.Length));
            if(s.Sockets.Length==0)return;
            staffSlot=Mathf.Clamp(staffSlot,0,s.Sockets.Length-1);
            void Set(int i,GemDefinition gem,float charge)
            {
                var draft=gem?WorkbenchDocumentStore.ExistingDraft(gem)??gem:null;
                if(!s.Sockets[i].Fits(draft)){magicMessage="孔径或切型不符，无法镶嵌";return;}
                MagicChange(b,"调整镶嵌",()=>{
                    if(b.Slots.Length<=i)Array.Resize(ref b.Slots,s.Sockets.Length);
                    b.Slots[i]=new StaffSlot{Gem=gem,Charge=charge};
                });
            }
            for(int i=0;i<s.Sockets.Length;i++)
            {
                var socket=s.Sockets[i];var current=b.At(i);
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Toggle(i==staffSlot,$"{i+1} · {(socket.Universal?"通用":socket.Preferred.ToString())}",EditorStyles.miniButton,GUILayout.Width(72)))staffSlot=i;
                    var gem=(GemDefinition)EditorGUILayout.ObjectField(current,typeof(GemDefinition),false,GUILayout.MinWidth(68));
                    if(current!=gem)Set(i,gem,0);
                    if(current && state!=null)
                    {
                        var fit=state.Fits[i];
                        GUILayout.Label($"{fit.Label} {fit.Score:0}  ×{fit.Power:0.##}",GUILayout.Width(111));
                        if(state.Capacity[i]>0)
                        {
                            float amount=EditorGUILayout.FloatField(b.Slots[i].Charge,GUILayout.Width(48));
                            if(amount!=b.Slots[i].Charge)Set(i,current,Mathf.Clamp(amount,0,state.Capacity[i]));
                        }
                    }
                }
            }
            if(state==null || staffPreview==null)return;
            GUILayout.Label($"储能 {state.Stored:0.#} / {state.MaxEnergy:0.#}     耐久 {state.Remaining:0.#} / {state.MaxDurability:0.#}     磨损 ×{state.WearFactor:0.##}");
            float condition=EditorGUILayout.Slider("初始耐久",b.Condition,0,1);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(MagicButton("修复"))condition=1;
                if(MagicButton("损坏"))condition=0;
                void Fill(float fraction)
                {
                    state.Reset(b.Condition,fraction);
                    MagicChange(b,"设置储能",()=>{foreach(int i in state.Order)if(i<b.Slots.Length)b.Slots[i].Charge=state.Energy[i];});
                }
                if(MagicButton("充满"))Fill(1);
                if(MagicButton("排空"))Fill(0);
            }
            if(condition!=b.Condition)MagicChange(b,"调整耐久",()=>b.Condition=condition);
            if(staffPreview==null)return;
            var selected=s.Sockets[staffSlot];
            GUILayout.Label($"试镶至 {staffSlot+1} 号孔    ≤ {selected.Size*1000:0} mm    {(selected.Cuts.Length==0?"不限切型":string.Join(" / ",selected.Cuts))}",EditorStyles.boldLabel);
            staffCandidate=(GemDefinition)EditorGUILayout.ObjectField("候选宝石",staffCandidate,typeof(GemDefinition),false);
            if(!staffCandidate || staffCandidate!=preview.SourceGem || !preview.Candidate)return;
            var candidate=preview.Candidate;
            if(!selected.Fits(candidate)){EditorGUILayout.HelpBox("孔径或切型不符",MessageType.Warning);return;}
            var copy=preview.Build;
            var saved=copy.Slots;
            var before=preview.Spell?new SpellStats(preview.Spell,state):null;
            StaffRuntimeState trial;
            try
            {
                copy.Slots=new StaffSlot[s.Sockets.Length];Array.Copy(saved,copy.Slots,Math.Min(saved.Length,copy.Slots.Length));
                copy.Slots[staffSlot]=new StaffSlot{Gem=candidate};
                trial=new StaffRuntimeState(copy);
                var fit=trial.Fits[staffSlot];
                EditorGUILayout.HelpBox($"{fit.Label}  {fit.Score:0} 分    增益 ×{fit.Power:0.##}    单孔磨损 ×{fit.Wear:0.##}\n容量 {state.MaxEnergy:0.#} → {trial.MaxEnergy:0.#}    耐久上限 {state.MaxDurability:0.#} → {trial.MaxDurability:0.#}    额外耗蓝 {trial.ExtraCost:P0}",
                    fit.Rank<=1?MessageType.Warning:MessageType.Info);
                if(before!=null)
                {
                    var after=new SpellStats(preview.Spell,trial);
                    GUILayout.Label($"{preview.Spell.Label} · 首档威力 {before.Damage(1):0.#} → {after.Damage(1):0.#}    法力 {before.Cost:0.##} → {after.Cost:0.##}",EditorStyles.wordWrappedLabel);
                    GUILayout.Label($"凝聚 {before.Interval:0.###} → {after.Interval:0.###} 秒    磨损 ×{state.WearFactor:0.##} → ×{trial.WearFactor:0.##}",EditorStyles.wordWrappedLabel);
                }
            }
            finally{copy.Slots=saved;}
            if(MagicButton("装入 "+candidate.Label))Set(staffSlot,staffCandidate,0);
        }
    }
}
