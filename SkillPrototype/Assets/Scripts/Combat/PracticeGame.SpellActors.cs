using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        sealed class SpellActor : IDisposable
        {
            public readonly SpellActorKind Kind;
            public readonly int Id;
            public readonly SkillDefinition Skill;
            public readonly SpellArt Art;
            public readonly System.Random Random;
            public readonly List<SpellUnit> Held=new(),Flights=new();
            public SpellCastRuntime Cast;
            public SkillRun Run;
            public Vector3 Feet,Tip;
            public float Hold,Next,Shield;
            public int Generation;
            public bool Single,Started;
            public SpellActor(SpellActorKind kind,int id,SkillDefinition skill,SpellCastRuntime cast,Transform parent,System.Random random)
            {
                Kind=kind;Id=id;Skill=skill;Cast=cast;Random=random;
                Art=new SpellArt(parent,cast.Stats);
            }
            public void DiscardHeld()
            {
                foreach(var unit in Held)unit.View.Dispose();
                Held.Clear();
            }
            public void Dispose()
            {
                DiscardHeld();
                foreach(var unit in Flights)unit.View.Dispose();
                Flights.Clear();Art.Dispose();
            }
        }

        sealed class SpellUnit
        {
            public SpellUnitView View;
            public SkillRun Run;
            public Vector2 Offset;
            public float Seed,Age,Damage,Radius,Size;
            public SpellRoute Route;
            public bool Fading;
            public readonly Dictionary<int,(int count,float next)> Contacts=new();
        }
        readonly List<SpellActor> otherMagic=new();
        internal Vector3 CurrentSpellTip=>playerMagic?.Tip??Vector3.zero;
        public SpellCastRuntime TrialCaster=>previewCaster?.Cast??SpellCast;
        int sceneCasterId=-10;
        SkillRun BeginMagicRun(SpellActor actor)
        {
            var run=new SkillRun{Definition=actor.Skill,SpellSnapshot=actor.Cast.Stats,MagicOwner=actor,Caster=actor.Id,
                Aim=actor.Cast.Target-actor.Feet,CostCommitted=true};
            run.Cast=new SkillCast{Run=run,Id=++CastCount,Move=actor.Skill.EntryMove};
            actor.Run=run;
            return run;
        }

        void Gather(SpellActor actor)
        {
            var c=actor.Cast;var recipe=c.Stats.Recipe;
            int count=recipe.Count(recipe.Input==SpellInputMode.持续引导?1:c.Count);
            while(actor.Held.Count<count)
                actor.Held.Add(new SpellUnit{View=actor.Art.CreateUnit(),Seed=(float)actor.Random.NextDouble(),Run=actor.Run});
            for(int i=0;i<count;i++)
            {
                var unit=actor.Held[i];unit.Offset=recipe.Offset(i,count,unit.Seed);
                unit.Size=c.Stats.Size*(recipe.Multiple?.36f:.22f+.095f*c.Count);
            }
            SpellLog($"凝聚 {c.Count}/{c.Stats.Limit} · {count} 个实体 · 剩余法力 {c.Mana:0.##}",actor.Run);
            MagicEventAt(MagicEvent.凝聚,actor.Run,actor.Id);
        }
        void PresentActor(SpellActor actor)
        {
            var c=actor.Cast;var r=c.Stats.Recipe;
            actor.Art.Draw(c,actor.Tip,actor.Feet);
            foreach(var o in actor.Held)
            {
                var route=SpellRouting.Route(c.Stats,actor.Feet,actor.Tip,c.Target,o.Offset,c.Held,SpellFloor);
                o.View.Hold(route.At(0),o.Size,c.Held,r.ShowCharging);
            }
        }
        void Emit(SpellActor actor)
        {
            var c=actor.Cast;var s=c.Stats.Spell;
            if(actor==playerMagic)
            {
                float carry=c.Time;
                if(c.Stage==SpellStage.收招)c.Time=0;
                Pose(lastMoveAmount,0);c.Time=carry;
                if(actor.Skill.Cooldown>0)skillCooldowns[actor.Skill]=skillClock+actor.Skill.Cooldown;
            }
            LastSpellOrigin=actor.Tip;
            for(int i=0;i<actor.Held.Count;i++)
            {
                var o=actor.Held[i];
                o.Route=SpellRouting.Route(c.Stats,actor.Feet,actor.Tip,c.Target,o.Offset,c.Held,SpellFloor);
                o.Age=-s.Score.Delay-i/Mathf.Max(1,s.Batch)*s.Stagger;
                o.Damage=c.Stats.Damage(c.Count)*actor.Skill.BaseDamageScale;
                o.Radius=c.Stats.Radius(c.Count);
                o.View.Hold(o.Route.At(0),o.Size,0,o.Age>=0 && s.Score.Effect.Contains(0) && c.Stats.Recipe.ShowCharging);
                actor.Flights.Add(o);SpellShots++;
            }
            SpellLog($"{actor.Kind} · {s.Label} · 出手 {actor.Held.Count} · 基础伤害 {c.Stats.Damage(c.Count):0.#}",actor.Run);
            actor.Held.Clear();
            MagicEventAt(MagicEvent.出手,actor.Run,actor.Id);
        }

        void TickActor(SpellActor actor,float dt)
        {
            var c=actor.Cast;
            if(c.Busy && actor.Run!=null)actor.Run.Cast.Time+=dt;
            AdvanceFlights(actor,dt);
            if(c.Busy)c.Tick(dt,()=>Gather(actor),()=>Emit(actor));
            else c.Tick(dt,null,null);
        }

        void AdvanceFlights(SpellActor actor,float dt)
        {
            for(int i=actor.Flights.Count-1;i>=0;i--)
            {
                var unit=actor.Flights[i];
                if(!StepUnit(unit,dt))continue;
                unit.View.Dispose();actor.Flights.RemoveAt(i);
            }
        }

        bool StepUnit(SpellUnit unit,float dt)
        {
            var route=unit.Route;var r=route.Recipe;var track=r.Spell.Score;
            float prev=Mathf.Max(0,unit.Age);
            unit.Age+=dt;
            if(unit.Age<0)return false;
            if(unit.Fading)
            {
                unit.View.Dissolve(unit.Age/r.Fade,unit.Radius);
                return unit.Age>=r.Fade;
            }
            float travel=track.Travel.Start;
            float finish=travel+route.Duration;
            float t=Mathf.Clamp01((unit.Age-travel)/route.Duration);
            float start=Mathf.Clamp01((prev-travel)/route.Duration);
            var before=route.At(start);var point=route.At(t);
            var source=unit.Run.MagicOwner;
            bool active=track.Contact.Contains(unit.Age);
            bool arrived=t>=1;
            if(active && r.Contact==SpellContactMode.首次接触爆发)
            {
                float nearest=2;
                var shape=TouchShape(r,unit.Run.SpellSnapshot);
                var a=new CombatShapePose(shape,before,route.Facing);
                var b=new CombatShapePose(shape,point,route.Facing);
                if(FirstBlocker(environment,LevelCollisionChannel.Projectile,a,b,shape.Id,out var wall))
                    nearest=wall.Contact.Fraction;
                for(int k=FirstOpponent(source);k<OpponentEnd(source);k++)
                    if(ValidOpponent(k) && SpellTouches(k,a,b,out var contact))nearest=Mathf.Min(nearest,contact.Contact.Fraction);
                if(nearest<=1){point=Vector3.Lerp(before,point,nearest);arrived=true;}
            }
            unit.View.Update(route,point,t,unit.Age,unit.Size,track.Effect.Contains(unit.Age));
            if(active && (!r.Burst || arrived))
            {
                for(int k=FirstOpponent(source);k<OpponentEnd(source);k++)
                {
                    if(!ValidOpponent(k) || !SkillTargetPosition(k,out var feet))continue;
                    if(r.Burst)
                    {
                        if(Ground(feet-point).magnitude>unit.Radius+.32f)continue;
                    }
                    else
                    {
                        bool touching=OverlapsUnit(unit,k,feet,before,point,t);
                        unit.Contacts.TryGetValue(k,out var last);
                        if(!touching)
                        {
                            if(r.Contact==SpellContactMode.持续接触 && last.count>0)unit.Contacts[k]=(last.count,0);
                            continue;
                        }
                        if(last.next>unit.Age+.00001f || last.count>0 && r.Contact==SpellContactMode.每目标一次 ||
                            r.MaxHits>0 && last.count>=r.MaxHits)continue;
                        unit.Contacts[k]=(last.count+1,unit.Age+Mathf.Max(.025f,r.Period));
                    }
                    SpellImpact(unit.Run,k,unit.Damage,point);
                }
            }
            if(!arrived || !r.Burst && unit.Age<finish+r.Stay)return false;
            unit.Fading=true;unit.Age=0;
            unit.View.Impact(point);
            return false;
        }
        static int FirstOpponent(SpellActor actor,bool monsters)=>actor.Kind==SpellActorKind.玩家?(monsters?0:DummySkillTarget):CasterSkillTarget;
        int FirstOpponent(SpellActor actor)=>FirstOpponent(actor,MonstersEnabled);
        int OpponentEnd(SpellActor actor)=>actor.Kind==SpellActorKind.玩家?(MonstersEnabled?Encounter.Count:0):CasterSkillTarget+1;
        bool ValidOpponent(int id)=>id>=0?Encounter[id].Alive:TrySkillHealth(id,out int hp) && hp>0;
        static CombatShape TouchShape(SpellRecipe r,SpellStats stats)=>new()
        {
            Id="Spell",Kind=r.Volume switch {SpellVolume.盒=>CombatShapeKind.Box,SpellVolume.胶囊=>CombatShapeKind.Capsule,_=>CombatShapeKind.Sphere},
            Radius=r.HitRadius*stats.Size,Height=Mathf.Max(r.HitHeight,2*r.HitRadius)*stats.Size,Size=r.HitSize*stats.Size
        };
        bool SpellTouches(int id,CombatShapePose a,CombatShapePose b,out ShapeImpact hit)
        {
            if(id!=CasterSkillTarget)return HitTarget(id,a,b,"Spell",out hit,0,1);
            return HitBody(PlayerCollisionBody,LegacyHurtbox("player",SlimeMotion.FighterRadius,1.7f),fighter.position,fighter.position,
                fighter,a,b,"Spell",out hit,fighterArt.CollisionAnchor,playerHurtboxWindows,playerHurtboxWindowTime,playerHurtboxWindowTime);
        }
        bool OverlapsUnit(SpellUnit unit,int id,Vector3 feet,Vector3 before,Vector3 point,float progress)
        {
            var route=unit.Route;var r=route.Recipe;
            if(r.Volume==SpellVolume.圆柱)
            {
                if(id>=0)feet.y+=Encounter[id].HopHeight;
                var center=r.Grow?route.From:point;
                float radius=unit.Run.SpellSnapshot.Area;
                float top=center.y+(r.Grow?Mathf.Max(0,point.y-center.y):r.HitHeight);
                float extra=id>=0?Encounter[id].BodyRadius:id==DummySkillTarget?.52f:SlimeMotion.FighterRadius;
                return top>=feet.y && center.y<=feet.y+1.7f && Ground(feet-center).sqrMagnitude<=(radius+extra)*(radius+extra);
            }
            var shape=TouchShape(r,unit.Run.SpellSnapshot);
            if(!r.Grow)return SpellTouches(id,new CombatShapePose(shape,before,route.Facing),new CombatShapePose(shape,point,route.Facing),out _);
            Vector3 previous=route.At(0);
            int segments=r.Path==SpellTrajectory.自由曲线?12:1;
            for(int j=1;j<=segments;j++)
            {
                Vector3 p=route.At(progress*j/segments);
                if(SpellTouches(id,new CombatShapePose(shape,previous,route.Facing),new CombatShapePose(shape,p,route.Facing),out _))return true;
                previous=p;
            }
            return false;
        }
    }
}
