using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BladeLab.Editor
{
    public static class SpellLabChecks
    {
        static void Check(bool value,string name)
        {
            if(!value)throw new InvalidOperationException("SpellLab · "+name);
        }

        [MenuItem("Blade Lab/魔法制作/验证装配与命中")]
        public static void Run()
        {
            var skills=new Dictionary<string,SkillDefinition>();
            string[] names={"蓄力火球术","火球雨","骨刺穿刺","树根缠绕","焚天火柱","旋转火伞"};
            foreach(string name in names)
            {
                string folder=skills.Count<2?MagicExamples.Folder:"Assets/Settings/SpellLab";
                var skill=AssetDatabase.LoadAssetAtPath<SkillDefinition>(folder+"/SkillDefinition/"+name+"试招.asset");
                Check(skill && skill.Spell && skill.Spell.Modules.Modules.All(m=>m),name+" · 模块缺失");
                Check(MagicDocuments.Validate(skill.Spell)==null,name+" · 配置");
                skills.Add(name,skill);
            }
            SpellModuleCatalog.Report();
            var root=EditorUtility.CreateGameObjectWithHideFlags("SpellLab",HideFlags.HideAndDontSave);
            var game=root.AddComponent<PracticeGame>();
            var owned=new List<ScriptableObject>();
            try
            {
                var actor=ArenaArtParts.Child(root.transform,"演员").AddComponent<FighterArt>();actor.Build();
                var dummy=ArenaArtParts.Child(root.transform,"木桩").AddComponent<DummyArt>();dummy.Build();
                game.InitializeWorkbench(actor,dummy,ArenaArtParts.Child(root.transform,"相机").AddComponent<Camera>(),WorkbenchDraft.Load());
                Vector3 target=Vector3.forward*5;
                void Step(int frames,int rate)
                {
                    for(int i=0;i<frames;i++)game.Simulate(1f/rate,Vector3.zero);
                }
                (int shots,int hits) Cast(SkillDefinition skill,int fps)
                {
                    game.ResetTrial();dummy.transform.position=target;
                    game.EquipSpell(skill,100);
                    Check(game.BeginSpell(target),"无法施法 · "+skill.name);
                    Step(fps,fps);game.ReleaseSpell();
                    Step(fps,fps);
                    int stacks=game.SkillBuffStacks("spell.bind");
                    Step(fps*3,fps);
                    Debug.Log($"SPELL_SAMPLE {skill.name} {fps}Hz {game.SpellShots} shots {game.SpellHits} hits hp {game.Health} bind {stacks}");
                    if(skill==skills["树根缠绕"])Check(stacks>0 && game.SkillBuffStacks("spell.bind")==0,"缠绕刷新与结束");
                    return (game.SpellShots,game.SpellHits);
                }
                foreach(var pair in skills)
                {
                    var sample=Cast(pair.Value,60);
                    var recipe=new SpellRecipe(pair.Value.Spell);
                    Check(sample.shots>0,pair.Key+" · 未出手");
                    if(!recipe.Multiple)Check(sample.shots==recipe.Copies,pair.Key+" · 数量");
                    if(pair.Key=="骨刺穿刺")Check(sample.hits>=1 && sample.hits<=7,"每刺限一次");
                    if(pair.Key=="焚天火柱")Check(sample.hits>=3,"火柱周期命中");
                    foreach(int rate in new[]{30,120,144})Check(sample==Cast(pair.Value,rate),pair.Key+" · 帧率差 "+rate);
                }
                var rain=skills["火球雨"].Spell;
                var locked=Object.Instantiate(rain);owned.Add(locked);
                var heavy=new StaffRuntimeState(rain.Alternatives.First(b=>b.Staff.Kind==StaffKind.重杖));
                var unlockedStats=new SpellStats(locked,heavy);
                locked.Modifiers=Array.Empty<MagicStat>();
                var lockedStats=new SpellStats(locked,heavy);
                Check(lockedStats.Interval>unlockedStats.Interval && lockedStats.Recipe.Path==unlockedStats.Recipe.Path &&
                    lockedStats.Recipe.Pattern==unlockedStats.Recipe.Pattern && lockedStats.Recipe.Input==unlockedStats.Recipe.Input,
                    "法术开放参数与表现隔离");
                var spike=skills["骨刺穿刺"].Spell;
                var vine=skills["树根缠绕"].Spell;
                var snapshot=MagicDocuments.Capture(spike,vine).Restore(owned);
                Check(((SpellDefinition)snapshot[spike]).Modules.Emission==((SpellDefinition)snapshot[vine]).Modules.Emission &&
                    ((SpellDefinition)snapshot[spike]).Modules.Emission!=spike.Modules.Emission,"快照保留共享模块");
                var fresh=ScriptableObject.CreateInstance<SpellDefinition>();owned.Add(fresh);
                var entry=ScriptableObject.CreateInstance<SkillDefinition>();owned.Add(entry);entry.Spell=fresh;
                foreach(var module in spike.Modules.Modules)fresh.Modules.Set(module);
                fresh.Modules.Set(vine.Modules.Visual);
                fresh.Modules.Set(skills["焚天火柱"].Spell.Modules.Hit);
                fresh.Score.Contact.Start=20;
                Check(Cast(entry,60)==(7,0),"混装 · 关闭命中窗口");
                fresh.Score.Contact.Start=0;
                Check(Cast(entry,60).hits>0,"混装 · 开放命中窗口");
                var casting=Object.Instantiate(fresh.Modules.Casting);owned.Add(casting);fresh.Modules.Set(casting);
                casting.Input=SpellInputMode.瞬发;
                Check(Cast(entry,60).shots==7,"瞬发");
                casting.Input=SpellInputMode.持续引导;fresh.Interval=.25f;
                Check(Cast(entry,60).shots==14,"持续引导");
                var umbrella=skills["旋转火伞"].Spell;
                var stat=new SpellStats(umbrella);
                var route=SpellRouting.Route(stat,Vector3.zero,Vector3.one,target,stat.Recipe.Offset(0,12,.5f),1,p=>p);
                Check((route.At(1)-route.Center).magnitude>(route.At(0)-route.Center).magnitude+1 &&
                    Vector3.Angle(route.At(.15f)-route.Center,route.At(0)-route.Center)>1,"旋转扩散");
                foreach(var role in new[]{SpellActorKind.敌人,SpellActorKind.机关})
                {
                    game.ResetTrial();int hp=game.PlayerHealth;
                    Check(game.PreviewSource(role,skills["蓄力火球术"],target,.8f,100,100,12,false),"施法主体");
                    Step(210,60);
                    Debug.Log($"SPELL_ACTOR {role} {game.SpellShots} shots {game.SpellHits} hits hp {hp}->{game.PlayerHealth}");
                    Check(game.PlayerHealth<hp && game.SpellHits==1,role+" · 玩家受击");
                }
                Debug.Log("SPELL_LAB_OK");
            }
            finally
            {
                game.ReleaseWorkbench();Object.DestroyImmediate(root);
                foreach(var asset in owned)Object.DestroyImmediate(asset);
            }
        }
    }
}
