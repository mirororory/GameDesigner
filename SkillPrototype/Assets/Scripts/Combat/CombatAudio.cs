using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal enum CombatCue
    {
        Horizontal, Vertical, Thrust, Wave, SpinTurn, SpinSlam,
        WoodLight, WoodHeavy, GelLight, GelHeavy, BodyLight, BodyHeavy, BulletWood,
        PistolShot, MachineShot, PistolRemove, PistolSeat, PistolReady,
        MachineRemove, MachineSeat, MachineReady,
        SlimeHop, SlimeLand, SlimeWarn, SlimeRush, SlimeSpit, GooImpact, SlimeDefeat
    }

    internal sealed class CombatAudio
    {
        private const int VoiceCount = 12;
        private const float MixBudget = 1.08f;
        private static readonly Dictionary<string, AudioClip[]> Clips = LoadClips();
        private readonly Voice[] voices = new Voice[VoiceCount];
        private readonly CueHistory[] history = new CueHistory[Enum.GetValues(typeof(CombatCue)).Length];
        private uint sequence = 172951u;

        private sealed class Voice
        {
            public AudioSource Source;
            public CombatCue Cue;
            public int Priority;
            public double Ends;
            public float Gain;
        }

        private struct CueHistory
        {
            public float LastTime;
            public int Requests, Played, LastIndex;
        }

        public CombatAudio(Transform parent)
        {
            var output = new GameObject("Combat audio").transform;
            output.SetParent(parent, false);
            for (int i = 0; i < voices.Length; i++)
            {
                var source = output.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.dopplerLevel = 0f;
                voices[i] = new Voice { Source = source };
            }
        }

        public int Requests(CombatCue cue) => history[(int)cue].Requests;
        public int Played(CombatCue cue) => history[(int)cue].Played;
        public int LastVariant(CombatCue cue) => history[(int)cue].LastIndex;

        public static int Variants(CombatCue cue) => Clips.TryGetValue(cue.ToString(), out var clips) ? clips.Length : 0;

        public static float GainAt(float distance) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, 19f, distance));

        public void Play(CombatCue cue, Vector3 offset, Vector3 cameraRight, float time)
        {
            ref CueHistory previous = ref history[(int)cue];
            previous.Requests++;
            bool repeated = previous.Played > 0;
            float silence = cue == CombatCue.MachineShot ? .034f : cue == CombatCue.SlimeHop ? .1f : .047f;
            if ((repeated && time - previous.LastTime < silence) || !Clips.TryGetValue(cue.ToString(), out var clips))
                return;

            offset.y = 0f;
            float distance = offset.magnitude;
            var (priority, level) = Mix(cue);
            float gain = level * GainAt(distance);
            if (gain < .008f) return;

            double now = AudioSettings.dspTime;
            Voice voice = GetVoice(cue, priority, now);
            if (voice == null) return;
            int index = repeated && clips.Length > 1
                ? (previous.LastIndex + 1 + (int)(Next() * (clips.Length - 1))) % clips.Length : (int)(Next() * clips.Length);
            previous.LastTime = time;
            previous.LastIndex = index;
            previous.Played++;
            AudioClip clip = clips[index];
            float pitch = Mathf.Lerp(.958f, 1.042f, Next());
            voice.Source.Stop();
            voice.Source.clip = clip;
            voice.Source.pitch = pitch;
            voice.Source.priority = 180 - priority * 32;
            voice.Source.panStereo = .62f * Mathf.Clamp(Vector3.Dot(offset, cameraRight) / (distance + 2.8f), -1f, 1f);
            voice.Cue = cue;
            voice.Priority = priority;
            voice.Ends = now + clip.length / pitch;
            voice.Gain = gain * Mathf.Lerp(.91f, 1f, Next());
            Rebalance(now);
            voice.Source.Play();
        }

        public void Stop()
        {
            for (int i = 0; i < history.Length; i++) history[i].LastTime = float.NegativeInfinity;
            foreach (Voice voice in voices)
            {
                if (voice.Ends <= 0d) continue;
                voice.Source.Stop();
                voice.Ends = 0d;
            }
        }

        private Voice GetVoice(CombatCue cue, int priority, double now)
        {
            Voice free = null, same = null, quietest = null;
            int repeats = 0;
            foreach (Voice voice in voices)
            {
                if (voice.Ends <= now)
                {
                    free ??= voice;
                    continue;
                }
                if (voice.Cue == cue)
                {
                    repeats++;
                    if (same == null || voice.Ends < same.Ends) same = voice;
                }
                if (quietest == null || voice.Priority < quietest.Priority ||
                    (voice.Priority == quietest.Priority && voice.Ends < quietest.Ends)) quietest = voice;
            }

            if (repeats >= (cue == CombatCue.MachineShot ? 4 : 2)) return same;
            return free ?? (quietest != null && priority >= quietest.Priority ? quietest : null);
        }

        private void Rebalance(double now)
        {
            float total = 0f;
            foreach (Voice voice in voices)
                if (voice.Ends > now) total += voice.Gain;
            float scale = Mathf.Min(1f, MixBudget / total);
            foreach (Voice voice in voices)
                if (voice.Ends > now) voice.Source.volume = voice.Gain * scale;
        }

        private float Next()
        {
            sequence = unchecked(sequence * 1664525u + 1013904223u);
            return (sequence >> 8) * (1f / 16777216f);
        }

        private static (int priority, float level) Mix(CombatCue cue) => cue switch
        {
            CombatCue.PistolShot => (4, .82f),
            CombatCue.MachineShot => (4, .61f),
            CombatCue.WoodHeavy or CombatCue.GelHeavy or CombatCue.BodyHeavy or CombatCue.SpinSlam => (4, .72f),
            CombatCue.WoodLight or CombatCue.GelLight or CombatCue.BodyLight or CombatCue.BulletWood => (3, .58f),
            CombatCue.Horizontal or CombatCue.Vertical or CombatCue.Thrust or CombatCue.SpinTurn => (3, .54f),
            CombatCue.Wave or CombatCue.SlimeRush or CombatCue.SlimeDefeat => (3, .65f),
            CombatCue.SlimeHop or CombatCue.SlimeLand => (1, .34f),
            CombatCue.SlimeWarn or CombatCue.SlimeSpit or CombatCue.GooImpact => (2, .53f),
            _ => (2, .52f)
        };

        private static Dictionary<string, AudioClip[]> LoadClips()
        {
            var groups = new Dictionary<string, List<AudioClip>>(StringComparer.Ordinal);
            AudioClip[] files = Resources.LoadAll<AudioClip>("CombatAudio");
            Array.Sort(files, (left, right) => string.CompareOrdinal(left.name, right.name));
            foreach (AudioClip clip in files)
            {
                int extension = clip.name.LastIndexOf('-');
                if (extension <= 0) continue;
                string cue = clip.name.Substring(0, extension);
                if (!groups.TryGetValue(cue, out var bank)) groups.Add(cue, bank = new List<AudioClip>());
                bank.Add(clip);
            }
            var loaded = new Dictionary<string, AudioClip[]>(StringComparer.Ordinal);
            foreach (var entry in groups) loaded.Add(entry.Key, entry.Value.ToArray());
            return loaded;
        }
    }
}
