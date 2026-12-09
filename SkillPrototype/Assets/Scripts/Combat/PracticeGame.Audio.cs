using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private CombatAudio combatAudio;
        private float combatAudioClock;
        private bool playedBladeSound;
        internal CombatAudio Sound => combatAudio;

        private static bool IsHeavyImpact(int damage, Vector3 push) => damage >= 35 || push.sqrMagnitude > .49f;

        internal void PlayCombatAudio(CombatCue cue, Vector3 source)
        {
            if (combatAudio == null || IsPosePreview || fighter == null) return;
            Vector3 right = aimCamera != null ? aimCamera.transform.right : Vector3.right;
            combatAudio.Play(cue, source - fighter.position, right, combatAudioClock);
        }

        private void PlayBladePass()
        {
            float lead = ActiveMove == SwordMove.Thrust ? .055f : .065f;
            if (playedBladeSound || ActiveMove == SwordMove.Wave ||
                !Reached(Elapsed, Mathf.Max(0f, ActiveSettings.VisualContact - lead))) return;

            playedBladeSound = true;
            CombatCue cue = ActiveMove switch
            {
                SwordMove.Vertical => CombatCue.Vertical,
                SwordMove.Thrust => CombatCue.Thrust,
                _ => CombatCue.Horizontal
            };
            PlayCombatAudio(cue, fighter.position + fighter.forward * .65f);
        }

        private void PlayReloadFoley(GunKind gun, float before, float now)
        {
            bool pistol = gun == GunKind.Pistol;
            if (before < .20f && now >= .20f)
                PlayCombatAudio(pistol ? CombatCue.PistolRemove : CombatCue.MachineRemove, fighter.position);
            if (before < .77f && now >= .77f)
                PlayCombatAudio(pistol ? CombatCue.PistolSeat : CombatCue.MachineSeat, fighter.position);
            if (before < .93f && now >= .93f)
                PlayCombatAudio(pistol ? CombatCue.PistolReady : CombatCue.MachineReady, fighter.position);
        }
    }
}
