using UnityEngine;

namespace BladeLab
{
    public enum BuiltinWorkbenchEffect
    {
        None, BladeTrail, WaveFlight, WaveTail, WaveImpact, SlamRing, Muzzle, Tracer, GunImpact,
        WoodChips, GooSplash, EnemyWarning
    }

    public enum WorkbenchEffectTrigger { Timeline, Contact }
    public enum WorkbenchEffectPlayback { Stretch, Once, Loop, Hold }

    public readonly struct WorkbenchEffectSample
    {
        public readonly float Time, Duration, ActionTime;
        public readonly uint Seed;
        public readonly bool Contact, Simulated;
        internal readonly float HistoryStart, HistoryEnd;
        public float Progress => Mathf.Clamp01(Time / Duration);

        internal WorkbenchEffectSample(float time, float duration, float actionTime, uint seed, bool contact, bool simulated,
            float historyStart = 0f, float historyEnd = 0f)
        {
            Time = time;
            Duration = duration;
            ActionTime = actionTime;
            Seed = seed;
            Contact = contact;
            Simulated = simulated;
            HistoryStart = historyStart;
            HistoryEnd = historyEnd;
        }

        internal WorkbenchEffectSample HistorySample(float progress) => new WorkbenchEffectSample(Time * progress, Duration,
            Mathf.Lerp(HistoryStart, HistoryEnd, progress), Seed, Contact, Simulated);
    }

    /// <summary>Sample absolute time. Implementations must reproduce the same visual state after a seek.</summary>
    public interface IWorkbenchEffectSampler
    {
        void SampleEffect(WorkbenchEffectSample sample);
    }

    internal readonly struct WorkbenchEffectContact
    {
        internal readonly float Time;
        internal readonly Vector3 Position, Forward;
        internal readonly bool Valid, Simulated;
        internal readonly int Identity;
        internal readonly float ActionTime;

        internal WorkbenchEffectContact(float time, Vector3 position, Vector3 forward, bool simulated = false,
            int identity = 0, float actionTime = -1f)
        {
            Time = time;
            Position = position;
            Forward = forward;
            Valid = true;
            Simulated = simulated;
            Identity = identity;
            ActionTime = actionTime;
        }
    }

    internal static class WorkbenchEffectTiming
    {
        internal static bool Sample(VisualAttachment item, float time, WorkbenchEffectContact contact, out WorkbenchEffectSample sample)
        {
            sample = default;
            bool usesContact = item.EffectTrigger == WorkbenchEffectTrigger.Contact;
            if (!item.EffectEnabled || usesContact && (!contact.Valid || contact.Time > time)) return false;
            int frame = ActionVisuals.Frame(time);
            FrameSpan active = null;
            foreach (var span in item.Windows)
                if (span.Contains(frame) && (active == null || span.First >= active.First)) active = span;
            if (active == null) return false;
            float start = active.First / 60f;
            if (usesContact)
            {
                if (!active.Contains(ActionVisuals.Frame(contact.Time))) return false;
                start = contact.Time;
            }
            float duration = Mathf.Max(1f / 60f, item.EffectDuration);
            float age = Mathf.Max(0f, time - start);
            float historyEnd = time;
            switch (item.EffectPlayback)
            {
                case WorkbenchEffectPlayback.Stretch:
                    age *= duration / Mathf.Max(1f / 60f, active.End / 60f - start);
                    break;
                case WorkbenchEffectPlayback.Once:
                    if (age >= duration) return false;
                    break;
                case WorkbenchEffectPlayback.Loop:
                    age = Mathf.Repeat(age, duration);
                    start = time - age;
                    break;
                case WorkbenchEffectPlayback.Hold:
                    age = Mathf.Min(age, duration - .00001f);
                    historyEnd = start + age;
                    break;
            }
            uint seed = 2166136261u;
            foreach (char character in item.Id) seed = unchecked((seed ^ character) * 16777619u);
            if (usesContact) seed ^= unchecked((uint)contact.Identity * 2654435761u);
            sample = new WorkbenchEffectSample(age, duration, time, seed == 0 ? 1u : seed, usesContact,
                usesContact && contact.Simulated, start, historyEnd);
            return true;
        }
    }
}
