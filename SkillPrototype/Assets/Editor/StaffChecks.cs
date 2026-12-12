using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public static class StaffChecks
    {
        static void Require(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Staff check failed · "+message);
        }
        static void Near(float a,float b,string label)=>Require(Mathf.Abs(a-b)<.002f,$"{label} · {a} vs {b}");
        public static void Run()
        {
            var builds=StaffExamples.Create();
            foreach(var pair in new[]{("StaffDefinition",6),("StaffLoadout",6),("StaffPoseProfile",9),("GemDefinition",24),("StaffWearProfile",5)})
                Require(AssetDatabase.FindAssets("t:"+pair.Item1,new[]{StaffExamples.Folder}).Length>=pair.Item2,pair.Item1);
            foreach(string guid in AssetDatabase.FindAssets("t:ScriptableObject",new[]{StaffExamples.Folder}))
            {
                var asset=AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                var error=MagicDocuments.Validate(asset);
                Require(error==null,asset.name+" "+error);
            }
            var skill=AssetDatabase.LoadAssetAtPath<SkillDefinition>(MagicExamples.Folder+"/SkillDefinition/火球雨试招.asset");
            var rain=skill.Spell;
            Require(rain.Loadout==builds[2],"default loadout");
            var light=new SpellStats(rain,new StaffRuntimeState(builds[0]));
            var heavy=new SpellStats(rain,new StaffRuntimeState(builds[4]));
            Require(light.Raise<heavy.Raise && light.Recover<heavy.Recover && heavy.Interval<light.Interval,"weight and channel gem");
            var copy=UnityEngine.Object.Instantiate(builds[0]);
            try
            {
                copy.Slots[0].Gem=builds[4].At(0);
                Require(GemCompatibilityResolver.Validate(copy)!=null,"size/cut lock");
                copy.Slots[0].Gem=null;
                Require(new StaffRuntimeState(copy).MaxEnergy==0,"no storage in shaft");
                copy.Slots[0].Gem=builds[2].At(1);
                var mismatch=new StaffRuntimeState(copy);
                Require(mismatch.Fits[0].Rank<3 && mismatch.WearFactor>1,"adverse pairing");
            }
            finally{UnityEngine.Object.DestroyImmediate(copy);}
            foreach(int fps in new[]{30,60,120,144})
            {
                var pool=new MagicResourceRuntime(12,7.5f);
                var cast=new SpellCastRuntime(rain,pool,builds[2]);
                var state=cast.Staff;
                cast.Infuse(true);
                for(int frame=0;frame<fps;frame++)cast.Tick(1f/fps,null,null);
                Near(pool.Mana,0,"transfer");Near(state.Stored,7.5f,"partial charge");
                Require(!cast.Infusing,"empty stops transfer");
                cast.Tick(4,null,null);
                Near(pool.Mana,12,"delayed regen");
                Require(pool.Equip(builds[0]).Stored==0 && pool.Equip(builds[2])==state,"independent loadouts");
                Require(cast.Begin(Vector3.forward),"start");
                for(int frame=0;frame<fps*2;frame++)cast.Tick(1f/fps,null,null);
                Require(cast.Count==3 && cast.Full && cast.Aiming,"mana plus crystal");
                Near(state.Stored,0,"gem first");Near(pool.Mana,4.5f,"remainder");
                Near(state.Remaining,state.MaxDurability-(.2f+3*.25f)*state.WearFactor,"wear per charge");
                float wear=state.Remaining;cast.Tick(2,null,null);Near(state.Remaining,wear,"wait no wear");
                cast.Cancel();Near(pool.Mana,4.5f,"no refund");
                Require(!cast.Begin(Vector3.zero),"insufficient mana");
                state.Reset(.01f,1);
                var worn=new SpellStats(rain,state);
                Require(worn.Cost>rain.Cost && worn.Power<1,"degradation");
                state.Reset(.33f*state.WearFactor/state.MaxDurability,1);
                Require(cast.Begin(Vector3.zero),"last shot");
                cast.Tick(3,null,null);
                Require(cast.Count==1 && state.Broken,"stop on break");
                int fired=0;cast.Release();cast.Tick(2,null,()=>fired++);
                Require(fired==1 && !cast.Begin(Vector3.zero),"release after break");
                float stored=state.Stored;state.Repair();Near(state.Stored,stored,"repair no energy");
            }
            Debug.Log("STAFF_RESOURCES_OK");
            var root=EditorUtility.CreateGameObjectWithHideFlags("Staff verification",HideFlags.HideAndDontSave);
            var game=root.AddComponent<PracticeGame>();
            try
            {
                var actor=ArenaArtParts.Child(root.transform,"演员").AddComponent<FighterArt>();actor.Build();
                var dummy=ArenaArtParts.Child(root.transform,"木桩").AddComponent<DummyArt>();dummy.Build();
                Vector3 target=Vector3.forward*5;dummy.transform.position=target;
                game.InitializeWorkbench(actor,dummy,ArenaArtParts.Child(root.transform,"镜头").AddComponent<Camera>(),WorkbenchDraft.Load());
                game.EquipSpell(skill,25);
                game.StaffInput(true,false,false);game.Simulate(.3f,Vector3.zero);
                game.StaffInput(false,false,false);
                var first=game.SpellCast.Staff;
                Near(first.Stored,4.5f,"trial infusion");
                for(int i=0;i<6;i++)game.StaffInput(false,true,false);
                Require(game.SpellCast.Staff==first,"swap back");
                Near(game.SpellCast.Mana,20.5f,"shared mana");
                float peak=0,maxGrip=0;
                foreach(int fps in new[]{30,60,120,144})
                {
                    game.ResetTrial();game.EquipSpell(skill,37);
                    Require(game.BeginSpell(target),"pose cast");
                    Vector3 prev=actor.SpellTip;
                    for(int frame=0;frame<fps*3;frame++)
                    {
                        if(frame==2*fps)game.ReleaseSpell();
                        game.Simulate(1f/fps,Vector3.zero);
                        var tip=actor.SpellTip;
                        float speed=Vector3.Distance(tip,prev)*fps;
                        peak=Mathf.Max(peak,speed);prev=tip;
                        Require(float.IsFinite(speed) && speed<35,$"tip discontinuity {fps} fps, frame {frame}, {speed}");
                        maxGrip=Mathf.Max(maxGrip,Vector3.Distance(actor.ControlPosition(2),actor.HandTarget));
                        if(actor.SupportWeight>.999f) maxGrip=Mathf.Max(maxGrip,Vector3.Distance(actor.ControlPosition(3),actor.SupportTarget));
                        Near(Vector3.Distance(actor.ControlPosition(7),actor.ControlPosition(8)),.34f,"upper arm");
                        Near(Vector3.Distance(actor.ControlPosition(8),actor.ControlPosition(2)),.34f,"lower arm");
                    }
                }
                foreach(var item in builds)
                {
                    game.ResetTrial();game.EquipSpell(skill,100);
                    for(int i=0;i<6 && game.SpellCast.Staff.Build!=item;i++)game.StaffInput(false,true,false);
                    Require(game.SpellCast.Staff.Build==item,"equip "+item.Label);
                    game.Simulate(.02f,Vector3.zero);
                    game.BeginSpell(target);
                    var previous=actor.SpellTip;
                    float maxStep=0;
                    for(int i=0;i<180;i++)
                    {
                        if(i==110)game.ReleaseSpell();
                        game.Simulate(1f/60,Vector3.zero);
                        float distance=Vector3.Distance(previous,actor.SpellTip);
                        maxStep=Mathf.Max(maxStep,distance);
                        Require(float.IsFinite(distance) && distance<.65f,$"jump {item.name} frame {i} {distance}");
                        previous=actor.SpellTip;
                    }
                    Debug.Log($"STAFF_POSE {item.Label} max step {maxStep:0.000}");
                }
                Require(maxGrip<.01f,"grip drift "+maxGrip);
                Debug.Log($"STAFF_MOTION_OK peak {peak:0.000} m/s grip {maxGrip:0.000000} m");
            }
            finally{game.ReleaseWorkbench();UnityEngine.Object.DestroyImmediate(root);}
            MagicPlayChecks.Regression();
            Debug.Log("STAFF_CHECKS_OK");
        }
    }
}
