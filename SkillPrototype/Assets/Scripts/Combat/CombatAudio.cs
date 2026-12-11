using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum CombatCue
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
            public int Layer;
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

        public static int Variants(CombatCue cue) => BuiltInClips(cue).Length;

        public static AudioClip[] BuiltInClips(CombatCue cue) =>
            Clips.TryGetValue(cue.ToString(), out var clips) ? clips : Array.Empty<AudioClip>();

        public static float GainAt(float distance) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, 19f, distance));

        public void Play(CombatPresentation presentation, CombatCue cue, Vector3 offset, Vector3 cameraRight, float time)
        {
            ref CueHistory previous = ref history[(int)cue];
            previous.Requests++;
            bool repeated = previous.Played > 0;
            CombatAudioCue settings = presentation.AudioFor(cue);
            if (!settings.Enabled || repeated && time - previous.LastTime < settings.MinimumInterval)
                return;

            offset.y = 0f;
            float distance = offset.magnitude;
            SoundBus bus = presentation.Audio.Bus(settings.Group);
            float gain = settings.Gain * bus.Gain * presentation.Audio.Master * GainAt(distance);
            if (gain < .008f) return;

            double now = AudioSettings.dspTime;
            float pan = .62f * Mathf.Clamp(Vector3.Dot(offset, cameraRight) / (distance + 2.8f), -1f, 1f);
            bool played = PlayBank(settings.Variants(cue), 0, gain,
                repeated && settings.AvoidRepeat ? previous.LastIndex : -1, out int index);
            if (played) previous.LastIndex = index;
            for (int layer = 0; layer < settings.Layers.Length; layer++)
            {
                CombatSoundLayer entry = settings.Layers[layer];
                if (entry != null) played |= PlayBank(entry.Clips, layer + 1, gain * entry.Gain, -1, out _);
            }
            if (!played) return;
            previous.LastTime = time;
            previous.Played++;
            Rebalance(now);

            bool PlayBank(AudioClip[] clips, int layer, float level, int avoid, out int selected)
            {
                selected = -1;
                if (clips == null || clips.Length == 0 || level < .008f) return false;
                Voice voice = GetVoice(cue, layer, settings.Priority, settings.VoiceLimit, now);
                if (voice == null) return false;
                int start = avoid >= 0 && avoid < clips.Length && clips.Length > 1
                    ? (avoid + 1 + (int)(Next() * (clips.Length - 1))) % clips.Length
                    : (int)(Next() * clips.Length);
                selected = start;
                for (int i = 0; i < clips.Length && (clips[selected] == null || selected == avoid); i++)
                {
                    int next = (selected + 1) % clips.Length;
                    if (next == start) break;
                    selected = next;
                }
                if (clips[selected] == null && avoid >= 0 && avoid < clips.Length) selected = avoid;
                AudioClip clip = clips[selected];
                if (clip == null) return false;
                float pitch = Mathf.Clamp(settings.BasePitch + Mathf.Lerp(-settings.PitchVariation, settings.PitchVariation, Next()), .1f, 3f);
                voice.Source.Stop();
                voice.Source.clip = clip;
                voice.Source.pitch = pitch;
                voice.Source.priority = 180 - settings.Priority * 32;
                voice.Source.panStereo = pan;
                voice.Source.outputAudioMixerGroup = bus.Output;
                voice.Cue = cue;
                voice.Layer = layer;
                voice.Priority = settings.Priority;
                voice.Ends = now + clip.length / pitch;
                voice.Gain = level * Mathf.Lerp(.91f, 1f, Next());
                voice.Source.volume = voice.Gain;
                voice.Source.Play();
                return true;
            }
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

        private Voice GetVoice(CombatCue cue, int layer, int priority, int voiceLimit, double now)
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
                if (voice.Cue == cue && voice.Layer == layer)
                {
                    repeats++;
                    if (same == null || voice.Ends < same.Ends) same = voice;
                }
                if (quietest == null || voice.Priority < quietest.Priority ||
                    (voice.Priority == quietest.Priority && voice.Ends < quietest.Ends)) quietest = voice;
            }

            if (repeats >= voiceLimit) return same;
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
