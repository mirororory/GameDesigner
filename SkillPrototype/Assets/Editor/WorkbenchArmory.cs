using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BladeLab.Editor
{
    internal static class WorkbenchArmory
    {
        internal const string Folder="Assets/Settings/WorkbenchArmory";
        private static Material wood,steel,brass,leather,linen;
        [MenuItem("Blade Lab/示例/创建斧弓与装备素材")]
        public static void Create()
        {
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Settings","WorkbenchArmory");
            wood=MaterialAsset("赤榆木",new Color(.35f,.16f,.065f),.03f);
            steel=MaterialAsset("锻钢",new Color(.37f,.52f,.57f),.72f);
            brass=MaterialAsset("旧黄铜",new Color(.78f,.5f,.19f),.58f);
            leather=MaterialAsset("深褐皮革",new Color(.16f,.08f,.045f),.02f);
            linen=MaterialAsset("蓝绿箭羽",new Color(.15f,.65f,.62f),.05f);
            var arrow=Prefab("羽箭",BuildArrow);
            var axe=Prefab("月刃长斧",BuildAxe);
            var bow=Prefab("反曲猎弓",root=>BuildBow(root,arrow));
            Prefab("皮革箭袋",root=>BuildQuiver(root,arrow)); Prefab("铜边圆盾",BuildShield);
            var cleave=Action("横扫斧击",SwordMove.Horizontal,.34f,.46f,33,2.25f,158,0);
            var split=Action("举斧劈落",SwordMove.Vertical,.53f,.62f,48,2.35f,39,1);
            var hook=Action("钩斧突进",SwordMove.Thrust,.24f,.42f,25,2.65f,34,2);
            var quick=Action("短拉快射",SwordMove.Horizontal,.17f,.24f,14,9f,6,3);
            var draw=Action("满弓重矢",SwordMove.Wave,.41f,.5f,32,12f,6,4);
            var bash=Action("弓背推击",SwordMove.Vertical,.18f,.35f,12,1.35f,68,5);
            Weapon("长柄战斧",axe,null,new[]{cleave,split,hook},new Vector3(0,0,1.35f));
            Weapon("林地猎弓",bow,arrow,new[]{quick,draw,bash},new Vector3(0,.79f,-.18f));
            Status("碎甲印记","armor-crack",3,5); Status("敏捷步伐","swift-step",1,2.5f);
            AssetDatabase.SaveAssets();
        }
        private static Material MaterialAsset(string name,Color color,float metal)
        {
            string path=Folder+"/"+name+".mat"; var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat)return mat;
            mat=new Material(Shader.Find("Standard")){name=name,color=color};
            mat.SetFloat("_Metallic",metal);mat.SetFloat("_Glossiness",metal>.3f?.53f:.24f);
            AssetDatabase.CreateAsset(mat,path);return mat;
        }
        private static GameObject Prefab(string name,Action<Transform> build)
        {
            string path=Folder+"/"+name+".prefab"; var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(existing)return existing;
            var go=new GameObject(name);
            try {build(go.transform);return PrefabUtility.SaveAsPrefabAsset(go,path);}
            finally{Object.DestroyImmediate(go);}
        }
        private static Transform Part(Transform root,string name,PrimitiveType kind,Vector3 pos,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(kind);Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=pos;go.transform.localScale=scale;
            go.GetComponent<MeshRenderer>().sharedMaterial=material;return go.transform;
        }
        private static Transform Rod(Transform root,string name,Vector3 a,Vector3 b,float width,Material material)
        {
            var rod=Part(root,name,PrimitiveType.Cylinder,(a+b)*.5f,new Vector3(width,(b-a).magnitude*.5f,width),material);
            rod.localRotation=Quaternion.FromToRotation(Vector3.up,b-a); return rod;
        }
        private static void Plate(Transform root,string name,Vector2[] outline,float thickness,Material mat)
        {
            string path=Folder+"/"+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh)
            {
                int n=outline.Length;var points=new Vector3[n*2];var triangles=new System.Collections.Generic.List<int>();
                for(int i=0;i<n;i++){points[i]=new Vector3(outline[i].x,-thickness/2,outline[i].y);points[i+n]=points[i]+Vector3.up*thickness;}
                for(int i=1;i<n-1;i++){triangles.AddRange(new[]{0,i,i+1,n,n+i+1,n+i});}
                for(int i=0;i<n;i++){int j=(i+1)%n;triangles.AddRange(new[]{i,n+i,j,j,n+i,n+j});}
                mesh=new Mesh{name=name,vertices=points,triangles=triangles.ToArray()};mesh.RecalculateNormals();mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh,path);
            }
            var part=new GameObject(name);part.transform.SetParent(root,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;part.AddComponent<MeshRenderer>().sharedMaterial=mat;
        }
        private static Vector3 Z(float v)=>Vector3.forward*v;
        private static void BuildAxe(Transform root)
        {
            Rod(root,"斧柄",Z(-.27f),Z(1.26f),.075f,wood);
            Rod(root,"握把",Z(-.22f),Z(.16f),.092f,leather);
            for(int i=0;i<5;i++)Rod(root,"握把绕线",Z(-.21f+i*.08f),Z(-.19f+i*.08f),.097f,brass);
            Rod(root,"斧首箍",Z(.96f),Z(1.25f),.13f,brass);
            Plate(root,"月刃斧头网格",new[]{new Vector2(-.12f,1.08f),new Vector2(.30f,.86f),new Vector2(.42f,1.03f),new Vector2(.43f,1.24f),new Vector2(.35f,1.38f),new Vector2(-.12f,1.23f)},.105f,steel);
        }
        private static void BuildArrow(Transform root)
        {
            Rod(root,"箭杆",Z(0),Z(.69f),.022f,wood);
            Plate(root,"菱形箭镞网格",new[]{new Vector2(-.044f,.66f),new Vector2(0,.64f),new Vector2(.044f,.66f),new Vector2(0,.81f)},.024f,steel);
            for(int i=0;i<3;i++)
            {
                var vane=Part(root,"箭羽",PrimitiveType.Cube,new Vector3(0,.026f,.1f),new Vector3(.012f,.054f,.15f),linen);
                vane.RotateAround(root.position,root.forward,120*i);
            }
        }
        private static void BuildBow(Transform root,GameObject arrow)
        {
            Rod(root,"弓把",new Vector3(0,-.13f,0),new Vector3(0,.13f,0),.08f,leather);
            var rig=root.gameObject.AddComponent<BowStringRig>();
            foreach(int side in new[]{-1,1})
            {
                Vector3 a=new Vector3(0,side*.12f,0), b=new Vector3(0,side*.34f,.055f), c=new Vector3(0,side*.65f,-.23f), tip=new Vector3(0,side*.79f,-.18f);
                Rod(root,"弓肩",a,b,.076f,wood);Rod(root,"弓臂",b,c,.055f,wood);Rod(root,"反曲梢",c,tip,.033f,brass);
                var anchor=new GameObject("弦耳").transform;anchor.SetParent(root,false);anchor.localPosition=tip;
                var strand=Rod(root,"弓弦",tip,rig.RestNock,.009f,leather);
                if(side>0){rig.TopTip=anchor;rig.TopString=strand;}else{rig.BottomTip=anchor;rig.BottomString=strand;}
            }
            rig.NockedArrow=((GameObject)PrefabUtility.InstantiatePrefab(arrow,root)).transform;
            rig.Sample(0,true);
        }
        private static void BuildQuiver(Transform root,GameObject arrow)
        {
            Rod(root,"箭袋筒",Z(-.32f),Z(.19f),.20f,leather);Rod(root,"包边",Z(.15f),Z(.2f),.214f,brass);
            for(int i=0;i<4;i++){var a=((GameObject)PrefabUtility.InstantiatePrefab(arrow,root)).transform;
                float angle=i*1.57f; a.localPosition=new Vector3(Mathf.Cos(angle)*.055f,Mathf.Sin(angle)*.055f,.43f+.018f*i);a.localRotation=Quaternion.Euler(0,177+i,0);}
        }
        private static void BuildShield(Transform root)
        {
            Part(root,"盾面",PrimitiveType.Cylinder,Vector3.zero,new Vector3(.62f,.042f,.62f),brass);
            Part(root,"皮面",PrimitiveType.Cylinder,Vector3.up*.034f,new Vector3(.57f,.024f,.57f),leather);
            Part(root,"铜盾脐",PrimitiveType.Sphere,Vector3.up*.062f,new Vector3(.18f,.12f,.18f),brass);
        }
        private static SlashDefinition Action(string name,SwordMove move,float prep,float recover,int damage,float range,float angle,int style)
        {
            string path=Folder+"/"+name+".asset"; var result=AssetDatabase.LoadAssetAtPath<SlashDefinition>(path);
            if(result)return result;
            result=ScriptableObject.CreateInstance<SlashDefinition>();result.name=name;result.Template=move;
            var s=SlashSettings.Default;s.Windup=prep;s.Recovery=recover;s.Damage=damage;s.Angle=angle;
            s.Radius=Mathf.Min(4.8f,range);s.WaveRange=range;s.WaveSpeed=style==4?24:17;s.VisualKey="armory."+style;
            s.AllowMoveCancel=style!=1;s.CancelDelay=recover*.55f;s.CancelEnd=recover;s.LightStepDistance=style<3?.3f:0;
            s.HasArmor=style==1;s.ArmorFrom=.23f;s.ArmorUntil=prep+.08f;
            s.Score=new ActionScore();
            float turn=style switch{0=>-44,1=>-12,2=>-25,3=>28,4=>36,_=>-16};
            var pose=new RigAdjustment{ChestEuler=new Vector3(style==1?-18:0,turn,0),RightWristEuler=new Vector3(style==1?-64:-12,0,style==0?-34:6),
                RightHand=style>=3?new Vector3(.05f,.15f,.1f):new Vector3(.06f,.10f,-.14f),
                LeftHand=style>=3?new Vector3(.13f,.20f,-.23f):new Vector3(.12f,.06f,.07f)};
            s.Score.Poses=new[]{new ActionPoseKey{Time=0},new ActionPoseKey{Time=prep*.67f,Pose=pose},
                new ActionPoseKey{Time=prep,Pose=new RigAdjustment{ChestEuler=new Vector3(style==1?17:0,-turn*.68f,0),RightHand=new Vector3(.02f,.04f,.20f)}},new ActionPoseKey{Time=prep+recover}};
            s.Score.GameplayEvents=new[]{new ActionGameplayEvent{EventId=style==3 || style==4?"放箭":"武器接触",Time=prep}};
            result.SetAuthoredSettings(s);AssetDatabase.CreateAsset(result,path);return result;
        }
        private static void Weapon(string name,GameObject model,GameObject arrow,SlashDefinition[] actions,Vector3 tip)
        {
            string path=Folder+"/"+name+".asset";if(AssetDatabase.LoadMainAssetAtPath(path))return;
            var set=ScriptableObject.CreateInstance<WeaponActionSet>();set.Model=model;set.Markers=WeaponMarkers.Default();set.Markers.Tip=tip;
            set.ArrowPrefab=arrow;set.ArrowSlots=arrow?new[]{SwordMove.Horizontal,SwordMove.Wave}:Array.Empty<SwordMove>();
            set.Actions=Array.ConvertAll(actions,a=>new WeaponActionBinding{InputSlot=a.Template,Action=a});
            AssetDatabase.CreateAsset(set,path);
        }
        private static void Status(string name,string key,int cap,float seconds)
        {
            string path=Folder+"/"+name+".asset";if(AssetDatabase.LoadMainAssetAtPath(path))return;
            var s=ScriptableObject.CreateInstance<SkillStatusDefinition>();s.Key=key;s.MaxStacks=cap;s.Duration=seconds;AssetDatabase.CreateAsset(s,path);
        }
    }
}
