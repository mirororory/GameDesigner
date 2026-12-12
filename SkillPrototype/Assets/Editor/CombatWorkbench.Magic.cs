using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Object=UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        static readonly Type[] MagicTypes=new[]{typeof(SpellDefinition),typeof(MagicCircleBuild),typeof(MagicCircleDefinition),
            typeof(MagicCircleStyle),typeof(RuneDefinition),typeof(MagicEffectDefinition),typeof(SkillStatusDefinition),
            typeof(MagicFactionDefinition),typeof(MagicAffinityTable),typeof(MagicReactionDefinition),typeof(WeaponActionSet),typeof(SkillDefinition),
            typeof(StaffDefinition),typeof(GemDefinition),typeof(StaffLoadout),typeof(StaffPoseProfile),typeof(StaffWearProfile)}.Concat(SpellModuleCatalog.Types).ToArray();
        static readonly string[] MagicTabs=new[]{"法术","构筑","阵底","样式","符文","效果","Buff","阵营","克制","反应","装备","技能","法杖","宝石","镶嵌","握姿","磨损"}.Concat(SpellModuleCatalog.Types.Select(type=>
                Array.IndexOf(SpellModuleCatalog.Slots,type) is int i && i>=0?SpellModuleCatalog.Titles[i]:type.Name)).ToArray();
        [SerializeField] ScriptableObject magicSource;
        [SerializeField] int magicTab;
        [SerializeField] SpellDefinition magicSpell;
        [SerializeField] SkillDefinition magicSkill;
        [SerializeField] MagicFactionDefinition magicDefense;
        [SerializeField] bool magicSimulate,magicInfinite,magicEnemies;
        [SerializeField] float magicMaxMana,magicMana=100,magicHold=2,magicDistance=5;
        [SerializeField] int magicSeed=1;
        Vector2 magicLibraryScroll,magicInspectorScroll,magicToolsScroll;
        string magicSearch="",magicMessage="";
        int magicCompact;
        bool magicBatch;
        readonly List<ScriptableObject> magicSelection=new();
        readonly Stack<ScriptableObject> magicBack=new();
        readonly Dictionary<Type,ScriptableObject[]> magicLists=new();
        double magicRefresh;
        [MenuItem("Blade Lab/魔法阵与法术")]
        internal static void OpenMagicWorkbench()=>GetWorkbench().OpenMagic();
        void OpenMagic(ScriptableObject source=null)
        {
            magicLists.Clear();
            if(!source && !magicSource)source=MagicList(typeof(SpellDefinition)).FirstOrDefault();
            if(source) SelectMagic(source);
            OpenFloatingTool(FloatTool.Magic);Focus();
        }
        ScriptableObject[] MagicList(Type type)
        {
            if(EditorApplication.timeSinceStartup>magicRefresh){magicRefresh=EditorApplication.timeSinceStartup+3;magicLists.Clear();}
            if(!magicLists.TryGetValue(type,out var list))
                magicLists[type]=list=WorkbenchAssetCatalog.FindActive("t:"+type.Name)
                    .Select(id=>AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(id)))
                    .Where(a=>a && type.IsInstanceOfType(a)).OrderBy(a=>a.name).ToArray();
            return list;
        }
        void SelectMagic(ScriptableObject source,bool remember=true)
        {
            if(!source)return;
            int tab=Array.IndexOf(MagicTypes,source.GetType());if(tab<0)return;
            if(magicSource && source!=magicSource && remember)magicBack.Push(magicSource);
            DisposeMagicPreview();magicPlay=false;magicCursor=0;
            magicSource=source;magicTab=tab;magicMessage=magicSearch="";
            magicInspectorScroll=magicToolsScroll=Vector2.zero;
            magicSelection.Clear();magicSelection.Add(source);magicBatch=false;
            magicGroup=-1;magicPending=null;magicVertex=-1;staffDrag=-1;staffSlot=0;
            if(source is StaffLoadout && !magicSpell)magicSpell=MagicList(typeof(SpellDefinition)).FirstOrDefault() as SpellDefinition;
            if(source is SkillDefinition skill){magicSkill=skill;magicSpell=WorkbenchDocumentStore.Edit(skill).Spell;}
            if(source is SpellDefinition spell)
            {
                magicSpell=spell;magicMaxMana=0;spellModuleTab=-1;
                magicSkill=MagicList(typeof(SkillDefinition)).Cast<SkillDefinition>().FirstOrDefault(s=>(WorkbenchDocumentStore.ExistingDraft(s)??s).Spell==spell);
            }
            GUI.FocusControl(null);
            Repaint();
        }
        static string MagicLabel(ScriptableObject a)=>a is MagicAsset m?m.Label:a.name;
        static bool MagicButton(string label,float width=0)=>width>0?GUILayout.Button(label,WorkbenchChrome.Standard,GUILayout.Width(width)):GUILayout.Button(label,WorkbenchChrome.Standard);
        void MagicCreate(Type type,ScriptableObject copy=null,Action<ScriptableObject> bind=null)
        {
            string label=copy?copy.name+" 副本":"新建"+MagicTabs[Array.IndexOf(MagicTypes,type)];
            var owner=magicSource;
            EditorApplication.delayCall+=()=>
            {
                if(!this)return;
                string path=EditorUtility.SaveFilePanelInProject(label,label,"asset","保存魔法内容",MagicExamples.Ensure(type.Name));
                if(string.IsNullOrEmpty(path))return;
                var a=copy?Instantiate(WorkbenchDocumentStore.Edit(copy)):CreateInstance(type);
                a.hideFlags=HideFlags.None;a.name=System.IO.Path.GetFileNameWithoutExtension(path);
                if(a is MagicAsset m)m.Title=a.name;
                if(a is MagicFactionDefinition faction)faction.Id=Guid.NewGuid().ToString("N");
                if(a is SkillStatusDefinition state)state.Key=Guid.NewGuid().ToString("N");
                if(a is SkillDefinition skill){skill.Id=Guid.NewGuid().ToString("N");skill.DisplayName=a.name;}
                AssetDatabase.CreateAsset(a,AssetDatabase.GenerateUniqueAssetPath(path));
                magicLists.Clear();bind?.Invoke(a);
                if(owner) magicSource=owner;
                SelectMagic(a);
            };
        }
        void DrawMagicPanel()
        {
            float width=floatingBodySize.x,height=floatingBodySize.y;
            bool compact=width<820;
            using(new EditorGUILayout.HorizontalScope())
            {
                if(MagicButton("返回",52) && magicBack.Count>0)SelectMagic(magicBack.Pop(),false);
                if(MagicButton("新建",52))MagicCreate(MagicTypes[magicTab]);
                if(magicSource && MagicButton("复制",52))MagicCreate(magicSource.GetType(),magicSource);
                if(MagicButton("保存全部",78))
                {
                    if(WorkbenchDocumentStore.SaveAll(out string err))magicMessage="工作台草稿已保存";
                    else magicMessage=err;
                }
                if(width>620)
                {
                    if(MagicButton("撤销",52))Undo.PerformUndo();
                    if(MagicButton("重做",52))Undo.PerformRedo();
                    if(MagicButton("补齐示例",76))EditorApplication.delayCall+=()=>{MagicExamples.Create();magicLists.Clear();OpenMagic();};
                    GUILayout.FlexibleSpace();
                    if(MagicButton("资产管理",80))OpenAssetManagerPanel();
                }
            }
            if(compact)magicCompact=GUILayout.Toolbar(magicCompact,new[]{"内容库","画布与试验","属性"});
            float top=compact?60:32;
            float left=compact?0:Mathf.Clamp(width*.2f,184,265),right=compact?0:Mathf.Clamp(width*.31f,280,440);
            var whole=new Rect(4,top,width-8,Mathf.Max(70,height-top-28));
            if(!compact || magicCompact==0)
                DrawFloatingArea(compact?whole:new Rect(4,top,left-6,whole.height),DrawMagicLibrary);
            if(!compact || magicCompact==2)
                DrawFloatingArea(compact?whole:new Rect(width-right+3,top,right-8,whole.height),DrawMagicInspector);
            if(!compact || magicCompact==1)
                DrawFloatingArea(new Rect(left+4,top,width-left-right-8,whole.height),()=>DrawMagicCenter(width-left-right-8,whole.height));
            GUI.Label(new Rect(8,height-26,width-16,23),new GUIContent(string.IsNullOrEmpty(magicMessage)?
                magicSource is SpellDefinition?"拖动落点与轨道  ·  Shift 拖动曲线点调高度  ·  右键环绕  ·  滚轮缩放  ·  拖入素材装配":"左键拖动  ·  滚轮旋转符文  ·  右键移除整组  ·  双击项目资产进入制作":magicMessage,magicMessage),EditorStyles.miniLabel);
        }
        void DrawMagicLibrary()
        {
            int tab=GUILayout.SelectionGrid(magicTab,MagicTabs,3,EditorStyles.miniButton);
            if(tab!=magicTab)
            {
                magicTab=tab;magicSelection.Clear();magicSearch="";magicBatch=false;
                var first=MagicList(MagicTypes[tab]).FirstOrDefault();
                if(first)SelectMagic(first);
                else magicSource=null;
            }
            magicSearch=EditorGUILayout.TextField(magicSearch,EditorStyles.toolbarSearchField);
            var items=MagicList(MagicTypes[magicTab]);
            magicBatch=EditorGUILayout.ToggleLeft("批量修改同类属性",magicBatch);
            magicLibraryScroll=EditorGUILayout.BeginScrollView(magicLibraryScroll);
            foreach(var a in items)
            {
                if(!a)continue;
                var draft=WorkbenchDocumentStore.ExistingDraft(a)??a;
                var m=draft as MagicAsset;
                string tags=m?string.Join(" ",m.Tags):"";
                if(m is RuneDefinition r)tags+=" "+r.Kind+" "+(r.Faction?r.Faction.Label:"");
                if(m is GemDefinition gem)tags+=" "+gem.Family+" "+gem.Cut;
                var name=MagicLabel(draft);
                if((name+tags+a.name).IndexOf(magicSearch,StringComparison.OrdinalIgnoreCase)<0)continue;
                var row=GUILayoutUtility.GetRect(10,32,GUILayout.ExpandWidth(true));
                bool selected=magicBatch?magicSelection.Contains(a):a==magicSource;
                if(selected)EditorGUI.DrawRect(row,new Color(.13f,.47f,.56f,.45f));
                var icon=new Rect(row.x+4,row.y+5,22,22);
                if(m && m.Icon)GUI.DrawTexture(icon,m.Icon,ScaleMode.ScaleToFit);
                else if(m is RuneDefinition rune)MagicStroke(icon.center,10,rune.Outline,rune.Faction?rune.Faction.Primary:Color.white);
                else EditorGUI.DrawRect(new Rect(row.x+6,row.y+7,4,18),m is GemDefinition g?g.Color:m is MagicFactionDefinition f?f.Primary:new Color(.42f,.78f,.84f));
                if(GUI.Button(new Rect(row.x+30,row.y,row.width-30,32),new GUIContent((WorkbenchDocumentStore.IsDirty(a)?"• ":"")+name,tags),EditorStyles.label))
                {
                    if(!magicBatch)SelectMagic(a);
                    else if(!magicSelection.Remove(a))magicSelection.Add(a);
                }
            }
            if(items.Length==0 && MagicButton("创建示例内容"))EditorApplication.delayCall+=()=>{MagicExamples.Create();magicLists.Clear();OpenMagic();};
            EditorGUILayout.EndScrollView();
        }
        void DrawMagicInspector()
        {
            if(!magicSource)return;
            var draft=WorkbenchDocumentStore.Edit(magicSource);
            if(draft is SpellDefinition assembly && !magicBatch && spellModuleTab>=0)
            {
                if(MagicButton("‹  法术属性    "+assembly.Label))spellModuleTab=-1;
                if(spellModuleTab>=0)
                {
                    DrawModuleInspector(assembly);
                    return;
                }
            }
            EditorGUILayout.LabelField(magicBatch?$"批量修改 {magicSelection.Count} 项":MagicLabel(draft),EditorStyles.boldLabel);
            if(!magicBatch)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(MagicButton("查引用"))FindUsage(magicSource);
                    if(MagicButton("定位")){Selection.activeObject=magicSource;EditorGUIUtility.PingObject(magicSource);}
                    if(MagicButton("放弃改动") && EditorUtility.DisplayDialog("放弃当前草稿",magicSource.name,"放弃","返回"))
                        WorkbenchDocumentStore.Discard(magicSource);
                }
            }
            magicInspectorScroll=EditorGUILayout.BeginScrollView(magicInspectorScroll);
            float old=EditorGUIUtility.labelWidth;EditorGUIUtility.labelWidth=115;
            try
            {
                if(magicBatch && magicSelection.Count==0)return;
                var targets=magicBatch?magicSelection.Where(a=>a).Select(a=>(Object)WorkbenchDocumentStore.Edit(a)).ToArray():new Object[]{draft};
                using var so=new SerializedObject(targets);
                var p=so.GetIterator();
                bool children=true;
                while(p.NextVisible(children))
                {
                    children=false;
                    if(p.propertyPath=="m_Script" || magicBatch && p.name is "Title" or "Key" or "Id" or "DisplayName")continue;
                    if(draft is SpellDefinition && p.name=="Modules")continue;
                    if(draft is MagicCircleBuild && p.name is "Order" or "Groups")continue;
                    using(new EditorGUI.IndentLevelScope(Mathf.Min(3,p.depth)))DrawMagicField(p,draft);
                    children=p.isExpanded && p.propertyType==SerializedPropertyType.Generic;
                }
                if(so.ApplyModifiedProperties())WorkbenchDocumentStore.Notify();
                if(magicBatch)return;
                var error=MagicDocuments.Validate(draft);
                if(error!=null)EditorGUILayout.HelpBox(error,MessageType.Warning);
                if(draft is SpellModuleDefinition && magicSpell && MagicButton("装配至「"+magicSpell.Label+"」"))AttachSpellModule((SpellModuleDefinition)magicSource);
                if(draft is SkillDefinition skill && MagicButton("打开技能与节点图"))ShowSkill((SkillDefinition)magicSource);
            }
            finally{EditorGUIUtility.labelWidth=old;EditorGUILayout.EndScrollView();}
        }
        void DrawMagicField(SerializedProperty p,ScriptableObject draft)
        {
            var t=p.propertyType==SerializedPropertyType.ObjectReference?
                MagicTypes.FirstOrDefault(type=>p.type.Contains("<$"+type.Name+">") || p.type.Contains("<"+type.Name+">")):null;
            if(p.isArray && p.propertyType==SerializedPropertyType.Generic && !magicBatch)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(p,false);
                    if(MagicButton("＋",26)){p.arraySize++;p.isExpanded=true;}
                    using(new EditorGUI.DisabledScope(p.arraySize==0))
                        if(MagicButton("−",26))p.arraySize--;
                }
                return;
            }
            if(t==null || magicBatch)
            {
                EditorGUILayout.PropertyField(p,false);
                return;
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(p,false);
                if(p.objectReferenceValue is ScriptableObject obj && MagicButton("↗",26))EditorApplication.delayCall+=()=>SelectMagic(obj);
                if(MagicButton("＋",26))
                {
                    string path=p.propertyPath;
                    MagicCreate(t,null,a=>
                    {
                        if(!draft)return;
                        using var data=new SerializedObject(draft);
                        var field=data.FindProperty(path);
                        if(field!=null){field.objectReferenceValue=a;data.ApplyModifiedProperties();WorkbenchDocumentStore.Notify();}
                    });
                }
            }
        }
    }
}
