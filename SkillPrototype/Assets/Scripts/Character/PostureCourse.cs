using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal static class PostureCourse
    {
        internal static readonly Vector3 Spawn=new Vector3(74,0,-9);
        internal static bool Contains(Vector3 p)=>Mathf.Abs(p.x-Spawn.x)<11 && Mathf.Abs(p.z-Spawn.z-8)<12;
        internal static void Build(Transform parent,ArenaArtParts art,List<LevelCollisionBlocker> blocks,int layer)
        {
            var root=new GameObject("H · 生活与姿态").transform;
            root.SetParent(parent,false); root.position=Spawn;
            Material wood=art.Surface("樱桃木",new Color32(147,79,52,255));
            Material oak=art.Surface("榉木",new Color32(217,157,94,255));
            Material moss=art.Surface("海松绿",new Color32(46,137,121,255));
            Material gold=art.Surface("姜黄",new Color32(230,155,65,255));
            Material cream=art.Surface("亚麻",new Color32(236,215,166,255));
            Material stone=art.Surface("青石",new Color32(105,129,145,255));
            Material dark=art.Surface("地砖",new Color32(62,85,99,255));
            Transform Box(string id,Vector3 center,Vector3 size,Material mat,SurfaceUse use=SurfaceUse.Disabled,
                float back=0,float arm=0,float rest=0)
            {
                var t=art.Block(root,id,center,size,mat).transform;
                t.gameObject.layer=layer;
                t.rotation=Quaternion.Euler(0,180,0);
                blocks.Add(new LevelCollisionBlocker{Collider=t.gameObject.AddComponent<BoxCollider>(),
                    Channels=LevelCollisionChannel.All,BlockerId="H/"+id,
                    Interaction=new InteractionSurface{Use=use,BackHeight=back,BackAngle=back>0?8:0,ArmHeight=arm,FootRest=rest}});
                return t;
            }
            void Trim(string name,Vector3 p,Vector3 size,Material mat)=>art.Block(root,name,p,size,mat);
            Box("中庭",new Vector3(0,-.16f,8),new Vector3(21,.32f,23),dark);
            for(int i=-4;i<=4;i++)
                Trim("地面嵌线",new Vector3(i*2.4f,.001f,8),new Vector3(.012f,.002f,22),stone);
            void Chair(string name,float x,float h,float width,float depth,float back,float arm,float rest,Material color)
            {
                float z=2.8f;
                Box(name,new Vector3(x,h-.06f,z),new Vector3(width,.12f,depth),color,
                    arm>0?SurfaceUse.Sofa:width>1.4f?SurfaceUse.Bench:SurfaceUse.Seat,back,arm,rest);
                Trim("框架",new Vector3(x,h-.14f,z),new Vector3(width*.96f,.07f,depth*.95f),wood);
                foreach(int i in new[]{-1,1})
                {
                    foreach(int j in new[]{-1,1})
                        Trim("椅脚",new Vector3(x+i*(width*.5f-.085f),(h-.14f)*.5f,z+j*(depth*.5f-.08f)),
                            new Vector3(.085f,h-.14f,.085f),wood);
                    if (arm>0) Box(name+"扶手"+i,new Vector3(x+i*(width*.5f-.05f),h+arm*.5f,z),
                        new Vector3(.10f,arm,depth),color);
                }
                if (back>0)
                    Box(name+"靠背",new Vector3(x,h+back*.5f,z+depth*.5f+.04f),new Vector3(width,back,.10f),color)
                        .localRotation=Quaternion.Euler(8,180,0);
                if (rest>0) Trim("脚踏",new Vector3(x,rest-.03f,z-depth*.5f-.10f),new Vector3(width,.06f,.16f),oak);
            }
            Chair("矮凳",-6,.27f,.84f,.62f,0,0,0,oak);
            Chair("长椅",-3,.42f,2.15f,.68f,.48f,0,0,moss);
            Chair("木椅",0,.42f,.91f,.74f,.68f,0,0,gold);
            Chair("高凳",2.5f,.81f,.83f,.68f,0,0,0,oak);
            Chair("吧椅",4.8f,.77f,.92f,.78f,.45f,0,.41f,gold);
            Chair("沙发",7.5f,.38f,2.35f,.94f,.72f,.30f,0,moss);
            Box("矮墙",new Vector3(-6,.21f,7),new Vector3(3,.42f,.46f),stone,SurfaceUse.Ledge);
            Box("跨坐墙",new Vector3(-2,.41f,7),new Vector3(3,.82f,.32f),oak,SurfaceUse.Ledge);
            Box("高墙",new Vector3(2,.77f,7),new Vector3(3,1.54f,.96f),stone,SurfaceUse.Ledge);
            Box("窄沿",new Vector3(5,.32f,7),new Vector3(1.7f,.64f,.11f),gold,SurfaceUse.Ledge);
            Box("靠墙",new Vector3(8,1.23f,7),new Vector3(2.7f,2.46f,.42f),stone,SurfaceUse.Wall);
            Box("床垫",new Vector3(-6,.18f,11),new Vector3(2.6f,.36f,1.32f),cream,SurfaceUse.Bed);
            Box("栏杆",new Vector3(-2,.44f,11),new Vector3(2.6f,.88f,.2f),moss,SurfaceUse.Rail);
            Box("书桌",new Vector3(2,.79f,11),new Vector3(2.4f,.10f,1.1f),oak,SurfaceUse.Table);
            foreach(int i in new[]{-1,1})
                Box("桌脚"+i,new Vector3(2+i,.37f,11),new Vector3(.12f,.74f,1),wood);
            Box("滑动凳",new Vector3(7,.23f,11),new Vector3(2,.46f,.7f),gold,SurfaceUse.Bench)
                .gameObject.AddComponent<CharacterPlatform>().Travel=Vector3.right*.48f;
            for (int i=-1;i<=1;i++)
            {
                float height=i<0?1.18f:i==0?.95f:.75f;
                Box("低门"+i,new Vector3(5*i,height+.1f,15.7f),new Vector3(3,.2f,2.5f),i==0?moss:stone);
                foreach (int j in new[]{-1,1})
                    Box("门框"+i+"/"+j,new Vector3(5*i+j*1.4f,height*.5f,15.7f),new Vector3(.2f,height,2.5f),oak);
            }
        }
    }
}
