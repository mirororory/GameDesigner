using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace BladeLab.Editor
{
    internal sealed class MagicPreview : IDisposable
    {
        readonly PreviewRenderUtility scene;
        readonly PracticeGame game;
        readonly List<ScriptableObject> owned=new();
        internal readonly Vector3 target;
        internal Camera Camera=>scene.camera;
        internal int PlacementSeed {get;}
        internal Vector3 Tip=>game.CurrentSpellTip;
        readonly SpellActorKind role;
        readonly float release;
        float elapsed;
        public MagicPreview(SpellDefinition source,float hold,float mana,float distance,int seed,bool infinite,MagicFactionDefinition defense,float maximum=0,StaffPoseProfile pose=null,StaffWearProfile wear=null,StaffLoadout build=null,SpellActorKind subject=SpellActorKind.玩家,float x=0)
        {
            scene=new PreviewRenderUtility();
            scene.ambientColor=new Color(.34f,.39f,.45f);
            scene.lights[0].transform.rotation=Quaternion.Euler(48,-30,0);
            scene.lights[0].intensity=1.1f;
            scene.lights[1].transform.rotation=Quaternion.Euler(35,125,0);
            scene.lights[1].color=new Color(.58f,.78f,1f);scene.lights[1].intensity=.8f;
            var camera=scene.camera;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.044f,.068f,.093f);
            camera.nearClipPlane=.1f;camera.farClipPlane=120;camera.orthographic=true;
            var root=EditorUtility.CreateGameObjectWithHideFlags("法术预演",HideFlags.HideAndDontSave);
            scene.AddSingleGO(root);
            var floor=ArenaArtParts.Child(root.transform,"地面");
            floor.transform.localPosition=Vector3.down*.02f;floor.transform.localScale=new Vector3(8,1,8);
            floor.AddComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("New-Plane.fbx");
            floor.AddComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/PracticeFloor.mat");
            var map=MagicDocuments.Capture(source,defense,pose,wear,build).Restore(owned);
            var spell=(SpellDefinition)map[source];
            if(build)spell.Loadout=(StaffLoadout)map[build];
            if(pose && spell.Loadout && spell.Loadout.Staff)spell.Loadout.Staff.Pose=(StaffPoseProfile)map[pose];
            if(wear)spell.WearProfile=(StaffWearProfile)map[wear];
            var skill=ScriptableObject.CreateInstance<SkillDefinition>();owned.Add(skill);skill.Spell=spell;
            skill.hideFlags=HideFlags.HideAndDontSave;
            role=subject;
            target=new Vector3(x,0,distance);
            game=root.AddComponent<PracticeGame>();
            var actor=ArenaArtParts.Child(root.transform,"角色").AddComponent<FighterArt>();actor.Build();
            var dummy=ArenaArtParts.Child(root.transform,"木桩").AddComponent<DummyArt>();dummy.Build();dummy.transform.position=target;
            game.InitializeWorkbench(actor,dummy,camera,WorkbenchDraft.Load());
            if(defense)game.DummyFaction=(MagicFactionDefinition)map[defense];
            if(role==SpellActorKind.玩家)game.EquipSpell(skill,mana,seed,infinite,maximum);
            else
            {
                dummy.gameObject.SetActive(false);
                if(role==SpellActorKind.敌人)
                {
                    var enemy=ArenaArtParts.Child(root.transform,"敌方施法者").AddComponent<SlimeArt>();
                    enemy.transform.position=target;enemy.transform.rotation=Quaternion.Euler(0,180,0);
                    enemy.Build(SlimeKind.Spitter);
                }
                game.PreviewSource(role,skill,target,hold,mana,maximum,seed,infinite);
            }
            PlacementSeed=game.TrialSpellSeed(seed);
            release=hold+(Stats?.Raise??spell.Sequence.Raise);
            InitialEnergy=game.TrialCaster?.Staff?.Stored??0;
            InitialDurability=game.TrialCaster?.Staff?.Remaining??0;
            game.RefreshWorkbenchGuides();
            if(role==SpellActorKind.玩家)game.BeginSpell(target);
        }
        public readonly float InitialEnergy,InitialDurability;
        public StaffRuntimeState Equipment=>game.TrialCaster?.Staff;
        public SpellStats Stats=>game.TrialCaster?.Stats;
        internal Action<Texture> OnRendered;
        public void Draw(Rect rect,float seconds,bool close,float yaw=0,float pitch=30,float zoom=1)
        {
            if(Event.current.type!=EventType.Repaint || rect.width<4 || rect.height<4)return;
            var caster=game.TrialCaster;
            if(caster==null){GUI.Label(rect,"请检查阵图、配装和镶嵌孔");return;}
            while(elapsed<seconds-.00001f)
            {
                if(role==SpellActorKind.玩家 && elapsed>=release-.00001f && caster.Aiming)game.ReleaseSpell();
                float dt=Mathf.Min(.03333f,seconds-elapsed);
                if(elapsed<release-.00001f)dt=Mathf.Min(dt,release-elapsed);
                game.Simulate(dt,Vector3.zero);elapsed+=dt;
            }
            var camera=scene.camera;
            var s=caster.Stats.Spell;
            var recipe=caster.Stats.Recipe;
            float high=recipe.Origin==SpellOrigin.上空 || recipe.Path==SpellTrajectory.上升?s.Height:2;
            float span=recipe.Path==SpellTrajectory.旋转扩散?recipe.Orbit+recipe.Expansion:Mathf.Max(target.magnitude*.55f+2,caster.Stats.Area);
            var center=recipe.Path==SpellTrajectory.旋转扩散?(role==SpellActorKind.玩家?Vector3.zero:target):target*.5f;
            var focus=close?(role==SpellActorKind.玩家?Vector3.zero:target)+new Vector3(0,1.4f,.35f):center+Vector3.up*(high*.48f);
            var offset=close?new Vector3(5,1.4f,4.5f):new Vector3(9,0,-3);
            camera.transform.position=focus+Quaternion.Euler(0,yaw,0)*offset+Vector3.up*(close?0:Mathf.Tan(pitch*Mathf.Deg2Rad)*offset.magnitude);
            camera.farClipPlane=1000;
            camera.transform.LookAt(focus);
            camera.orthographicSize=zoom*(close?Mathf.Max(1.65f,(caster.Staff?.Staff.Length??0)*.85f):
                Mathf.Max(high*.52f+span*Mathf.Sin(pitch*Mathf.Deg2Rad)*.72f+.65f,span*1.15f*rect.height/rect.width));
            scene.BeginPreview(rect,GUIStyle.none);
            Texture tex;
            try{scene.Render(false,false);}
            finally{tex=scene.EndPreview();}
            OnRendered?.Invoke(tex);
            GUI.DrawTexture(rect,tex,ScaleMode.StretchToFill,false);
            GUI.Label(new Rect(rect.x+9,rect.y+5,rect.width-18,22),$"{caster.Stage}    {caster.Count} / {caster.Stats.Limit}    法力 {caster.Mana:0.#}   储能 {caster.Staff?.Stored:0.#}    命中 {game.SpellHits}",EditorStyles.whiteBoldLabel);
        }
        public void Dispose()
        {
            if(game)game.ReleaseWorkbench();
            scene.Cleanup();
            foreach(var obj in owned)if(obj)UnityEngine.Object.DestroyImmediate(obj);
        }
    }
    public sealed partial class CombatWorkbench
    {
        MagicPreview magicPreview;
        bool magicPlay,magicClose,magicDiagram;
        float magicCursor,magicRendered,magicYaw;
        double magicPrevTime;
        void DisposeMagicPreview(){staffPreview?.Dispose();staffPreview=null;magicPreview?.Dispose();magicPreview=null;magicRendered=0;}
        void DrawMagicPreview(SpellDefinition spell,Rect rect)
        {
            if(Event.current.type is not (EventType.Repaint or EventType.Layout))return;
            if(magicPreview==null || magicCursor<magicRendered)
            {
                DisposeMagicPreview();
                spellX=Mathf.Clamp(spellX,-spell.Range,spell.Range);
                magicDistance=Mathf.Clamp(magicDistance,-spell.Range,spell.Range);
                var target=Vector2.ClampMagnitude(new Vector2(spellX,magicDistance),spell.Range);
                spellX=target.x;magicDistance=target.sqrMagnitude<.01f?.1f:target.y;
                magicPreview=new MagicPreview(magicSource as SpellDefinition??magicSpell,magicHold,magicMana,magicDistance,magicSeed,magicInfinite,magicDefense,magicMaxMana,magicSource as StaffPoseProfile,magicSource as StaffWearProfile,magicSource as StaffLoadout,magicSource is SpellDefinition?spellSubject:SpellActorKind.玩家,spellX);
            }
            if(Event.current.type!=EventType.Repaint)return;
            magicPreview.Draw(rect,magicCursor,magicClose,magicYaw,spellPitch,spellZoom);
            magicRendered=magicCursor;
            if(magicPlay)
            {
                double now=EditorApplication.timeSinceStartup;
                magicCursor+=Mathf.Clamp((float)(now-magicPrevTime),0,.06f);magicPrevTime=now;
                if(magicCursor>MagicDuration(spell)){magicCursor=0;magicPlay=spellLoop;}
                Repaint();
            }
        }
        float MagicDuration(SpellDefinition s)
        {
            var stats=magicPreview?.Stats??new SpellStats(s);
            var r=stats.Recipe;
            int paid=Mathf.Min(stats.Limit,Mathf.FloorToInt((magicHold+.00005f)/stats.Interval));
            float stagger=Mathf.Max(0,r.Count(paid)-1)/Mathf.Max(1,s.Batch)*s.Stagger;
            float length=s.Score.Travel.Length>0?s.Score.Travel.Length:Mathf.Max(s.Height,new Vector2(spellX,magicDistance).magnitude+1)/stats.Speed;
            float launch=stats.Raise+(r.Input==SpellInputMode.瞬发?0:magicHold)+s.Sequence.Launch;
            return Mathf.Max(s.Score.Layers.ContentEnd(),launch+
                Mathf.Max(stats.Recover,s.Score.Delay+s.Score.Travel.Start+stagger+length+r.Stay+r.Fade))+.2f;
        }
        void MagicTransport(SpellDefinition s)
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                if(MagicButton(magicPlay?"暂停":"播放",50)){magicPlay=!magicPlay;magicPrevTime=EditorApplication.timeSinceStartup;magicDiagram=false;}
                if(MagicButton("−1帧",48)){magicPlay=false;magicCursor=Mathf.Max(0,magicCursor-1f/60);}
                if(MagicButton("+1帧",48)){magicPlay=false;magicCursor+=1f/60;}
                magicClose=GUILayout.Toggle(magicClose,"近景",GUILayout.Width(52));
                magicDiagram=GUILayout.Toggle(magicDiagram,"阵图",GUILayout.Width(52));
                spellLoop=GUILayout.Toggle(spellLoop,"循环",GUILayout.Width(50));
            }
            magicCursor=GUILayout.HorizontalSlider(magicCursor,0,MagicDuration(s));
            if(magicClose && !magicDiagram)magicYaw=EditorGUILayout.Slider("近景环绕",magicYaw,-180,180);
        }
    }
}
