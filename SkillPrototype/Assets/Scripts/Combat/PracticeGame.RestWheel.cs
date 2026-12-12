using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        readonly CharacterPosture[] choices=new CharacterPosture[8];
        internal int RestCount {get;private set;}
        internal int RestChoice {get;private set;}=-1;
        public bool RestWheelOpen {get;private set;}
        internal string RestLabel(int i) => choices[i]==Posture && Posture==CharacterPosture.Straddle
            ? "换方向" : Postures.Names[(int)choices[i]];
        ButtonControl postureButton;
        float buttonTime;
        bool tapCrouch,tapCycle;

        void CloseRestWheel()
        {
            RestWheelOpen=false;
            RestChoice=-1; buttonTime=0;
            postureButton=null;
        }

        internal void BuildRestChoices()
        {
            RestCount=0;
            void Offer(CharacterPosture pose)
            {
                if (RestCount==choices.Length || pose==Posture && pose!=CharacterPosture.Straddle || (pose!=CharacterPosture.Stand && !FindRest(pose,out _))) return;
                choices[RestCount++]=pose;
            }
            if (Rest.Active) Offer(CharacterPosture.Stand);
            if (!Rest.Active || Rest.OnSurface)
            {
                for(var p=CharacterPosture.Sit;p<=CharacterPosture.BraceSit;p++) Offer(p);
                for(var p=CharacterPosture.LeanBack;p<=CharacterPosture.Desk;p++) Offer(p);
            }
            if (Rest.Active && Rest.OnSurface && !Posture.Lie()) return;
            if (Posture.Lie() || Posture==CharacterPosture.Crawl)
            {
                Offer(CharacterPosture.Supine); Offer(CharacterPosture.LeftSide); Offer(CharacterPosture.RightSide);
                Offer(CharacterPosture.Prone); Offer(CharacterPosture.Recline); Offer(CharacterPosture.Crawl);
                Offer(CharacterPosture.Kneel); Offer(CharacterPosture.KneesUp);
            }
            else
            {
                Offer(CharacterPosture.Kneel); Offer(CharacterPosture.Supine); Offer(CharacterPosture.CrossLeg);
                Offer(CharacterPosture.Crawl); Offer(CharacterPosture.Prone); Offer(CharacterPosture.HalfKneel);
                Offer(CharacterPosture.KneelSit); Offer(CharacterPosture.HugKnees); Offer(CharacterPosture.KneesUp);
            }
        }

        bool ReadRestWheel(float dt,ButtonControl key,ButtonControl pad,Vector2 pointer,Vector2 stick)
        {
            tapCrouch=tapCycle=false;
            if (Paused || !environment || IsPosePreview || Vaulting || IsStunned || PlayerHealth<=0)
            {CloseRestWheel();return false;}
            if (Pressed(key) || Pressed(pad))
            {
                postureButton=Pressed(key) ? key:pad;
                buttonTime=0;
            }
            if (postureButton==null) return false;
            if (!postureButton.device.added || Pressed(Keyboard.current?.escapeKey))
            {CloseRestWheel();return true;}
            bool gamepad=postureButton.device is Gamepad;
            if (Held(postureButton)) buttonTime+=dt;
            if (!RestWheelOpen && buttonTime>=RestSettings.WheelDelay && CanRest)
            {
                BuildRestChoices();
                RestWheelOpen=true;
            }
            if (!RestWheelOpen)
            {
                if (!Held(postureButton))
                {
                    tapCycle=gamepad; tapCrouch=!gamepad;
                    CloseRestWheel();
                }
                return false;
            }
            var v=gamepad ? stick:(pointer-new Vector2(Screen.width,Screen.height)*.5f)/(.16f*Screen.height);
            RestChoice=RestCount==0 || v.magnitude<.32f ? -1 :
                Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(v.x,v.y)/(2*Mathf.PI),1)*RestCount)%RestCount;
            BeginControlFrame(Vector3.zero,fighter.forward,false,false);
            if (captureControls) capturingFrame.Choosing=true;
            if (!Held(postureButton))
            {
                if (RestChoice>=0) SubmitRest(choices[RestChoice]);
                CloseRestWheel();
            }
            EndControlFrame(dt);
            Advance(dt,Vector3.zero,false,false);
            return true;
        }
        void SubmitRest(CharacterPosture pose)
        {
            if (!TryPosture(pose)) return;
            if (captureControls) capturingFrame.RestCommand=(int)pose+1;
        }
    }
}
