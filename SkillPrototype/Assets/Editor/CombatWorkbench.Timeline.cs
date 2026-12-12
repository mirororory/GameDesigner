using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum MarkEdit { None, Windup, End, Contact, MoveFrom, MoveUntil, ChainFrom, ChainUntil,
            RollEnd, SafeFrom, SafeUntil, Stand, RollChain, SpinCharge, HitEnd, ArmorFrom, ArmorUntil, BladeSound, TrailOn, TrailOff }
        private readonly struct Mark
        {
            public readonly int Row;
            public readonly float Time;
            public readonly string Label;
            public readonly MarkEdit Edit;
            public readonly CombatCue? Sound;
            public readonly string Id;
            public readonly bool Enabled;
            public Mark(int row, float time, string label, MarkEdit edit = MarkEdit.None, CombatCue? sound = null,
                string id = null, bool enabled = true)
            { Row = row; Time = time; Label = label; Edit = edit; Sound = sound; Id = id ?? row + "." + edit + "." + label; Enabled = enabled; }
        }
        private readonly List<Mark> marks = new List<Mark>(32);
        private static readonly string[] Rows = { "阶段", "姿势", "判定", "移动取消", "接招", "声音", "特效", "抗打断" };
        private static readonly Color[] TrackColors = { new Color(.41f,.68f,.78f), new Color(.75f,.66f,.88f),
            new Color(.95f,.62f,.32f), new Color(.44f,.78f,.62f), new Color(.46f,.76f,.86f),
            new Color(.81f,.71f,.45f), new Color(.53f,.77f,.75f), new Color(.80f,.52f,.62f) };
        private float dragScale;
        private Mark selectedMark;
        private bool hasSelected;
        private Rect timelineRect;
        private readonly int[] rowPositions = new int[8];
        private GunSequence lastSequence;
        private GunPreviewOptions sequenceOptions;
        private GunSettings sequenceTuning;
        private GunKind sequenceGun;

        private GunSequence GunScore()
        {
            var gun = (GunKind)(action - 5);
            var tuning = Shown.GetGun(gun);
            var options = Options;
            if (lastSequence == null || gun != sequenceGun || !options.Equals(sequenceOptions) || !tuning.Equals(sequenceTuning))
            {
                lastSequence = new GunSequence(options, tuning, gun);
                sequenceOptions = options; sequenceTuning = tuning; sequenceGun = gun;
            }
            return lastSequence;
        }

        private float Duration() => Mathf.Max(BaseDuration(), Visuals?.ContentEnd() ?? 0);
        private float BaseDuration()
        {
            if (Gun) return GunScore().Duration;
            if (Id == "Roll") return Shown.Motion.Roll.Duration;
            if (!Sword) return viewport?.SelectedMotionDuration(Id, Shown.Motion) ?? WorkbenchViewport.MotionDuration(Id, Shown.Motion);
            var s = Shown.Get((SwordMove)action);
            if (Id == "Spin") return s.ChargeSeconds + PracticeGame.SpinDuration(s);
            if (ArrowAction)
                return Mathf.Max(s.Duration, s.Windup + SwordMoves.Footprint(SwordMove.Wave, s, charge).Reach / s.WaveSpeed);
            if (Id == "Wave")
            {
                var tail = ShownPresentation.Effects.WaveTail;
                return Mathf.Max(s.Duration, s.Windup + Mathf.Max(0f, SwordMoves.Footprint(SwordMove.Wave, s, charge).Reach
                    - FighterArt.WaveReleaseTip(s.ContactPose).z) / s.WaveSpeed + (tail.Enabled ? tail.Duration : 0f));
            }
            return s.Duration;
        }

        private void BuildMarks()
        {
            BuildLegacyMarks();
            if (Visuals != null)
            {
                foreach (var clip in Visuals.Clips)
                    marks.Add(new Mark(clip.Sound ? 5 : 1, clip.First / 60f, clip.Sound ? clip.Sound.name : clip.Animation ? clip.Animation.name : "缺失素材", id:clip.Id));
                foreach (var key in Visuals.Pose.Poses) marks.Add(new Mark(1,key.Time,"姿势",id:key.Id,enabled:key.Enabled));
            }
            if (viewport != null && viewport.PreviewHit >= 0) marks.Add(new Mark(2, viewport.PreviewHit, "模拟受击 · 仅预览"));
            if (!Sword || Shown.Get((SwordMove)action).Score == null) return;
            var settings = Shown.Get((SwordMove)action);
            var score = settings.Score;
            marks.RemoveAll(m => m.Row == 6 || (m.Row == 5 && action < 3 && m.Sound.HasValue));
            foreach (var key in score.Poses)
                marks.Add(new Mark(1,key.Time,"姿势",id:key.Id,enabled:key.Enabled));
            if (action < 3)
                foreach (var sound in score.Sounds)
                    marks.Add(new Mark(5,sound.At(settings),WorkbenchPresentation.CueLabel(sound.Cue),sound:sound.Cue,id:sound.Id,enabled:sound.Enabled));
            foreach (var effect in score.Trails)
            {
                marks.Add(new Mark(6,effect.Start,"刀光开始",id:effect.Id + ".start",enabled:effect.Enabled));
                marks.Add(new Mark(6,effect.End,"刀光结束",id:effect.Id + ".end",enabled:effect.Enabled));
            }
            if ((score.CustomHits || score.UseAttackShapes) && MeleeShapeAction)
            {
                marks.RemoveAll(m=>m.Row==2 && !m.Label.StartsWith("模拟", StringComparison.Ordinal));
                foreach(var hit in score.Hits ?? Array.Empty<ActionHitWindow>())
                {
                    string label = score.UseAttackShapes ? hit.Group + " · " : "";
                    marks.Add(new Mark(2,hit.From(settings),label + "攻击开始",id:hit.Id+".start",enabled:hit.Enabled));
                    marks.Add(new Mark(2,hit.Until(settings),label + "攻击结束",id:hit.Id+".end",enabled:hit.Enabled));
                }
            }
        }

        private void BuildLegacyMarks()
        {
            marks.Clear();
            if (Sword)
            {
                var move = (SwordMove)action;
                var s = Shown.Get(move);
                if (move == SwordMove.Spin)
                {
                    float rise = s.ChargeSeconds + PracticeGame.SpinRotationSeconds(s);
                    float land = s.ChargeSeconds + PracticeGame.SpinLandingSeconds(s);
                    marks.Add(new Mark(0, s.ChargeSeconds, "蓄满起转", MarkEdit.SpinCharge));
                    marks.Add(new Mark(1, rise, "起跳"));
                    marks.Add(new Mark(2, land, "落地范围判定"));
                    marks.Add(new Mark(5, land, "落地声", sound:CombatCue.SpinSlam));
                    marks.Add(new Mark(6, land, "环形冲击"));
                    for (float t = s.ChargeSeconds + s.SpinRevolutionSeconds; t < rise; t += s.SpinRevolutionSeconds)
                        marks.Add(new Mark(5, t, "旋转声", sound:CombatCue.SpinTurn, id:"spin.turn." + marks.Count));
                    return;
                }
                bool wave = move == SwordMove.Wave;
                bool projectile = wave || ArrowAction;
                marks.Add(new Mark(0, s.Windup, "起手结束", MarkEdit.Windup));
                marks.Add(new Mark(0, s.Duration, "收招", MarkEdit.End));
                marks.Add(new Mark(1, wave ? s.Windup : s.VisualContact, "刀锋经过", wave ? MarkEdit.Windup : MarkEdit.Contact));
                marks.Add(new Mark(2, s.Windup, projectile ? "发射" : "近战命中检测", MarkEdit.Windup));
                if (!projectile && s.ActiveSeconds > 0) marks.Add(new Mark(2, s.HitEnd, "判定结束", MarkEdit.HitEnd));
                if (s.HasArmor)
                {
                    marks.Add(new Mark(7, s.ArmorFrom, "抵抗打断开始", MarkEdit.ArmorFrom));
                    marks.Add(new Mark(7, s.ArmorUntil, "抵抗打断结束", MarkEdit.ArmorUntil));
                }
                if (s.AllowMoveCancel)
                {
                    marks.Add(new Mark(3, s.Windup + s.CancelDelay, "取消开始", MarkEdit.MoveFrom));
                    marks.Add(new Mark(3, s.Windup + s.CancelWindowEnd, "取消结束", MarkEdit.MoveUntil));
                }
                if (s.AllowAttackChain)
                {
                    marks.Add(new Mark(4, s.Windup + s.ChainFrom, "接招开始", MarkEdit.ChainFrom));
                    marks.Add(new Mark(4, s.Windup + s.ChainUntil, "接招结束", MarkEdit.ChainUntil));
                }
                else marks.Add(new Mark(4, s.Duration, "可自由出招"));
                float pass = wave ? s.Windup : CombatAudioTimeline.BladePassTime(move, s, ShownPresentation);
                marks.Add(new Mark(5, pass, wave ? "剑气释放声" : "挥刀声", wave ? MarkEdit.None : MarkEdit.BladeSound, CombatAudioTimeline.BladeCue(move)));
                if (ShownPresentation.Effects.BladeTrail)
                {
                    Vector2 trail = FighterArt.TrailWindow(move, s);
                    marks.Add(new Mark(6, trail.x, "刀光开始", MarkEdit.TrailOn));
                    marks.Add(new Mark(6, trail.y, "刀光结束", MarkEdit.TrailOff));
                }
                if (wave) marks.Add(new Mark(6, s.Windup, "剑气离刃"));
                return;
            }
            if (Id == "Roll")
            {
                var r = Shown.Motion.Roll;
                marks.Add(new Mark(0, r.Duration, "翻滚结束", MarkEdit.RollEnd));
                marks.Add(new Mark(1, r.StandTime, "起身", MarkEdit.Stand));
                marks.Add(new Mark(2, r.InvulnerableFrom, "无敌开始", MarkEdit.SafeFrom));
                marks.Add(new Mark(2, r.InvulnerableUntil, "无敌结束", MarkEdit.SafeUntil));
                marks.Add(new Mark(4, r.ChainTime, "可接剑招", MarkEdit.RollChain));
                return;
            }
            if (Gun)
            {
                var kind = (GunKind)(action - 5);
                var sequence = GunScore();
                foreach (var m in sequence.Marks)
                {
                    bool shot = m.Label.StartsWith("第", StringComparison.Ordinal);
                    marks.Add(new Mark(shot ? 2 : m.Label.Contains("换弹") || m.Label.Contains("完成") ? 0 : 1, m.Time, m.Label));
                    if (shot)
                    {
                        marks.Add(new Mark(5, m.Time, "枪声", sound:CombatAudioTimeline.ShotCue(kind), id:"sound." + m.Label));
                        marks.Add(new Mark(6, m.Time, "枪口火光", id:"flash." + m.Label));
                    }
                    if (m.Label == "开始换弹")
                    {
                        var phases = ShownPresentation.Audio.ReloadPhases;
                        for (int i = 0; i < 3; i++) marks.Add(new Mark(5, m.Time + Shown.GetGun(kind).ReloadSeconds * phases[i],
                            new[] { "退匣声", "入匣声", "就绪声" }[i], sound:CombatAudioTimeline.ReloadCue(kind, i)));
                    }
                }
                return;
            }
            marks.Add(new Mark(0, 0f, "开始"));
            marks.Add(new Mark(0, Duration(), "结束"));
            if (viewport != null && viewport.HasMotionInputChange(Id))
                marks.Add(new Mark(1, WorkbenchViewport.MotionInputChangeTime, viewport.MotionInputChangeLabel));
            if (Id == "Jump") marks.Add(new Mark(1, Shown.Motion.RiseSeconds, "最高点"));
            if (Id == "DoubleJump") marks.Add(new Mark(1, WorkbenchViewport.SecondJumpTime(Shown.Motion), "二段起跳"));
            if (Id == "ChargeJump") marks.Add(new Mark(1, Shown.Motion.JumpChargeSeconds, "蓄满起跳"));
        }

        private void RestartTimelineAudio()
        {
            PlaybackBounds(out float start, out float end);
            float duration = end - start;
            if (playing && (seconds < start || seconds >= end)) seconds = start;
            if (playing && sounds)
            {
                BuildMarks();
                var cues = new List<(float Time, CombatCue Cue)>();
                foreach (var mark in marks)
                    if (mark.Sound.HasValue && mark.Enabled && (!Sword || ActionScore.Enabled(Shown.Get((SwordMove)action).Score,mark.Row))
                        && mark.Time >= start && mark.Time < end && !mutedRows.Contains(mark.Row))
                        cues.Add((mark.Time - start, mark.Sound.Value));
                WorkbenchPresentation.AuditionTimeline(ShownPresentation, cues, duration, seconds - start, speed);
            }
            else WorkbenchPresentation.StopAudioPreview();
            lastTick = EditorApplication.timeSinceStartup;
        }

        private void EditMark(MarkEdit key, float t)
        {
            Undo.RecordObject(draft, "调整时间轴");
            if (Id == "Roll")
            {
                var r = draft.Data.Motion.Roll;
                switch (key)
                {
                    case MarkEdit.RollEnd: r.Duration = Mathf.Clamp(t,.24f,1f); break;
                    case MarkEdit.SafeFrom: r.InvulnerableFrom = Mathf.Min(t,r.InvulnerableUntil); break;
                    case MarkEdit.SafeUntil: r.InvulnerableUntil = Mathf.Max(t,r.InvulnerableFrom); break;
                    case MarkEdit.Stand:
                    case MarkEdit.RollChain:
                        if (!r.CustomRecovery) { r.StandAt = r.StandTime; r.ChainAt = r.Duration; r.CustomRecovery = true; }
                        if (key == MarkEdit.Stand) r.StandAt = t; else r.ChainAt = t;
                        break;
                }
                draft.Data.Motion.Roll = r.Clamped();
            }
            else if (Sword)
            {
                var move = (SwordMove)action;
                var s = draft.Data.Get(move);
                float offset = Mathf.Clamp(t - s.Windup, 0, s.Recovery);
                switch (key)
                {
                    case MarkEdit.Windup: s.Windup = t; break;
                    case MarkEdit.End:
                        if(s.Score!=null && t<s.Duration-.00001f && s.Score.Duration(s.Windup+.03f,s.VisualContact,s.Windup)>t)
                        {status="后方仍有动作内容，请先移动、缩短或停用这些内容";return;}
                        s.Recovery = t - s.Windup; break;
                    case MarkEdit.Contact: s.PoseOffset = t - s.Windup; break;
                    case MarkEdit.MoveFrom: s.CancelDelay = Mathf.Min(offset,s.CancelEnd); break;
                    case MarkEdit.MoveUntil: s.CancelEnd = Mathf.Max(offset,s.CancelDelay); break;
                    case MarkEdit.ChainFrom: s.ChainFrom = Mathf.Min(offset,s.ChainUntil); break;
                    case MarkEdit.ChainUntil: s.ChainUntil = Mathf.Max(offset,s.ChainFrom); break;
                    case MarkEdit.HitEnd: s.ActiveSeconds = offset; break;
                    case MarkEdit.ArmorFrom: s.ArmorFrom = Mathf.Min(t, s.ArmorUntil); break;
                    case MarkEdit.ArmorUntil: s.ArmorUntil = Mathf.Max(t, s.ArmorFrom); break;
                    case MarkEdit.BladeSound: s.CustomSoundTime = true; s.SoundOffset = t - s.VisualContact; break;
                    case MarkEdit.TrailOn:
                    case MarkEdit.TrailOff:
                        var window = FighterArt.TrailWindow(move, s);
                        float contact = move == SwordMove.Wave ? s.Windup : s.VisualContact;
                        s.CustomTrailWindow = true;
                        s.TrailLead = contact - (key == MarkEdit.TrailOn ? t : window.x);
                        s.TrailLinger = (key == MarkEdit.TrailOff ? t : window.y) - contact;
                        break;
                    case MarkEdit.SpinCharge: s.ChargeSeconds = t; break;
                }
                draft.Data.Set(move,s);
            }
            status = "已更新时间轴";
        }
    }
}
