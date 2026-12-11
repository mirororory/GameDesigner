using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum SkillRecipientKind { None, Caster, Dummy, Slime }

    public readonly struct SkillAtomContext
    {
        public readonly string SkillId, Key;
        public readonly SkillTrigger Trigger;
        public readonly SkillRecipientKind Recipient;
        public readonly SwordMove Move, SelectedAction;
        public readonly int CastId, SlimeIndex;
        public readonly int RecipientHealth;
        public readonly SkillDamageReceipt? CauseReceipt;
        public readonly float Time, ActionTime, Stamina, Value, Duration, Radius;
        public readonly bool HitConfirmed, InputConfirmed;
        public readonly Vector3 CasterPosition, RecipientPosition;

        internal SkillAtomContext(string skillId, string key, SkillTrigger trigger, SkillRecipientKind recipient,
            SwordMove move, SwordMove selectedAction, int castId, int slimeIndex, float time, float actionTime,
            float stamina, float value, float duration, float radius, bool hitConfirmed, bool inputConfirmed,
            Vector3 casterPosition, Vector3 recipientPosition, int recipientHealth, SkillDamageReceipt? causeReceipt)
        {
            SkillId = skillId;
            Key = key;
            Trigger = trigger;
            Recipient = recipient;
            Move = move;
            SelectedAction = selectedAction;
            CastId = castId;
            SlimeIndex = slimeIndex;
            Time = time;
            ActionTime = actionTime;
            Stamina = stamina;
            Value = value;
            Duration = duration;
            Radius = radius;
            HitConfirmed = hitConfirmed;
            InputConfirmed = inputConfirmed;
            CasterPosition = casterPosition;
            RecipientPosition = recipientPosition;
            RecipientHealth = recipientHealth;
            CauseReceipt = causeReceipt;
        }
    }

    public readonly struct SkillAtomIntent
    {
        public readonly SkillAtomKind Kind;
        public readonly SkillAtomTarget Target;
        public readonly string Key;
        public readonly float Value, Duration, Radius;
        public readonly SwordMove Move;

        public SkillAtomIntent(SkillAtomKind kind, SkillAtomTarget target = SkillAtomTarget.HitTarget, string key = null,
            float value = 0f, float duration = 0f, float radius = 0f, SwordMove move = SwordMove.Horizontal)
        {
            Kind = kind;
            Target = target;
            Key = key;
            Value = value;
            Duration = duration;
            Radius = radius;
            Move = move;
        }
    }

    public delegate IReadOnlyList<SkillAtomIntent> SkillAtomResolver(in SkillAtomContext context);

    public static class SkillAtomRegistry
    {
        public const int MaxIntents = 8;
        private static readonly Dictionary<string, SkillAtomResolver> resolvers = new Dictionary<string, SkillAtomResolver>(StringComparer.Ordinal);

        public static bool Register(string id, SkillAtomResolver resolver)
        {
            if (string.IsNullOrWhiteSpace(id) || resolver == null || resolvers.ContainsKey(id)) return false;
            resolvers.Add(id, resolver);
            return true;
        }

        public static bool Unregister(string id, SkillAtomResolver resolver)
        {
            return id != null && resolver != null && resolvers.TryGetValue(id, out var registered) &&
                registered == resolver && resolvers.Remove(id);
        }

        public static bool Contains(string id) => id != null && resolvers.ContainsKey(id);

        internal static bool TryFind(string id, out SkillAtomResolver resolver)
        {
            resolver = null;
            return id != null && resolvers.TryGetValue(id, out resolver);
        }
    }
}
