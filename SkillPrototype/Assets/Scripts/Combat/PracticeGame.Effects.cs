using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private static readonly TimedEffect DisabledChipEffect = new TimedEffect(.42f) { Enabled = false };
        private WorkbenchEffectContact sampledEffectContact;
        private struct RecordedEffectContact
        {
            internal string Key;
            internal int Owner;
            internal float Clock;
            internal WorkbenchEffectContact Contact;
        }
        private readonly List<RecordedEffectContact> recordedEffectContacts = new List<RecordedEffectContact>();
        private int effectContactIdentity;
        private float effectTakeStart;
        internal WorkbenchEffectContact SampledEffectContact => sampledEffectContact;

        private string EffectActionKey(SwordMove move) =>
            IsCasting && ActiveMove == move && !string.IsNullOrEmpty(ActiveSettings.VisualKey) ? ActiveSettings.VisualKey :
            !string.IsNullOrEmpty(SettingsFor(move).VisualKey) ? SettingsFor(move).VisualKey : move.ToString();

        private void RecordEffectContact(int owner, bool gun, string action, float actionTime, Vector3 position, Vector3 forward)
        {
            string key = gun ? action ?? SelectedGun.ToString() : EffectActionKey(action == "Wave" ? SwordMove.Wave : ActiveMove);
            bool simulated = fighterArt.ExternalVisualClock;
            float time = actionTime >= 0f ? actionTime : Elapsed;
            foreach (var previous in recordedEffectContacts)
                if (previous.Owner == owner && previous.Key == key && Mathf.Abs(previous.Contact.Time - time) < .00001f
                    && Vector3.SqrMagnitude(previous.Contact.Position - position) < .0001f) return;
            sampledEffectContact = new WorkbenchEffectContact(time, position, forward.normalized, simulated, ++effectContactIdentity);
            if (recordedEffectContacts.Count == 64) recordedEffectContacts.RemoveAt(0);
            recordedEffectContacts.Add(new RecordedEffectContact
            {
                Key = key, Owner = owner, Clock = combatAudioClock, Contact = sampledEffectContact
            });
        }

        internal void CopyPreviewEffectContacts(FighterArt art)
        {
            art.EffectContacts.Clear();
            foreach (var entry in recordedEffectContacts) art.EffectContacts.Add(entry.Contact);
        }

        private void CopyLiveEffectContacts(string key, float time, int owner)
        {
            fighterArt.EffectContacts.Clear();
            fighterArt.VisualContact = default;
            foreach (var entry in recordedEffectContacts)
            {
                if (entry.Key != key) continue;
                var contact = entry.Contact;
                float sampleTime = entry.Owner == owner && time >= contact.Time
                    ? time : contact.Time + Mathf.Max(0, combatAudioClock - entry.Clock);
                var sample = new WorkbenchEffectContact(contact.Time, contact.Position, contact.Forward,
                    false, contact.Identity, sampleTime);
                fighterArt.EffectContacts.Add(sample);
                fighterArt.VisualContact = sample;
            }
        }

        private void ResetEffectContact()
        {
            sampledEffectContact = default;
            recordedEffectContacts.Clear();
            effectContactIdentity = 0;
            effectTakeStart = combatAudioClock;
            visualCastAction = null;
        }

        internal TimedEffect DummyChipEffect(bool gun, string action = null)
        {
            string key = gun ? action ?? SelectedGun.ToString() : EffectActionKey(action == "Wave" ? SwordMove.Wave : ActiveMove);
            bool authored = fighterArt.ExternalVisualClock ? fighterArt.ReplacesEffect(BuiltinWorkbenchEffect.WoodChips) :
                Presentation.FindVisuals(key)?.ReplacesEffect(BuiltinWorkbenchEffect.WoodChips) == true;
            return authored ? DisabledChipEffect : Presentation.Effects.WoodChips;
        }
    }
}
