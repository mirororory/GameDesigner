using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed class SpellStats
    {
        public readonly List<(MagicEffectDefinition effect,float power)> Effects = new();
        public readonly SpellDefinition Spell;
        public readonly SpellRecipe Recipe;
        public readonly List<string> Sources=new();
        public readonly MagicCircleBuild Build;
        public readonly float Cost, Interval, Area, Speed, Size, Walk;
        public readonly int Limit;
        public readonly float Raise,Recover,Power,StartWear,StepWear,LaunchWear;
        readonly Dictionary<MagicStat,float> stats = new();
        public float Get(MagicStat key)=>stats.TryGetValue(key,out var value)?value:0;
        public static float Amount(MagicRule r,float power)
        {
            float value=r.Value*(r.Amplify?power:1);
            return r.Cap>0?Mathf.Clamp(value,-r.Cap,r.Cap):value;
        }
        public SpellStats(SpellDefinition spell, StaffRuntimeState staff=null)
        {
            Spell=spell; Recipe=new SpellRecipe(spell); Build=spell.Build;
            void Add(MagicEffectDefinition[] list,float power=1,bool powerSource=true)
            {
                foreach(var effect in list)
                {
                    if(!effect) continue;
                    Effects.Add((effect,power));
                    foreach(var rule in effect.Rules)
                        if(rule!=null && rule.When==MagicEvent.常驻)
                            {
                                float amount=Amount(rule,power);
                                bool open=powerSource || spell.Allows(rule.Stat);
                                if(open)stats[rule.Stat]=Get(rule.Stat)+amount;
                                Sources.Add($"{effect.Label} · {rule.Stat} {amount:+0.##;-0.##;0} {(open?"":"（未开放）")}");
                            }
                }
            }
            Add(spell.Effects);
            if(Build && Build.Circle)
            {
                var circle=Build.Circle;
                if(circle.Faction) Add(circle.Faction.Effects);
                Add(circle.Effects);
                foreach(var g in Build.Groups)
                    if(g.Rune) Add(g.Rune.Effects,Mathf.Max(0,g.Rune.Power.Evaluate((int)Build.Order)),false);
            }
            var model=staff?.Staff;
            Raise=Mathf.Max(.01f,spell.Sequence.Raise*(model?model.Raise.Evaluate(staff.Mass):1));
            Recover=Mathf.Max(.01f,spell.Sequence.Recover*(model?model.Recover.Evaluate(staff.Mass):1));
            Power=model?Mathf.Max(0,model.Power.Evaluate(staff.Condition)):1;
            var wear=spell.WearProfile;
            StartWear=wear?wear.Start*wear.Load:.1f;
            StepWear=wear?wear.Step*wear.Load:.15f;
            LaunchWear=wear?wear.Launch*wear.Load:.3f;
            if(model)
            {
                void Equip(MagicStat stat,float value)
                {
                    if(value==0)return;
                    if(spell.Allows(stat))stats[stat]=Get(stat)+value;
                    Sources.Add($"{model.Label} · {stat} {value:+0.##;-0.##;0} {(spell.Allows(stat)?"":"（未开放）")}");
                }
                Equip(MagicStat.伤害百分比,staff.Bonus.Power);
                Equip(MagicStat.节省法力百分比,staff.Bonus.Economy);
                Equip(MagicStat.凝聚加速百分比,staff.Bonus.Channel);
                Equip(MagicStat.按种类增伤百分比,staff.Bonus.Resonance);
            }
            float Factor(MagicStat stat)=>Mathf.Clamp(1-Get(stat)*.01f,.1f,10);
            Cost=Mathf.Max(.1f,spell.Cost*(model?model.Cost.Evaluate(staff.Condition)*(1+staff.ExtraCost):1)*Factor(MagicStat.节省法力百分比));
            Interval=Mathf.Max(.025f,spell.Interval*Factor(MagicStat.凝聚加速百分比));
            Limit=Mathf.Clamp(spell.Limit+Mathf.RoundToInt(Get(Recipe.Multiple?MagicStat.数量上限:MagicStat.强化上限)),1,128);
            if(Recipe.Multiple && Recipe.Input!=SpellInputMode.持续引导)
                Limit=Mathf.Min(Limit,256/Mathf.Clamp(Recipe.Copies,1,128));
            Area=spell.Area*Factor(MagicStat.散布缩小百分比);
            Speed=Mathf.Max(.1f,spell.Speed*(1+Get(MagicStat.落速百分比)*.01f));
            Size=Mathf.Max(.1f,1+Get(MagicStat.尺寸百分比)*.01f);
            Walk=Mathf.Clamp01(spell.Walk+Get(MagicStat.引导移速百分比)*.01f);
        }
        public float Damage(int level)
        {
            int kinds=Build?Build.Groups.Length:0;
            return Power*Spell.Damage.Evaluate(Recipe.Level(level))*(1+.01f*(Get(MagicStat.伤害百分比)+
                kinds*Get(MagicStat.按种类增伤百分比)+(kinds==1?Get(MagicStat.唯一符文增伤百分比):0)));
        }
        public float Radius(int level)=>Mathf.Max(.05f,Spell.Blast.Evaluate(Recipe.Level(level))*(1+.01f*Get(MagicStat.半径百分比)));
    }

    public enum SpellStage { 待机, 举杖, 引导, 释放, 收招 }
    public sealed class SpellCastRuntime
    {
        public SpellStats Stats { get; private set; }
        public readonly MagicResourceRuntime Resources;
        public readonly StaffRuntimeState Staff;
        public bool Infusing { get; private set; }
        public float Available=>Mana+(Staff?.Stored??0);
        internal float MediaTime {get; private set;}=-1;
        float mediaEnd;
        public float Clock=>Stage switch
        {
            SpellStage.举杖=>Time,SpellStage.引导=>Stats.Raise+Held,
            SpellStage.释放=>Stats.Raise+Held+Time,SpellStage.收招=>Stats.Raise+Held+(Stats.Recipe.Input==SpellInputMode.持续引导?0:Stats.Spell.Sequence.Launch)+Time,_=>0
        };
        public float Mana { get=>Resources.Mana; set=>Resources.Mana=Mathf.Clamp(value,0,Resources.MaxMana); }
        public float Rest { get=>Resources.Rest; set=>Resources.Rest=value; }
        public SpellStage Stage { get; private set; }
        public float Held, Time;
        public int Count;
        public bool Infinite;
        public Vector3 Target;
        public bool Busy=>Stage!=SpellStage.待机;
        public bool Aiming=>Stage==SpellStage.举杖 || Stage==SpellStage.引导;
        public bool Full=>Staff?.Broken==true || Count>=Stats.Limit || !Infinite && Available+.00001f<Stats.Cost;
        public SpellCastRuntime(SpellDefinition spell,float mana)
            :this(spell,new MagicResourceRuntime(spell.MaxMana,mana),spell.Loadout){}
        public SpellCastRuntime(SpellDefinition spell,MagicResourceRuntime resources,StaffLoadout build)
        {
            Resources=resources;
            Staff=resources.Equip(build);
            Stats=new SpellStats(spell,Staff);
        }
        public void RefreshStats()
        {
            if(Staff!=null && !Busy)Stats=new SpellStats(Stats.Spell,Staff);
        }
        public void Infuse(bool held)
        {
            Infusing=held && !Busy && Staff!=null && !Staff.Broken && Mana>0 && Staff.Stored<Staff.MaxEnergy;
            if(Infusing)Rest=0;
        }
        public bool Begin(Vector3 target)
        {
            if(Busy || Staff?.Broken==true) return false;
            Infuse(false);
            RefreshStats();
            if(!Infinite && Available+.00001f<Stats.Cost)return false;
            Staff?.Wear(Stats.StartWear);
            Time=Held=Rest=0;Count=0;Target=target;Stage=SpellStage.举杖;
            MediaTime=0;mediaEnd=Stats.Spell.Score.Layers.ContentEnd();
            return true;
        }
        public void Cancel(){MediaTime=-1;Stage=SpellStage.待机;Time=Held=Rest=0;Count=0;RefreshStats();}
        public void Release()
        {
            if(!Aiming || Stats.Recipe.Input==SpellInputMode.瞬发) return;
            if(Stats.Recipe.Input==SpellInputMode.持续引导 && Count>0){Stage=SpellStage.收招;Time=0;return;}
            if(Count==0) {Cancel();return;}
            Time=0;Stage=SpellStage.释放;
        }
        public void Tick(float dt,Action onCharge,Action onLaunch)
        {
            var s=Stats.Spell;var seq=s.Sequence;
            if(MediaTime>=0)MediaTime+=dt;
            if(!Busy)
            {
                if(MediaTime>mediaEnd)MediaTime=-1;
                if(Infusing)
                {
                    Mana-=Staff.Infuse(dt,Mana);
                    Infuse(true);
                    return;
                }
                Rest+=dt;
                Mana+=(s.Regen+(Staff?.Regen??0))*Mathf.Clamp(Rest-s.RegenDelay,0,dt);
                return;
            }
            Time+=dt;
            if(Stage==SpellStage.举杖 && Time>=Stats.Raise-.000001f)
            {
                Time=Mathf.Max(0,Time-Stats.Raise);Stage=SpellStage.引导;
            }
            if(Stage==SpellStage.引导)
            {
                if(Count==0 && Full){Cancel();return;}
                Held=Stats.Recipe.Input==SpellInputMode.瞬发?0:Time;
                while(Stage==SpellStage.引导 && !Full && (Stats.Recipe.Input==SpellInputMode.瞬发 || Held+.00005f>=(Count+1)*Stats.Interval))
                {
                    if(!Infinite && !Resources.Pay(Staff,Stats.Cost))break;
                    Staff?.Wear(Stats.StepWear);
                    Count++;onCharge?.Invoke();
                    if(Stats.Recipe.Input==SpellInputMode.瞬发){Stage=SpellStage.释放;break;}
                    if(Stats.Recipe.Input==SpellInputMode.持续引导)
                    {
                        Staff?.Wear(Stats.LaunchWear);
                        onLaunch?.Invoke();
                    }
                }
            }
            if(Stage==SpellStage.释放 && Time>=seq.Launch-.000001f)
            {
                Time=Mathf.Max(0,Time-seq.Launch);Stage=SpellStage.收招;
                Staff?.Wear(Stats.LaunchWear);
                onLaunch?.Invoke();
            }
            if(Stage==SpellStage.收招 && Time>=Stats.Recover)
            {
                float elapsed=MediaTime;
                Cancel();
                if(elapsed<=mediaEnd)MediaTime=elapsed;
            }
        }
    }
}
