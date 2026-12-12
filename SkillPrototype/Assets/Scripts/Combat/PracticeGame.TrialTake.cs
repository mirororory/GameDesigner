using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    [Flags] internal enum TakeInput
    {
        None=0, Attack=1, Charge=2, Release=4, Cancel=8, Roll=16, Dash=32, Jump=64, JumpUp=128,
        Interrupt=256, Reload=512, Fire=1024, GunFrame=2048, SpellBegin=4096, SpellEnd=8192, SpellCancel=16384,
        Crouch=32768, Prone=65536, Navigate=131072, Infuse=262144, SwapStaff=524288, RepairStaff=1048576, ChargeJump=2097152, ChargeJumpUp=4194304
    }
    [Serializable] internal struct TrialControlFrame
    {
        public float Delta;
        public bool InstantJump, Explore, Choosing;
        public int RestCommand;
        public Vector2 ViewAngles;
        public int Zone, Lane;
        public Vector3 Motion,Aim,Destination,GunPoint;
        public bool Sprint,Aiming,HasAim,GunHeld,GunAimed,Monsters;
        public SwordMove Move;
        public GunKind Gun;
        public TakeInput Inputs;
    }
    [Serializable] internal sealed class TrialControlTake
    {
        public float Start;
        public List<TrialControlFrame> Frames=new List<TrialControlFrame>();
        public string RequestJson, LoadoutJson, ScenePath, SceneVersion, ComparisonVersion, Revision;
        public string MonitoredSpawn;
        public int MonitoredGeneration, MonitorStep;
        public EnemyDecision[] Decisions, Applications;
        public bool DecisionsTruncated;
        public CombatContactRecord[] Contacts;
        public bool ContactsTruncated;
    }
    public sealed partial class PracticeGame
    {
        private TrialControlTake recordedTake,playingTake;
        private TrialControlFrame capturingFrame;
        private int takeCursor;
        private bool captureControls;
        internal TrialControlTake LastTake=>playingTake??recordedTake;
        internal TrialControlTake RecordedTake=>recordedTake;
        internal void ResetTake(TrialControlTake play)
        {
            playingTake=play?.Frames?.Count>0?play:null;takeCursor=0;recordedTake=null;captureControls=false;
        }
        private void CaptureButton(TakeInput flag)
        {
            if(captureControls) capturingFrame.Inputs|=flag;
        }
        private void BeginControlFrame(Vector3 movement,Vector3 aim,bool hasAim,bool sprint)
        {
            captureControls=workbenchTrial!=null && !workbenchAutomatic && playingTake==null && !Paused;
            if(!captureControls)return;
            recordedTake??=new TrialControlTake{Start=workbenchClock};
            capturingFrame=new TrialControlFrame{InstantJump=true, Explore=requestedExploration, ViewAngles=view.Angles, Motion=movement,Aim=aim,HasAim=hasAim,Sprint=sprint,Monsters=MonstersEnabled};
        }
        private void EndControlFrame(float dt)
        {
            if(!captureControls)return;
            capturingFrame.Move=SelectedMove;capturingFrame.Gun=SelectedGun;capturingFrame.GunHeld=gunTriggerHeld;
            capturingFrame.GunPoint=gunAimPoint;capturingFrame.GunAimed=gunAimHeld;capturingFrame.Aiming=gunHasAimPoint;
            capturingFrame.Delta=dt;
            recordedTake.Frames.Add(capturingFrame);
            captureControls=false;
        }
        internal bool ReplayingControls=>playingTake!=null;
        internal bool ReplayCompleted => playingTake != null && takeCursor >= playingTake.Frames.Count;
        internal void StepEnemySimulation()
        {
            if (ReplayingControls || workbenchAutomatic) { StepTrialInput(); return; }
            Paused = false;
            try
            {
                const float step = 1f / 120f;
                BeginControlFrame(Vector3.zero, fighter.forward, false, false);
                EndControlFrame(step);
                Advance(step, Vector3.zero, false, false);
            }
            finally { Paused = true; }
        }
        internal void ResumeManualControl()
        {
            if(playingTake!=null)
            {
                recordedTake=new TrialControlTake{Start=playingTake.Start,Frames=playingTake.Frames.GetRange(0,takeCursor)};
                playingTake=null;
                Paused=false;
            }
            TakeWorkbenchControl();
        }
        internal void StepTrialInput()
        {
            if(playingTake==null){Step();return;}
            bool wasPaused = Paused;
            Paused = false;
            try { PlayControlFrame(StepSeconds, true); }
            finally { Paused |= wasPaused; }
        }
        private bool PlayControlFrame(float dt,bool force=false)
        {
            if(playingTake==null)return false;
            if(Paused && !force)return true;
            if(workbenchAutomatic)
            {
                float left=playingTake.Start-workbenchClock;
                if(left>.00001f){AdvanceWorkbenchTrial(Mathf.Min(1f / 120f,left));return true;}
                TakeWorkbenchControl();
            }
            if(takeCursor>=playingTake.Frames.Count){CloseRestWheel();Paused=true;return true;}
            var f=playingTake.Frames[takeCursor++];
            if ((f.Inputs & TakeInput.Navigate) != 0) { GoToZone(f.Zone, f.Lane); return true; }
            if(f.Monsters!=MonstersEnabled)SetMonstersEnabled(f.Monsters);
            if(f.Gun!=SelectedGun)SelectGun(f.Gun);
            if(f.Gun==GunKind.None && f.Move!=SelectedMove)SelectMove(f.Move);
            if (f.InstantJump) { SetExploration(f.Explore); view.Angles = f.ViewAngles; }
            currentMovementInput=f.Motion;
            RestWheelOpen=f.Choosing;
            if (f.RestCommand>0 && f.RestCommand<=Postures.Names.Length) TryPosture((CharacterPosture)(f.RestCommand-1));
            if(f.HasAim && !Rest.Active && !MagicActive && f.Gun==GunKind.None)AimDuringAction(f.Aim);
            gunTriggerHeld=f.GunHeld;gunAimHeld=f.GunAimed;gunHasAimPoint=f.Aiming;gunAimPoint=f.GunPoint;
            bool Has(TakeInput key)=>(f.Inputs&key)!=0;
            if(Has(TakeInput.Crouch)) TryStance(PlayerStance.Crouching);
            if(Has(TakeInput.Prone)) TryStance(PlayerStance.Prone);
            if(MagicActive) StaffInput(Has(TakeInput.Infuse),Has(TakeInput.SwapStaff),Has(TakeInput.RepairStaff));
            if(MagicActive) SpellInput(f.Aim,f.HasAim,Has(TakeInput.SpellBegin),Has(TakeInput.SpellEnd),Has(TakeInput.SpellCancel));
            if(Has(TakeInput.Cancel))CancelCharge();
            if(Has(TakeInput.Interrupt))Interrupt();
            if(Has(TakeInput.Roll))TryControlRoll(f.Motion);
            if(Has(TakeInput.Dash))TryControlDash(f.Destination);
            if(Has(TakeInput.Charge) && BeginCharge(f.Move))Face(f.Aim);
            if(Has(TakeInput.Release))ReportWorkbenchInput(f.Move.ToString(),ReleaseCharge(f.Aim),"释放蓄力");
            if(Has(TakeInput.Attack))ReportWorkbenchAttack(f.Aim,f.Move);
            if(Has(TakeInput.Reload))ReportWorkbenchGunInput(TryReloadGun(),true);
            if(Has(TakeInput.Fire))ReportWorkbenchGunInput(TryFireGun(ResolveGunAim()),false);
            else if(Has(TakeInput.GunFrame))TryFireHeldGun();
            if (f.InstantJump)
            {
                if (Has(TakeInput.ChargeJump) && !IsAirborne) BeginChargedJump(f.Motion);
                if (Has(TakeInput.Jump)) PressJump(f.Motion);
                if (Has(TakeInput.JumpUp)) ReleaseJump(f.Motion);
                if (Has(TakeInput.ChargeJumpUp)) ReleaseChargedJump(f.Motion);
            }
            else
            {
                if (Has(TakeInput.Jump))
                {
                    if (IsAirborne) RequestJump(f.Motion);
                    else BeginChargedJump(f.Motion);
                }
                if (Has(TakeInput.JumpUp)) ReleaseChargedJump(f.Motion);
            }
            if(f.Delta>0)Advance(f.Delta,f.Motion,false,f.Sprint);
            return true;
        }
    }
}
