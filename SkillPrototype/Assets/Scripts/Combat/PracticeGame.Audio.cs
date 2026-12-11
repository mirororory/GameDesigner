using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private CombatAudio combatAudio;
        private float combatAudioClock;
        private bool playedBladeSound;
        internal CombatAudio Sound => combatAudio;

        private bool IsHeavyImpact(int damage, Vector3 push)
        {
            CombatFeedbackSettings feedback = Presentation.Feedback;
            return damage >= feedback.HeavyDamage || push.sqrMagnitude > feedback.HeavyPush * feedback.HeavyPush;
        }

        internal void PlayCombatAudio(CombatCue cue, Vector3 source)
        {
            if (combatAudio == null || IsPosePreview || fighter == null) return;
            Vector3 right = aimCamera != null ? aimCamera.transform.right : Vector3.right;
            combatAudio.Play(Presentation, cue, source - fighter.position, right, combatAudioClock);
        }

        private void PlayBladePass()
        {
            if (!ActionScore.Enabled(ActiveSettings.Score,5)) return;
            if (ActiveSettings.Score != null && ActiveMove != SwordMove.Spin && ActiveMove != SwordMove.Wave)
                return;
            if (playedBladeSound || ActiveMove == SwordMove.Wave ||
                !Reached(Elapsed, CombatAudioTimeline.BladePassTime(ActiveMove, ActiveSettings, Presentation))) return;

            playedBladeSound = true;
            PlayCombatAudio(CombatAudioTimeline.BladeCue(ActiveMove), fighter.position + fighter.forward * .65f);
        }

        private void PlayAuthoredSounds(float before, float after)
        {
            ActionScore score = ActiveSettings.Score;
            if (score == null || !score.RowEnabled(5) || ActiveMove == SwordMove.Spin || ActiveMove == SwordMove.Wave) return;
            foreach (var sound in score.Sounds)
            {
                float time = sound.At(ActiveSettings);
                if (sound.Enabled && ((time > before && Reached(after,time)) || (before == 0f && time == 0f)))
                    PlayCombatAudio(sound.Cue,fighter.position);
            }
        }

        private void PlayReloadFoley(GunKind gun, float before, float now)
        {
            for (int stage = 0; stage < 3; stage++)
            {
                float marker = Presentation.Audio.ReloadPhase(stage);
                if (before < marker && now >= marker)
                    PlayCombatAudio(CombatAudioTimeline.ReloadCue(gun, stage), fighter.position);
            }
        }
    }

    public static class CombatAudioTimeline
    {
        public static float BladePassTime(SwordMove move, SlashSettings settings, CombatPresentation presentation) =>
            Mathf.Clamp(settings.VisualContact + (settings.CustomSoundTime ? settings.SoundOffset : -(move == SwordMove.Thrust
                ? presentation.Audio.ThrustLead : presentation.Audio.BladeLead)), 0f, settings.Duration);

        public static CombatCue BladeCue(SwordMove move) => move switch
        {
            SwordMove.Vertical => CombatCue.Vertical,
            SwordMove.Thrust => CombatCue.Thrust,
            SwordMove.Spin => CombatCue.SpinTurn,
            SwordMove.Wave => CombatCue.Wave,
            _ => CombatCue.Horizontal
        };

        public static CombatCue ShotCue(GunKind gun) =>
            gun == GunKind.Pistol ? CombatCue.PistolShot : CombatCue.MachineShot;

        public static CombatCue ReloadCue(GunKind gun, int stage) =>
            (CombatCue)((int)(gun == GunKind.Pistol ? CombatCue.PistolRemove : CombatCue.MachineRemove) + Mathf.Clamp(stage, 0, 2));
    }
}
