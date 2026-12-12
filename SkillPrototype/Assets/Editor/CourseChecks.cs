using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static class CourseChecks
    {
        private const string Key="BladeLab.CheckCourse";
        static CourseChecks()
        {
            if (SessionState.GetBool(Key,false)) EditorApplication.update += Check;
        }

        public static void Run()
        {
            var data=LevelEditorWindow.CreateCourseLayout();
            var clone=data.Copy();
            clone.Course.Walls[0]=1.7f;
            if (data.Course.Walls[0]!=.2f || data.Course.Validate()!=null) throw new Exception("模板参数未隔离");
            clone.Course.Gaps[1]=-1;
            if (LevelLayoutDraft.Validate(clone).Length==0)throw new Exception("非法间距未拦截");
            PublishedLevels.PrepareExample();
            var level=AssetDatabase.LoadAssetAtPath<LevelLayout>(PublishedLevels.DefaultPath);
            var draft=WorkbenchDocumentStore.Edit(level);
            draft.Data.Course.Walls[7]=2.75f;
            EditorUtility.SetDirty(draft);
            WorkbenchDocumentStore.Notify();
            SessionState.SetBool(Key,true);
            if (!WorkbenchTrials.StartLevel(level,"Horizontal",JsonUtility.ToJson(WorkbenchDraft.Load()),
                WorkbenchDraft.Presentation,Vector2.up,0,default,courseEntry:4) || !WorkbenchTrials.IsActive)
                throw new InvalidOperationException("无法从工作台启动综合测试场");
        }

        private static void Check()
        {
            if(!EditorApplication.isPlaying || EditorApplication.isCompiling)return;
            var scene=UnityEngine.Object.FindFirstObjectByType<PracticeScene>();
            if (!scene || !scene.Game)return;
            SessionState.EraseBool(Key);
            EditorApplication.update-=Check;
            int failures=0;
            void Expect(bool pass,string test)
            {
                if(!pass)failures++;
                Debug.Log($"COURSE {(pass?"PASS":"FAIL")} {test}");
            }
            try
            {
                Physics.SyncTransforms();
                var game=scene.Game;
                var course=game.Course;
                Expect(WorkbenchTrials.ActiveGame==game && game.CurrentZone==3 && !game.WorkbenchAutomatic,
                    "workbench starts in selected group");
                Expect(course.Walls[7]==2.75f && game.Level.Source.Data.Course.Walls[7]==2.6f,
                    "draft dimensions without publishing changes");
                Vector3 Feet()=>game.WorkbenchPlayerPosition;
                void Place(int zone,float x,float z,float y=0)
                {
                    var marker=game.Level.Spawn;
                    marker.Position=TrainingCourse.Center(zone)+new Vector3(x,y,z);
                    game.SetLevelCheckpoint(marker);
                    game.ResetTrial();
                }
                for(int i=0;i<6;i++)
                {
                    game.GoToZone(i);
                    Expect(game.CurrentZone==i && Vector3.Distance(Feet(),course.Start(i))<.04f,$"entry {i} {Feet()}");
                }
                game.GoToZone(3,3);
                game.Simulate(2.5f,Vector3.forward);
                Expect(Feet().z < -16,"stand blocked "+Feet());
                Expect(game.TryStance(PlayerStance.Crouching),"crouch");
                game.Simulate(.55f,Vector3.forward);
                Expect(Feet().z > -16 && Feet().z < -14 && !game.TryStance(PlayerStance.Standing),"low ceiling "+Feet());
                game.Simulate(1,Vector3.forward);
                Expect(game.CourseResult=="成功通过门洞" && game.TryStance(PlayerStance.Standing),"crouch pass "+Feet());
                game.GoToZone(3,5);
                game.TryStance(PlayerStance.Crouching);
                game.Simulate(4,Vector3.forward);
                Expect(Feet().z < -16,"crouch blocked "+Feet());
                game.TryStance(PlayerStance.Prone);
                game.Simulate(1.2f,Vector3.forward);
                Expect(!game.TryStance(PlayerStance.Crouching) && !game.TryJump() && !game.TryRoll(Vector3.forward),"prone headroom "+Feet());
                game.Simulate(2,Vector3.forward);
                Expect(Feet().z > -14 && game.TryStance(PlayerStance.Standing),"prone pass "+Feet());
                Place(2,course.Lane(2,2),-1.45f);
                game.TryJump(Vector3.forward);
                game.Simulate(1,Vector3.forward);
                Expect(game.CourseResult=="已越过墙体","jump pass "+Feet());
                game.GoToZone(2,7);
                game.Simulate(2.5f,Vector3.forward);
                Expect(Feet().z < -15 && Feet().y<.1f,"high wall "+Feet());
                for(int i=0;i<2;i++)
                {
                    int lane=i==0?0:6;
                    Place(4,course.Lane(4,lane),-3.15f,course.DeckHeight);
                    game.TryJump(Vector3.forward);
                    game.Simulate(.95f,Vector3.forward);
                    Expect(game.CourseResult==(i==0?"成功落台":"未落到目标台"),$"deck {lane} {Feet()} {game.CourseResult}");
                }
                Place(4,0,-12.25f);
                game.Simulate(1.3f,Vector3.forward);
                Expect(Mathf.Abs(Feet().y-course.DeckHeight)<.05f,"access steps "+Feet());
                game.Simulate(1.6f,Vector3.back);
                Expect(Feet().y<.05f && !game.IsAirborne,"return from deck "+Feet());

                var env=scene.GetComponent<PracticeEnvironment>();
                Vector3 p=TrainingCourse.Center(0)+new Vector3(-1,0,-4);
                void Walk(float x,float z,int zone)
                {
                    Vector3 target=TrainingCourse.Center(zone)+new Vector3(x,0,z);
                    Vector3 delta=Vector3.ProjectOnPlane(target-p,Vector3.up);
                    p=env.MoveCapsule(p,delta,.28f,1.7f,true,true,true,out _);
                }
                for(int floor=1;floor<=3;floor++)
                {
                    Walk(-1,2,0);Walk(1,2,0);Walk(1,-4,0);Walk(-1,-4,0);
                    Expect(Mathf.Abs(p.y-floor*course.TowerHeight)<.05f,$"tower {floor} {p}");
                }
                p=TrainingCourse.Center(1)+Vector3.back*(course.Radius+2);
                Walk(0,-course.Radius,1);
                for(int i=1;i<=3*96;i++)
                {
                    float angle=i*Mathf.PI*2/96;
                    Walk(-course.Radius*Mathf.Sin(angle),-course.Radius*Mathf.Cos(angle),1);
                    if(i%96==0)Expect(Mathf.Abs(p.y-course.SpiralHeight*i/96)<.26f,$"spiral {i/96} {p}");
                }
                for(int i=3*96-1;i>=0;i--)
                {
                    float angle=i*Mathf.PI*2/96;
                    Walk(-course.Radius*Mathf.Sin(angle),-course.Radius*Mathf.Cos(angle),1);
                }
                Walk(0,-course.Radius-2,1);
                Expect(p.y<.05f,"spiral descent "+p);
                game.GoToZone(5);
                var targets=game.Encounter;
                Expect(targets.Count==9 && targets[0].IsRangeTarget,"9 training targets");
                for(int i=0;i<3;i++)targets.Hurt(i,50);
                Expect(targets[0].Health==50 && targets[1].Health==65 && targets[2].Health==80,"independent damage");
                Vector3 start=targets[7].Position;
                targets.Hurt(0,150);
                game.Simulate(.5f,Vector3.zero);
                Expect(!targets[0].Alive && Vector3.Distance(targets[7].Position,start)>.9f,"moving / down");
                game.Simulate(2.6f,Vector3.zero);
                Expect(targets[0].Health==100 && game.PlayerHealth==100,"respawn / passive");
                game.GoToZone(5);
                game.SelectGun(GunKind.Pistol);
                game.TryFireGun(targets[1].Position);
                game.Simulate(.6f,Vector3.zero);
                Expect(game.RangeHit!=null && targets[1].Health<100,"contact "+game.RangeHit);
                int hp=targets[1].Health;
                game.GoToZone(3,4);
                game.ResetPracticeFromInput();
                Expect(targets[1].Health==hp && Feet()==course.Start(3,4),"lane retry preserves other group");
                game.GoToZone(-1);
                Expect(Feet()==Vector3.zero && game.Stance==PlayerStance.Standing,"central spawn");
                game.GoToZone(3,5);
                var take = new TrialControlTake();
                take.Frames.Add(new TrialControlFrame { Inputs=TakeInput.Navigate,Zone=3,Lane=5 });
                take.Frames.Add(new TrialControlFrame { Inputs=TakeInput.Prone,Delta=.02f,Monsters=true });
                game.ResetTake(take);
                game.TickControls(.02f);
                game.TickControls(.02f);
                Expect(game.Stance==PlayerStance.Prone && game.CurrentZone==3 && game.ReplayCompleted,
                    "replay navigation and pose");
            }
            catch(Exception ex){Debug.LogException(ex);failures++;}
            Debug.Log("COURSE CHECKS FAILED="+failures);
            EditorApplication.Exit(failures==0?0:1);
        }
    }
}
