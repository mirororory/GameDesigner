using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed class CourseMarkings : MonoBehaviour
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int>[] indices = { new List<int>(), new List<int>(), new List<int>() };
        private Mesh mesh;
        private Font font;
        private Material lettering;
        private Material[] paint;

        internal readonly List<(Renderer renderer, OcclusionTarget target)> Signs = new List<(Renderer, OcclusionTarget)>();

        private void Start()
        {
            var data = GetComponent<PracticeLevel>().Course;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "DengXian" },64);
            if (font)
            {
                lettering=new Material(Resources.Load<Shader>("CourseLabel"));
                Font.textureRebuilt+=RefreshFont;
                RefreshFont(font);
            }
            for (int i=-28;i<=28;i+=2)
            {
                Line(new Vector3(i,0,0),Vector3.forward,60,.018f,1);
                Line(new Vector3(0,0,i),Vector3.right,60,.018f,1);
            }
            for(int i=0;i<6;i++)
            {
                Vector3 centre = TrainingCourse.Center(i);
                foreach(int sign in new[]{-1,1})
                {
                    Border(centre+Vector3.right*(8.6f*sign),Vector3.forward,24);
                    for(int side=-1;side<=1;side+=2)
                        Border(centre+new Vector3(side*5.5f,0,sign*11.85f),Vector3.right,6.2f);
                    if ((sign<0 && i!=4) || (sign>0 && i>=2 && i<5)) Label(centre + Vector3.forward * (sign*11.13f),TrainingCourse.Names[i],.84f);
                }
                if(i==0)
                {
                    for(int floor=0;floor<data.Floors;floor++)
                    {
                        float y=floor*data.TowerHeight;
                        Label(centre+new Vector3(-(data.TowerWidth+4)*.25f,y+data.TowerHeight*.5f,-data.TowerDepth*.5f-.04f),
                            $"{floor+1:00}",1.34f,true);
                        Label(centre+new Vector3((data.TowerWidth+4)*.25f,y+data.TowerHeight*.5f,-data.TowerDepth*.5f-.04f),
                            $"+{y:0.0} m",.43f,true);
                        Label(centre+new Vector3(-1,y,-3.7f),"↑",.88f);
                    }
                }
                if(i==1)
                {
                    for(int floor=0;floor<=3;floor++)
                    {
                        float y=floor*data.SpiralHeight;
                        Label(centre+new Vector3(0,y,-data.Radius-1.8f),$"{floor+1:00}F",.66f);
                        Label(centre+new Vector3(0,y,-data.Radius-1.25f),data.Clockwise?"←":"→",.56f);
                    }
                }
                if(i>=2 && i<=4)
                {
                    float[] series=i==2 ? data.Walls : i==3 ? data.Doors : data.Gaps;
                    for(int j=0;j<series.Length;j++)
                    {
                        float x=data.Lane(i,j), y=i==4? data.DeckHeight:0;
                        Vector3 start=centre+new Vector3(x,y,-6);
                        Label(start,$"{series[j]:0.00} m",.32f);
                        Arrow(start+Vector3.forward*.85f,Vector3.forward);
                        if(i!=4)
                        {
                            Line(centre+new Vector3(x-(i==2?data.Pitch:2.75f)*.5f,0,0),Vector3.forward,18,.045f,2);
                            Label(centre+new Vector3(x,0,4),$"{series[j]:0.00} m",.32f);
                        }
                        if(i==3) Label(start+Vector3.back*.62f,series[j]>1.72f?"站立":series[j]>1.02f?"蹲行":series[j]>.67f?"趴行":"阻挡",.32f);
                    }
                }
                if(i==5)
                    for(int m=3;m<=15;m+=3) Label(centre+new Vector3(-7,0,m-6.6f),m+" m",.38f);
            }
            for(int i=-24;i<=24;i+=4)
            {
                Line(new Vector3(i,0,0),Vector3.right,2,.08f,2);
                if(i%20==0)
                    foreach(int sign in new[]{-1,1}) Arrow(new Vector3(i,0,sign*1.85f),Vector3.forward*sign);
            }
            mesh=new Mesh { name="地坪分缝与安全标识" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount=3;
            for(int i=0;i<3;i++) mesh.SetTriangles(indices[i],i);
            mesh.RecalculateNormals();
            var surface=new GameObject("场地标线",typeof(MeshFilter),typeof(MeshRenderer));
            surface.transform.SetParent(transform,false);
            surface.GetComponent<MeshFilter>().sharedMesh=mesh;
            Material Paint(Color color) => new Material(Shader.Find("Standard")) {color=color};
            paint=new[]{Paint(new Color32(255,176,16,255)), Paint(new Color32(46,58,63,255)), Paint(Color.white)};
            var renderer=surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterials=paint;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
        }

        private void RefreshFont(Font changed)
        {
            if (changed==font) lettering.mainTexture=font.material.mainTexture;
        }

        private void Label(Vector3 p,string text,float height,bool vertical=false)
        {
            if(!font) return;
            var label=new GameObject(text).AddComponent<TextMesh>();
            label.transform.SetParent(transform,false);
            label.transform.SetPositionAndRotation(p+Vector3.up*.026f,vertical?Quaternion.identity:Quaternion.Euler(90,0,0));
            label.anchor=TextAnchor.MiddleCenter;
            label.alignment=TextAlignment.Center;
            label.font=font;
            label.fontSize=64;
            label.characterSize=height*10/64;
            label.fontStyle=FontStyle.Bold;
            label.color=Color.white;
            label.text=text;
            var renderer=label.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=lettering;
            if (TrainingCourse.Zone(p)==0 && (vertical || text=="↑"))
                Signs.Add((renderer, OcclusionTarget.CoursePart(0, vertical ? "门柱" : "箭头",p.y+.01f,GetComponent<PracticeLevel>().Course)));
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,int material)
        {
            int start=vertices.Count;
            vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
            var triangles=indices[material];
            triangles.Add(start); triangles.Add(start+1); triangles.Add(start+2);
            triangles.Add(start); triangles.Add(start+2); triangles.Add(start+3);
        }
        private void Line(Vector3 centre,Vector3 direction,float length,float width,int material)
        {
            Vector3 half=direction*(length*.5f), edge=Vector3.Cross(Vector3.up,direction)*(width*.5f);
            centre.y+=.002f+material*.003f;
            Quad(centre-half-edge,centre+half-edge,centre+half+edge,centre-half+edge,material);
        }
        private void Arrow(Vector3 p,Vector3 forward)
        {
            Line(p,forward,.72f,.115f,0);
            foreach(int side in new[]{-1,1})
            {
                Vector3 d=(forward+Vector3.Cross(Vector3.up,forward)*side).normalized;
                Line(p+forward*.4f-d*.22f,d,.44f,.12f,0);
            }
        }
        private void Border(Vector3 centre, Vector3 direction,float length)
        {
            Vector3 edge=Vector3.Cross(Vector3.up,direction);
            Line(centre,direction,length,.36f,1);
            Line(centre+edge*.24f,direction,length,.05f,0);
            for(float d=-length*.5f;d<length*.5f-.5f;d+=.58f)
            {
                Vector3 p=centre+direction*d+Vector3.up*.012f;
                Vector3 a=p-edge*.18f,b=p+edge*.18f+direction*.24f;
                Quad(a,a+direction*.29f,b+direction*.29f,b,0);
            }
        }
        private void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (paint!=null) foreach(var item in paint) Destroy(item);
            Font.textureRebuilt-=RefreshFont;
            if (lettering) Destroy(lettering);
            if (font) Destroy(font);
        }
    }
}
