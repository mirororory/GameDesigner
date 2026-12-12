using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        readonly List<(SkillBuff buff,int target)> pulseQueue=new();
        readonly List<(float time,Vector3 pos,int damage,SkillRun run,string key)> pulses=new();
        readonly HashSet<MagicEffectDefinition> magicStack=new();
        static MagicFactionDefinition Attacker(SkillRun run)=>run?.SpellSnapshot?.Build?.Circle?.Faction;
        MagicAffinity MatchAffinity(SkillRun run,int target)
        {
            var table=run?.SpellSnapshot?.Spell.Affinity;
            if(!table || target==run.Caster)return null;
            var defense=target>=0 && Encounter[target].Archetype && Encounter[target].Archetype.MagicFaction ? Encounter[target].Archetype.MagicFaction :
                target==CasterSkillTarget?SpellCast?.Stats.Build?.Circle?.Faction??DummyFaction:DummyFaction;
            return table.Find(Attacker(run),defense);
        }
        float MagicDuration(SkillRun run,int target)=>Mathf.Max(.01f,(MatchAffinity(run,target)?.Duration??1)*
            (1+run.SpellSnapshot.Get(MagicStat.状态延长百分比)*.01f));
        internal float MagicSpeed(SlimeAgent slime)
        {
            float speed=1;
            foreach(var pair in skillBuffs)
                if(pair.Key.Item1>=0 && pair.Key.Item1<Encounter.Count && Encounter[pair.Key.Item1]==slime && pair.Value.Status)
                    speed=Mathf.Min(speed,1-pair.Value.Status.Slow);
            return Mathf.Clamp01(speed);
        }
        void SpellImpact(SkillRun run,int target,float damage,Vector3 center)
        {
            if(!TrySkillHealth(target,out int before)||before<=0)return;
            var stats=run?.SpellSnapshot??SpellCast.Stats;
            float factor=MatchAffinity(run,target)?.Damage??1;
            if(before<=.3f*(target>=0?Encounter[target].MaxHealth:MaxHealth))factor*=1+.01f*stats.Get(MagicStat.低血增伤百分比);
            if(run.MagicOwner.Random.NextDouble()*100<stats.Get(MagicStat.暴击率))factor*=1.5f+.01f*stats.Get(MagicStat.暴击伤害百分比);
            int final=Mathf.Max(0,Mathf.RoundToInt(damage*factor));
            SpellLog($"{SkillTargetLabel(target)} · {damage:0.#} × {factor:0.##} → {final}",run);
            if(final==0)return;
            ResolveMagicDamage(run,target,final,center,stats.Spell.Label,stats.Spell.Knockback);
            if(!TrySkillHealth(target,out int after)||after>=before)return;
            SpellHits++;
            var table=stats.Spell.Affinity;
            if(table && after>0)
            {
                var reactions=new List<MagicReactionDefinition>();
                foreach(var r in table.Reactions)
                    if(r && r.Source==Attacker(run) && SkillStatusStacks(r.Requires,run.Definition.Id,target,run.Caster)>0)reactions.Add(r);
                reactions.Sort((a,b)=>a.Priority!=b.Priority?b.Priority.CompareTo(a.Priority):string.CompareOrdinal(a.Label,b.Label));
                foreach(var reaction in reactions)
                {
                    if(SkillStatusStacks(reaction.Requires,run.Definition.Id,target,run.Caster)<=0)continue;
                    if(reaction.Consume>0)ConsumeMagicStatus(run,target,reaction.Requires,reaction.Consume);
                    ApplyMagic(reaction.Effect,1,MagicEvent.命中,run,target,before-after);
                }
                ApplyMagic(MatchAffinity(run,target)?.Effect,1,MagicEvent.命中,run,target,before-after);
            }
            MagicEventAt(MagicEvent.命中,run,target,before-after);
            if(TrySkillHealth(target,out after) && after==0)MagicEventAt(MagicEvent.击杀,run,target,before);
        }
        void ConsumeMagicStatus(SkillRun run,int target,SkillStatusDefinition status,int amount)
        {
            if(!status)return;
            var key=StatusKey(target,status,null,run.Definition.Id,run.Caster);
            if(!skillBuffs.TryGetValue(key,out var buff))return;
            if(buff.Stacks>amount){buff.Stacks-=amount;return;}
            RemoveSkillBuff(target,new SkillAtom{Kind=SkillAtomKind.ConsumeBuff,Status=status},run,run.Cast,0);
        }
        void TriggerMagicStatus(SkillBuff buff,SkillTrigger trigger,int target)
        {
            if(!buff.Status || buff.Status.Effects.Length==0)return;
            var evt=trigger switch
            {
                SkillTrigger.StatusExpired=>MagicEvent.到期,SkillTrigger.StatusConsumed=>MagicEvent.消耗,
                SkillTrigger.StatusStackCapped=>MagicEvent.满层,SkillTrigger.StatusDispelled=>MagicEvent.驱散,
                _=>MagicEvent.状态施加
            };
            StatusEffects(buff,evt,target);
        }
        void StatusEffects(SkillBuff buff,MagicEvent evt,int target)
        {
            var run=buff.Cast?.Run;
            if(run?.MagicOwner==null)return;
            foreach(var effect in buff.Status.Effects)ApplyMagic(effect,1,evt,run,target,0,buff.Stacks);
        }
        void TickMagicStatuses()
        {
            for(int i=pulses.Count-1;i>=0;i--)
            {
                var p=pulses[i];if(skillClock<p.time)continue;pulses.RemoveAt(i);
                for(int k=FirstOpponent(p.run.MagicOwner);k<OpponentEnd(p.run.MagicOwner);k++)
                    if(SkillTargetPosition(k,out var q) && Ground(q-p.pos).magnitude<=1.5f)
                        ResolveMagicDamage(p.run,k,p.damage,p.pos,p.key);
            }
            pulseQueue.Clear();
            foreach(var pair in skillBuffs)
            {
                var buff=pair.Value;
                if(!buff.Status || buff.Status.Effects.Length==0 || skillClock+.00001f<buff.NextPulse || buff.NextPulse>buff.Expires+.0001f)continue;
                buff.NextPulse+=Mathf.Max(.05f,buff.Status.Interval);
                pulseQueue.Add((buff,pair.Key.Item1));
            }
            foreach(var pair in pulseQueue)
                if(skillBuffs.ContainsValue(pair.buff))StatusEffects(pair.buff,MagicEvent.周期,pair.target);
        }
        void MagicEventAt(MagicEvent evt,SkillRun run,int target,int damage=0)
        {
            if(run?.SpellSnapshot==null)return;
            foreach(var (effect,power) in run.SpellSnapshot.Effects)ApplyMagic(effect,power,evt,run,target,damage);
        }
        void ApplyMagic(MagicEffectDefinition effect,float power,MagicEvent evt,SkillRun run,int target,int damage,int layers=1)
        {
            if(!effect || magicStack.Count>=12 || !magicStack.Add(effect))return;
            try
            {
                foreach(var r in effect.Rules)
                {
                    if(r==null || r.When!=evt || !TrySkillHealth(target,out int hp))continue;
                    int owner=r.Self?run.Caster:target;
                    bool player=run.Caster==CasterSkillTarget;
                    int stacks=r.Requires?SkillStatusStacks(r.Requires,run.Definition.Id,target,run.Caster):layers;
                    if(r.Requires && stacks<r.Stacks || r.Health<100 && hp*100f>r.Health*(target>=0?Encounter[target].MaxHealth:MaxHealth))continue;
                    run.MagicUses??=new();
                    var uses=run.MagicUses.TryGetValue((r,target),out var prior)?prior:default;
                    if(uses.ready>skillClock || r.Limit>0 && uses.count>=r.Limit)continue;
                    run.MagicUses[(r,target)]=(uses.count+1,skillClock+r.Cooldown);
                    float v=SpellStats.Amount(r,power)*(r.Scale switch
                    {
                        MagicScale.实际伤害百分比=>damage*.01f,MagicScale.状态层数=>stacks,
                        MagicScale.符文种类数=>run.SpellSnapshot?.Build?.Groups.Length??0,
                        MagicScale.已损生命比例=>1-PlayerHealth/(float)MaxHealth,
                        MagicScale.法术基础伤害百分比=>((run?.SpellSnapshot??SpellCast?.Stats)?.Damage(1)??0)*.01f,_=>1
                    });
                    int amount=Mathf.RoundToInt(Mathf.Clamp(v,0,10000));
                    var caster=run.MagicOwner?.Cast;
                    SpellLog($"{effect.Label} · {evt} · {r.Stat} {v:0.##}",run);
                    switch(r.Stat)
                    {
                        case MagicStat.回魔:
                        case MagicStat.伤害转化法力百分比:
                            if(caster!=null)caster.Mana+=r.Stat==MagicStat.回魔?v:damage*v*.01f;break;
                        case MagicStat.护盾:
                            if(player)SpellShield=Mathf.Clamp(SpellShield+v,0,MaxHealth);
                            else if(run.MagicOwner!=null)run.MagicOwner.Shield=Mathf.Max(0,run.MagicOwner.Shield+v);
                            break;
                        case MagicStat.回复耐力: if(player)Stamina=Mathf.Clamp(Stamina+v,0,MaxStamina);break;
                        case MagicStat.消耗生命: if(player)PlayerHealth=Mathf.Max(1,PlayerHealth-amount);break;
                        case MagicStat.吸血百分比:
                        case MagicStat.回复生命:
                            HealSkillRecipient(run,run.Cast,run.Caster,new SkillAtom{Value=r.Stat==MagicStat.回复生命?v:damage*v*.01f},0);break;
                        case MagicStat.消耗状态:ConsumeMagicStatus(run,owner,r.Status,amount);break;
                        case MagicStat.施加状态:
                            if(!r.Status || amount==0 || Array.IndexOf(MatchAffinity(run,owner)?.Immunity??Array.Empty<SkillStatusDefinition>(),r.Status)>=0)break;
                            AddSkillBuff(owner,new SkillAtom{Kind=SkillAtomKind.AddBuff,Status=r.Status,Value=amount},run.Definition.Id,run.Caster,run,run.Cast,0);break;
                        case MagicStat.净化:
                            foreach(var pair in new List<((int,string,string,int) Key,SkillBuff Buff)>(StatusSnapshot(owner)))
                                if(pair.Buff.Status && pair.Buff.Status.Negative && pair.Buff.Status.Dispellable && amount-->0 && skillBuffs.Remove(pair.Key))
                                    DispatchStatusEvent(pair.Buff,SkillTrigger.StatusDispelled,pair.Key.Item2,owner,0,run,run.Cast);
                            break;
                        case MagicStat.追加伤害:
                            if(SkillTargetPosition(owner,out var pos))ResolveMagicDamage(run,owner,amount,pos,effect.Label);break;
                        case MagicStat.燃烧地面:
                        case MagicStat.延时回响:
                            if(SkillTargetPosition(target,out var point))
                                for(int k=1;k<=(r.Stat==MagicStat.燃烧地面?3:1);k++)pulses.Add((skillClock+.5f*k,point,amount,run,effect.Label));
                            break;
                        case MagicStat.分裂伤害:
                        case MagicStat.反伤:
                        case MagicStat.弹射伤害:
                            if(!SkillTargetPosition(target,out var origin))break;
                            for(int j=FirstOpponent(run.MagicOwner);j<OpponentEnd(run.MagicOwner);j++)
                                if(j!=target && SkillTargetPosition(j,out var q) && Vector3.Distance(q,origin)<=5)
                                {
                                    ResolveMagicDamage(run,j,amount,origin,effect.Label);
                                    if(r.Stat==MagicStat.弹射伤害)break;
                                }
                            break;
                    }
                }
            }
            finally{magicStack.Remove(effect);}
        }
        IEnumerable<((int,string,string,int),SkillBuff)> StatusSnapshot(int target)
        {
            foreach(var pair in skillBuffs)if(pair.Key.Item1==target) yield return (pair.Key,pair.Value);
        }
    }
}
