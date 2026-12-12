using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        bool resolvingSpell;
        float PlayerMagicSpeed()
        {
            float speed=1;
            foreach(var pair in skillBuffs)
                if(pair.Key.Item1==CasterSkillTarget && pair.Value.Status)
                    speed=Mathf.Min(speed,1-pair.Value.Status.Slow);
            return Mathf.Clamp01(speed);
        }
        void ResetSpellActors()
        {
            foreach(var actor in otherMagic)actor.Dispose();
            otherMagic.Clear();previewCaster=null;pulses.Clear();sceneCasterId=-10;
            SpellShots=SpellHits=0;SpellShield=0;LastSpellOrigin=Vector3.zero;
        }

        internal System.Collections.Generic.Dictionary<ScriptableObject,ScriptableObject> TrialSpellCopies;
        public bool TriggerSpell(SkillDefinition skill,Vector3 anchor,float hold)
        {
            if(skill && TrialSpellCopies!=null && TrialSpellCopies.TryGetValue(skill,out var frozen))skill=(SkillDefinition)frozen;
            return AddSpellSource(SpellActorKind.机关,sceneCasterId--,skill,anchor,hold,true)!=null;
        }

        SpellActor AddSpellSource(SpellActorKind kind,int id,SkillDefinition skill,Vector3 feet,float hold,bool single,
            float mana=-1,float maximum=0,int seed=1,bool infinite=false)
        {
            if(!skill || !skill.Spell || !skill.Validate(out _))return null;
            var s=skill.Spell;
            if(s.Loadout && GemCompatibilityResolver.Validate(s.Loadout)!=null)return null;
            float max=maximum>0?maximum:s.MaxMana;
            var cast=new SpellCastRuntime(s,new MagicResourceRuntime(max,mana<0?max:mana),s.Loadout){Infinite=infinite};
            var actor=new SpellActor(kind,id,skill,cast,transform,new System.Random(seed^id))
                {Feet=feet,Hold=Mathf.Max(0,hold),Single=single,Generation=id>=0?Encounter[id].SpawnGeneration:0};
            otherMagic.Add(actor);
            return actor;
        }

        internal bool PreviewSource(SpellActorKind kind,SkillDefinition skill,Vector3 anchor,float hold,float mana,float maximum,int seed,bool infinite)
        {
            int id=kind==SpellActorKind.机关?sceneCasterId--:MonstersEnabled && Encounter!=null && Encounter.Count>0?0:DummySkillTarget;
            if(id>=0)
            {
                if(!Encounter[id].InWorkbenchGroup && Encounter.Count>1)id=1;
                anchor=Encounter[id].Position;
            }
            var actor=AddSpellSource(kind,id,skill,anchor,hold,true,mana,maximum,seed,infinite);
            if(actor==null)return false;
            previewCaster=actor;ClearMagic();
            return true;
        }
        void TickOtherCasters(float dt)
        {
            if(MonstersEnabled && Encounter!=null)
            {
                for(int i=0;i<Encounter.Count;i++)
                {
                    var enemy=Encounter[i];var def=enemy.Archetype;
                    if(!enemy.Alive || !def || !def.MagicSkill || !def.MagicSkill.Spell)continue;
                    bool present=false;
                    foreach(var actor in otherMagic)if(actor.Id==i && actor.Generation==enemy.SpawnGeneration){present=true;break;}
                    if(!present)AddSpellSource(SpellActorKind.敌人,i,def.MagicSkill,enemy.Position,def.MagicHold,false);
                }
            }
            for(int i=otherMagic.Count-1;i>=0;i--)
            {
                var a=otherMagic[i];var c=a.Cast;
                if(a.Kind==SpellActorKind.玩家)
                {
                    AdvanceFlights(a,dt);
                    if(a.Flights.Count==0){a.Dispose();otherMagic.RemoveAt(i);}
                    continue;
                }
                bool alive=a.Id<0 || MonstersEnabled && a.Id<Encounter.Count && Encounter[a.Id].Alive && Encounter[a.Id].SpawnGeneration==a.Generation;
                bool interrupted=!alive || a.Id>=0 && Encounter[a.Id].Phase==SlimePhase.Stagger;
                if(!alive && a.Flights.Count==0){a.Dispose();otherMagic.RemoveAt(i);continue;}
                if(alive && a.Id>=0)a.Feet=Encounter[a.Id].Position+Vector3.up*Encounter[a.Id].HopHeight;
                a.Tip=a.Feet+Vector3.up*(a.Kind==SpellActorKind.机关?.3f:1.35f);
                if(interrupted && c.Busy){a.DiscardHeld();c.Cancel();}
                var spell=c.Stats.Spell;
                Vector3 aim=fighter.position;
                float range=Vector3.Distance(a.Feet,aim);
                if(!interrupted && !c.Busy && (!a.Started || !a.Single) && skillClock>=a.Next &&
                    (a.Single || range<=Mathf.Min(spell.Range,Encounter[a.Id].DetectionRange)))
                {
                    a.Started=true;
                    if(c.Begin(aim))
                    {
                        var run=BeginMagicRun(a);
                        MagicEventAt(MagicEvent.起手,run,a.Id);
                    }
                    a.Next=skillClock+Mathf.Max(a.Skill.Cooldown,a.Single?0:Mathf.Max(.05f,Encounter[a.Id].Archetype.MagicInterval));
                }
                if(c.Aiming)
                {
                    c.Target=SpellFloor(a.Feet+Vector3.ClampMagnitude(aim-a.Feet,spell.Range));
                    if(c.Stage==SpellStage.引导 && c.Held+.00001f>=a.Hold && c.Stats.Recipe.Input!=SpellInputMode.瞬发)
                    {
                        if(c.Count>0)c.Release();
                        else c.Cancel();
                    }
                }
                TickActor(a,dt);PresentActor(a);
                if(a.Kind==SpellActorKind.机关 && a.Started && !c.Busy && a.Flights.Count==0 && c.MediaTime<0 && a!=previewCaster)
                {a.Dispose();otherMagic.RemoveAt(i);}
            }
        }
        internal int TrialSpellSeed(int seed)=>seed^(previewCaster?.Id??0);
        SpellActor previewCaster;
        void ResolveMagicDamage(SkillRun run,int target,int amount,Vector3 point,string label,float knockback=0)
        {
            if(run?.SpellSnapshot==null){ApplySkillDamage(run,run?.Cast,target,amount,point,label,0,knockback);return;}
            if(amount<=0 || !ValidOpponent(target))return;
            bool previous=resolvingSpell;
            resolvingSpell=true;
            try
            {
                if(target==CasterSkillTarget)ReceiveSlimeHit(amount,point,0);
                else
                {
                    foreach(var actor in otherMagic)
                        if(actor.Id==target && actor.Shield>0)
                        {
                            int absorb=Mathf.Min((int)actor.Shield,amount);
                            actor.Shield-=absorb;amount-=absorb;
                        }
                    if(amount>0)ApplySkillDamage(run,run.Cast,target,amount,point,label,run.Cast.Time,knockback);
                }
            }
            finally{resolvingSpell=previous;}
        }
    }
}
