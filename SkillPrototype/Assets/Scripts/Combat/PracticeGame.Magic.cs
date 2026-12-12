using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        SpellActor playerMagic;
        SkillDefinition spellSkill;
        SkillRun incantation;
        System.Random spellRandom;
        public SpellCastRuntime SpellCast {get; private set;}
        public int SpellShots {get; private set;}
        public int SpellHits {get; private set;}
        public Vector3 LastSpellOrigin {get; private set;}
        public float SpellShield {get; private set;}
        public MagicFactionDefinition DummyFaction;
        public bool MagicActive=>SpellCast!=null && SelectedGun==GunKind.None && spellSkill && spellSkill.EntryMove==SelectedMove;
        MagicResourceRuntime spellResources;
        StaffLoadout selectedStaff;
        bool infuseHeld;
        internal void StaffInput(bool held,bool swap,bool repair)
        {
            if(held)CaptureButton(TakeInput.Infuse);
            if(swap)CaptureButton(TakeInput.SwapStaff);
            if(repair)CaptureButton(TakeInput.RepairStaff);
            var c=SpellCast;
            bool start=held && !infuseHeld;
            infuseHeld=held;
            if(!held)c.Infuse(false);
            if(c.Busy || IsRolling || IsStunned || PlayerHealth<=0)return;
            if(swap)
            {
                if(playerMagic.Flights.Count>0){SpellLog("弹体结算中，暂不能换杖");return;}
                var s=c.Stats.Spell;
                var options=s.Alternatives;
                int current=System.Array.IndexOf(options,selectedStaff)+1;
                for(int k=1;k<=options.Length;k++)
                {
                    int i=(current+k)%(options.Length+1);
                    var next=i==0?s.Loadout:options[i-1];
                    if(!next || next==selectedStaff || spellResources.Equip(next)==null)continue;
                    selectedStaff=next;
                    SpellCast=new SpellCastRuntime(s,spellResources,next){Infinite=c.Infinite,Target=c.Target};
                    playerMagic.Cast=SpellCast;
                    fighterArt.Magic=SpellCast;
                    fighterArt.SetEquipment(null);
                    SpellLog("换杖 · "+next.Label);
                    return;
                }
            }
            if(c.Staff==null)return;
            if(repair)
            {
                c.Staff.Repair();c.RefreshStats();
                SpellLog("修复 · "+c.Staff.Staff.Label);
            }
            if(start)
            {
                c.Infuse(true);
                if(c.Infusing)SpellLog("开始注能 · "+c.Staff.Staff.Label);
            }
        }
        void RefreshSpell()
        {
            var skill=EquippedSkill(SelectedMove);
            if(skill && skill.Spell)EquipSpell(skill,skill.Spell.MaxMana,1,SpellCast?.Infinite??false,0,true);
            else ClearMagic(true);
        }
        internal void EquipSpell(SkillDefinition skill,float mana=100,int seed=1,bool infinite=false,float maximum=0,bool preserve=false)
        {
            ClearMagic(preserve);
            if(!skill || !skill.Spell || !fighterArt) return;
            var s=skill.Spell;
            if(s.Build && MagicLayout.Check(s.Build.Circle,s.Build.Order,s.Build.Groups)!=null) return;
            if(!preserve || spellResources==null)
            {
                spellResources=new MagicResourceRuntime(maximum>0?maximum:s.MaxMana,mana);
                selectedStaff=null;infuseHeld=false;
            }
            selectedStaff??=s.Loadout;
            if(selectedStaff && spellResources.Equip(selectedStaff)==null)return;
            spellSkill=skill;
            SpellCast=new SpellCastRuntime(s,spellResources,selectedStaff){Infinite=infinite};
            spellRandom=new System.Random(seed);
            playerMagic=new SpellActor(SpellActorKind.玩家,CasterSkillTarget,skill,SpellCast,transform,spellRandom);
            fighterArt.Magic=SpellCast;
            fighterArt.SetEquipment(selectedStaff?null:s.Staff);
            Pose(0,0);
        }
        void ClearMagic(bool keepFlights=false)
        {
            if(SpellCast==null)return;
            if(keepFlights && playerMagic.Flights.Count>0)
            {
                playerMagic.DiscardHeld();
                playerMagic.Cast.Cancel();
                PresentActor(playerMagic);
                otherMagic.Add(playerMagic);
            }
            else playerMagic?.Dispose();
            playerMagic=null;
            if(fighterArt){fighterArt.Magic=null;fighterArt.SetEquipment(Presentation.SwordEquipment);}
            SpellCast=null;spellSkill=null;incantation=null;
            if(!keepFlights){SpellShots=SpellHits=0;SpellShield=0;}
        }
        void SpellLog(string msg,SkillRun run=null)
        {
            run??=incantation;
            AddEvent(msg);
            RecordWorkbenchSettlement("魔法",msg,SpellCast?.Held??0,run?.Cast?.Id??0);
        }
        Vector3 SpellFloor(Vector3 p)
        {
            if(environment && environment.GroundAt(p,out var hit)) return hit.point;
            return Ground(p);
        }
        public void AimSpell(Vector3 target)
        {
            if(!MagicActive || !SpellCast.Aiming) return;
            var v=Vector3.ClampMagnitude(Ground(target-fighter.position),spellSkill.Spell.Range);
            SpellCast.Target=SpellFloor(fighter.position+v);
            Face(v);
        }
        public bool BeginSpell(Vector3 target)
        {
            if(!MagicActive || IsStunned || IsRolling || IsCasting || IsCharging || PlayerHealth<=0 || IsAirborne ||
                !spellSkill.Validate(out _) || !CanPaySkill(spellSkill) || !SpellCast.Begin(target))return false;
            SpendSkillStamina(spellSkill.StaminaCost);
            AimSpell(target);
            incantation=BeginMagicRun(playerMagic);
            SpellLog(spellSkill.Spell.Label+" · 举杖");
            MagicEventAt(MagicEvent.起手,incantation,CasterSkillTarget);
            return true;
        }
        public void ReleaseSpell()
        {
            if(SpellCast?.Aiming!=true)return;
            if(SpellCast.Stats.Recipe.Input==SpellInputMode.瞬发)return;
            if(SpellCast.Count==0){CancelSpell();return;}
            SpellCast.Release();
            incantation.Aim=SpellCast.Target-fighter.position;
            SpellLog($"锁定落点 {SpellCast.Target:F2} · {SpellCast.Count} 档");
        }
        public void CancelSpell()
        {
            SpellCast?.Infuse(false);
            if(SpellCast?.Busy!=true || SpellCast.Stage==SpellStage.收招) return;
            playerMagic.DiscardHeld();SpellCast.Cancel();
            SpellLog($"施法中断 · 剩余法力 {SpellCast.Mana:0.##}");
        }
        void PresentSpell()
        {
            if(playerMagic==null)return;
            fighterArt.PresentStaff();
            playerMagic.Feet=fighter.position;
            playerMagic.Tip=fighterArt.SpellTip;
            PresentActor(playerMagic);
        }
        void AdvanceMagic(float dt)
        {
            if(playerMagic!=null)
            {
                var c=SpellCast;
                if(c.Infusing && (!MagicActive || IsStunned || IsRolling || PlayerHealth<=0))c.Infuse(false);
                if(!MagicActive && c.Busy)CancelSpell();
                if(c.Aiming)AimSpell(c.Target);
                playerMagic.Feet=fighter.position;
                TickActor(playerMagic,dt);
            }
            TickOtherCasters(dt);
        }
        void SpellInput(Vector3 aim,bool valid,bool down,bool up,bool cancel)
        {
            var target=Ground(fighter.position)+aim;
            if(valid && SpellCast.Aiming)AimSpell(target);
            else if(valid && !SpellCast.Busy)Face(aim);
            if(cancel){CaptureButton(TakeInput.SpellCancel);CancelSpell();return;}
            if(down && valid){CaptureButton(TakeInput.SpellBegin);BeginSpell(target);}
            if(up){CaptureButton(TakeInput.SpellEnd);ReleaseSpell();}
        }
    }
}
