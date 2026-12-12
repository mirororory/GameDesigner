using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace BladeLab.Editor
{
    public static class MagicChecks
    {
        static void Require(bool value,string label){if(!value)throw new InvalidOperationException("Magic check failed · "+label);}
        static T Load<T>(string name) where T:ScriptableObject=>AssetDatabase.LoadAssetAtPath<T>(MagicExamples.Folder+"/"+typeof(T).Name+"/"+name+".asset");
        public static void Run()
        {
            MagicExamples.Create();
            var single=Load<SkillDefinition>("蓄力火球术试招");var rain=Load<SkillDefinition>("火球雨试招");
            foreach(var pair in new[]{("RuneDefinition",44),("MagicFactionDefinition",6),("MagicCircleDefinition",12)})
                Require(AssetDatabase.FindAssets("t:"+pair.Item1,new[]{MagicExamples.Folder}).Length>=pair.Item2,pair.Item1);
            foreach(string guid in AssetDatabase.FindAssets("t:ScriptableObject",new[]{MagicExamples.Folder}))
            {
                var asset=AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                var error=MagicDocuments.Validate(asset);Require(error==null,asset.name+" "+error);
            }
            var layout=single.Spell.Build;var rune=layout.Groups[0].Rune;
            var group=new[]{new RunePlacement{Rune=rune,Position=new Vector2(.65f,.22f)}};
            Require(MagicLayout.Check(layout.Circle,MagicOrder.对半,group,_=>3)==null,"three allow pair");
            Require(MagicLayout.Check(layout.Circle,MagicOrder.四分,group,_=>3)!=null,"three reject four");
            group[0].Position=Vector2.up*.6f;
            Require(MagicLayout.Check(layout.Circle,MagicOrder.对半,group)!=null,"axis overlap");
            foreach(MagicOrder order in Enum.GetValues(typeof(MagicOrder)))
            {
                group[0].Position=MagicLayout.Rotate(Vector2.up*.72f,180f/(int)order);
                Require(MagicLayout.Check(layout.Circle,order,group)==null,"valid "+order);
            }
            foreach(int fps in new[]{30,60,120,144})
            {
                var cast=new SpellCastRuntime(rain.Spell,37);cast.Begin(Vector3.forward);
                int events=0,fire=0;
                for(int n=0;n<fps*7;n++)cast.Tick(1f/fps,()=>events++,()=>fire++);
                Require(cast.Count==7 && cast.Aiming && events==7 && fire==0 && cast.Mana==2,"hold "+fps);
                cast.Release();cast.Tick(.1f,null,()=>fire++);Require(fire==0,"release marker");
                cast.Tick(.3f,null,()=>fire++);Require(fire==1,"launch once");
            }
            var draft=WorkbenchDocumentStore.Edit(rain.Spell);
            var old=draft.Cost;var owned=new List<ScriptableObject>();
            try
            {
                draft.Cost=7;
                var snapshot=JsonUtility.FromJson<MagicDocuments>(JsonUtility.ToJson(MagicDocuments.Capture(rain)));
                var frozen=(SkillDefinition)snapshot.Restore(owned)[rain];
                Require(frozen.Spell.Cost==7 && rain.Spell.Cost==old && frozen.Spell.Build!=rain.Spell.Build,"nested draft freeze");
                Require(frozen.Spell.Build.Circle.Faction==frozen.Spell.Affinity.Entries[0].Source,"shared reference");
            }
            finally{draft.Cost=old;foreach(var a in owned)UnityEngine.Object.DestroyImmediate(a);}
            var root=EditorUtility.CreateGameObjectWithHideFlags("Magic verification",HideFlags.HideAndDontSave);
            var game=root.AddComponent<PracticeGame>();
            try
            {
                var actor=ArenaArtParts.Child(root.transform,"演员").AddComponent<FighterArt>();actor.Build();
                var dummy=ArenaArtParts.Child(root.transform,"木桩").AddComponent<DummyArt>();dummy.Build();
                Vector3 target=Vector3.forward*5;
                dummy.transform.position=target;
                game.InitializeWorkbench(actor,dummy,ArenaArtParts.Child(root.transform,"镜头").AddComponent<Camera>(),WorkbenchDraft.Load());
                void Step(int n){for(int i=0;i<n;i++)game.Simulate(1f/60,Vector3.zero);}
                game.EquipSpell(rain,37);
                Require(game.BeginSpell(target),"begin rain");Step(130);
                Require(game.SpellCast.Count==7 && game.SpellCast.Mana==2,"seven paid");
                game.CancelSpell();Require(game.SpellCast.Mana==2 && game.SpellShots==0,"cancel no refund");
                game.EquipSpell(rain,37);game.BeginSpell(target+Vector3.right);Step(150);
                game.AimSpell(target);game.ReleaseSpell();game.AimSpell(target+Vector3.right*3);
                Require(game.SpellCast.Target==target,"lock on release");
                Step(19);Require(game.SpellShots==7,"seven shots");
                Step(115);Require(game.SpellHits>0,"rain impact");
                game.ResetTrial();game.EquipSpell(single,100);game.BeginSpell(target);Step(51);
                Require(game.SpellCast.Count==1,"charge level one");
                game.ReleaseSpell();Step(15);
                Require(game.SpellShots==1 && game.LastSpellOrigin.y>.7f,"single origin");
                Step(43);
                Require(game.Health==67 && game.SpellHits==1,"direct hit "+game.Health);
                Require(game.SkillBuffStacks("magic.灼烧")==4,"one amplified group");
                Step(75);Require(game.Health==55,"burn tick "+game.Health);
                game.ResetTrial();game.EquipSpell(single,100);
                game.DummyFaction=Load<MagicFactionDefinition>("霜月");
                game.SeedSkillStatus(Load<SkillStatusDefinition>("冻结"),-1,1);
                game.BeginSpell(target);Step(51);game.ReleaseSpell();Step(50);
                Require(game.Health==20 && game.SkillBuffStacks("magic.冻结")==0,"1.5 affinity + melt "+game.Health);
                game.ResetTrial();game.EquipSpell(single,100);game.BeginSpell(target);Step(220);
                Require(game.SpellCast.Count==5 && game.SpellCast.Mana==50 && game.SpellShots==0,"full single waits");
                game.ReleaseSpell();Step(21);Require(game.SpellShots==1,"charged launches one");
                Debug.Log("MAGIC_CHECK_OK · content / symmetry / freeze / mana / release / hits / status");
            }
            finally{game.ReleaseWorkbench();UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
