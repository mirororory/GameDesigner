using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab
{
    public sealed partial class PracticeHud
    {
        private bool levelMenu;
        private Vector2 levelScroll;
        private bool CanChangeLevel => !Application.isEditor && SceneManager.sceneCountInBuildSettings > 1;

        private Rect LevelButton(Rect guide) => At(guide,0,40,122,34);
        private Rect Navigation(Vector2 size) => new Rect((size.x-780)*.5f,size.y-54,780,40);
        private Rect RestNavigation(Vector2 size) => At(Navigation(size),154,-36,148,32);
        private Rect Coordination(Vector2 size) => At(Navigation(size),5,-36,144,32);
        private Rect Reading(Vector2 size) => new Rect((size.x-550)*.5f,18,550,36);
        private void DrawCourseHud(Vector2 size, Rect guide)
        {
            if (game.Course != null)
            {
                Rect bar=Navigation(size), reading=Reading(size);
                Panel(reading);
                Fill(At(reading,0,0,4,reading.height),Amber);
                Text(reading,game.CourseReading(),buttonLabel,TextColor);
                Panel(bar);
                if (Button(RestNavigation(size),"H  生活与姿态",game.CurrentZone==7,!game.ReplayingControls)) game.GoToZone(7);
                if (Button(Coordination(size),"G  身体协调",game.CurrentZone==6,!game.ReplayingControls)) game.GoToZone(6);
                for (int i=0;i<6;i++)
                    if (Button(At(bar,5+i*96,4,92,32),TrainingCourse.Names[i],game.CurrentZone==i,!game.ReplayingControls))
                        game.GoToZone(i);
                if (Button(At(bar,581,4,94,32),"重试  F8",false,!game.ReplayingControls)) game.ResetPracticeFromInput();
                if (Button(At(bar,679,4,96,32),"全场重置",false,!game.ReplayingControls)) game.GoToZone(-1);
            }
            if (CanChangeLevel && Button(LevelButton(guide),"切换关卡"))
            {
                game.SetControlsOpen(true);
                levelMenu=true;
            }
        }

        private void DrawLevelMenu(Vector2 size)
        {
            Fill(new Rect(Vector2.zero,size),new Color(.02f,.04f,.06f,.78f));
            var bounds=new Rect((size.x-460)*.5f,(size.y-430)*.5f,460,430);
            Panel(bounds);
            Text(At(bounds,24,16,260,40),"切换关卡",title,TextColor);
            Text(At(bounds,24,57,412,24),"切换后将从新关卡的出生点开始。",label,Muted);
            int count=SceneManager.sceneCountInBuildSettings;
            levelScroll=GUI.BeginScrollView(At(bounds,22,95,418,310),levelScroll,new Rect(0,0,392,count*50));
            for(int i=0;i<count;i++)
            {
                string name=Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
                if(name.EndsWith(" - Playable"))name=name.Substring(0,name.Length-" - Playable".Length);
                if(Button(new Rect(0,i*50,392,44),i==0?"原练习场":name,SceneManager.GetActiveScene().buildIndex==i))
                {
                    levelMenu=false;
                    SceneManager.LoadSceneAsync(i,LoadSceneMode.Single);
                }
            }
            GUI.EndScrollView();
            if(Button(At(bounds,340,20,92,32),"返回 Esc"))
            {
                game.SetControlsOpen(false);
                levelMenu=false;
            }
        }

        private void DrawRangeHealth(float scale,SlimeAgent target)
        {
            Vector3 p=game.PracticeCamera.WorldToScreenPoint(target.HealthAnchor);
            if (p.z<=0 || !game.PracticeCamera.pixelRect.Contains((Vector2)p))return;
            float distance=Vector3.Distance(game.WorkbenchPlayerPosition,target.Position);
            var rect=new Rect(p.x/scale-53,(Screen.height-p.y)/scale-37,106,37);
            Panel(rect);
            Text(At(rect,0,0,106,16),$"{target.DisplayName}   {target.Health}/{target.MaxHealth}",markerLabel,TextColor);
            Text(At(rect,0,15,106,16),$"{distance:F1} m    防 {target.Target.Defense}%",markerLabel,Amber);
            Fill(At(rect,4,31,98f*target.Health/target.MaxHealth,3),Cyan);
        }
    }
}
