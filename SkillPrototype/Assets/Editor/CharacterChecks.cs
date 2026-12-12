using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static partial class CharacterChecks
    {
        const string Pending="BladeLab.CharacterChecks";
        static CharacterChecks()
        {
            if (SessionState.GetBool(Pending,false)) EditorApplication.update+=Check;
        }

        public static void Play()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Practice.unity");
            SessionState.SetBool(Pending,true);
            EditorApplication.EnterPlaymode();
        }

        public static void Course()
        {
            EditorSceneManager.OpenScene("Assets/Settings/Levels/综合测试场 - Playable.unity");
            SessionState.SetBool(Pending,true);
            EditorApplication.EnterPlaymode();
        }

        static int passed,failed;
        static void Expect(bool ok,string name)
        {
            if (ok) passed++;
            else { failed++; Debug.LogError("CHARACTER CHECK FAILED "+name); }
        }
        public static void Run()
        {
            WorkbenchEnvironmentChecks.CheckCollisionChannels();
            Vector3 Distance(int fps)
            {
                Vector3 pos=default,vel=default;
                for(int i=0;i<fps*2;i++)
                {
                    var dir=i<fps ? Vector3.forward : i<fps*3/2 ? Vector3.right : Vector3.left;
                    pos+=CharacterMotor.Steer(ref vel,dir*4.2f,25,38,32,1f/fps);
                }
                return pos;
            }
            Expect((Distance(30)-Distance(120)).magnitude<.01f && (Distance(60)-Distance(120)).magnitude<.01f,"frame rates");
            foreach(float length in new[]{.12f,.28f,.64f})
            foreach(var goal in new[]{Vector3.zero,Vector3.up*5,Vector3.right*.18f})
            {
                CharacterIK.SolveLimb(Vector3.zero,goal,goal,length,length*.8f,Vector3.forward,out var joint,out var end);
                Expect(Mathf.Abs(joint.magnitude-length)<.0001f && Mathf.Abs((end-joint).magnitude-length*.8f)<.0001f,"chain lengths");
            }
            var track=new LimbContactTrack{Point=Vector3.right,First=2,End=9};
            var mirrored=track.Copy(true);
            Expect(mirrored.Id!=track.Id && mirrored.Point.x==-1 && mirrored.Limb==Limb.RightFoot && track.Weight(1)==0 &&
                track.Weight(2)>0 && track.Weight(5)==1 && track.Weight(9)==0,"contact windows");
            if (failed>0) throw new Exception("Character unit checks failed");
            Debug.Log("CHARACTER UNIT PASS "+passed);
        }

        // Build a short-legged T-pose in memory. This tests the actual Unity Humanoid route without a distributable asset.
        static void CheckHumanoid(PracticeGame game, FighterArt art)
        {
            var model=new GameObject("TestAvatar");
            var bones=new List<HumanBone>();
            Transform Bone(Transform parent,HumanBodyBones id,float x,float y,float z=0)
            {
                var node=new GameObject(id.ToString()).transform;
                node.SetParent(parent,false);
                node.localPosition=new Vector3(x,y,z);
                bones.Add(new HumanBone{boneName=node.name,humanName=HumanTrait.BoneName[(int)id],
                    limit=new HumanLimit{useDefaultValues=true}});
                return node;
            }
            var hips=Bone(model.transform,HumanBodyBones.Hips,0,.66f);
            var spine=Bone(hips,HumanBodyBones.Spine,0,.16f);
            var chest=Bone(spine,HumanBodyBones.Chest,0,.16f);
            var neck=Bone(chest,HumanBodyBones.Neck,0,.15f);
            Bone(neck,HumanBodyBones.Head,0,.16f);
            foreach(int side in new[]{-1,1})
            {
                bool left=side<0;
                var upper=Bone(chest,left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm,.24f*side,.06f);
                var elbow=Bone(upper,left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm,.32f*side,0,-.01f);
                Bone(elbow,left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand,.33f*side,0,.01f);
                var thigh=Bone(hips,left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg,.12f*side,-.01f);
                var knee=Bone(thigh,left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg,0,-.27f,.02f);
                var foot=Bone(knee,left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot,0,-.29f,-.02f);
                Bone(foot,left?HumanBodyBones.LeftToes:HumanBodyBones.RightToes,0,-.06f,.13f);
            }
            var skeleton=new List<SkeletonBone>();
            foreach(var t in model.GetComponentsInChildren<Transform>())
                skeleton.Add(new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale});
            var avatar=AvatarBuilder.BuildHumanAvatar(model,new HumanDescription{human=bones.ToArray(),skeleton=skeleton.ToArray(),
                upperArmTwist=.5f,lowerArmTwist=.5f,upperLegTwist=.5f,lowerLegTwist=.5f,armStretch=.05f,legStretch=.05f});
            Expect(avatar && avatar.isHuman && avatar.isValid,"synthetic avatar");
            model.AddComponent<Animator>().avatar=avatar;
            var settings=ScriptableObject.CreateInstance<CombatPresentation>();
            settings.Character=model;
            var idle=new ActionVisuals{Key=""};
            var track=new LimbContactTrack{Limb=Limb.LeftHand,Point=new Vector3(-.37f,.90f,.36f),End=150};
            idle.Contacts.Add(track);
            settings.VisualActions.Add(idle);
            game.SetPresentationOverride(settings);
            game.ResetTrial();
            art.transform.SetPositionAndRotation(CharacterCourse.Spawn,Quaternion.identity);
            game.Simulate(.1f,Vector3.zero);
            Expect(art.HasCharacter && Mathf.Abs(art.BodyProfile.LeftArm-.65f)<.01f,"measured humanoid arm");
            Debug.Log($"CHARACTER HUMANOID {art.VisualTime:F4}s weight {art.Goal(Limb.LeftHand).Weight:F2} hand error {art.ContactError(Limb.LeftHand):F5} m");
            Expect(art.Goal(Limb.LeftHand).Weight>.99f && art.ContactError(Limb.LeftHand)<.02f,"manual humanoid contact "+art.ContactError(Limb.LeftHand));
            var footPoint=art.Endpoint(Limb.LeftFoot);
            Expect(Mathf.Abs(footPoint.y)<.02f,"humanoid planted foot "+footPoint);
            track.Point=Vector3.left*3;
            game.Simulate(.05f,Vector3.zero);
            Expect(art.ContactError(Limb.LeftHand)>1 && Vector3.Distance(art.HumanJoint(9).position,art.HumanJoint(3).position)<.652f,
                "unreachable point cannot stretch bones");
            if (game.Course!=null)
            {
                Expect(game.TryPosture(CharacterPosture.Kneel),"humanoid kneel");
                game.Simulate(1.2f,Vector3.zero);
                Expect(game.Rest.Holding && Mathf.Abs(art.BodyPoint(BodyContact.RightKnee).y-.09f)<.02f,
                    "humanoid kneeling contact "+art.BodyPoint(BodyContact.RightKnee));
            }
            game.SetPresentationOverride(null);
            game.Simulate(.02f,Vector3.zero);
            Expect(!art.HasCharacter,"remove local avatar");
            UnityEngine.Object.Destroy(model);
            UnityEngine.Object.Destroy(avatar);
            UnityEngine.Object.Destroy(settings);
        }

        static void Check()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var scene=UnityEngine.Object.FindObjectOfType<PracticeScene>();
            if (!scene || !scene.Game || Time.frameCount<5) return;
            EditorApplication.update-=Check;
            SessionState.EraseBool(Pending);
            try
            {
                Run();
                var game=scene.Game;
                var art=UnityEngine.Object.FindObjectOfType<FighterArt>();
                var actor=art.transform;
                game.Paused=true;
                if (SessionState.GetBool(Pending+".Avatars",false))
                {
                    SessionState.EraseBool(Pending+".Avatars");
                    CheckAvatars(game,art);
                    Debug.Log($"AVATAR CHECKS {passed} passed, {failed} failed");
                    EditorApplication.Exit(failed==0?0:1);
                    return;
                }
                if (SessionState.GetBool(Pending+".Life",false))
                {
                    SessionState.EraseBool(Pending+".Life");
                    CheckPostures(game,art);
                    Debug.Log($"POSTURE CHECKS {passed} passed, {failed} failed");
                    EditorApplication.Exit(failed==0?0:1);
                    return;
                }
                if (scene.gameObject.scene.name.Contains("综合测试场"))
                {
                    Expect(game.Course!=null,"course loaded");
                    game.GoToZone(6);
                    game.Simulate(.1f,Vector3.zero);
                    Expect(game.CurrentZone==6 && game.Exploring && !game.IsAirborne,"G spawn "+actor.position);
                    Expect(game.CourseReading().StartsWith("G"),"G status");
                    for (int i=0;i<110;i++) game.Simulate(1f/60, Vector3.forward);
                    Expect(actor.position.y>1.30f && !game.IsAirborne,"G ramp and steps "+actor.position);
                    game.GoToZone(6);
                    Expect(Vector3.Distance(actor.position,CharacterCourse.Spawn)<.02f,"G retry "+actor.position);
                    game.GoToZone(2);
                    Expect(!game.Exploring && game.CurrentZone==2,"return to C");
                    Debug.Log($"CHARACTER COURSE {passed} passed, {failed} failed");
                    EditorApplication.Exit(failed==0?0:1);
                    return;
                }
                MotorVerification.Run(game,Expect);
                InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                ControlsVerification.Run(game,actor,Expect);
                game.SetMonstersEnabled(false);
                game.ResetTrial();
                game.PressJump(Vector3.zero);
                Expect(game.IsAirborne && !game.JumpHoldActive,"instant jump");
                game.ReleaseJump(Vector3.zero);
                game.Simulate(.22f,Vector3.zero);
                Expect(game.JumpHeight>.31f && game.JumpHeight<.37f,"short jump "+game.JumpHeight);
                game.Simulate(1,Vector3.zero);
                game.BeginChargedJump(Vector3.zero);
                game.Simulate(.85f,Vector3.zero);
                Expect(game.JumpCharge01>.99f && !game.IsAirborne,"charge");
                game.ReleaseChargedJump(Vector3.zero);
                Expect(game.IsAirborne,"charge release");
                game.ResetTrial();
                var world=new GameObject("Test world").AddComponent<PracticeEnvironment>();
                var parts=CharacterCourse.Build(world);
                game.SetEnvironment(world);
                void Place(Vector3 p)
                {
                    game.ResetTrial();
                    game.SetExploration(true);
                    actor.SetPositionAndRotation(CharacterCourse.Spawn+p,Quaternion.identity);
                    game.Simulate(.02f,Vector3.zero);
                }
                Place(Vector3.zero);
                Vector3 sole=art.Endpoint(Limb.LeftFoot);
                for (int i=0;i<60;i++) game.Simulate(1f/60,Vector3.zero);
                Expect(Vector3.Distance(sole,art.Endpoint(Limb.LeftFoot))<.02f,"sole drift");
                game.SetExploration(false);
                game.PressJump(Vector3.zero);
                game.SetExploration(true);
                Expect(!game.Exploring,"switch deferred");
                game.Simulate(1,Vector3.zero);
                Expect(game.Exploring,"switch applied");
                Place(new Vector3(0,1.68f,26.6f));
                for (int i=0;i<50 && !game.IsAirborne;i++) game.Simulate(1f/60,Vector3.forward);
                Expect(game.IsAirborne && !game.CanDoubleJump,"edge fall");
                game.Simulate(.08f,Vector3.forward);
                game.PressJump(Vector3.forward);
                Expect(game.VerticalVelocity>0 && game.CanDoubleJump,"coyote jump preserves second");
                Place(Vector3.zero);
                game.PressJump(Vector3.zero);
                game.Simulate(game.TimeToLand-.06f,Vector3.zero);
                game.PressJump(Vector3.zero);
                game.Simulate(.1f,Vector3.zero);
                Expect(game.IsAirborne && game.VerticalVelocity>0,"landing buffer");
                Place(Vector3.zero);
                for(int i=0;i<110;i++) game.Simulate(1f/60,Vector3.forward);
                Expect(actor.position.y>1.30f && !game.IsAirborne,"ramp to stairs "+actor.position);
                foreach(int angle in new[]{30,45})
                {
                    Place(new Vector3(angle==30 ? -3:3,1.68f,21.88f));
                    for(int i=0;i<28;i++) game.Simulate(1f/60,Vector3.forward);
                    Expect(actor.position.y>2.17f && !game.IsAirborne,"climb "+angle+" "+actor.position);
                }
                world.MaxSlope=35;
                Place(new Vector3(3,2.60f,23));
                var beforeSlide=actor.position;
                game.Simulate(.4f,Vector3.zero);
                Expect(actor.position.z<beforeSlide.z-.15f,"steep slide "+actor.position);
                world.MaxSlope=45;
                Place(new Vector3(0,1.68f,19.24f));
                game.SetExploration(false);
                game.PressJump(Vector3.forward);
                Expect(game.IsAirborne && !game.Vaulting,"combat preserves jump");
                Place(new Vector3(0,1.68f,19.24f));
                game.PressJump(Vector3.forward);
                Expect(game.Vaulting,"vault "+game.TraversalStatus+" "+actor.position);
                game.Simulate(.20f,Vector3.forward);
                Expect(art.Goal(Limb.LeftHand).Weight>.9f,"hand support");
                float palmError=0;
                for(int i=0;i<33;i++)
                {
                    game.Simulate(1f/60,Vector3.zero);
                    foreach (var limb in new[]{Limb.LeftHand,Limb.RightHand})
                        if (art.Goal(limb).Weight>.999f) palmError=Mathf.Max(palmError,art.ContactError(limb));
                }
                Debug.Log($"CHARACTER PALM {palmError:F5}");
                Expect(palmError<=.02f,"vault palms "+palmError);
                Expect(!game.Vaulting && !game.IsAirborne && actor.position.z>6.84f+world.PlayerRadius && world.CanOccupy(actor.position,world.PlayerRadius,world.PlayerHeight) && Mathf.Abs(actor.position.y-1.68f)<.02f,"vault exit "+actor.position+" "+game.TraversalStatus);
                Place(new Vector3(0,1.68f,19.24f));
                game.PressJump(Vector3.right);
                Expect(game.IsAirborne && !game.Vaulting,"tangential jump");
                Place(new Vector3(0,1.68f,19.24f));
                game.PressJump(Vector3.forward);
                game.Simulate(.12f,Vector3.zero);
                var wall=world.FindSupport("G/翻越");
                wall.gameObject.SetActive(false);
                game.Simulate(.12f,Vector3.zero);
                Expect(!game.Vaulting && actor.position.z<6.56f && art.Goal(Limb.LeftHand).Weight==0,"lost vault support");
                wall.gameObject.SetActive(true);
                Place(new Vector3(0,1.68f,15));
                for(int i=0;i<12;i++) game.Simulate(1f/60,Vector3.forward);
                Expect(art.Goal(Limb.RightHand).Weight>.8f && art.ContactError(Limb.RightHand)<.02f,"wall hand "+art.ContactError(Limb.RightHand));
                foreach (var carrier in world.GetComponentsInChildren<CharacterPlatform>())
                {
                    game.ResetTrial();
                    actor.position=carrier.transform.position+Vector3.right*.45f+Vector3.up*(carrier.transform.lossyScale.y*.5f);
                    game.Simulate(.02f,Vector3.zero);
                    var local=carrier.transform.InverseTransformPoint(actor.position);
                    var localFoot=carrier.transform.InverseTransformPoint(art.Endpoint(Limb.LeftFoot));
                    float drift=0, footDrift=0;
                    for(int i=0;i<300;i++)
                    {
                        game.Simulate(.1f,Vector3.zero);
                        drift=Mathf.Max(drift,Vector3.Distance(actor.position,carrier.transform.TransformPoint(local)));
                        footDrift=Mathf.Max(footDrift,Vector3.Distance(art.Endpoint(Limb.LeftFoot),carrier.transform.TransformPoint(localFoot)));
                    }
                    Debug.Log($"CHARACTER PLATFORM {carrier.name} root {drift:F5} foot {footDrift:F5}");
                    Expect(drift<.03f,carrier.name+" drift "+drift);
                    Expect(footDrift<.03f,carrier.name+" foot drift "+footDrift);
                    if (carrier.Travel.x>.1f)
                    {
                        float prior=actor.position.x;
                        game.PressJump(Vector3.zero);
                        game.Simulate(.15f,Vector3.zero);
                        float predicted=carrier.Travel.x*(2*Mathf.PI/carrier.Period)*.15f;
                        Expect(Mathf.Abs(actor.position.x-prior-predicted)<.005f,"jump inherits platform speed "+carrier.name);
                    }
                }
                Place(Vector3.zero);
                CheckHumanoid(game,art);
                parts.Release();
                Debug.Log($"CHARACTER CHECKS {passed} passed, {failed} failed");
                EditorApplication.Exit(failed==0?0:1);
            }
            catch(Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
    }
}
