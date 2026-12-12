using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    [DisallowMultipleComponent]
    public sealed class CharacterPlatform : MonoBehaviour
    {
        public Vector3 Travel = Vector3.right;
        [Min(.5f)] public float Period = 5;
        public float DegreesPerSecond;
        Vector3 origin;
        Quaternion rotation;
        bool initialized;
        internal void Sample(double time)
        {
            if (!initialized)
            {
                origin = transform.localPosition;
                rotation = transform.localRotation;
                initialized = true;
            }
            transform.SetLocalPositionAndRotation(origin + Travel * (float)System.Math.Sin(time * 2 * System.Math.PI / Mathf.Max(.5f,Period)),
                rotation * Quaternion.Euler(0,(float)(time * DegreesPerSecond % 360),0));
        }
    }

    internal static class CharacterCourse
    {
        public static readonly Vector3 Spawn = new Vector3(52,0,-13);
        internal static bool Contains(Vector3 point)
        {
            var p=point-Spawn;
            return Mathf.Abs(p.x)<6 && p.z>=-3 && p.z<=28;
        }

        internal static ArenaArtParts Build(PracticeEnvironment environment)
        {
            var blocks = new List<LevelCollisionBlocker>(environment.AuthoredBlockers);
            var root = new GameObject("G · 身体协调与翻越").transform;
            root.SetParent(environment.transform,false);
            root.position=Spawn;
            var art = new ArenaArtParts();
            var floor=art.Surface("岩面",new Color32(81,106,125,255));
            var jade=art.Surface("踏步",new Color32(60,164,151,255));
            var gold=art.Surface("支撑",new Color32(234,156,61,255));
            int mask=environment.GroundLayers.value & environment.ObstacleLayers.value;
            int layer=0;
            while (layer<31 && ((1<<layer)&mask)==0) layer++;
            GameObject Box(string id, Vector3 center, Vector3 size, Material material, float pitch=0)
            {
                var obj=art.Block(root,id,center,size,material).gameObject;
                obj.layer=layer;
                obj.transform.localRotation=Quaternion.Euler(pitch,0,0);
                var box=obj.AddComponent<BoxCollider>();
                box.enabled=true;
                blocks.Add(new LevelCollisionBlocker{BlockerId="G/"+id,Collider=box,Channels=LevelCollisionChannel.All});
                return obj;
            }
            Box("起点",new Vector3(0,-.15f,1),new Vector3(12,.3f,8),floor);
            Box("缓坡",new Vector3(0,.3f,3.5f),new Vector3(3,.2f,3.11f),jade,-15);
            for (int i=0;i<5;i++)
                Box("踏步"+i,new Vector3(0,.8f+i*.18f,5.32f+i*.64f),new Vector3(3,.32f,.64f),i%2==0?floor:jade);
            Box("横移台",new Vector3(0,1.5f,10.15f),new Vector3(3,.36f,2.5f),gold)
                .AddComponent<CharacterPlatform>().Travel=Vector3.right*.95f;
            Box("落地区",new Vector3(0,1.5f,19.5f),new Vector3(9,.36f,15),floor);
            Box("扶墙",new Vector3(.68f,2.55f,15.4f),new Vector3(.32f,1.74f,3.7f),jade);
            Box("翻越",new Vector3(0,2.06f,19.7f),new Vector3(4,.76f,.28f),gold);
            Box("升降台",new Vector3(-3,-.08f,6.5f),new Vector3(2,.2f,2.6f),jade)
                .AddComponent<CharacterPlatform>().Travel=Vector3.up*.65f;
            var rotor=Box("旋转台",new Vector3(3.5f,-.08f,7),new Vector3(3,.2f,3),gold).AddComponent<CharacterPlatform>();
            rotor.Travel=Vector3.zero; rotor.DegreesPerSecond=30;
            foreach (int angle in new[]{30,45})
            {
                float rad=angle*Mathf.Deg2Rad;
                Box("斜坡"+angle,new Vector3(angle==30?-3:3,1.58f+1.25f*Mathf.Sin(rad),22+1.25f*Mathf.Cos(rad)),
                    new Vector3(2,.2f,2.5f),jade,-angle);
            }
            PostureCourse.Build(environment.transform,art,blocks,layer);
            environment.ConfigureBlockers(blocks.ToArray());
            Physics.SyncTransforms();
            return art;
        }
    }
}
