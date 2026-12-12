using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public readonly struct GemFit
    {
        public readonly int Rank;
        public readonly float Score, Power, Wear;
        public string Label=>Rank switch {4=>"共鸣",3=>"适配",2=>"一般",1=>"排斥",_=>"严重冲突"};
        public GemFit(float score,int rank,float power,float wear)
        {
            Score=score; Rank=rank; Power=power; Wear=wear;
        }
    }

    public static class GemCompatibilityResolver
    {
        public static GemFit Resolve(StaffLoadout build,int index,float stability=0)
        {
            var staff=build.Staff;
            var socket=staff.Sockets[index];
            var gem=build.At(index);
            if(!gem || !socket.Fits(gem))return default;
            var t=staff.Tuning;
            float Match<T>(T[] allowed,T actual)=>allowed.Length==0?.8f:Array.IndexOf(allowed,actual)>=0?1:0;
            float relation=.8f;
            for(int i=0;i<staff.Sockets.Length;i++)
            {
                var other=build.At(i);
                if(i==index || !other)continue;
                if(Array.IndexOf(gem.Rivals,other)>=0 || Array.IndexOf(other.Rivals,gem)>=0){relation=0;break;}
                if(Array.IndexOf(gem.Allies,other)>=0 || Array.IndexOf(other.Allies,gem)>=0)relation=1;
            }
            var w=Vector4.Max(t.Weights,Vector4.zero);
            var match=new Vector4(socket.Universal?.8f:socket.Preferred==gem.Family?1:0,
                Match(gem.Staves,staff.Kind),Match(gem.Materials,staff.Surface),
                !staff.Faction || !gem.Faction ? .8f : staff.Faction==gem.Faction?1:0);
            float sum=w.x+w.y+w.z+w.w+t.Relation;
            float score=Mathf.Clamp((sum<=0?80:100*(Vector4.Dot(w,match)+t.Relation*relation)/sum)+stability,0,100);
            int rank=0;
            while(rank<4 && score>=t.Bands[rank+1])rank++;
            return new GemFit(score,rank,Mathf.Max(0,t.Gain[rank]*socket.Gain),Mathf.Max(0,t.Wear[rank]));
        }

        public static string Validate(StaffDefinition s)
        {
            if(!s)return "请选择法杖";
            if(s.Model && s.Model.Model && s.Grip>=1)return "导入模型时主握点需要位于杖尖以下";
            var t=s.Tuning;
            if(t==null || t.Bands.Length!=5 || t.Gain.Length!=5 || t.Wear.Length!=5)return "适配度需要五档阈值、增益和磨损倍率";
            for(int i=0;i<5;i++)
                if((i==0?t.Bands[i]!=0:t.Bands[i]<=t.Bands[i-1]) || t.Bands[i]>100 || t.Gain[i]<0 || t.Wear[i]<0)
                    return "适配度从 0 开始递增，增益与磨损不可为负";
            if(Mathf.Abs(s.Grip-s.Support)*s.Length<.06f && s.Pose && (int)s.Pose.Grip>=4 && s.Pose.Grip!=StaffGrip.驻地持杖)return "双手握点至少间隔 6 厘米";
            return null;
        }
        public static string Validate(StaffLoadout b)
        {
            string error=Validate(b.Staff);
            if(error!=null)return error;
            for(int i=0;i<b.Slots.Length;i++)
                if(b.At(i) && (i>=b.Staff.Sockets.Length || !b.Staff.Sockets[i].Fits(b.At(i))))
                    return $"孔位 {i+1} 不存在或宝石尺寸、切型不符";
            return null;
        }
    }

    // Only these instances hold mutable equipment values. Authoring assets never receive combat writes.
    public sealed class StaffRuntimeState
    {
        public readonly StaffLoadout Build;
        public StaffDefinition Staff=>Build.Staff;
        public readonly GemFit[] Fits;
        public readonly float[] Capacity, Energy;
        public readonly float MaxDurability, MaxEnergy, WearFactor, Mass, Regen, ExtraCost;
        public readonly StaffBonus Bonus;
        public readonly int[] Order;
        public float Remaining {get;private set;}
        public float Stored {get;private set;}
        public float Condition=>Remaining/MaxDurability;
        public bool Broken=>Remaining<=0;
        public StaffRuntimeState(StaffLoadout build)
        {
            Build=build;
            var s=build.Staff;
            int n=s.Sockets.Length;
            Fits=new GemFit[n];Capacity=new float[n];Energy=new float[n];Order=new int[n];
            float stability=0,wear=0,protection=0,energy=0;
            int filled=0;
            var bonus=new StaffBonus();
            for(int i=0;i<n;i++)
            {
                Order[i]=i;
                var gem=build.At(i);
                if(gem)stability+=gem.Stability*GemCompatibilityResolver.Resolve(build,i).Power;
            }
            Array.Sort(Order,(a,b)=>s.Sockets[a].Priority==s.Sockets[b].Priority?a.CompareTo(b):s.Sockets[a].Priority.CompareTo(s.Sockets[b].Priority));
            MaxDurability=s.Durability;Mass=s.Mass;
            foreach(int i in Order)
            {
                var g=build.At(i);
                if(!g || !s.Sockets[i].Fits(g))continue;
                var f=Fits[i]=GemCompatibilityResolver.Resolve(build,i,stability);
                filled++;wear+=f.Wear;
                bonus.Add(g.Effects.Length==0?g.Bonus:StaffBonus.Convert(g.Effects),f.Power);
                if(f.Rank<=1)bonus.Add(g.Penalties.Length==0?g.Penalty:StaffBonus.Convert(g.Penalties),f.Rank==0?1:.5f);
                Capacity[i]=Mathf.Max(0,g.Capacity*f.Power);
                energy+=Capacity[i];
                MaxDurability+=g.Toughness*f.Power;
                protection+=g.Protection*f.Power;
                Regen+=g.Regen*f.Power;
                Mass+=g.Mass;
                if(f.Rank==0)ExtraCost+=s.Tuning.Penalty;
            }
            Bonus=bonus; Regen=Mathf.Max(0,Regen+bonus.Recovery);
            MaxEnergy=Mathf.Min(s.Capacity,energy);
            WearFactor=s.Wear*(filled>0?wear/filled:1)*Mathf.Clamp(1-protection,.1f,1);
            Reset(build.Condition,-1);
        }
        public void Reset(float condition,float chargeRatio)
        {
            Remaining=MaxDurability*Mathf.Clamp01(condition);
            Stored=0;
            foreach(int i in Order)
            {
                float amount=chargeRatio<0 ? (i<Build.Slots.Length?Build.Slots[i].Charge:0) : MaxEnergy*Mathf.Clamp01(chargeRatio)-Stored;
                Energy[i]=Mathf.Clamp(amount,0,Mathf.Min(Capacity[i],Mathf.Max(0,MaxEnergy-Stored)));
                Stored+=Energy[i];
            }
        }
        public float Infuse(float seconds,float available)
        {
            if(Broken)return 0;
            float amount=0;
            foreach(int i in Order)
            {
                if(seconds<=0 || available<=0 || Stored>=MaxEnergy)break;
                if(Capacity[i]<=Energy[i])continue;
                float rate=Mathf.Max(.01f,Build.At(i).Rate);
                float part=Mathf.Min(Mathf.Min(available,seconds*rate),Mathf.Min(MaxEnergy-Stored,Capacity[i]-Energy[i]));
                Energy[i]+=part;amount+=part;Stored+=part;available-=part;seconds-=part/rate;
            }
            return amount;
        }
        internal float Spend(float requested)
        {
            float left=requested;
            foreach(int i in Order)
            {
                if(left<=0)break;
                float part=Mathf.Min(Energy[i],left);
                Energy[i]-=part;left-=part;
            }
            Stored=Mathf.Max(0,Stored-(requested-left));
            return left;
        }
        public void Wear(float amount)=>Remaining=Mathf.Max(0,Remaining-Mathf.Max(0,amount)*WearFactor);
        public void Repair()=>Remaining=MaxDurability;
    }

    public sealed class MagicResourceRuntime
    {
        readonly Dictionary<StaffLoadout,StaffRuntimeState> states=new();
        public readonly float MaxMana;
        public float Mana, Rest;
        public MagicResourceRuntime(float max,float mana)
        {
            MaxMana=Mathf.Max(1,max);Mana=Mathf.Clamp(mana,0,MaxMana);
        }
        public StaffRuntimeState Equip(StaffLoadout b)
        {
            if(!b || GemCompatibilityResolver.Validate(b)!=null)return null;
            if(!states.TryGetValue(b,out var state))states[b]=state=new StaffRuntimeState(b);
            return state;
        }
        public bool Pay(StaffRuntimeState staff,float cost)
        {
            if(staff?.Broken==true || Mana+(staff?.Stored??0)+.00001f<cost)return false;
            Mana=Mathf.Max(0,Mana-(staff?.Spend(cost)??cost));return true;
        }
    }
}
