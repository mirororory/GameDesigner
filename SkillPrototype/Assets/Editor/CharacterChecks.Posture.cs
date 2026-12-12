using UnityEngine;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using P=BladeLab.CharacterPosture;

namespace BladeLab.Editor
{
    internal static partial class CharacterChecks
    {
        public static void Life()
        {
            SessionState.SetBool(Pending+".Life",true);
            Course();
        }

        static void CheckPostures(PracticeGame game,FighterArt art)
        {
            var actor=art.transform;
            var origin=PostureCourse.Spawn;
            game.GoToZone(7);
            Expect(game.CurrentZone==7 && game.Exploring,"H navigation");
            void At(float x,float z,float y=0)
            {
                game.ResetTrial();
                game.SetExploration(true);
                actor.SetPositionAndRotation(origin+new Vector3(x,y,z),Quaternion.identity);
                game.Simulate(.04f,Vector3.zero);
            }
            void Check(P p)
            {
                bool ok=game.TryPosture(p);
                game.Simulate(1.1f,Vector3.zero);
                Expect(ok && game.Posture==p && game.Rest.Holding,p+" "+game.PosturePhase+" "+(actor.position-origin)+" "+game.PostureHint);
                var a=art.LimbOrigin(Limb.LeftFoot);
                var b=art.BodyPoint(BodyContact.LeftKnee);
                var c=art.Endpoint(Limb.LeftFoot)+art.EndpointRotation(Limb.LeftFoot)*Vector3.up*art.BodyProfile.SoleDepth;
                Expect(Mathf.Abs(Vector3.Distance(a,b)-art.BodyProfile.LeftThigh)<.0002f &&
                    Mathf.Abs(Vector3.Distance(b,c)-art.BodyProfile.LeftShin)<.0002f,p+" bone length");
            }
            void Leave()
            {
                var p=game.Posture;
                var ok=game.TryPosture(P.Stand);
                game.Simulate(1,Vector3.zero);
                Expect(ok && !game.Rest.Active && !game.IsAirborne,"exit "+p+" "+game.PostureHint);
            }
            foreach(float x in new[]{-6,-3,0,2.5f,4.8f,7.5f})
            {
                At(x,1.90f);
                Check(P.Sit);
                Expect(game.Rest.Target.Id?.StartsWith("H/")==true,"seat "+x);
                if (x==0) Expect(Mathf.Abs(art.Endpoint(Limb.LeftFoot).y)<.02f,"seat floor "+art.Endpoint(Limb.LeftFoot).y);
                if (x==2.5f) Expect(art.Endpoint(Limb.LeftFoot).y>.3f,"dangling foot");
                Leave();
            }
            At(-3,1.94f); Check(P.Sit);Check(P.SideSit);Check(P.BraceSit); Leave();
            At(-2,6.40f); Check(P.Straddle);
            var facing=actor.forward;
            game.BuildRestChoices();
            bool offered=false;
            for(int i=0;i<game.RestCount;i++) offered|=game.RestLabel(i)=="换方向";
            Check(P.Straddle);
            Expect(offered && Vector3.Dot(actor.forward,facing)<-.99f,"straddle turn on same wall");
            Leave();
            At(5,6.51f); Expect(!game.TryPosture(P.Sit),"reject narrow ledge");
            At(2,6.1f); Expect(!game.TryPosture(P.Sit),"reject high wall");
            At(2,7,1.54f); Check(P.Sit); Leave();
            foreach(var p in new[]{P.LeanBack,P.LeanHand,P.LeanShoulder})
            {At(8,6.35f);Check(p);Leave();}
            At(-2,10.45f);Check(P.Rail);Leave();
            At(2,10); Check(P.Elbows);Check(P.Desk);Leave();
            At(-6,9.95f);Check(P.Supine);Check(P.LeftSide);Leave();
            foreach(var p in new[]{P.Kneel,P.KneelSit,P.HalfKneel,P.Prone,P.Crawl,P.Supine,P.Recline,
                P.LeftSide,P.RightSide,P.CrossLeg,P.KneesUp,P.HugKnees})
            {
                At(0,0); Check(p);
                if (p.Mobile())
                {
                    var start=actor.position;
                    game.Simulate(.52f,Vector3.right);
                    Expect(game.Posture==p && actor.position.x>start.x+.25f,p+" locomotion");
                }
                Leave();
            }
            foreach(int fps in new[]{30,60,120})
            {
                At(0,1.6f);
                for(int i=0;i<fps/6;i++) game.Simulate(1f/fps,Vector3.forward*.4f);
                for(int i=0;i<fps*2;i++) game.Simulate(1f/fps,Vector3.zero);
                Expect(game.Posture==P.Sit && game.Rest.Holding,"auto sit at "+fps+" "+actor.position);
                game.Simulate(.9f,Vector3.back);
                Expect(!game.Rest.Active,"move exits seat");
            }
            for(int i=0;i<100;i++)
            {
                At(-1.45f,1.65f);
                game.Simulate(.48f,Vector3.right,true);
                game.Simulate(.15f,Vector3.right);
                Expect(!game.Rest.Active,"pass by "+i);
            }
            At(0,1.6f);
            game.SetExploration(false); game.Simulate(.17f,Vector3.forward*.4f);game.Simulate(2,Vector3.zero);
            Expect(!game.Rest.Active,"combat no auto sit");
            At(8,6.05f); game.Simulate(.19f,Vector3.forward*.4f); game.Simulate(1.8f,Vector3.zero);
            Expect(game.Posture==P.LeanBack,"auto lean");
            foreach(int lane in new[]{-1,0,1})
            {
                At(5*lane,13.5f);
                bool entered=false,blocked=false;
                for(int i=0;i<320;i++)
                {
                    game.Simulate(1f/60,Vector3.forward);
                    if (actor.position.z-origin.z>15 && actor.position.z-origin.z<16)
                    {
                        entered|=lane<0 ? game.Stance==PlayerStance.Crouching : game.Posture==(lane==0?P.Crawl:P.Prone);
                        if (lane>=0 && !blocked) blocked=!game.TryPosture(P.Stand);
                    }
                    if (actor.position.z-origin.z>18.5f) break;
                }
                Expect(entered && (lane<0 || blocked),"low door "+lane+" at "+(actor.position-origin)+" "+game.Posture);
                Expect(actor.position.z-origin.z>17 && !game.Rest.Active && game.Stance==PlayerStance.Standing,"clear door "+lane);
            }
            At(7,10.18f);Check(P.Sit);
            var bench=game.Rest.Target.Support;
            if (bench)
            {
                var anchor=bench.InverseTransformPoint(art.BodyPoint(BodyContact.Pelvis));
                float drift=0;
                for(int k=0;k<300;k++)
                {
                    game.Simulate(.1f,Vector3.zero);
                    drift=Mathf.Max(drift,Vector3.Distance(bench.TransformPoint(anchor),art.BodyPoint(BodyContact.Pelvis)));
                }
                Expect(art.VisualTime>=2.9f && art.VisualTime<3,"idle never samples exit contacts");
                Debug.Log($"POSTURE MOVING SEAT max {drift:F5} m");
                Expect(game.Rest.Holding && drift<.02f,"moving seat "+drift);
                Leave();
            }
            At(0,0); Check(P.Kneel);
            Expect(Mathf.Abs(art.BodyPoint(BodyContact.LeftKnee).y-.09f)<.02f,"left knee support");
            var bindings=ScriptableObject.CreateInstance<CombatPresentation>();
            var seq=new ActionVisuals{Key=Postures.Keys[(int)P.Kneel]};
            var marker=new LimbContactTrack {Limb=Limb.Pelvis,Point=new Vector3(.05f,.39f,0),First=0,End=180,Priority=3};
            seq.Contacts.Add(marker);
            seq.Contacts.Add(new LimbContactTrack {Limb=Limb.Pelvis,Point=Vector3.up*2,First=0,End=180,Priority=1});
            bindings.VisualActions.Add(seq);
            game.SetPresentationOverride(bindings); game.Simulate(.03f,Vector3.zero);
            Expect(Vector3.Distance(art.BodyPoint(BodyContact.Pelvis),actor.TransformPoint(marker.Point))<.01f,"body track priority");
            Expect(new LimbContactTrack{Limb=Limb.LeftElbow}.Copy(true).Limb==Limb.RightElbow,"mirror elbow");
            game.SetPresentationOverride(null); UnityEngine.Object.Destroy(bindings);
            At(0,0);
            var take=new TrialControlTake();
            take.Frames.Add(new TrialControlFrame{InstantJump=true,Explore=true,Monsters=game.MonstersEnabled,
                RestCommand=(int)P.Kneel+1,Delta=1f});
            game.ResetTake(take);game.StepTrialInput();
            Expect(game.Posture==P.Kneel && game.Rest.Holding,"replay posture");
            game.ResetTake(null);
            At(0,1.90f);Check(P.Sit);
            var chair=game.Rest.Target.Support;
            if (chair)
            {
                chair.gameObject.SetActive(false);
                game.Simulate(1,Vector3.zero);
                Expect(!game.Rest.Active && !game.IsAirborne,"lost support");
                chair.gameObject.SetActive(true);
            }
            At(0,0);
            CheckWheel(game);
            At(0,0);
            CheckHumanoid(game,art);
            game.GoToZone(6);
            Expect(game.CurrentZone==6 && !game.Rest.Active,"return G");
        }

        static void CheckWheel(PracticeGame game)
        {
            var input=InputSystem.settings;
            input.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            input.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var mode=input.updateMode;
            input.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var pad=InputSystem.AddDevice<Gamepad>();
            game.Paused=false;
            try
            {
                void Pump(float dt)
                {
                    InputSystem.Update();keyboard.MakeCurrent();pad.MakeCurrent();game.TickControls(dt);
                }
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                InputSystem.QueueStateEvent(pad,new GamepadState()); Pump(.02f);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.B));Pump(.03f);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());Pump(.02f);
                Expect(game.Stance==PlayerStance.Crouching && !game.RestWheelOpen,"short press B");
                game.ResetTrial(); game.Paused=false;
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.RightStick));Pump(.4f);
                Expect(game.RestWheelOpen && game.RestCount>0 && game.RestChoice<0,"hold R3");
                InputSystem.QueueStateEvent(pad,new GamepadState{rightStick=Vector2.up});Pump(.02f);
                Expect(!game.RestWheelOpen && game.Posture==P.Kneel,"release R3 selects");
            }
            finally
            {
                InputSystem.RemoveDevice(pad); InputSystem.RemoveDevice(keyboard);
                input.updateMode=mode;
                game.Paused=true;
            }
        }
    }
}
