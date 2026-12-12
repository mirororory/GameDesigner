using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        Vector2 spellTargetForCheck,spellMotionForCheck;
        void VerifySpellStudio()
        {
            SelectMagic(MagicList(typeof(SpellDefinition)).First(a=>a.name=="旋转火伞"));
            magicClose=false;spellGuides=true;magicCursor=1.3f;
            for(int i=0;i<5;i++)
            {
                spellModuleTab=i;
                PaintForCheck();PaintForCheck();
                Check(magicPreview?.Stats!=null,"Preview module "+i);
            }
            spellModuleTab=-1;PaintForCheck();PaintForCheck();
            void Drag(Vector2 point)
            {
                var delta=new Vector2(24,0);
                SendEvent(new Event{type=EventType.MouseDown,button=0,mousePosition=point});
                SendEvent(new Event{type=EventType.MouseDrag,button=0,mousePosition=point+delta,delta=delta});
                SendEvent(new Event{type=EventType.MouseUp,button=0,mousePosition=point+delta});
                PaintForCheck();PaintForCheck();
            }
            var spell=WorkbenchDocumentStore.Edit(magicSpell);
            float z=magicDistance,x=spellX,at=spell.Score.Travel.Start;
            try
            {
                Drag(spellTargetForCheck);
                Check(Mathf.Abs(z-magicDistance)+Mathf.Abs(x-spellX)>.01f,"Drag spell target "+spellTargetForCheck);
                Drag(spellMotionForCheck);
                Check(spell.Score.Travel.Start>at,"Drag spell motion "+spellMotionForCheck);
                foreach(var role in new[]{SpellActorKind.敌人,SpellActorKind.机关})
                {
                    spellSubject=role;DisposeMagicPreview();PaintForCheck();PaintForCheck();
                    Check(magicPreview?.Stats!=null,"Preview "+role);
                }
            }
            finally
            {
                magicDistance=z;spellX=x;spell.Score.Travel.Start=at;spellSubject=SpellActorKind.玩家;
                DisposeMagicPreview();WorkbenchDocumentStore.Notify();
            }
            Debug.Log("SPELL_STUDIO_OK");
        }

        public static void VerifyMagicPanels()
        {
            var w=CreateInstance<CombatWorkbench>();
            string key=w.FloatingLayoutKey;bool exists=EditorPrefs.HasKey(key);string previous=EditorPrefs.GetString(key);
            try
            {
                w.ShowUtility();w.position=new Rect(20,20,1370,900);w.autoUiScale=false;w.uiScale=1;
                w.recoveryChecked=true;w.recovery=null;w.floatLayout=new FloatLayout();
                w.OpenMagic();
                foreach(var type in MagicTypes)
                {
                    var source=w.MagicList(type).FirstOrDefault();
                    if(!source)continue;
                    w.SelectMagic(source);w.magicCursor=1.1f;
                    w.PaintForCheck();w.PaintForCheck();
                    if(type==typeof(SpellDefinition) && w.magicPreview!=null && Application.isBatchMode)
                    {
                        string filename=null;
                        void Capture(Texture texture)
                        {
                            var old=RenderTexture.active;var t=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
                            try
                            {
                                RenderTexture.active=(RenderTexture)texture;
                                t.ReadPixels(new Rect(0,0,t.width,t.height),0,0);
                                System.IO.File.WriteAllBytes(filename??(w.magicClose?"Logs/SinglePreview.png":"Logs/MagicPreview.png"),t.EncodeToPNG());
                            }
                            finally{RenderTexture.active=old;DestroyImmediate(t);}
                        }
                        w.magicPreview.OnRendered=Capture;
                        w.magicClose=false;w.magicCursor=2.1f;w.PaintForCheck();
                        w.SelectMagic(w.MagicList(type).First(a=>a.name=="蓄力火球术"));w.PaintForCheck();
                        w.magicPreview.OnRendered=Capture;w.magicClose=true;w.magicCursor=1.95f;w.PaintForCheck();
                        foreach(var item in w.MagicList(typeof(StaffLoadout)).Cast<StaffLoadout>().Where(a=>a.Staff && a.Staff.Pose && AssetDatabase.GetAssetPath(a).StartsWith(StaffExamples.Folder+"/",StringComparison.Ordinal)))
                        {
                            w.SelectMagic(item);w.staffAct=true;w.PaintForCheck();
                            filename="Logs/Staff"+(int)item.Staff.Kind+".png";
                            w.magicPreview.OnRendered=Capture;
                            w.magicCursor=1.27f;w.PaintForCheck();
                            filename="Logs/Cast"+(int)item.Staff.Kind+".png";
                            w.magicCursor=2+w.magicPreview.Stats.Raise+.215f;w.PaintForCheck();
                        }
                        w.staffAct=false;
                    }
                    Check(w.floatFrames.Exists(f=>f.Tool==FloatTool.Magic),"Magic panel visible");
                    if(type==typeof(SpellDefinition))Check(w.magicPreview!=null,"Spell preview initialized");
                }
                w.VerifySpellStudio();
                Debug.Log("MAGIC_CHECK_PANELS_OK");
            }
            finally
            {
                w.Close();
                if(exists)EditorPrefs.SetString(key,previous);else EditorPrefs.DeleteKey(key);
            }
        }
    }
    [InitializeOnLoad]
    public static class MagicPlayChecks
    {
        const string Key="BladeLab.MagicPlayChecks";
        static MagicPlayChecks()
        {
            if(SessionState.GetInt(Key,0)>0)EditorApplication.update+=Watch;
        }
        // Unity -batchmode -executeMethod BladeLab.Editor.MagicPlayChecks.Run (without -quit).
        public static void Regression()
        {
            MagicChecks.Run();
            CombatWorkbench.VerifyMagicPanels();
            CombatWorkbench.VerifyWorkbenchMenus();
            CombatWorkbench.VerifyTabGroups();
            WorkbenchContentWorkflowChecks.Run();
            Debug.Log("MAGIC_CHECK_REGRESSION_OK");
        }
        public static void Run()
        {
            MagicChecks.Run();
            CombatWorkbench.VerifyMagicPanels();
            var skill=AssetDatabase.LoadAssetAtPath<SkillDefinition>(MagicExamples.Folder+"/SkillDefinition/火球雨试招.asset");
            SessionState.SetInt(Key,1);
            EditorApplication.update+=Watch;
            var problem=WorkbenchTrials.StartMagic(skill,JsonUtility.ToJson(WorkbenchDraft.Load()),WorkbenchDraft.Presentation,37,2,71,false,false,5,null);
            if(!WorkbenchTrials.IsActive)Fail(problem??"could not start");
        }
        static void Fail(string why){SessionState.SetInt(Key,0);Debug.LogError(why);EditorApplication.Exit(1);}
        static void CheckManual(PracticeGame game)
        {
            var config=new WorkbenchTrialRequest{Action="Horizontal",SettingsJson=JsonUtility.ToJson(WorkbenchDraft.Load()),
                Distance=5,SpellHold=-1,SpellMana=37,Seed=71};
            if(!game.BeginWorkbenchTrial(config))throw new InvalidOperationException("manual trial setup");
            var background=InputSystem.settings.backgroundBehavior;
            var focus=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var mouse=InputSystem.AddDevice<Mouse>();
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                void Tick(bool held,float x)
                {
                    var state=new MouseState{position=new Vector2(Screen.width*x,Screen.height*.52f)};
                    InputSystem.QueueStateEvent(mouse,state.WithButton(MouseButton.Left,held));
                    InputSystem.Update();game.TickControls(PracticeGame.StepSeconds);
                }
                Tick(true,.46f);
                var start=game.SpellCast.Target;
                for(int i=0;i<155;i++)Tick(true,.59f);
                if(game.SpellCast.Count!=7 || !game.SpellCast.Aiming || Vector3.Distance(start,game.SpellCast.Target)<.05f)
                    throw new InvalidOperationException($"pointer tracking {start} {game.SpellCast.Target} {game.SpellCast.Count}");
                Tick(false,.59f);
                var locked=game.SpellCast.Target;
                for(int i=0;i<125;i++)Tick(false,.4f);
                if(game.SpellShots!=7 || Vector3.Distance(locked,game.SpellCast.Target)>.005f)throw new InvalidOperationException("manual cast did not release at locked target");
                var staff=game.SpellCast.Staff;
                if(staff==null || staff.Condition>=1)throw new InvalidOperationException("missing wear");
                void StaffKey(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));
                    Tick(false,.4f);
                }
                StaffKey(UnityEngine.InputSystem.Key.L);
                for(int i=0;i<5;i++)StaffKey(UnityEngine.InputSystem.Key.J);
                StaffKey();
                if(staff.Condition<1 || staff.Stored<=0 || game.SpellCast.Infusing)throw new InvalidOperationException("repair or infusion input");
                for(int i=0;i<6;i++){StaffKey(UnityEngine.InputSystem.Key.K);StaffKey();}
                if(game.SpellCast.Staff!=staff || Vector3.Distance(locked,game.SpellCast.Target)>.005f)throw new InvalidOperationException("staff cycle");
                float energy=staff.Stored,mana=game.SpellCast.Mana;
                var recorded=game.RecordedTake;
                int hits=game.SpellHits;
                if(recorded==null || recorded.Frames.Count<250)throw new InvalidOperationException("missing cast recording");
                config.Replay=recorded;
                if(!game.BeginWorkbenchTrial(config))throw new InvalidOperationException("replay setup");
                for(int i=0;i<recorded.Frames.Count;i++)game.StepTrialInput();
                if(game.SpellShots!=7 || game.SpellHits!=hits || Vector3.Distance(locked,game.SpellCast.Target)>.005f)
                    throw new InvalidOperationException($"replayed spell differs · {game.SpellShots} shots · {game.SpellHits}/{hits} hits · {game.SpellCast.Target}/{locked}");
                var replay=game.SpellCast;
                if(replay.Staff.Staff.Kind!=StaffKind.标准 || Mathf.Abs(replay.Staff.Stored-energy)>.001f ||
                    Mathf.Abs(replay.Mana-mana)>.001f || replay.Staff.Condition<1)
                    throw new InvalidOperationException("staff replay differs");
                Debug.Log("STAFF_REPLAY_OK · repair, infuse, cycle");
                Debug.Log("MAGIC_CHECK_INPUT_OK · aim, release, replay "+recorded.Frames.Count);
                foreach(var role in new[]{SpellActorKind.敌人,SpellActorKind.机关})
                {
                    var trial=new WorkbenchTrialRequest{Action="Horizontal",SettingsJson=config.SettingsJson,Distance=5,
                        SpellActor=role,SpellMana=37,SpellHold=2,Seed=71};
                    if(!game.BeginWorkbenchTrial(trial) || game.TrialCaster==null || game.MagicActive)
                        throw new InvalidOperationException("trial actor "+role);
                    for(int i=0;i<300;i++)game.Step();
                    if(game.SpellShots!=7 || game.SpellHits==0)
                        throw new InvalidOperationException($"{role} emitted {game.SpellShots} shots, {game.SpellHits} hits");
                    Debug.Log($"SPELL_TRIAL_OK {role} shots {game.SpellShots} hits {game.SpellHits}");
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior=background;
                InputSystem.settings.editorInputBehaviorInPlayMode=focus;
            }
        }
        static void Watch()
        {
            try
            {
                var stage=SessionState.GetInt(Key,0);
                var game=WorkbenchTrials.ActiveGame;
                if(stage==1 && EditorApplication.isPlaying && game)
                {
                    if(!game.MagicActive || !game.WorkbenchAutomatic){Fail("spell is not equipped");return;}
                    game.RerunWorkbenchTrial();
                    for(int i=0;i<340;i++)game.Step();
                    if(game.SpellShots!=7 || game.SpellHits==0){Fail($"rain {game.SpellShots} hits {game.SpellHits}");return;}
                    Debug.Log("MAGIC_CHECK_PLAY_OK · "+game.SpellHits+" hits");
                    CheckManual(game);
                    SessionState.SetInt(Key,2);WorkbenchTrials.Stop();
                }
                else if(stage==2 && !EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    SessionState.SetInt(Key,0);
                    Debug.Log("MAGIC_CHECK_RETURN_OK");EditorApplication.delayCall+=()=>EditorApplication.Exit(0);
                }
            }
            catch(Exception e){Fail(e.ToString());}
        }
    }
}
