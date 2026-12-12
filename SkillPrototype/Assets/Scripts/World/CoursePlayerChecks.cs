using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab
{
    // Opt-in acceptance run for the multi-scene Windows player.
    internal sealed class CoursePlayerChecks : MonoBehaviour
    {
        private string folder;
        private float deadline;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void VerifyIfRequested()
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-verifyCourse");
            if(i<0 || i+1>=args.Length)return;
            var runner=new GameObject("Course checks").AddComponent<CoursePlayerChecks>();
            DontDestroyOnLoad(runner.gameObject);
            runner.folder=Path.GetFullPath(args[i+1]);
            runner.deadline=Time.realtimeSinceStartup+100;
            Application.runInBackground=true;
        }

        private void Update()
        {
            if(Time.realtimeSinceStartup>deadline) Application.Quit(2);
        }

        private void Capture(string name)
        {
            var image=PracticeVerification.CapturePracticeCamera();
            int lit=0;
            for(int x=12;x<image.width;x+=60)
                for(int y=12;y<image.height;y+=60)
                    if(image.GetPixel(x,y).maxColorComponent>.15f)lit++;
            if(lit<20)throw new InvalidOperationException("Empty course capture");
            File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
            Destroy(image);
        }

        private IEnumerator CheckVisibility(PracticeGame game)
        {
            var course = game.Course;
            var scene = game.GetComponent<PracticeScene>();
            var env = game.GetComponent<PracticeEnvironment>();
            var cam = game.PracticeCamera;
            void Place(int zone, float x, float y, float z)
            {
                var marker = game.Level.Spawn;
                marker.Position = TrainingCourse.Center(zone) + new Vector3(x,y,z);
                game.SetLevelCheckpoint(marker);
                game.ResetTrial();
            }
            void Verify(bool pass, string key)
            {
                if (!pass) throw new InvalidOperationException("Visibility: " + key);
                Debug.Log("VISIBILITY PASS " + key);
            }
            for (int i=0; i<=course.Floors; i++)
            {
                float y=i*course.TowerHeight;
                Place(0, -3, y, 0);
                yield return new WaitForSecondsRealtime(.55f);
                Verify(scene.Visibility.CurrentFloor==(i==course.Floors ? 0 : i+1), "tower floor "+i);
                Vector3 target = TrainingCourse.Center(0)+new Vector3(-3,y,0);
                var ray = new Ray(target-cam.transform.forward*30,cam.transform.forward);
                Verify(env.Aim(ray,out var p) && Mathf.Abs(p.y-y)<.05f, "visible floor pick "+p);
                Capture("Tower-"+(i+1));
            }
            Place(1, 0, 0, -course.Radius-1.8f);
            yield return new WaitForSecondsRealtime(.45f);
            Capture("Spiral");
            Place(1, -course.Radius, course.SpiralHeight*.25f, 0);
            yield return new WaitForSecondsRealtime(.45f);
            Capture("Spiral-step");
            Place(2, course.Lane(2,7), 0, .65f);
            yield return new WaitForSecondsRealtime(.45f);
            Capture("Wall");
            var actor = game.WorkbenchPlayerPosition;
            var through = new Ray(actor + Vector3.up*.78f-cam.transform.forward*12,cam.transform.forward);
            Verify(Physics.Raycast(through, out var wall, 20) && scene.Visibility.HiddenAt(wall.collider,wall.point)
                && env.Aim(through,out var floor) && Mathf.Abs(floor.y)<.05f, "local wall pick");
            // Opaque scenery outside the editable surface set exercises the last-resort silhouette.
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.GetComponent<Collider>().enabled = false;
            cover.transform.position = actor + Vector3.up*.8f - cam.transform.forward*4;
            cover.transform.localScale = Vector3.one*2;
            Capture("Silhouette");
            Destroy(cover);
            Place(3, course.Lane(3,3), 0, -1.65f);
            Verify(game.TryStance(PlayerStance.Crouching), "crouching");
            game.Simulate(.55f,Vector3.forward);
            yield return new WaitForSecondsRealtime(.35f);
            Capture("Crouch");
            Place(3, course.Lane(3,5), 0, -1.65f);
            Verify(game.TryStance(PlayerStance.Prone), "prone");
            game.Simulate(1.2f,Vector3.forward);
            yield return new WaitForSecondsRealtime(.45f);
            Capture("Prone");
            Verify(!game.TryStance(PlayerStance.Standing), "physical ceiling retained");
            Verify(scene.Visibility.CurrentFloor==0, "room reset");
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            int index=-1;
            for(int i=1;i<SceneManager.sceneCountInBuildSettings;i++)
                if(SceneUtility.GetScenePathByBuildIndex(i).EndsWith("/综合测试场 - Playable.unity",StringComparison.Ordinal))index=i;
            if(index<0){Debug.LogError("Course not published"); Application.Quit(1);yield break;}
            yield return SceneManager.LoadSceneAsync(index);
            yield return null;
            var game=FindFirstObjectByType<PracticeGame>();
            if(!game || game.Course==null || game.Encounter.Count!=9) { Application.Quit(1);yield break; }
            for(int i=0;i<6;i++)
            {
                game.GoToZone(i,i==2?4:i==3?3:i==4?3:0);
                if(i==2 || i==3)game.Simulate(1.1f,Vector3.forward);
                if(i==4)game.Simulate(1.35f,Vector3.forward);
                if(i==5)game.SelectGun(GunKind.Pistol);
                yield return null;
                yield return new WaitForEndOfFrame();
                if(game.CurrentZone!=i) {Application.Quit(1);yield break;}
                Capture($"{(char)('A'+i)}-play");
                var cam=game.PracticeCamera;
                Vector3 point=TrainingCourse.Center(i)+Vector3.up*(i<2?4.3f:.5f);
                var rotation=cam.transform.rotation;
                var look=Quaternion.Euler(i<2?27:43,i<2?32:0,0);
                cam.transform.SetPositionAndRotation(point-look*Vector3.forward*42,look);
                cam.orthographicSize=i<2?11:10.5f;
                Capture($"{(char)('A'+i)}");
                cam.transform.rotation=rotation;
            }
            yield return CheckVisibility(game);
            game.GoToZone(-1);
            yield return null;
            yield return new WaitForEndOfFrame();
            {
                var cam=game.PracticeCamera;
                cam.transform.rotation=Quaternion.Euler(52,0,0);
                cam.transform.position=-cam.transform.forward*66+Vector3.up;
                cam.orthographicSize=28;
                Capture("Overview");
            }
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var original=FindFirstObjectByType<PracticeGame>();
            if (!original || original.Level || FindObjectsByType<PracticeGame>(FindObjectsSortMode.None).Length!=1)
            { Application.Quit(1);yield break; }
            Debug.Log("COURSE PLAYER VERIFIED");
            Application.Quit(0);
        }
    }
}
