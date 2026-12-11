using UnityEngine;

namespace BladeLab
{
    internal sealed class LevelSoundscape
    {
        internal const float DefaultMusicVolume = .36f;
        private const float FadeSeconds = 1.65f;
        private readonly AudioSource music, ambient;
        private readonly float musicVolume, ambientVolume;
        private float fade;

        internal LevelSoundscape(GameObject owner, PracticeLevel level)
        {
            AudioClip musicClip = level ? level.MusicClip : null;
            AudioClip ambientClip = level ? level.AmbientClip : null;
            musicVolume = Mathf.Clamp01(level ? level.MusicVolume : DefaultMusicVolume);
            ambientVolume = Mathf.Clamp01(level ? level.AmbientVolume : LevelAtmosphere.Default.AmbientVolume);

            // A generated scene can already have an authored ambience source. Reuse that voice.
            AudioSource bakedAmbient = owner.GetComponent<AudioSource>();
            if (!ambientClip && bakedAmbient && bakedAmbient.clip) ambientClip = bakedAmbient.clip;
            ambient = Start(owner, bakedAmbient, ambientClip, "CourtyardAir", ambientVolume);
            music = Start(owner, null, musicClip, "HillsAtDawn", musicVolume);
        }

        internal void Advance(float seconds)
        {
            if (fade >= 1f) return;
            fade = Mathf.Min(1f, fade + seconds / FadeSeconds);
            float gain = Mathf.SmoothStep(0f, 1f, fade);
            if (music) music.volume = musicVolume * gain;
            if (ambient) ambient.volume = ambientVolume * gain;
        }

        private static AudioSource Start(GameObject owner, AudioSource voice, AudioClip clip,
            string fallback, float volume)
        {
            if (voice)
            {
                voice.playOnAwake = false;
                voice.Stop();
            }
            if (volume <= 0f) return null;
            if (!clip) clip = Resources.Load<AudioClip>("LevelAudio/" + fallback);
            if (!clip) return null;
            if (!voice) voice = owner.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = clip;
            voice.loop = true;
            voice.spatialBlend = 0f;
            voice.dopplerLevel = 0f;
            voice.priority = 55;
            voice.volume = 0f;
            voice.Play();
            return voice;
        }
    }
}
