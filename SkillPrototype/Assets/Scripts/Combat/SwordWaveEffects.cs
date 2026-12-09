using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class SwordWaveEffects
    {
        private struct Impact
        {
            public WaveArt Art;
            public Vector3 Position, Forward;
            public float Age, Charge;
        }

        private readonly Transform parent;
        private readonly Stack<WaveArt> unused = new Stack<WaveArt>();
        private readonly List<Impact> impacts = new List<Impact>();
        private struct Tail
        {
            public WaveArt Art;
            public Vector3 Origin, Forward;
            public float Range, Speed, Charge, Age;
        }
        private readonly List<Tail> tails = new List<Tail>();

        public SwordWaveEffects(Transform parent) { this.parent = parent; }

        public WaveArt Rent()
        {
            if (unused.Count != 0)
            {
                WaveArt available = unused.Pop();
                available.gameObject.SetActive(true);
                return available;
            }
            var art = new GameObject("Sword energy").AddComponent<WaveArt>();
            art.transform.SetParent(parent, false);
            art.Initialize();
            return art;
        }

        public void Release(WaveArt art)
        {
            if (art == null) return;
            art.gameObject.SetActive(false);
            unused.Push(art);
        }

        public void ImpactAt(Vector3 position, Vector3 direction, float charge)
        {
            var impact = new Impact { Art = Rent(), Position = position, Forward = direction, Charge = charge };
            impact.Art.SampleImpact(position, direction, 0f, charge);
            impacts.Add(impact);
        }

        public void SetResidueVisible(bool visible)
        {
            foreach (var tail in tails) tail.Art.gameObject.SetActive(visible);
            foreach (var hit in impacts) hit.Art.gameObject.SetActive(visible);
        }

        public void Tick(float dt)
        {
            for (int i = tails.Count - 1; i >= 0; i--)
            {
                var tail = tails[i];
                tail.Age += dt;
                if (tail.Age >= WaveArt.TailDuration)
                {
                    Release(tail.Art);
                    tails.RemoveAt(i);
                }
                else
                {
                    tail.Art.SampleTail(tail.Origin, tail.Forward, tail.Range, tail.Speed, tail.Charge, tail.Age);
                    tails[i] = tail;
                }
            }
            for (int i = impacts.Count - 1; i >= 0; i--)
            {
                var impact = impacts[i];
                impact.Age += dt;
                if (impact.Age >= WaveArt.ImpactDuration)
                {
                    Release(impact.Art);
                    impacts.RemoveAt(i);
                }
                else
                {
                    impact.Art.SampleImpact(impact.Position, impact.Forward, impact.Age, impact.Charge);
                    impacts[i] = impact;
                }
            }
        }

        public void LeaveTail(WaveArt art, Vector3 origin, Vector3 forward, float range, float speed, float charge)
        {
            art.SampleTail(origin, forward, range, speed, charge, 0f);
            tails.Add(new Tail { Art = art, Origin = origin, Forward = forward, Range = range, Speed = speed, Charge = charge });
        }

        public void Clear()
        {
            foreach (var hit in impacts) Release(hit.Art);
            impacts.Clear();
            foreach (var tail in tails) Release(tail.Art);
            tails.Clear();
        }
    }
}
