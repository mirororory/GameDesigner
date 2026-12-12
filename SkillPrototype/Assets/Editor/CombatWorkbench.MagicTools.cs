using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        void DrawMagicTable(MagicAffinityTable table)
        {
            var factions=MagicList(typeof(MagicFactionDefinition)).Cast<MagicFactionDefinition>().Where(f=>f).ToArray();
            GUILayout.Label("行 · 法术来源     列 · 防守阵营     1 为中性，0 为免疫",EditorStyles.wordWrappedLabel);
            magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(80);
                foreach(var f in factions)GUILayout.Label(f.Label,GUILayout.Width(62));
            }
            foreach(var a in factions)
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(a.Label,GUILayout.Width(76));
                foreach(var b in factions)
                {
                    var entry=table.Find(a,b);
                    float before=entry?.Damage??1;
                    var color=GUI.backgroundColor;
                    GUI.backgroundColor=before==1?color:before>1?new Color(1,.57f,.4f):MagicBlue;
                    var next=EditorGUILayout.DelayedFloatField(before,GUILayout.Width(62));
                    GUI.backgroundColor=color;
                    if(next!=before && float.IsFinite(next))
                        MagicChange(table,"编辑阵营克制",()=>
                        {
                            if(entry==null){entry=new MagicAffinity{Source=a,Target=b};table.Entries=table.Entries.Append(entry).ToArray();}
                            entry.Damage=Mathf.Max(0,next);
                        });
                }
            }
            EditorGUILayout.EndScrollView();
        }
        void DrawMagicSummary(ScriptableObject d)
        {
            magicToolsScroll=EditorGUILayout.BeginScrollView(magicToolsScroll);
            if(d is MagicFactionDefinition f)
            {
                var box=GUILayoutUtility.GetRect(10,50,GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(box,f.Primary);
                foreach(var type in new[]{typeof(MagicCircleDefinition),typeof(RuneDefinition)})
                    foreach(var a in MagicList(type))
                        if((a is MagicCircleDefinition c && c.Faction==magicSource || a is RuneDefinition r && r.Faction==magicSource) &&
                            MagicButton(MagicLabel(a)))SelectMagic(a);
            }
            if(d is SkillStatusDefinition status)
            {
                GUILayout.Label($"持续 {status.Duration:0.##} 秒    最多 {status.MaxStacks} 层");
                if(MagicButton("添加状态效果"))AddEffect(status);
            }
            if(d is MagicEffectDefinition e)
            {
                if(MagicButton("＋  添加效果规则"))MagicChange(e,"增加效果规则",()=>e.Rules=e.Rules.Append(new MagicRule()).ToArray());
                for(int i=0;i<e.Rules.Length;i++)
                {
                    int index=i;var rule=e.Rules[i];
                    if(rule==null)continue;
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"{rule.When}  →  {rule.Stat}  {rule.Value:0.##}",EditorStyles.wordWrappedLabel);
                        if(MagicButton("删除",54))MagicChange(e,"移除规则",()=>e.Rules=e.Rules.Where((_,j)=>j!=index).ToArray());
                    }
                }
                EditorGUILayout.HelpBox("展开右侧「规则」配置触发条件。常驻修改法术参数，其余事件执行状态、伤害和资源变化。",MessageType.Info);
            }
            if(d is SkillDefinition skill && skill.Spell && MagicButton("查看 "+skill.Spell.Label))SelectMagic(skill.Spell);
            if(d is MagicReactionDefinition reaction && reaction.Effect && MagicButton("编辑反应效果"))SelectMagic(reaction.Effect);
            var path=AssetDatabase.GetAssetPath(magicSource);
            WorkbenchAssetReferences.Request();
            GUILayout.Label("引用此内容的资产",EditorStyles.boldLabel);
            if(WorkbenchAssetReferences.Ready)
                foreach(var entry in WorkbenchAssetReferences.Incoming(path,magicSource))
                    if(MagicButton(entry.Label))entry.Navigate?.Invoke();
            EditorGUILayout.EndScrollView();
        }
        void AddEffect(ScriptableObject owner)
        {
            MagicCreate(typeof(MagicEffectDefinition),null,a=>MagicChange(owner,"绑定新效果",()=>
            {
                using var so=new SerializedObject(owner);var list=so.FindProperty("Effects");
                int i=list.arraySize++; list.GetArrayElementAtIndex(i).objectReferenceValue=a;so.ApplyModifiedProperties();
            }));
        }
        [SerializeField] string magicBaseline;
        void MagicComparison(SpellDefinition s,SpellStats stats,int level)
        {
            int shots=stats.Recipe.TotalCount(level);
            float total=0;
            if(stats.Recipe.Input==SpellInputMode.持续引导)
            {
                for(int n=1;n<=level;n++)total+=stats.Recipe.Count(1)*stats.Damage(n);
            }
            else if(level>0)total=shots*stats.Damage(level);
            string current=$"{s.Label} · {shots} 个 · {level*stats.Cost:0.##} 法力 · {total:0.#} 首击合计 · 每点法力 {(level>0?total/(level*stats.Cost):0):0.##}";
            GUILayout.Label(current,EditorStyles.wordWrappedLabel);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(MagicButton("固定当前数值对比"))magicBaseline=current;
                if(!string.IsNullOrEmpty(magicBaseline) && MagicButton("清除",54))magicBaseline=null;
            }
            if(!string.IsNullOrEmpty(magicBaseline))EditorGUILayout.HelpBox("对比基准  "+magicBaseline+"\n按每个实体命中一次计算，未计入持续命中、暴击、克制和触发效果。",MessageType.Info);
        }
        void DrawSpellTools(SpellDefinition s)
        {
            if(WorkbenchTrials.IsActive)
            {
                var game=WorkbenchTrials.ActiveGame;
                if(game && game.TrialCaster!=null)
                {
                    var state=game.TrialCaster;
                    GUILayout.Label($"{state.Stage}   法力 {state.Mana:0.#}   凝聚 {state.Count}   出手 {game.SpellShots}   命中 {game.SpellHits}");
                    if(state.Staff is StaffRuntimeState staff)
                        GUILayout.Label($"{staff.Staff.Label}   储能 {staff.Stored:0.#}/{staff.MaxEnergy:0.#}   耐久 {staff.Remaining:0.#}/{staff.MaxDurability:0.#}");
                    WorkbenchTrials.DrawLiveControls();
                    foreach(var record in game.WorkbenchRecords.Reverse().Take(22))
                        GUILayout.Label($"{record.TrialSeconds:0.00}s   {record.Detail}",EditorStyles.wordWrappedMiniLabel);
                }
                if(MagicButton("停止魔法试验"))WorkbenchTrials.Stop();
                return;
            }
            if(s.Build && MagicButton("编辑构筑   ·   "+s.Build.Label))SelectMagic(s.Build);
            if(s.Loadout && MagicButton("镶嵌与配装   ·   "+s.Loadout.Label))SelectMagic(s.Loadout);
            var stats=magicPreview?.Stats??new SpellStats(s);
            float maximum=magicMaxMana>0?magicMaxMana:s.MaxMana;
            float energy=magicPreview?.InitialEnergy??0;
            int max=magicInfinite?stats.Limit:Mathf.Min(stats.Limit,Mathf.FloorToInt((Mathf.Min(magicMana,maximum)+energy+.00001f)/stats.Cost));
            if(magicPreview?.Equipment is StaffRuntimeState tool)
            {
                float start=magicPreview.InitialDurability;
                float balance=start-stats.StartWear*tool.WearFactor;
                if(balance<=0)max=0;
                else if(stats.StepWear*tool.WearFactor>0)max=Mathf.Min(max,Mathf.CeilToInt(balance/(stats.StepWear*tool.WearFactor)));
                GUILayout.Label($"初始储能 {energy:0.#} / {tool.MaxEnergy:0.#}    耐久 {start:0.#} / {tool.MaxDurability:0.#}");
                GUILayout.Label($"磨损    起手 {stats.StartWear*tool.WearFactor:0.##}    每档 {stats.StepWear*tool.WearFactor:0.##}    释放 {stats.LaunchWear*tool.WearFactor:0.##}");
            }
            int level=Mathf.Min(max,stats.Recipe.Input==SpellInputMode.瞬发?1:Mathf.FloorToInt((magicHold+.00005f)/stats.Interval));
            foreach(string source in stats.Sources)GUILayout.Label(source,EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label($"每档 {stats.Cost:0.##} 法力  /  {stats.Interval:0.###} 秒     可达 {max} 档");
            GUILayout.Label($"预计 {stats.Recipe.TotalCount(level)} 个    等级 {level}  ·  单颗 {(level==0?0:stats.Damage(level)):0.#}  ·  半径 {stats.Radius(Mathf.Max(1,level)):0.##} m");
            EditorGUI.BeginChangeCheck();
            magicHold=EditorGUILayout.Slider("模拟引导秒数",magicHold,0,Mathf.Max(6,stats.Interval*stats.Limit));
            float edited=EditorGUILayout.FloatField("角色法力上限",maximum);
            if(edited!=maximum)magicMaxMana=maximum=Mathf.Max(1,edited);
            magicMana=EditorGUILayout.Slider("初始法力",magicMana,0,maximum);
            spellX=EditorGUILayout.Slider("横向位置",spellX,-s.Range,s.Range);
            magicDistance=EditorGUILayout.Slider("纵向位置",magicDistance,-s.Range,s.Range);
            magicSeed=EditorGUILayout.IntField("落点种子",magicSeed);
            magicDefense=(MagicFactionDefinition)EditorGUILayout.ObjectField("目标阵营",magicDefense,typeof(MagicFactionDefinition),false);
            magicSkill=(SkillDefinition)EditorGUILayout.ObjectField("试招技能",magicSkill,typeof(SkillDefinition),false);
            using(new EditorGUILayout.HorizontalScope())
            {
                magicInfinite=GUILayout.Toggle(magicInfinite,"无限法力");
                magicEnemies=GUILayout.Toggle(magicEnemies,"敌人组");
            }
            if(EditorGUI.EndChangeCheck())DisposeMagicPreview();
            MagicComparison(s,stats,level);
            if(!magicSkill)
            {
                if(MagicButton("新建并绑定试招技能"))MagicCreate(typeof(SkillDefinition),null,a=>
                {
                    var skill=(SkillDefinition)a;skill.Spell=magicSpell;EditorUtility.SetDirty(skill);AssetDatabase.SaveAssetIfDirty(skill);
                });
                return;
            }
            var draft=WorkbenchDocumentStore.Edit(magicSkill);
            if(draft.Spell!=magicSource)
            {
                if(MagicButton("绑定到当前技能草稿"))MagicChange(draft,"绑定法术",()=>draft.Spell=(SpellDefinition)magicSource);
                return;
            }
            void Launch(float hold)
            {
                if(!WorkbenchDocumentStore.ValidateAll(out magicMessage))return;
                magicMessage=WorkbenchTrials.StartMagic(magicSkill,JsonUtility.ToJson(Shown),ActionTrialPresentation(),magicMana,
                    hold,magicSeed,magicInfinite,magicEnemies,magicDistance,magicDefense,maximum,spellSubject,spellX);
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                if(spellSubject==SpellActorKind.玩家 && MagicButton("▶  手动施法"))Launch(-1);
                if(MagicButton("定时试招"))Launch(magicHold);
            }
        }
        void DrawRuneShape(RuneDefinition r,float height)
        {
            var rect=GUILayoutUtility.GetRect(8,Mathf.Max(90,height*.55f),GUILayout.ExpandWidth(true));
            var c=rect.center;float scale=Mathf.Min(rect.width,rect.height)*.425f;
            EditorGUI.DrawRect(rect,new Color(.045f,.067f,.1f));
            TextureOnDisc(c,Vector2.one*scale,0,r.Icon,r.Tint);
            MagicStroke(c,scale,r.Outline,MagicLayout.Simple(r.Outline)?MagicBlue:Color.red);
            var e=Event.current;
            for(int i=0;i<r.Outline.Length;i++)
            {
                var p=MapMagic(c,scale,r.Outline[i]);
                var mark=new Rect(p.x-5,p.y-5,10,10);
                EditorGUI.DrawRect(mark,MagicGold);
                if(e.type==EventType.MouseDown && mark.Contains(e.mousePosition))
                {
                    if(e.button==1 && r.Outline.Length>3)MagicChange(r,"移除顶点",()=>r.Outline=r.Outline.Where((_,j)=>j!=i).ToArray());
                    else magicVertex=i;
                    e.Use();break;
                }
            }
            if(e.type==EventType.MouseDrag && magicVertex>=0 && magicVertex<r.Outline.Length)
            {
                Vector2 p=(e.mousePosition-c)/scale;p.y=-p.y;
                MagicChange(r,"移动顶点",()=>r.Outline[magicVertex]=p);e.Use();
            }
            if(e.rawType==EventType.MouseUp)magicVertex=-1;
            if(e.type==EventType.MouseDown && rect.Contains(e.mousePosition) && e.clickCount==2)
            {
                Vector2 p=(e.mousePosition-c)/scale;p.y=-p.y;
                var list=r.Outline.ToList();
                int edge=Enumerable.Range(0,list.Count).OrderBy(i=>HandleUtility.DistancePointLine(p,list[i],list[(i+1)%list.Count])).FirstOrDefault();
                list.Insert(Mathf.Min(list.Count,edge+1),p);MagicChange(r,"添加顶点",()=>r.Outline=list.ToArray());e.Use();
            }
            GUILayout.Label("拖动顶点  ·  双击插入  ·  右键删除",EditorStyles.miniLabel);
            if(r.Icon && MagicButton("从透明通道提取轮廓"))
            {
                var outline=MagicAlphaOutline.Trace(r.Icon);
                if(MagicLayout.Simple(outline))MagicChange(r,"提取轮廓",()=>r.Outline=outline);
                else magicMessage="透明区域不足，无法识别轮廓";
            }
            using(new EditorGUILayout.HorizontalScope())
                foreach(MagicOrder order in Enum.GetValues(typeof(MagicOrder)))
                    GUILayout.Label($"{order} ×{r.Power.Evaluate((int)order):0.#}",EditorStyles.miniLabel);
            if(MagicButton("＋ 新建并关联效果"))AddEffect(r);
            if(r.Effects!=null)foreach(var effect in r.Effects)if(effect && MagicButton(effect.Label))SelectMagic(effect);
        }
    }
}
