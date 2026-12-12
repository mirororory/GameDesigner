using System;
using UnityEngine;

namespace BladeLab.Editor
{
    // All dimensions use metres. Shared by the scene preview and the playable scene baker.
    internal static class CourseGeometry
    {
        internal delegate void Box(string name, Vector3 centre, Vector3 size, Quaternion rotation, Color color, bool solid);
        static readonly Color Steel = new Color32(47,64,75,255);
        static readonly Color Concrete = new Color32(159,174,177,255);
        static readonly Color Yellow = new Color32(255,180,32,255);
        static readonly Color Blue = new Color32(39,118,134,255);

        internal static void Draw(TrainingCourse data, int zone, Box create)
        {
            Vector3 origin = TrainingCourse.Center(zone);
            void Part(string name, float x,float y,float z,float w,float h,float d, Color color, bool solid=true, float yaw=0)
                => create(name, origin + new Vector3(x,y+h*.5f,z), new Vector3(w,h,d), Quaternion.Euler(0,yaw,0), color,solid);
            void Rail(float x,float y,float z,float w,float d)
            {
                Part("安全栏",x,y,z,w,1,d,Steel);
                Part("警示沿",x,y+1,z,w+.025f,.075f,d+.025f,Yellow,false);
            }
            if (zone == 0)
            {
                float w=data.TowerWidth, d=data.TowerDepth, h=data.TowerHeight;
                for (int side=-1;side<=1;side+=2)
                    foreach (float z in new[]{ -d*.5f+.2f,0,d*.5f-.2f })
                        Part("承重柱",side*(w*.5f-.2f),0,z,.4f,h*data.Floors,.4f,Steel);
                int steps=Mathf.CeilToInt(h/.44f);
                for (int floor=0;floor<data.Floors;floor++)
                {
                    float y=floor*h;
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=side*(w+4)*.25f;
                        Part("侧廊",x,y+h-.18f,0,(w-4)*.5f,.18f,d,Concrete);
                        Part("楼板",0,y+h-.18f,side*(d+6)*.25f,4,.18f,(d-6)*.5f,Concrete);
                        Part("窗台",side*(w*.5f-.15f),y,0,.3f,1,d,Blue);
                        Part("窗楣",side*(w*.5f-.15f),y+h-.62f,0,.3f,.44f,d,Steel);
                        Part("门柱",x,y,-d*.5f+.16f,(w-4)*.5f,h-.18f,.34f,Blue);
                        Part("入口立边",side*2.07f,y,-d*.5f-.03f,.14f,h-.18f,.06f,Steel,false);
                        for(int k=0;k<4;k++)
                            Part("警示带",side*2.07f,y+.16f+k*.21f,-d*.5f-.07f,.15f,.11f,.035f,Yellow,false);
                        Rail(x,y+h,d*.5f-.1f,(w-4)*.5f,.14f);
                    }
                    Part("折返平台",0,y+h*.5f-.15f,2,4,.15f,2,Steel);
                    float rise=h/(steps*2), run=4f/steps;
                    for (int n=0;n<steps;n++)
                    {
                        float z=-3+(n+.5f)*run;
                        Part("上行", -1,y+n*rise,z,1.98f,rise,run, n%2==0 ? Concrete : Blue);
                        Part("折返", 1,y+(steps+n)*rise,-2-z,1.98f,rise,run, n%2==0 ? Concrete : Blue);
                    }
                    Part("层标线",0,y+h-.19f,-d*.5f-.015f,w,.18f,.03f,Yellow,false);
                }
                for(int sign=-1;sign<=1;sign+=2) Rail(sign*(w*.5f-.1f),h*data.Floors,0,.14f,d);
            }
            else if (zone == 1)
            {
                float r=data.Radius, rise=data.SpiralHeight/data.Steps;
                Part("中心柱",0,0,0,1.2f,data.SpiralHeight*3+1,1.2f,Steel);
                for(int i=0;i<4;i++)
                {
                    float y=i*data.SpiralHeight;
                    if(i>0) Part("休息平台",0,y-.18f,-r-2,3,.18f,2.4f,Blue);
                    Part("层标线",0,y+.005f,-r-3.18f,3,.025f,.08f,Yellow,false);
                }
                for(int n=0;n<data.Steps*3;n++)
                {
                    float yaw=(data.Clockwise ? 1:-1)*(n+.5f)*360/data.Steps;
                    Vector3 radial=Quaternion.Euler(0,yaw,0)*Vector3.back;
                    float y=(n+1)*rise;
                    // Two concentric tread strips close the outer seam without a large overlap inside.
                    for(int j=0;j<2;j++)
                    {
                        float middle=r+(j-.5f)*.92f;
                        float width=2*(middle+.46f)*Mathf.Tan(Mathf.PI/data.Steps);
                        Part("螺旋踏步",radial.x*middle,y-.15f,radial.z*middle,width,.15f,.93f,
                            n%data.Steps==data.Steps-1 ? Yellow : n%2==0 ? Concrete : Blue,true,yaw);
                    }
                    Part("踏步支梁",radial.x*r*.5f,y-.22f,radial.z*r*.5f,.19f,.095f,r+.3f,Steel,false,yaw);
                    float edge=r+.91f;
                    if(Mathf.Abs(radial.x*edge)<1.55f && radial.z<0) continue;
                    float length=2*edge*Mathf.Tan(Mathf.PI/data.Steps);
                    Part("护柱",radial.x*edge,y,radial.z*edge,.09f,1,.09f,Steel,true,yaw);
                    float lean=Mathf.Atan(rise/length)*Mathf.Rad2Deg*(data.Clockwise?-1:1);
                    create("螺旋扶手",origin+radial*edge+Vector3.up*(y+1),new Vector3(length+.06f,.09f,.12f),
                        Quaternion.Euler(0,yaw,0)*Quaternion.Euler(0,0,lean),Yellow,true);
                }
            }
            else if (zone == 2)
                for(int n=0;n<data.Walls.Length;n++)
                {
                    float x=data.Lane(zone,n), height=data.Walls[n];
                    Part("跨越墙",x,0,0,data.Pitch-.25f,height,data.Thickness,Concrete);
                    Part("标高",x,height-.06f,0,data.Pitch-.24f,.062f,data.Thickness+.01f,Yellow,false);
                    for(int k=1;k*.25f<height-.05f;k++)
                        Part("刻度",x-data.Pitch*.5f+.32f,k*.25f,-data.Thickness*.5f-.01f,k%4==0?.36f:.19f,.026f,.02f,Steel,false);
                }
            else if (zone == 3)
                for(int n=0;n<data.Doors.Length;n++)
                {
                    float x=data.Lane(zone,n), height=data.Doors[n], depth=data.DoorDepth;
                    float width=(2.75f-data.DoorWidth)*.5f;
                    for(int sign=-1;sign<=1;sign+=2)
                        Part("门框", x+sign*(data.DoorWidth+width)*.5f,0,0,width,height,depth,Steel);
                    Part("过梁",x,height,0,2.75f,.38f,depth,Blue);
                    Part("净空线",x,height,-depth*.5f-.015f,data.DoorWidth,.08f,.03f,Yellow,false);
                }
            else if (zone == 4)
                for(int n=0;n<data.Gaps.Length;n++)
                {
                    float x=data.Lane(zone,n), h=data.DeckHeight, w=data.DeckWidth, gap=data.Gaps[n];
                    int steps=Mathf.CeilToInt(h/.24f);
                    for(int k=1;k<steps;k++)
                        Part("上台踏步",x,0,-10-(steps-k-.5f)*.4f,w,h*k/steps,.4f,k%2==0?Steel:Concrete);
                    Part("助跑台",x,0,-6.4f,w,h,7.2f,Blue);
                    Part("落台",x,0,gap-1.15f,w,h,3.3f,Concrete);
                    Part("起跳线",x,h,-2.9f,w,.008f,.16f,Color.white,false);
                    Part("落点线",x,h,gap-2.7f,w,.008f,.16f,Yellow,false);
                    for(int j=0;j<=gap;j++) Part("米刻度",x,.005f,j-2.8f,w*.75f,.01f,.055f,Color.white,false);
                }
            else
            {
                Part("靶场背板",0,0,11,16,3,.3f,Steel);
                Part("起始线",0,.005f,-7,16,.01f,.12f,Yellow,false);
                for(int j=1;j<=17;j++)
                    Part("距离线",0,.004f,j-7,15,.008f,j%3==0?.07f:.025f,j%3==0?Color.white:Steel,false);
                foreach(var target in data.Targets)
                    if(target.Travel>0) Part("滑轨",target.X,.016f,target.Distance-7,target.Travel*2+.8f,.03f,.19f,Yellow,false);
            }
        }
    }
}
