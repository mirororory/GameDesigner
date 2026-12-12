using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public struct RangeTarget
    {
        public int Life, Defense;
        public float X, Distance, Travel, Speed, Respawn;

        public int DamageAfterDefense(int damage) => Mathf.RoundToInt(damage * ((100 - Defense) / 100f));

        public RangeTarget(float x, float distance, int life, int defense, float travel = 0, float speed = 0)
        {
            X = x; Distance = distance; Life = life; Defense = defense;
            Travel = travel; Speed = speed; Respawn = 3;
        }
    }

    [Serializable]
    public sealed class TrainingCourse
    {
        public bool Enabled;
        public int Floors = 3, Steps = 16;
        public float TowerHeight = 3.2f, TowerWidth = 10, TowerDepth = 12;
        public float Radius = 3, SpiralHeight = 3.2f;
        public bool Clockwise = true;
        public float[] Walls = { .2f, .4f, .6f, .85f, 1.2f, 1.6f, 1.9f, 2.6f };
        public float Thickness = .26f, Pitch = 2;
        public float[] Doors = { 3, 2.1f, 1.8f, 1.35f, 1.1f, .75f };
        public float DoorWidth = 1.85f, DoorDepth = 2;
        public float[] Gaps = { 1, 2, 3, 4, 5, 6, 8 };
        public float DeckHeight = 1.2f, DeckWidth = 1.85f;
        public RangeTarget[] Targets =
        {
            new RangeTarget(-3,3,100,0), new RangeTarget(0,3,100,30), new RangeTarget(3,3,100,60),
            new RangeTarget(-6,6,200,0), new RangeTarget(6,9,300,30), new RangeTarget(0,12,500,60),
            new RangeTarget(5.7f,5,150,0,1.35f,1), new RangeTarget(-2.8f,8,250,20,1.7f,2),
            new RangeTarget(3,11,350,40,1.65f,3)
        };

        public TrainingCourse Copy() => JsonUtility.FromJson<TrainingCourse>(JsonUtility.ToJson(this));
        public static readonly string[] Names = { "A  高塔", "B  旋转楼梯", "C  跳墙", "D  门洞", "E  跳台", "F  射击场" };
        public static Vector3 Center(int i) => new Vector3((i switch { 0 or 2 => -20, 1 or 3 => 0, _ => 20 }), 0, i is 0 or 1 or 5 ? 15 : -15);
        public static int Zone(Vector3 feet)
        {
            for (int i = 0; i < Names.Length; i++)
            {
                Vector3 p = feet - Center(i);
                if (Mathf.Abs(p.x) <= 8.75f && Mathf.Abs(p.z) <= 12) return i;
            }
            return -1;
        }

        public float Lane(int i, int n) => i switch
        {
            2 => (n - 3.5f) * Pitch, 3 => (n - 2.5f) * 2.75f, _ => (n - 3) * 2.35f
        };
        public Vector3 Start(int i, int n = 0)
        {
            if (i < 0) return Vector3.zero;
            if (i == 4) return Center(i) + new Vector3(Lane(i, n), DeckHeight, -9);
            if (i == 5) return Center(i) + Vector3.back * 7;
            if (i == 2 || i == 3) return Center(i) + new Vector3(Lane(i, n), 0, -8);
            return Center(i) + Vector3.back * 9;
        }
        public Vector3 TargetPosition(int n) => Start(5) + new Vector3(Targets[n].X, 0, Targets[n].Distance);

        public string Validate()
        {
            bool In(float f, float lo, float hi) => f >= lo && f <= hi;
            bool Series(float[] data, int count, float lo, float hi) =>
                data?.Length == count && Array.TrueForAll(data, v => In(v, lo, hi));
            if (!In(Floors,3,6) || !In(TowerHeight,2.8f,4) || !In(TowerWidth,9,14) || !In(TowerDepth,10,15)) return "高塔尺寸超出范围";
            if (!In(Steps,14,24) || !In(Radius,2.6f,4.5f) || !In(SpiralHeight,2.8f,4) || SpiralHeight/Steps > .28f) return "请调整旋梯尺寸，单级高度不能超过 0.28 米";
            if (!Series(Walls,8,.1f,4) || !In(Thickness,.1f,1) || !In(Pitch,1.35f,2.1f)) return "请检查墙体尺寸和间距";
            if (!Series(Doors,6,.5f,4) || !In(DoorWidth,1,2.35f) || !In(DoorDepth,.25f,5)) return "请检查门洞尺寸";
            if (!Series(Gaps,7,.25f,10) || !In(DeckWidth,1,2.2f) || !In(DeckHeight,.5f,2.5f)) return "请检查高台尺寸和间距";
            if (Targets?.Length != 9) return "射击场需要 9 个目标";
            for (int i = 0; i < 9; i++)
            {
                RangeTarget t = Targets[i];
                if (!In(t.Life,1,100000) || !In(t.Defense,0,100) || !In(t.Travel,0,7) || !In(t.Speed,0,10) ||
                    !In(t.Respawn,.1f,60) || !In(t.Distance,1.5f,17) || !In(Mathf.Abs(t.X)+t.Travel,0,7.6f))
                    return $"F{i+1:00} 属性或轨道越界";
                for (int j = 0; j < i; j++)
                    if (Mathf.Abs(t.Distance-Targets[j].Distance) < 1 && Mathf.Abs(t.X-Targets[j].X) < t.Travel+Targets[j].Travel+1.25f)
                        return $"F{i+1:00} 与 F{j+1:00} 轨道重叠";
            }
            return null;
        }
    }
}
