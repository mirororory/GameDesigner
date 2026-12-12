using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        private int focusZone=-1;
        private bool solo;
        private bool levelList;
        private bool[] zoneFold = new bool[6];
        private string[] levelGuids;
        private int targetIndex;

        internal static LevelLayoutData CreateCourseLayout()
        {
            LevelLayoutData data=StarterLayout();
            data.Elements=data.Elements.Take(2).ToArray();
            data.Elements[0].Size=new Vector3(60,.25f,60);
            data.Elements[0].Color=new Color32(118,133,141,255);
            data.Elements[1].Position=Vector3.zero;
            data.Course=new TrainingCourse { Enabled=true };
            return data;
        }

        private void AddLevelMenu()
        {
            var menu=new WorkbenchMenu();
            foreach(string name in new[]{"空白关卡","基础战斗关卡","综合测试场"})
                menu.AddItem(new GUIContent(name),false,()=>Create(name));
            menu.ShowAsContext();
        }

        private void DrawLevelList()
        {
            bool open=EditorGUILayout.Foldout(levelList,"我的关卡",true);
            if(open && (!levelList || levelGuids==null)) levelGuids=AssetDatabase.FindAssets("t:LevelLayout",new[]{"Assets"});
            levelList=open;
            if(!open)return;
            var catalog=PublishedLevels.Catalog;
            using var disabled=new EditorGUI.DisabledScope(staged!=null);
            foreach(string guid in levelGuids)
            {
                var item=AssetDatabase.LoadAssetAtPath<LevelLayout>(AssetDatabase.GUIDToAssetPath(guid));
                if(!item)continue;
                using var row=new EditorGUILayout.HorizontalScope();
                if(GUILayout.Button((layoutSource==item?"●  ":"")+item.name,WorkbenchChrome.Standard))OpenLayout(item);
                bool published=catalog && catalog.Contains(item);
                if(GUILayout.Button(published?"移出发布列表":"加入游戏列表",WorkbenchChrome.Small,GUILayout.Width(108)))
                    PublishedLevels.Toggle(item);
            }
            if(GUILayout.Button("构建包含已发布关卡的 Windows 版",WorkbenchChrome.Standard)) Run(PracticeBuild.BuildWindows);
            EditorGUILayout.HelpBox("试玩使用草稿。保存布局并重新构建后，已发布关卡会出现在游戏的选关菜单中。",MessageType.Info);
        }

        private void DrawCourse()
        {
            if(layout.Data.Course?.Enabled!=true)return;
            EditorGUILayout.Space(6);
            using(new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("综合测试场  /  八区",EditorStyles.boldLabel);
                if(GUILayout.Button("显示全部",WorkbenchChrome.Small,GUILayout.Width(85)))
                { solo=false;focusZone=-1;Frame();SceneView.RepaintAll(); }
            }
            if (owner && GUILayout.Button("G  身体协调 · 第三人称开测", WorkbenchChrome.Standard)) owner.StartCourseTrial(7);
            if (owner && GUILayout.Button("H  生活与姿态 · 家具与低门", WorkbenchChrome.Standard)) owner.StartCourseTrial(8);
            for(int i=0;i<6;i++)
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    zoneFold[i]=EditorGUILayout.Foldout(zoneFold[i],TrainingCourse.Names[i],true);
                    if(GUILayout.Button("聚焦",WorkbenchChrome.Small,GUILayout.Width(44))) FocusCourse(i,false);
                    if(GUILayout.Button("独显",WorkbenchChrome.Small,GUILayout.Width(44))) FocusCourse(i,true);
                    if(owner && GUILayout.Button("开测",WorkbenchChrome.Small,GUILayout.Width(44)))owner.StartCourseTrial(i+1);
                }
                if(!zoneFold[i])continue;
                using var box=new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                var d=layout.Data.Course.Copy();
                var defaults=new TrainingCourse();
                bool reset=GUILayout.Button("恢复本组默认",WorkbenchChrome.Small);
                EditorGUI.BeginChangeCheck();
                float Field(string label,float v,float min,float max) => EditorGUILayout.Slider(label,v,min,max);
                void Series(string title,float[] values,float low,float high)
                {
                    for(int k=0;k<values.Length;k++)values[k]=Field($"{title} {k+1:00} (m)",values[k],low,high);
                }
                switch(i)
                {
                    case 0:
                        d.Floors=reset?defaults.Floors:EditorGUILayout.IntSlider("层数",d.Floors,3,6);
                        d.TowerHeight=reset?defaults.TowerHeight:Field("层高",d.TowerHeight,2.8f,4);
                        d.TowerWidth=reset?defaults.TowerWidth:Field("宽度",d.TowerWidth,9,14);
                        d.TowerDepth=reset?defaults.TowerDepth:Field("进深",d.TowerDepth,10,15);
                        break;
                    case 1:
                        d.Radius=reset?defaults.Radius:Field("行走半径",d.Radius,2.6f,4.5f);
                        d.SpiralHeight=reset?defaults.SpiralHeight:Field("层高",d.SpiralHeight,2.8f,4);
                        d.Steps=reset?defaults.Steps:EditorGUILayout.IntSlider("每圈踏步",d.Steps,Mathf.Max(14,Mathf.CeilToInt(d.SpiralHeight/.28f)),24);
                        d.Clockwise=reset?defaults.Clockwise:EditorGUILayout.Toggle("顺时针",d.Clockwise);
                        break;
                    case 2:
                        d.Pitch=reset?defaults.Pitch:Field("跑道间距",d.Pitch,1.35f,2.1f);
                        d.Thickness=reset?defaults.Thickness:Field("厚度",d.Thickness,.1f,1);
                        if(reset)d.Walls=defaults.Walls;else Series("墙高",d.Walls,.1f,4);
                        break;
                    case 3:
                        d.DoorWidth=reset?defaults.DoorWidth:Field("净宽",d.DoorWidth,1,2.35f);
                        d.DoorDepth=reset?defaults.DoorDepth:Field("通道长度",d.DoorDepth,.25f,5);
                        if(reset)d.Doors=defaults.Doors;else Series("净高",d.Doors,.5f,4);
                        break;
                    case 4:
                        d.DeckWidth=reset?defaults.DeckWidth:Field("平台宽度",d.DeckWidth,1,2.2f);
                        d.DeckHeight=reset?defaults.DeckHeight:Field("台高",d.DeckHeight,.5f,2.5f);
                        if(reset)d.Gaps=defaults.Gaps;else Series("净间距",d.Gaps,.25f,10);
                        break;
                    case 5:
                        if(reset){d.Targets=defaults.Targets;break;}
                        targetIndex=EditorGUILayout.IntSlider("目标编号",targetIndex+1,1,9)-1;
                        var t=d.Targets[targetIndex];
                        t.Life=Mathf.Clamp(EditorGUILayout.IntField("生命值",t.Life),1,100000);
                        t.Defense=EditorGUILayout.IntSlider("减伤 (%)",t.Defense,0,100);
                        t.X=Field("横向位置",t.X,-7.6f,7.6f);
                        t.Distance=Field("基准距离",t.Distance,1.5f,17);
                        t.Travel=Field("横移半程",t.Travel,0,7);
                        t.Speed=Field("速度 (m/s)",t.Speed,0,10);
                        t.Respawn=Field("复活时间 (s)",t.Respawn,.1f,60);
                        d.Targets[targetIndex]=t;
                        break;
                }
                if(EditorGUI.EndChangeCheck() || reset)
                {
                    if(d.Validate() is string error) SetStatus(error,MessageType.Warning);
                    else if(JsonUtility.ToJson(d)!=JsonUtility.ToJson(layout.Data.Course))
                    {
                        var next=layout.Data.Copy();
                        next.Course=d;
                        WriteData(next,"修改"+TrainingCourse.Names[i]);
                        status=null;
                    }
                }
            }
        }

        private void FocusCourse(int i,bool only)
        {
            focusZone=i;solo=only;preview=true;
            var scene=SceneView.lastActiveSceneView?SceneView.lastActiveSceneView:GetWindow<SceneView>();
            scene.Frame(new Bounds(TrainingCourse.Center(i)+Vector3.up*(i<2?5:1),new Vector3(18,i<2?12:3,24)),false);
            SceneView.RepaintAll();
        }

        private void PreviewCourse(TrainingCourse data)
        {
            if(data?.Enabled!=true || Event.current.type!=EventType.Repaint || data.Validate()!=null)return;
            for(int i=0;i<6;i++)
            {
                if(solo && focusZone!=i)continue;
                var center=TrainingCourse.Center(i);
                using(new Handles.DrawingScope(new Color(1,.72f,.08f)))
                {
                    Handles.DrawWireCube(center,new Vector3(17.2f,.02f,23.7f));
                    Handles.Label(center+Vector3.back*11,TrainingCourse.Names[i]);
                }
                CourseGeometry.Draw(data,i,(name,p,size,rot,color,solid)=>
                {
                    using var paint=new Handles.DrawingScope(color,Matrix4x4.TRS(p,rot,size));
                    Handles.CubeHandleCap(0,Vector3.zero,Quaternion.identity,1,EventType.Repaint);
                });
                if(i==5)for(int n=0;n<data.Targets.Length;n++)
                {
                    Vector3 p=data.TargetPosition(n);
                    Handles.DrawWireCube(p+Vector3.up*.85f,new Vector3(.8f,1.7f,.6f));
                    Handles.Label(p+Vector3.up*2,$"F{n+1:00}  {data.Targets[n].Life} HP  {data.Targets[n].Defense}%");
                }
            }
        }
    }
}
