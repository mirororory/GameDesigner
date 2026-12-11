using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class SwordWaveEffects
    {
        private struct Impact
        {
            public WaveArt Art;
            public Transform Anchor;
            public Vector3 Position, Forward;
            public float Age, Charge, Duration, Size;
        }

        private readonly Transform parent;
        internal Transform Root => parent;
        private readonly System.Func<CombatPresentation> presentation;
        public CombatEffectsSettings Settings => presentation().Effects;
        private readonly Stack<WaveArt> unused = new Stack<WaveArt>();
        private readonly List<Impact> impacts = new List<Impact>();
        private struct Tail
        {
            public WaveArt Art;
            public Vector3 Origin, Forward;
            public float Range, Speed, Charge, Age, Duration, Size;
        }
        private readonly List<Tail> tails = new List<Tail>();

        public SwordWaveEffects(Transform parent, System.Func<CombatPresentation> presentation)
        {
            this.parent = parent;
            this.presentation = presentation;
        }

        public WaveArt Rent()
        {
            if (unused.Count != 0)
            {
                WaveArt available = unused.Pop();
                available.gameObject.SetActive(true);
                return available;
            }
            var art = ArenaArtParts.Child(parent, "Sword energy").AddComponent<WaveArt>();
            art.Initialize();
            return art;
        }

        public void Release(WaveArt art)
        {
            if (art == null) return;
            art.gameObject.SetActive(false);
            unused.Push(art);
        }

        public void ImpactAt(Vector3 contact, Vector3 target, Transform body, Vector3 direction, float charge)
        {
            TimedEffect settings = Settings.WaveImpact;
            if (!settings.Enabled) return;
            WaveImpactAnchor anchor = Settings.WaveAnchor;
            Vector3 position = ImpactAnchor(anchor, contact, target);
            var impact = new Impact
            {
                Art = Rent(), Position = position, Forward = direction, Charge = charge,
                Duration = Mathf.Max(.02f, settings.Duration), Size = settings.Size,
                Anchor = anchor == WaveImpactAnchor.FollowTarget ? body : null
            };
            impact.Art.SampleImpact(position, direction, 0f, charge, impact.Duration, impact.Size);
            impacts.Add(impact);
        }

        public static Vector3 ImpactAnchor(WaveImpactAnchor anchor, Vector3 contact, Vector3 target) =>
            anchor == WaveImpactAnchor.ContactPoint ? contact : new Vector3(target.x,
                anchor == WaveImpactAnchor.FollowTarget ? target.y : 0f, target.z);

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
                if (tail.Age >= tail.Duration)
                {
                    Release(tail.Art);
                    tails.RemoveAt(i);
                }
                else
                {
                    tail.Art.SampleTail(tail.Origin, tail.Forward, tail.Range, tail.Speed, tail.Charge, tail.Age,
                        tail.Duration, tail.Size, Settings);
                    tails[i] = tail;
                }
            }
            for (int i = impacts.Count - 1; i >= 0; i--)
            {
                var impact = impacts[i];
                impact.Age += dt;
                if (impact.Age >= impact.Duration)
                {
                    Release(impact.Art);
                    impacts.RemoveAt(i);
                }
                else
                {
                    if (impact.Anchor != null) impact.Position = impact.Anchor.position;
                    impact.Art.SampleImpact(impact.Position, impact.Forward, impact.Age, impact.Charge,
                        impact.Duration, impact.Size);
                    impacts[i] = impact;
                }
            }
        }

        public void LeaveTail(WaveArt art, Vector3 origin, Vector3 forward, float range, float speed, float charge)
        {
            TimedEffect settings = Settings.WaveTail;
            if (!settings.Enabled)
            {
                Release(art);
                return;
            }
            float duration = Mathf.Max(.02f, settings.Duration);
            art.gameObject.SetActive(true);
            art.SampleTail(origin, forward, range, speed, charge, 0f, duration, settings.Size, Settings);
            tails.Add(new Tail { Art = art, Origin = origin, Forward = forward, Range = range, Speed = speed, Charge = charge,
                Duration = duration, Size = settings.Size });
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
