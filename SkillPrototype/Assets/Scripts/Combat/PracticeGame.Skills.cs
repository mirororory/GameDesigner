using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const int NoSkillTarget = -2;
        private const int DummySkillTarget = -1;
        private const int CasterSkillTarget = -3;
        private const int SkillHistoryLimit = 192;
        public const string SkillImmunityTag = "damage-immunity";
        public const string SkillArmorTag = "super-armor";
        private readonly SkillDefinition[] equippedSkills = new SkillDefinition[(int)SwordMove.Spin + 1];
        private readonly List<SkillDefinition> passiveSkills = new List<SkillDefinition>();
        private readonly Dictionary<int, SkillCast> waveSkills = new Dictionary<int, SkillCast>();
        private readonly Dictionary<(int, string, string, int), SkillBuff> skillBuffs = new Dictionary<(int, string, string, int), SkillBuff>();
        private readonly Dictionary<(int, string), float> skillAttributes = new Dictionary<(int, string), float>();
        private readonly Dictionary<SkillDefinition, float> skillCooldowns = new Dictionary<SkillDefinition, float>();
        private readonly List<SkillRun> pendingSkillCosts = new List<SkillRun>();
        private readonly HashSet<(SkillDefinition, SkillTrigger)> dispatchingSkillEvents = new HashSet<(SkillDefinition, SkillTrigger)>();
        private readonly List<SkillDamageReceipt> skillReceipts = new List<SkillDamageReceipt>();
        private readonly List<SkillEventRecord> skillEvents = new List<SkillEventRecord>();
        private readonly List<SkillRun> skillFlows = new List<SkillRun>();
        private readonly Queue<SkillActionRequest> skillActions = new Queue<SkillActionRequest>();
        private SkillCast activeSkillCast;
        private SkillRun chargingSkill;
        private float skillClock;

        public IReadOnlyList<SkillDamageReceipt> SkillReceipts => skillReceipts;
        public IReadOnlyList<SkillEventRecord> SkillEvents => skillEvents;

        private sealed class SkillBuff
        {
            internal int Stacks;
            internal float Expires, NextPulse;
            internal SkillStatusDefinition Status;
            internal SkillDefinition Source;
            internal SkillCast Cast;
            internal int Caster;
        }

        private sealed class SkillRun
        {
            internal readonly Dictionary<string, SkillDataValue> Data = new Dictionary<string, SkillDataValue>();
            internal SkillDefinition Definition;
            internal SpellStats SpellSnapshot;
            internal SpellActor MagicOwner;
            internal Vector3 Aim;
            internal string Node, WaitSignal;
            internal float ReadyAt;
            internal bool Waiting, Cancelled;
            internal SkillTrigger LastTrigger;
            internal int LastTarget = NoSkillTarget;
            internal bool SkipChargedEntry;
            internal SkillCast Cast;
            internal float ReservedStamina;
            internal bool CostCommitted;
            internal int DispatchDepth;
            internal int Caster = CasterSkillTarget;
            internal string ActiveRuleId;
            internal Dictionary<(MagicRule,int), (int count,float ready)> MagicUses;
            internal SkillDamageReceipt? CauseReceipt;
        }

        private sealed class SkillCast
        {
            internal SkillRun Run;
            internal int Id;
            internal SwordMove Move;
            internal SlashSettings Settings;
            internal bool Hit;
            internal bool InputAccepted;
            internal int LastTarget = NoSkillTarget;
            internal float Time;
        }

        private readonly struct SkillActionRequest
        {
            internal readonly SkillRun Run;
            internal readonly SwordMove Move;
            internal readonly int Target;

            internal SkillActionRequest(SkillRun run, SwordMove move, int target)
            {
                Run = run;
                Move = move;
                Target = target;
            }
        }

        public void SetSkill(SkillDefinition skill)
        {
            if (!skill) return;
            if (skill.Passive)
            {
                int existing = passiveSkills.FindIndex(item => item == skill || item.Id == skill.Id);
                if (existing < 0) passiveSkills.Add(skill);
                else passiveSkills[existing] = skill;
                return;
            }
            if (!ValidSkillMove(skill.EntryMove)) return;
            for (int i = 0; i < equippedSkills.Length; i++)
                if (equippedSkills[i] == skill) equippedSkills[i] = null;
            equippedSkills[(int)skill.EntryMove] = skill;
            if(fighterArt && skill.EntryMove==SelectedMove && (skill.Spell || SpellCast!=null))RefreshSpell();
        }

        public void ClearSkills()
        {
            ClearMagic();
            Array.Clear(equippedSkills, 0, equippedSkills.Length);
            passiveSkills.Clear();
            ResetSkillState();
        }

        public bool StartSkill(SkillDefinition skill, Vector3 direction)
            => skill && skill.Spell ? skill==spellSkill && BeginSpell(fighter.position+direction) : StartSkillCore(skill, direction);

        private SkillDefinition EquippedSkill(SwordMove move) => ValidSkillMove(move) ? equippedSkills[(int)move] : null;
        private static bool ValidSkillMove(SwordMove move) => move >= SwordMove.Horizontal && move <= SwordMove.Spin;

        private bool CanPaySkill(SkillDefinition skill)
        {
            return !skill.Passive && float.IsFinite(skill.StaminaCost) && skill.StaminaCost <= Stamina &&
                (string.IsNullOrEmpty(skill.RequiredTag) || ReadSkillTag(CasterSkillTarget, skill.RequiredTag)) &&
                (string.IsNullOrEmpty(skill.BlockedTag) || !ReadSkillTag(CasterSkillTarget, skill.BlockedTag)) &&
                !pendingSkillCosts.Exists(run => run.Definition == skill) &&
                (!skillCooldowns.TryGetValue(skill, out float ready) || skillClock >= ready);
        }

        private bool StartSkillCore(SkillDefinition skill, Vector3 direction, SlashSettings? chargedSettings = null, float charge = 0f)
        {
            if (!skill || !ValidSkillMove(skill.EntryMove) || !CanStartAttack() ||
                ((skill.EntryMove == SwordMove.Spin || chargedSettings.HasValue && skill.EntryMove == SwordMove.Wave) && IsAirborne) ||
                (skill.EntryMove == SwordMove.Spin && Stamina - Mathf.Max(0f, skill.StaminaCost) <= .01f) ||
                !CanPaySkill(skill))
                return false;

            if (!skill.Validate(out string error))
            {
                AddEvent(error);
                return false;
            }

            EndPreviousActionForChain();
            var run = new SkillRun { Definition = skill, Aim = direction, ReservedStamina = Mathf.Max(0f, skill.StaminaCost) };
            Stamina -= run.ReservedStamina;
            pendingSkillCosts.Add(run);
            DispatchSkill(run, null, SkillTrigger.Input, skill.EntryMove.ToString(), NoSkillTarget, 0f);
            if (chargedSettings.HasValue)
            {
                StartSkillAction(run, skill.EntryMove, NoSkillTarget, chargedSettings, charge);
                if (skill.Flow && skill.FlowTrigger == SkillTrigger.Input)
                {
                    run.SkipChargedEntry = true;
                    StartSkillFlow(run);
                }
            }
            else if (skill.Flow && skill.FlowTrigger == SkillTrigger.Input)
            {
                StartSkillFlow(run);
            }
            else
            {
                StartSkillAction(run, skill.EntryMove, NoSkillTarget);
            }
            FlushSkillActions();
            RefundAbandonedSkillCosts();
            return run.CostCommitted || pendingSkillCosts.Contains(run);
        }

        private void RefundAbandonedSkillCosts()
        {
            for (int i = pendingSkillCosts.Count - 1; i >= 0; i--)
            {
                var run = pendingSkillCosts[i];
                if (!run.Cancelled && (run.Node != null || chargingSkill == run || HasQueuedSkillAction(run))) continue;
                RefundSkillCost(run);
            }
        }

        private bool HasQueuedSkillAction(SkillRun run)
        {
            foreach (var request in skillActions)
                if (request.Run == run) return true;
            return false;
        }

        private void RefundSkillCost(SkillRun run)
        {
            pendingSkillCosts.Remove(run);
            if (run.ReservedStamina <= 0f) return;
            Stamina = Mathf.Min(MaxStamina, Stamina + run.ReservedStamina);
            RecordWorkbenchSettlement(SkillTargetLabel(run.Caster), $"{run.Definition.Id} · 返还耐力 {run.ReservedStamina:0.##}",
                run.Cast?.Time ?? 0f, run.Cast?.Id ?? 0);
            run.ReservedStamina = 0f;
        }

        private void CommitSkillCost(SkillRun run, SkillCast cast)
        {
            if (!pendingSkillCosts.Remove(run)) return;
            run.CostCommitted = true;
            if (float.IsFinite(run.Definition.Cooldown) && run.Definition.Cooldown > 0f)
                skillCooldowns[run.Definition] = skillClock + run.Definition.Cooldown;
            if (run.ReservedStamina > 0f)
            {
                regenWait = RegenDelay;
                RecordWorkbenchSettlement(SkillTargetLabel(run.Caster), $"{run.Definition.Id} · 扣除耐力 {run.ReservedStamina:0.##}",
                    cast?.Time ?? 0f, cast?.Id ?? 0);
            }
        }

        private void CancelQueuedSkill(SkillRun run)
        {
            if (run == null) return;
            run.Cancelled = true;
            if (!run.CostCommitted) RefundSkillCost(run);
        }

        private void StartSkillFlow(SkillRun run)
        {
            run.Node = run.Definition.Flow.EntryNode;
            skillFlows.Add(run);
            AdvanceSkillFlow(run);
        }

        private void SpendSkillStamina(float amount)
        {
            if (!float.IsFinite(amount) || amount <= 0f) return;
            Stamina = Mathf.Max(0f, Stamina - amount);
            regenWait = RegenDelay;
        }

        private void StartSkillAction(SkillRun run, SwordMove move, int target, SlashSettings? chargeSettings = null, float charge = 0f)
        {
            if (!ValidSkillMove(move) || !CanStartAttack() || run.Cancelled) return;
            Vector3 direction = target != run.Caster && SkillTargetPosition(target, out Vector3 position)
                ? position - fighter.position : run.Aim;
            var settings = chargeSettings ?? SkillSettingsFor(run.Definition, move);
            if (move == SwordMove.Spin)
            {
                if (chargeSettings.HasValue)
                    StartSpin(direction, settings, run);
                else if (BeginCharge(move, true, settings))
                {
                    Face(direction);
                    chargingSkill = run;
                    spinAutoCharge = true;
                    AddEvent("旋风斩蓄力 · 蓄满自动起转");
                }
                return;
            }
            StartCast(direction, move, settings, charge, chargeSettings.HasValue, run);
        }

        internal SlashSettings SkillSettingsFor(SkillDefinition skill, SwordMove move) =>
            skill && skill.EntryMove == move && skill.EntryAction && skill.EntryAction.Template == move
                ? skill.EntryAction.Settings : SettingsFor(move);

        private void FlushSkillActions()
        {
            while (skillActions.Count > 0)
            {
                if (skillActions.Peek().Run.Cancelled) { skillActions.Dequeue(); continue; }
                if (IsCasting || IsCharging) return;
                var next = skillActions.Dequeue();
                StartSkillAction(next.Run, next.Move, next.Target);
            }
        }

        private void BeginSkillCast(SkillRun run)
        {
            activeSkillCast = new SkillCast { Run = run, Move = ActiveMove, Id = CastCount, Settings = ActiveSettings };
            if (run != null)
            {
                run.Cast = activeSkillCast;
                CommitSkillCost(run, activeSkillCast);
                DispatchSkill(run, activeSkillCast, SkillTrigger.CastStart, null, NoSkillTarget, 0f);
            }
            DispatchPassiveSkills(run?.Definition, SkillTrigger.CastStart, null, NoSkillTarget, 0f, activeSkillCast);
            SampleSkillTimeline(-1f, 0f);
        }

        private SlashSettings PrepareSkillSettings(SkillRun run, SwordMove move, SlashSettings settings)
        {
            if (settings.Score != null)
                settings.Score = JsonUtility.FromJson<ActionScore>(JsonUtility.ToJson(settings.Score));
            var events = run?.Definition.EntryEvents;
            if (run == null || move != run.Definition.EntryMove || events == null || events.Length == 0) return settings;
            settings.Score ??= ActionScore.FromLegacy(move, settings, Presentation);
            var authored = settings.Score.GameplayEvents ?? Array.Empty<ActionGameplayEvent>();
            var merged = new List<ActionGameplayEvent>(authored);
            foreach (var entry in events)
            {
                if (entry == null || merged.Exists(item => item != null &&
                    (item.Id == entry.Id || !string.IsNullOrEmpty(entry.EventId) && item.EventId == entry.EventId)))
                    continue;
                merged.Add(entry);
            }
            settings.Score.GameplayEvents = merged.ToArray();
            return settings;
        }

        private void FinishSkillCast(bool interrupted)
        {
            var cast = activeSkillCast;
            activeSkillCast = null;
            if (cast == null) return;
            var trigger = interrupted ? SkillTrigger.Interrupted : SkillTrigger.CastEnd;
            DispatchSkill(cast.Run, cast, trigger, null, cast.LastTarget, Elapsed);
            DispatchPassiveSkills(cast.Run?.Definition, trigger, null, cast.LastTarget, Elapsed, cast);
            if (interrupted && cast.Run != null)
            {
                cast.Run.Cancelled = true;
                if (cast.Run.Definition.RefundOnInterrupt) RefundSkillCost(cast.Run);
            }
        }

        private bool SignalSkillInput(SwordMove move)
        {
            var cast = activeSkillCast;
            if (cast?.Run == null) return false;
            int count = skillActions.Count;
            float before = cast.Run.ReadyAt;
            bool accepted = cast.InputAccepted;
            DispatchSkill(cast.Run, cast, SkillTrigger.Input, move.ToString(), cast.LastTarget, Elapsed);
            bool consumed = !accepted && cast.InputAccepted || skillActions.Count > count ||
                cast.Run.Waiting && before > skillClock && cast.Run.ReadyAt <= skillClock;
            if (CapturesSkillInput(move) && cast.Run.Definition.Flow)
                RecordGraphStep(cast.Run.Definition.Flow, cast.Run.Node ?? cast.Run.Definition.Flow.EntryNode,
                    SkillTargetLabel(cast.LastTarget), consumed ? "派生输入已接收" : accepted ? "派生输入已消费" : "派生输入条件未通过",
                    Elapsed);
            return consumed;
        }

        private bool CapturesSkillInput(SwordMove move)
        {
            var cast = activeSkillCast;
            if (cast?.Run?.Definition.Rules == null) return false;
            foreach (var rule in cast.Run.Definition.Rules)
                if (rule != null && rule.Enabled && rule.Trigger == SkillTrigger.Input && rule.CaptureDuringCast &&
                    (!rule.MatchMove || rule.Move == cast.Move) && (string.IsNullOrEmpty(rule.EventId) || rule.EventId == move.ToString()))
                    return true;
            return false;
        }

        private void SampleSkillTimeline(float from, float until)
        {
            var cast = activeSkillCast;
            if (cast == null) return;
            cast.Time = until;
            var markers = cast.Settings.Score?.GameplayEvents;
            if (markers == null) return;
            foreach (var marker in markers)
            {
                if (!ValidMarker(marker)) continue;
                string key = string.IsNullOrEmpty(marker.EventId) ? marker.Id : marker.EventId;
                float start = marker.Start(cast.Settings.Windup);
                if (start > from && start <= until)
                {
                    DispatchSkill(cast.Run, cast, SkillTrigger.Timeline, key, cast.LastTarget, start);
                    DispatchPassiveSkills(cast.Run?.Definition, SkillTrigger.Timeline, key, cast.LastTarget, start, cast);
                }
                float end = start + marker.Duration;
                if (marker.Duration > 0f && end > from && end <= until)
                {
                    DispatchSkill(cast.Run, cast, SkillTrigger.WindowEnd, key, cast.LastTarget, end);
                    DispatchPassiveSkills(cast.Run?.Definition, SkillTrigger.WindowEnd, key, cast.LastTarget, end, cast);
                }
            }
        }

        private static bool ValidMarker(ActionGameplayEvent marker) => marker != null && marker.Enabled &&
            float.IsFinite(marker.Time) && float.IsFinite(marker.Duration);

        private void SplitAtSkillBoundary(ref float span)
        {
            var markers = activeSkillCast?.Settings.Score?.GameplayEvents;
            if (markers != null) foreach (var marker in markers)
            {
                if (!ValidMarker(marker)) continue;
                float start = marker.Start(activeSkillCast.Settings.Windup);
                SplitAt(ref span, start - Elapsed);
                if (marker.Duration > 0f) SplitAt(ref span, start + marker.Duration - Elapsed);
            }
            foreach (var run in skillFlows)
                if (run.Waiting && !run.Cancelled) SplitAt(ref span, run.ReadyAt - skillClock);
            foreach (var buff in skillBuffs.Values) SplitAt(ref span, buff.Expires - skillClock);
        }

        private void DispatchSkill(SkillRun run, SkillCast cast, SkillTrigger trigger, string key, int target, float time)
        {
            if (run != null && (run.Cancelled || !run.Definition)) return;
            if (run == null && trigger != SkillTrigger.Timeline && trigger != SkillTrigger.WindowEnd) return;
            SwordMove move = cast?.Move ?? run?.Definition.EntryMove ?? ActiveMove;
            RecordSkillEvent(run, trigger, key, move, target, cast?.Id ?? 0, time);
            if (run == null) return;
            if(run?.Definition && run.Definition.Spell)return;
            var dispatch = (run.Definition, trigger);
            if (dispatchingSkillEvents.Count >= 16 || !dispatchingSkillEvents.Add(dispatch)) return;
            var previousTrigger = run.LastTrigger;
            int previousTarget = run.LastTarget;
            run.DispatchDepth++;
            try { ExecuteSkillEvent(run, cast, trigger, key, target, time, move); }
            finally
            {
                if (--run.DispatchDepth > 0)
                {
                    run.LastTrigger = previousTrigger;
                    run.LastTarget = previousTarget;
                }
                dispatchingSkillEvents.Remove(dispatch);
            }
        }

        private void ExecuteSkillEvent(SkillRun run, SkillCast cast, SkillTrigger trigger, string key, int target, float time, SwordMove move)
        {
            run.LastTrigger = trigger;
            if (target != NoSkillTarget && (target != CasterSkillTarget || cast == null)) run.LastTarget = target;
            foreach (var rule in run.Definition.Rules ?? Array.Empty<SkillRule>())
            {
                if (rule == null || !rule.Enabled || rule.Trigger != trigger || rule.MatchMove && rule.Move != move ||
                    trigger == SkillTrigger.Input && cast != null && (!rule.CaptureDuringCast || cast.InputAccepted) ||
                    !string.IsNullOrEmpty(rule.EventId) && rule.EventId != key ||
                    !SkillRuleMet(rule, run, cast, target, time)) continue;
                ExecuteSkillAtoms(rule, run, cast, target, time);
            }
            if (run.Waiting && run.WaitSignal != null && (run.WaitSignal == key || run.WaitSignal == trigger.ToString()))
                run.ReadyAt = skillClock;
            if (run.Definition.Flow && trigger != SkillTrigger.Input && run.Definition.FlowTrigger == trigger &&
                (string.IsNullOrEmpty(run.Definition.FlowEventId) || run.Definition.FlowEventId == key))
                StartSkillFlow(new SkillRun
                {
                    Definition = run.Definition, Aim = run.Aim, Cast = cast, LastTrigger = trigger, LastTarget = target,
                    Caster = run.Caster, CauseReceipt = run.CauseReceipt
                });
        }

        private bool SkillRuleMet(SkillRule rule, SkillRun run, SkillCast cast, int target, float time)
        {
            var conditions = rule.Conditions;
            if (conditions == null || conditions.Length == 0) return SkillConditionMet(rule.Condition, run, cast, target, time);
            bool any = rule.ConditionMode == SkillConditionMode.Any;
            foreach (var condition in conditions)
            {
                if (condition == null) continue;
                if (SkillConditionMet(condition, run, cast, target, time) == any) return any;
            }
            return !any;
        }

        private bool SkillConditionMet(SkillCondition condition, SkillRun run, SkillCast cast, int target, float time)
        {
            if (condition == null) return true;
            int owner = condition.Target == SkillAtomTarget.Caster ? run.Caster : target;
            string source = string.IsNullOrEmpty(condition.StatusSourceSkillId) ? run?.Definition.Id : condition.StatusSourceSkillId;
            switch (condition.Kind)
            {
                case SkillConditionKind.Always: return true;
                case SkillConditionKind.HasTag: return condition.Status
                    ? SkillStatusStacks(condition.Status, source, owner, run.Caster) > 0 : ReadSkillTag(owner, condition.Key);
                case SkillConditionKind.BuffStacks:
                    int stacks = condition.Status ? SkillStatusStacks(condition.Status, source, owner, run.Caster) : SkillStacks(owner, condition.Key);
                    return CompareSkillValue(stacks, condition.Comparison == SkillComparison.AtLeast ? Mathf.Max(1f, condition.Value) : condition.Value, condition.Comparison);
                case SkillConditionKind.Stamina: return CompareSkillValue(Stamina, condition.Value, condition.Comparison);
                case SkillConditionKind.Health: return TrySkillHealth(owner, out int health) && CompareSkillValue(health, condition.Value, condition.Comparison);
                case SkillConditionKind.Attribute: return CompareSkillValue(ReadSkillAttribute(owner, condition.Key), condition.Value, condition.Comparison);
                case SkillConditionKind.DamageCause: return run.CauseReceipt?.Cause == condition.Cause;
                case SkillConditionKind.HitConfirmed: return cast?.Hit == true;
                case SkillConditionKind.InputConfirmed: return cast?.InputAccepted == true;
                case SkillConditionKind.InWindow: return SkillWindowAt(cast, condition.Key, time);
                default: return false;
            }
        }

        private static bool CompareSkillValue(float current, float expected, SkillComparison comparison)
        {
            if (!float.IsFinite(expected)) return false;
            return comparison switch
            {
                SkillComparison.AtLeast => current >= expected,
                SkillComparison.AtMost => current <= expected,
                SkillComparison.Equal => current == expected,
                SkillComparison.NotEqual => current != expected,
                SkillComparison.Greater => current > expected,
                SkillComparison.Less => current < expected,
                _ => false
            };
        }

        private static bool SkillWindowAt(SkillCast cast, string key, float time)
        {
            if (string.IsNullOrEmpty(key) || cast?.Settings.Score?.GameplayEvents == null) return false;
            foreach (var marker in cast.Settings.Score.GameplayEvents)
            {
                if (!ValidMarker(marker) || marker.Duration <= 0f || marker.Id != key && marker.EventId != key) continue;
                float start = marker.Start(cast.Settings.Windup);
                if (time >= start && time < start + marker.Duration) return true;
            }
            return false;
        }

        private void ExecuteSkillAtoms(SkillRule rule, SkillRun run, SkillCast cast, int target, float time, float? valueOverride = null)
        {
            string previousRule = run.ActiveRuleId;
            run.ActiveRuleId = rule.Id;
            try { ExecuteSkillAtomList(rule, run, cast, target, time, valueOverride); }
            finally { run.ActiveRuleId = previousRule; }
        }

        private void ExecuteSkillAtomList(SkillRule rule, SkillRun run, SkillCast cast, int target, float time, float? valueOverride)
        {
            float available = Stamina;
            foreach (var atom in rule.Atoms ?? Array.Empty<SkillAtom>())
            {
                if (atom == null) continue;
                float amount = valueOverride ?? atom.Value;
                if (!float.IsFinite(amount) || !float.IsFinite(atom.Duration) || !float.IsFinite(atom.Radius) || amount <= 0f) continue;
                if (atom.Kind == SkillAtomKind.SpendStamina) available -= amount;
                if (atom.Kind == SkillAtomKind.GrantStamina && (atom.Target == SkillAtomTarget.Caster ? run.Caster : target) == CasterSkillTarget)
                    available = Mathf.Min(MaxStamina, available + amount);
                if (available < 0f) return;
            }
            foreach (var sourceAtom in rule.Atoms ?? Array.Empty<SkillAtom>())
            {
                var atom = valueOverride.HasValue ? sourceAtom?.WithValue(valueOverride.Value) : sourceAtom;
                if (atom == null || !float.IsFinite(atom.Value) || !float.IsFinite(atom.Duration) || !float.IsFinite(atom.Radius)) continue;
                bool continueRule = atom.Kind == SkillAtomKind.Registered
                    ? ExecuteRegisteredAtom(atom, run, cast, target, time)
                    : ExecuteBuiltinAtom(atom, run, cast, target, time);
                if (!continueRule) return;
            }
        }

        private bool ExecuteBuiltinAtom(SkillAtom atom, SkillRun run, SkillCast cast, int target, float time)
        {
            int owner = atom.Target == SkillAtomTarget.Caster ? run.Caster : target;
            switch (atom.Kind)
            {
                case SkillAtomKind.PlayAction:
                    QueueSkillAction(run, atom.Move, owner);
                    break;
                case SkillAtomKind.DealDamage:
                    if (atom.Value > 0f && SkillTargetPosition(owner, out _)) CommitSkillCost(run, cast);
                    DealSkillDamage(run, cast, owner, atom, time);
                    break;
                case SkillAtomKind.AddBuff:
                case SkillAtomKind.SetTag:
                    AddSkillBuff(owner, atom, run.Definition.Id, run.Caster, run, cast, time);
                    break;
                case SkillAtomKind.ClearTag:
                case SkillAtomKind.RemoveBuff:
                case SkillAtomKind.ConsumeBuff:
                    RemoveSkillBuff(owner, atom, run, cast, time);
                    break;
                case SkillAtomKind.SpendStamina:
                    if (Stamina < atom.Value) return false;
                    if (atom.Value > 0f) CommitSkillCost(run, cast);
                    SpendSkillStamina(atom.Value);
                    break;
                case SkillAtomKind.EmitEvent:
                    RecordSkillEvent(run, run.LastTrigger, atom.Key, cast?.Move ?? run.Definition.EntryMove,
                        owner, cast?.Id ?? 0, time);
                    if (!string.IsNullOrEmpty(atom.Key)) AddEvent(atom.Key);
                    break;
                case SkillAtomKind.ConsumeInput:
                    if (cast != null) cast.InputAccepted = true;
                    break;
                case SkillAtomKind.Heal:
                    HealSkillRecipient(run, cast, owner, atom, time);
                    break;
                case SkillAtomKind.GrantStamina:
                    if (owner == CasterSkillTarget && atom.Value > 0f)
                    {
                        CommitSkillCost(run, cast);
                        Stamina = Mathf.Min(MaxStamina, Stamina + atom.Value);
                    }
                    break;
                case SkillAtomKind.ModifyAttribute:
                    if (!string.IsNullOrWhiteSpace(atom.Key) && SkillTargetPosition(owner, out _))
                    {
                        CommitSkillCost(run, cast);
                        skillAttributes[(owner, atom.Key)] = Mathf.Clamp(ReadSkillAttribute(owner, atom.Key) + atom.Value, -100000f, 100000f);
                    }
                    break;
            }
            return true;
        }

        private bool ExecuteRegisteredAtom(SkillAtom atom, SkillRun run, SkillCast cast, int target, float time)
        {
            if (!SkillAtomRegistry.TryFind(atom.ResolverId, out var resolve))
            {
                AddEvent($"技能原子未注册 · {atom.ResolverId}");
                return true;
            }
            int owner = atom.Target == SkillAtomTarget.Caster ? run.Caster : target;
            SkillTargetPosition(owner, out Vector3 position);
            TrySkillHealth(owner, out int health);
            var recipient = owner == CasterSkillTarget ? SkillRecipientKind.Caster : owner == DummySkillTarget ?
                SkillRecipientKind.Dummy : owner >= 0 ? SkillRecipientKind.Slime : SkillRecipientKind.None;
            var context = new SkillAtomContext(run.Definition.Id, atom.Key, run.LastTrigger, recipient,
                cast?.Move ?? run.Definition.EntryMove, atom.Move, cast?.Id ?? 0, owner >= 0 ? owner : -1,
                skillClock, time, Stamina, atom.Value, atom.Duration, atom.Radius, cast?.Hit == true,
                cast?.InputAccepted == true, fighter.position, position, health, run.CauseReceipt);
            SkillAtomIntent[] intents;
            try
            {
                var result = resolve(in context);
                int count = result?.Count ?? 0;
                if (count <= 0) return true;
                if (count > SkillAtomRegistry.MaxIntents)
                {
                    AddEvent($"技能原子返回过多指令 · {atom.ResolverId}");
                    return true;
                }
                intents = new SkillAtomIntent[count];
                for (int i = 0; i < intents.Length; i++) intents[i] = result[i];
            }
            catch (Exception error)
            {
                AddEvent($"技能原子执行失败 · {atom.ResolverId} · {error.GetType().Name}");
                return true;
            }
            foreach (var intent in intents)
            {
                if (intent.Kind < SkillAtomKind.PlayAction || intent.Kind > SkillAtomKind.ConsumeBuff || intent.Kind == SkillAtomKind.Registered ||
                    !float.IsFinite(intent.Value) || !float.IsFinite(intent.Duration) || !float.IsFinite(intent.Radius)) continue;
                var builtin = new SkillAtom
                {
                    Kind = intent.Kind, Target = intent.Target, Key = intent.Key, Value = intent.Value,
                    Duration = intent.Duration, Radius = intent.Radius, Move = intent.Move
                };
                if (!ExecuteBuiltinAtom(builtin, run, cast, owner, time)) return false;
            }
            return true;
        }

        private void QueueSkillAction(SkillRun run, SwordMove move, int target)
        {
            if (run.SkipChargedEntry)
            {
                run.SkipChargedEntry = false;
                if (move == run.Definition.EntryMove) return;
            }
            if (ValidSkillMove(move)) skillActions.Enqueue(new SkillActionRequest(run, move, target));
        }

        private static int SkillBaseDamage(SkillRun run, int damage)
        {
            float scale = run?.Definition.BaseDamageScale ?? 1f;
            if (!float.IsFinite(scale) || scale <= 0f) return damage;
            return Mathf.Max(1, Mathf.RoundToInt(damage * Mathf.Min(100f, scale)));
        }

        private static (int, string, string, int) StatusKey(int target, SkillStatusDefinition status, string key, string skillId, int caster)
            => (target, status ? status.Key : key, status && status.SeparateBySkill ? skillId : null,
                status && status.SeparateByCaster ? caster : NoSkillTarget);

        private void AddSkillBuff(int target, SkillAtom atom, string skillId, int caster, SkillRun run, SkillCast cast, float time)
        {
            var status = atom.Status;
            var key = StatusKey(target, status, atom.Key, skillId, caster);
            if (!TrySkillHealth(target, out int health) || health <= 0 || string.IsNullOrWhiteSpace(key.Item2) ||
                status && status.SeparateBySkill && string.IsNullOrWhiteSpace(skillId)) return;
            float duration = status ? status.Duration : atom.Duration;
            if(status && run?.SpellSnapshot!=null)duration*=MagicDuration(run,target);
            if (!float.IsFinite(duration) || duration < 0f) return;
            if (run != null) CommitSkillCost(run, cast);
            int limit = status ? Mathf.Clamp(status.MaxStacks, 1, 999) : 999;
            skillBuffs.TryGetValue(key, out var old);
            int stacks = old != null && skillClock < old.Expires ? old.Stacks : 0;
            float expire = duration > 0f ? skillClock + duration : float.PositiveInfinity;
            if (stacks > 0 && status)
            {
                if (status.Refresh == SkillRefreshMode.KeepExpiry) expire = old.Expires;
                if (status.Refresh == SkillRefreshMode.Extend && duration > 0f) expire = old.Expires + duration;
            }
            var buff = new SkillBuff
            {
                Stacks = atom.Kind == SkillAtomKind.SetTag ? 1 :
                    Mathf.Min(limit, stacks + Mathf.RoundToInt(Mathf.Clamp(atom.Value, 1f, 999f))),
                NextPulse = stacks>0 ? old.NextPulse : skillClock+(status?Mathf.Max(.05f,status.Interval):1),
                Expires = expire, Status = status, Source = run?.Definition, Cast = cast, Caster = caster
            };
            skillBuffs[key] = buff;
            if (run == null || !status) return;
            DispatchStatusEvent(buff, SkillTrigger.StatusApplied, key.Item2, target, time);
            if (stacks < limit && buff.Stacks == limit && skillBuffs.TryGetValue(key, out var current) && current == buff)
                DispatchStatusEvent(buff, SkillTrigger.StatusStackCapped, key.Item2, target, time);
        }

        private void RemoveSkillBuff(int target, SkillAtom atom, SkillRun run, SkillCast cast, float time)
        {
            string skillId = string.IsNullOrWhiteSpace(atom.StatusSourceSkillId) ? run.Definition.Id : atom.StatusSourceSkillId;
            var key = StatusKey(target, atom.Status, atom.Key, skillId, run.Caster);
            bool consuming = atom.Kind == SkillAtomKind.ConsumeBuff;
            if (string.IsNullOrWhiteSpace(key.Item2) || !skillBuffs.TryGetValue(key, out var buff) ||
                skillClock >= buff.Expires || !consuming && buff.Status && !buff.Status.Dispellable || !skillBuffs.Remove(key)) return;
            CommitSkillCost(run, cast);
            if (buff.Status)
                DispatchStatusEvent(buff, consuming ? SkillTrigger.StatusConsumed : SkillTrigger.StatusDispelled, key.Item2, target, time, run, cast);
        }

        private void DispatchStatusEvent(SkillBuff buff, SkillTrigger trigger, string key, int target, float time,
            SkillRun instigator = null, SkillCast cast = null)
        {
            var eventCast = cast ?? buff.Cast;
            TriggerMagicStatus(buff,trigger,target);
            RecordWorkbenchSettlement(SkillTargetLabel(target), $"{key} · {trigger} · {buff.Stacks} 层", time, eventCast?.Id ?? 0);
            var source = buff.Source;
            if(resolvingSpell || source && source.Spell || instigator?.SpellSnapshot!=null)return;
            if (source)
                DispatchSkill(new SkillRun { Definition = source, Aim = fighter.forward, Caster = buff.Caster, Cast = buff.Cast },
                    buff.Cast, trigger, key, target, time);
            if (instigator != null && instigator.Definition != source)
                DispatchSkill(instigator, cast, trigger, key, target, time);
            DispatchPassiveSkills(source, trigger, key, target, time, eventCast, excluding: instigator?.Definition);
        }

        private void ExpireSkillBuffs()
        {
            List<((int, string, string, int) Key, SkillBuff Buff)> expired = null;
            foreach (var pair in skillBuffs)
                if (skillClock >= pair.Value.Expires)
                    (expired ??= new List<((int, string, string, int), SkillBuff)>()).Add((pair.Key, pair.Value));
            if (expired == null) return;
            expired.Sort((a, b) =>
            {
                int order = a.Buff.Expires.CompareTo(b.Buff.Expires);
                if (order != 0) return order;
                order = a.Key.Item1.CompareTo(b.Key.Item1);
                if (order != 0) return order;
                order = string.CompareOrdinal(a.Key.Item2, b.Key.Item2);
                if (order != 0) return order;
                order = string.CompareOrdinal(a.Key.Item3, b.Key.Item3);
                return order != 0 ? order : a.Key.Item4.CompareTo(b.Key.Item4);
            });
            foreach (var item in expired)
            {
                if (!skillBuffs.TryGetValue(item.Key, out var current) || current != item.Buff) continue;
                skillBuffs.Remove(item.Key);
                if (item.Buff.Status)
                    DispatchStatusEvent(item.Buff, SkillTrigger.StatusExpired, item.Key.Item2, item.Key.Item1, item.Buff.Cast?.Time ?? 0f);
            }
        }

        public int SkillBuffStacks(string key, int slimeIndex = DummySkillTarget) => SkillStacks(slimeIndex, key);
        public int SkillStatusStacks(SkillStatusDefinition status, string sourceSkillId = null, int slimeIndex = DummySkillTarget,
            int sourceCasterId = CasterSkillTarget) => status && (!status.SeparateBySkill || !string.IsNullOrEmpty(sourceSkillId)) &&
                skillBuffs.TryGetValue(StatusKey(slimeIndex, status, null, sourceSkillId, sourceCasterId), out var buff) &&
                skillClock < buff.Expires ? buff.Stacks : 0;
        public int CasterSkillStatusStacks(SkillStatusDefinition status, string sourceSkillId = null, int sourceCasterId = CasterSkillTarget)
            => SkillStatusStacks(status, sourceSkillId, CasterSkillTarget, sourceCasterId);

        public void SeedSkillStatus(SkillStatusDefinition status, int target, int stacks, string sourceSkillId = null,
            int sourceCasterId = CasterSkillTarget)
        {
            if (status && stacks > 0) AddSkillBuff(target, new SkillAtom { Status = status, Value = stacks }, sourceSkillId,
                sourceCasterId, null, null, 0f);
        }

        public bool ReadSkillTag(int target, string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            foreach (var pair in skillBuffs)
            {
                var buff = pair.Value;
                if (pair.Key.Item1 != target || skillClock >= buff.Expires) continue;
                if (pair.Key.Item2 == key || buff.Status && Array.IndexOf(buff.Status.GrantedTags ?? Array.Empty<string>(), key) >= 0)
                    return true;
            }
            return false;
        }

        public float ReadSkillAttribute(int target, string key) => !string.IsNullOrWhiteSpace(key) &&
            skillAttributes.TryGetValue((target, key), out float value) ? value : 0f;

        public int ReadSkillHealth(int target) => TrySkillHealth(target, out int health) ? health : 0;

        private int SkillStacks(int target, string key) => !string.IsNullOrEmpty(key) &&
            skillBuffs.TryGetValue((target, key, null, NoSkillTarget), out SkillBuff buff) && skillClock < buff.Expires ? buff.Stacks : 0;

        private bool TrySkillHealth(int target, out int health)
        {
            health = 0;
            if (!SkillTargetPosition(target, out _)) return false;
            health = target == CasterSkillTarget ? PlayerHealth : target == DummySkillTarget ? Health : Encounter[target].Health;
            return true;
        }

        private void ClearSkillRecipientState(int target)
        {
            var statuses = new List<(int, string, string, int)>(skillBuffs.Keys);
            foreach (var key in statuses)
                if (key.Item1 == target) skillBuffs.Remove(key);
            var attributes = new List<(int, string)>(skillAttributes.Keys);
            foreach (var key in attributes)
                if (key.Item1 == target) skillAttributes.Remove(key);
        }

        private bool SkillTargetPosition(int target, out Vector3 position)
        {
            if (target == CasterSkillTarget) { position = fighter.position; return true; }
            if (target == DummySkillTarget && !MonstersEnabled) { position = dummy.position; return true; }
            if (target >= 0 && MonstersEnabled && Encounter != null && target < Encounter.Count) { position = Encounter[target].Position; return true; }
            position = default;
            return false;
        }

        private void DealSkillDamage(SkillRun run, SkillCast cast, int target, SkillAtom atom, float time)
        {
            int damage = Mathf.RoundToInt(Mathf.Clamp(atom.Value, 0f, 10000f));
            if (damage == 0 || !SkillTargetPosition(target, out Vector3 center)) return;
            if (atom.Radius <= 0f)
            {
                ApplySkillDamage(run, cast, target, damage, center, atom.Key, time);
                return;
            }
            if (MonstersEnabled)
            {
                for (int i = 0; i < Encounter.Count; i++)
                    if ((Encounter[i].Position - center).sqrMagnitude <= atom.Radius * atom.Radius)
                        ApplySkillDamage(run, cast, i, damage, center, atom.Key, time);
            }
            else if ((dummy.position - center).sqrMagnitude <= atom.Radius * atom.Radius)
                ApplySkillDamage(run, cast, DummySkillTarget, damage, center, atom.Key, time);
        }

        private void ApplySkillDamage(SkillRun run, SkillCast cast, int target, int damage, Vector3 center, string source, float time, float knockback=.25f)
        {
            if (target == CasterSkillTarget || !SkillTargetPosition(target, out Vector3 position)) return;
            Vector3 push = Ground(position - center).normalized * knockback;
            int castId = cast?.Id ?? 0;
            string key = string.IsNullOrEmpty(source) ? "SkillDamage" : source;
            if (target == DummySkillTarget)
                ApplyHit(castId, damage, key, push, workbenchTime: time, skillSource: key, skillRun: run);
            else
                DamageSlime(target, damage, castId, push, workbenchTime: time, skillSource: key, skillRun: run);
        }

        private void RecordSkillDamage(int castId, int target, int damage, int before, int after, float time,
            bool gun, string source, SkillRun sourceRun, SkillDamageCause cause = SkillDamageCause.Applied)
        {
            SkillCast cast = sourceRun?.Cast;
            if (!gun && sourceRun == null)
            {
                cast = activeSkillCast?.Id == castId ? activeSkillCast : null;
                if (cast == null) waveSkills.TryGetValue(castId, out cast);
            }
            SkillRun run = sourceRun ?? cast?.Run;
            float actionTime = time >= 0f ? time : Elapsed;
            string key = source ?? (gun ? "Gun" : cast?.Move == SwordMove.Wave ? "Wave" : "Sword");
            if (cause == SkillDamageCause.Applied)
                cause = before > 0 && after == 0 ? SkillDamageCause.Defeated : before == 0 ? SkillDamageCause.TargetDown : cause;
            var receipt = AddSkillReceipt(run, target, key, castId, damage, before, after, actionTime, cause);
            if (before <= after)
            {
                DispatchSettlement(run, cast, SkillTrigger.DamageBlocked, key, target, actionTime, receipt);
                return;
            }
            if (cast != null && sourceRun == null)
            {
                cast.Hit = true;
                cast.LastTarget = target;
                DispatchSettlement(run, cast, SkillTrigger.Hit, null, target, actionTime, receipt);
            }
            DispatchSettlement(run, cast, SkillTrigger.DamageDealt, key, target, actionTime, receipt);
            if (after == 0)
            {
                DispatchSettlement(run, cast, SkillTrigger.Kill, key, target, actionTime, receipt);
                ClearSkillRecipientState(target);
            }
        }

        private SkillDamageReceipt AddSkillReceipt(SkillRun run, int target, string source, int castId, int requested,
            int before, int after, float time, SkillDamageCause cause)
        {
            if (skillReceipts.Count == SkillHistoryLimit) skillReceipts.RemoveAt(0);
            var receipt = new SkillDamageReceipt(run?.Definition.Id, SkillTargetLabel(target), source, castId,
                requested, before, after, skillClock, time, cause, target, run?.ActiveRuleId);
            skillReceipts.Add(receipt);
            RecordWorkbenchSettlement(receipt.Target, $"{source} · {cause} · {before} → {after}（请求 {requested}）", time, castId);
            return receipt;
        }

        private void DispatchSettlement(SkillRun run, SkillCast cast, SkillTrigger trigger, string key, int target,
            float time, SkillDamageReceipt receipt)
        {
            if(run?.SpellSnapshot!=null || resolvingSpell)return;
            if (run != null)
            {
                if (run.Cancelled)
                    run = new SkillRun { Definition = run.Definition, Aim = run.Aim, Cast = cast, Caster = run.Caster };
                var previousReceipt = run.CauseReceipt;
                run.CauseReceipt = receipt;
                try { DispatchSkill(run, cast, trigger, key, target, time); }
                finally { run.CauseReceipt = previousReceipt; }
            }
            DispatchPassiveSkills(run?.Definition, trigger, key ?? receipt.Source, target, time, cast, receipt);
        }

        private void RecordPlayerDamage(int damage, int before, float time, SkillCast affectedCast, SkillDamageCause cause)
        {
            var receipt = AddSkillReceipt(null, CasterSkillTarget, "Slime", 0, damage, before, PlayerHealth, time, cause);
            SkillTrigger trigger = before > PlayerHealth ? SkillTrigger.DamageTaken : SkillTrigger.DamageBlocked;
            SkillDefinition active = affectedCast?.Run?.Definition;
            DispatchSettlement(affectedCast?.Run, affectedCast, trigger, "Slime", CasterSkillTarget, time, receipt);
            foreach (var skill in equippedSkills)
            {
                if (resolvingSpell || skill == active || !HasSkillReaction(skill, trigger, "Slime")) continue;
                if (!skill.Validate(out _)) continue;
                DispatchSkill(new SkillRun { Definition = skill, Aim = fighter.forward, CauseReceipt = receipt }, null,
                    trigger, "Slime", CasterSkillTarget, time);
            }
            if (cause == SkillDamageCause.Defeated) ClearSkillRecipientState(CasterSkillTarget);
        }

        private void DispatchPassiveSkills(SkillDefinition source, SkillTrigger trigger, string key, int target, float time,
            SkillCast cast = null, SkillDamageReceipt? receipt = null, SkillDefinition excluding = null)
        {
            foreach (var skill in passiveSkills)
            {
                if (skill == source || skill == excluding || !HasSkillReaction(skill, trigger, key, cast?.Move) || !skill.Validate(out _)) continue;
                if (!string.IsNullOrEmpty(skill.RequiredTag) && !ReadSkillTag(CasterSkillTarget, skill.RequiredTag) ||
                    !string.IsNullOrEmpty(skill.BlockedTag) && ReadSkillTag(CasterSkillTarget, skill.BlockedTag)) continue;
                DispatchSkill(new SkillRun { Definition = skill, Aim = fighter.forward, Cast = cast, CauseReceipt = receipt },
                    cast, trigger, key, target, time);
            }
        }

        private static bool HasSkillReaction(SkillDefinition skill, SkillTrigger trigger, string key, SwordMove? activeMove = null)
        {
            if (!skill) return false;
            if (skill.Flow && skill.FlowTrigger == trigger &&
                (string.IsNullOrEmpty(skill.FlowEventId) || skill.FlowEventId == key)) return true;
            foreach (var rule in skill.Rules ?? Array.Empty<SkillRule>())
                if (rule != null && rule.Enabled && rule.Trigger == trigger &&
                    (!rule.MatchMove || rule.Move == (activeMove ?? skill.EntryMove)) &&
                    (string.IsNullOrEmpty(rule.EventId) || rule.EventId == key)) return true;
            return false;
        }

        private void HealSkillRecipient(SkillRun run, SkillCast cast, int target, SkillAtom atom, float time)
        {
            int amount = Mathf.RoundToInt(Mathf.Clamp(atom.Value, 0f, 10000f));
            if (amount == 0 || !TrySkillHealth(target, out int before)) return;
            CommitSkillCost(run, cast);
            int after = before;
            if (before > 0)
            {
                if (target == CasterSkillTarget) after = PlayerHealth = Mathf.Min(MaxHealth, PlayerHealth + amount);
                else if (target == DummySkillTarget) after = Health = Mathf.Min(MaxHealth, Health + amount);
                else after = Encounter[target].HealSkillTarget(amount);
            }
            string source = string.IsNullOrWhiteSpace(atom.Key) ? "SkillHeal" : atom.Key;
            var cause = after > before ? SkillDamageCause.Healed : before == 0 ? SkillDamageCause.TargetDown : SkillDamageCause.FullHealth;
            var receipt = AddSkillReceipt(run, target, source, cast?.Id ?? 0, amount, before, after, time, cause);
            if (after > before) DispatchSettlement(run, cast, SkillTrigger.Healed, source, target, time, receipt);
        }

        private void RecordSkillEvent(SkillRun run, SkillTrigger trigger, string key, SwordMove move, int target, int castId, float time)
        {
            if (skillEvents.Count == SkillHistoryLimit) skillEvents.RemoveAt(0);
            skillEvents.Add(new SkillEventRecord(run?.Definition.Id, trigger, key, move, SkillTargetLabel(target), castId,
                skillClock, time, target, run?.Caster ?? NoSkillTarget));
        }

        private static string SkillTargetLabel(int target) => target == DummySkillTarget ? "木桩" :
            target == CasterSkillTarget ? "玩家" : target >= 0 ? $"史莱姆 {target + 1}" : null;

        private void TickSkillRuntime()
        {
            for (int i = 0; i < skillFlows.Count; i++)
            {
                var run = skillFlows[i];
                if (!run.Cancelled) AdvanceSkillFlow(run);
            }
            skillFlows.RemoveAll(run => run.Cancelled || run.Node == null);
            FlushSkillActions();
            RefundAbandonedSkillCosts();
        }

        private void AdvanceSkillFlow(SkillRun run)
        {
            if (run.Waiting && skillClock < run.ReadyAt) return;
            var graph = run.Definition.Flow;
            for (int steps = 0; run.Node != null && steps < graph.Nodes.Count; steps++)
            {
                var node = graph.FindNode(run.Node);
                if (node == null) { run.Node = null; return; }
                var cast = run.Cast;
                float time = cast?.Time ?? 0f;
                int target = run.LastTarget;
                if (node.Kind == WorkbenchGraphNodeKind.Wait && !run.Waiting)
                {
                    run.Waiting = true;
                    run.WaitSignal = string.IsNullOrEmpty(node.Key) ? null : node.Key;
                    run.ReadyAt = node.Value > 0f ? skillClock + node.Value :
                        run.WaitSignal == null ? skillClock : float.PositiveInfinity;
                    RecordGraphStep(graph, node.Id, SkillTargetLabel(target), "等待 " + (run.WaitSignal ?? $"{node.Value:0.###} s"), time);
                    return;
                }
                run.Waiting = false;
                run.WaitSignal = null;
                SkillRule rule = null;
                if (!string.IsNullOrEmpty(node.Key))
                    rule = Array.Find(run.Definition.Rules ?? Array.Empty<SkillRule>(), item => item != null && item.Enabled && item.Id == node.Key);
                var branch = WorkbenchGraphCondition.Always;
                string detail = node.Kind.ToString();
                if (node.Kind == WorkbenchGraphNodeKind.SkillCondition)
                {
                    bool passed = rule != null && (!rule.MatchMove || rule.Move == (cast?.Move ?? run.Definition.EntryMove)) &&
                        SkillRuleMet(rule, run, cast, ReadGraphTarget(graph, node, run, target), time);
                    branch = passed ? WorkbenchGraphCondition.True : WorkbenchGraphCondition.False;
                    detail = passed ? "条件成立" : "条件未通过";
                }
                else if (node.Kind == WorkbenchGraphNodeKind.SkillAction)
                {
                    if (rule != null) ExecuteGraphRule(graph, node, rule, run, cast, target, time);
                    else if (string.IsNullOrEmpty(node.Key))
                        QueueSkillAction(run, node.Action, target);
                    detail = rule != null ? $"执行 {rule.Id}" : string.IsNullOrEmpty(node.Key) ? SwordMoves.Label(node.Action) : $"找不到规则 {node.Key}";
                }
                if (node.Kind != WorkbenchGraphNodeKind.SkillAction) CaptureGraphOutput(graph, node, run, cast, target, time);
                RecordGraphStep(graph, node.Id, SkillTargetLabel(target), detail, time);
                string next = null;
                foreach (var edge in graph.Outgoing(node.Id))
                    if (edge.Condition == branch || edge.Condition == WorkbenchGraphCondition.Always) { next = edge.To; break; }
                run.Node = node.Kind == WorkbenchGraphNodeKind.End ? null : next;
            }
            if (run.Node != null)
            {
                RecordGraphStep(graph, run.Node, SkillTargetLabel(run.LastTarget), "流程超过单步执行上限", run.Cast?.Time ?? 0f);
                run.Node = null;
            }
        }

        private void ResetSkillState()
        {
            pulses.Clear();
            foreach (var run in pendingSkillCosts)
                Stamina = Mathf.Min(MaxStamina, Stamina + run.ReservedStamina);
            activeSkillCast = null;
            chargingSkill = null;
            skillFlows.Clear();
            skillActions.Clear();
            waveSkills.Clear();
            skillBuffs.Clear();
            skillAttributes.Clear();
            skillCooldowns.Clear();
            pendingSkillCosts.Clear();
            skillEvents.Clear();
            skillReceipts.Clear();
            skillClock = 0f;
        }
    }
}
