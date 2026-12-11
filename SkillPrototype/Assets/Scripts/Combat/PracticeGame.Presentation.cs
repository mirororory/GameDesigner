using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private CombatPresentation presentationOverride;
        private float hitStopRemaining;
        private float shakeRemaining, shakeDuration, shakeAmount;
        private float playerFlash = 1f;

        public CombatPresentation Presentation => presentationOverride != null
            ? presentationOverride : CombatPresentation.Current;

        public void SetPresentationOverride(CombatPresentation draft)
        {
            presentationOverride = draft;
            if (fighterArt != null) fighterArt.CombatEffects = draft != null ? draft.Effects : null;
            if (fighterArt != null) fighterArt.SetEquipment(Presentation.SwordEquipment);
            if (gunPreviewShadow != null) gunPreviewShadow.SetPresentationOverride(draft);
        }

        private float StunSeconds => Mathf.Max(0f, Presentation.Feedback.InterruptStun);
        private float ContactFlashSeconds => Mathf.Max(.01f, Presentation.Feedback.ContactFlash);
        private float HurtDuration => Mathf.Max(.01f, Presentation.Feedback.PlayerReaction);
        private float RespawnDelay => Mathf.Max(.05f, Presentation.Feedback.PlayerRespawn);

        public Vector3 CameraShake
        {
            get
            {
                if (shakeRemaining <= 0f || aimCamera == null || IsPosePreview) return Vector3.zero;
                float age = shakeDuration - shakeRemaining;
                float strength = shakeAmount * shakeRemaining / shakeDuration;
                return (aimCamera.transform.right * Mathf.Sin(age * 137f + .7f)
                    + aimCamera.transform.up * Mathf.Cos(age * 173f)) * strength;
            }
        }

        private void BeginImpactFeedback(HitFeedback feedback)
        {
            if (feedback.HitStop)
                hitStopRemaining = Mathf.Max(hitStopRemaining, feedback.HitStopSeconds);
            if (feedback.Shake && feedback.ShakeSeconds > 0f && feedback.ShakeSize > 0f)
            {
                shakeRemaining = shakeDuration = feedback.ShakeSeconds;
                shakeAmount = feedback.ShakeSize;
            }
        }

        private HitFeedback FeedbackFor(bool heavy) => heavy ? Presentation.Feedback.Heavy : Presentation.Feedback.Light;

        private float ConsumeHitStop(float dt)
        {
            float frozen = Mathf.Min(dt, hitStopRemaining);
            hitStopRemaining -= frozen;
            combatAudioClock += frozen;
            shakeRemaining = Mathf.Max(0f, shakeRemaining - frozen);
            return frozen;
        }
    }
}
