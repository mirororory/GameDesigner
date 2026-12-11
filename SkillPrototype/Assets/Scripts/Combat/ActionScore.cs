using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public sealed class ActionRow
    {
        public bool Enabled = true;
    }

    [Serializable]
    public sealed class ActionSound
    {
        public string Id = Guid.NewGuid().ToString("N");
        public bool Enabled = true, FollowContact = true;
        public float Time;
        public CombatCue Cue;
        public float At(SlashSettings settings) => Mathf.Max(0f, Time + (FollowContact ? settings.VisualContact : 0f));
    }

    public enum PoseInterpolation { Smooth, Linear, Hold, Bezier }

    [Serializable]
    public struct RigAdjustment
    {
        public Vector3 Hips, ChestEuler, HeadEuler, RightHand, LeftHand, LeftFoot, RightFoot, WeaponEuler;
        public Vector3 RightWristEuler, GripEuler, GripOffset;
        public Vector3 HeadOffset, LeftHandEuler, LeftFootEuler, RightFootEuler;
        public Vector3 RightShoulder, LeftShoulder, RightElbow, LeftElbow, RightKnee, LeftKnee, RightUpperEuler, LeftUpperEuler, RightLowerEuler, LeftLowerEuler, RightThighEuler, LeftThighEuler, RightShinEuler, LeftShinEuler;
        public static RigAdjustment Lerp(RigAdjustment a, RigAdjustment b, float t) => new RigAdjustment
        {
            Hips = Vector3.Lerp(a.Hips, b.Hips, t),
            ChestEuler = Vector3.Lerp(a.ChestEuler, b.ChestEuler, t),
            HeadEuler = Vector3.Lerp(a.HeadEuler, b.HeadEuler, t),
            RightHand = Vector3.Lerp(a.RightHand, b.RightHand, t),
            LeftHand = Vector3.Lerp(a.LeftHand, b.LeftHand, t),
            LeftFoot = Vector3.Lerp(a.LeftFoot, b.LeftFoot, t),
            RightFoot = Vector3.Lerp(a.RightFoot, b.RightFoot, t),
            WeaponEuler = Vector3.Lerp(a.WeaponEuler, b.WeaponEuler, t),
            RightWristEuler = Quaternion.Slerp(Quaternion.Euler(a.RightWristEuler), Quaternion.Euler(b.RightWristEuler), t).eulerAngles,
            GripEuler = Quaternion.Slerp(Quaternion.Euler(a.GripEuler), Quaternion.Euler(b.GripEuler), t).eulerAngles,
            GripOffset = Vector3.Lerp(a.GripOffset, b.GripOffset, t),
            HeadOffset = Vector3.Lerp(a.HeadOffset, b.HeadOffset, t),
            LeftHandEuler = Vector3.Lerp(a.LeftHandEuler, b.LeftHandEuler, t),
            LeftFootEuler = Vector3.Lerp(a.LeftFootEuler, b.LeftFootEuler, t),
            RightFootEuler = Vector3.Lerp(a.RightFootEuler, b.RightFootEuler, t),
            RightShoulder = Vector3.Lerp(a.RightShoulder, b.RightShoulder, t),
            LeftShoulder = Vector3.Lerp(a.LeftShoulder, b.LeftShoulder, t),
            RightElbow = Vector3.Lerp(a.RightElbow, b.RightElbow, t),
            LeftElbow = Vector3.Lerp(a.LeftElbow, b.LeftElbow, t),
            RightKnee = Vector3.Lerp(a.RightKnee, b.RightKnee, t),
            LeftKnee = Vector3.Lerp(a.LeftKnee, b.LeftKnee, t),
            RightUpperEuler = Vector3.Lerp(a.RightUpperEuler, b.RightUpperEuler, t),
            LeftUpperEuler = Vector3.Lerp(a.LeftUpperEuler, b.LeftUpperEuler, t),
            RightLowerEuler = Vector3.Lerp(a.RightLowerEuler, b.RightLowerEuler, t),
            LeftLowerEuler = Vector3.Lerp(a.LeftLowerEuler, b.LeftLowerEuler, t),
            RightThighEuler = Vector3.Lerp(a.RightThighEuler, b.RightThighEuler, t),
            LeftThighEuler = Vector3.Lerp(a.LeftThighEuler, b.LeftThighEuler, t),
            RightShinEuler = Vector3.Lerp(a.RightShinEuler, b.RightShinEuler, t),
            LeftShinEuler = Vector3.Lerp(a.LeftShinEuler, b.LeftShinEuler, t)
        };
    }

    [Serializable]
    public sealed class ActionPoseKey
    {
        public string Id = Guid.NewGuid().ToString("N");
        public bool Enabled = true;
        public float Time;
        public PoseInterpolation Interpolation;
        public Vector3 HandInTangent, HandOutTangent;
        public RigAdjustment Pose;
    }

    [Serializable]
    public sealed class ActionEffectWindow
    {
        public string Id = Guid.NewGuid().ToString("N");
        public bool Enabled = true;
        public float Start, End;
    }

    [Serializable]
    public sealed class ActionHitWindow
    {
        public string Id = Guid.NewGuid().ToString("N"), Group = "第一刀";
        public bool Enabled = true, FollowContact = true;
        public float Start, End;
        public CombatShape[] AttackShapes = Array.Empty<CombatShape>();
        public float From(SlashSettings s) => Start + (FollowContact ? s.Windup : 0f);
        public float Until(SlashSettings s) => End + (FollowContact ? s.Windup : 0f);
    }

    [Serializable]
    public sealed class ActionHurtboxWindow
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string HurtboxId;
        public bool Enabled = true;
        public float Start, End;
    }

    [Serializable]
    public sealed class ActionScore
    {
        public ActionRow[] Rows = { new ActionRow(), new ActionRow(), new ActionRow(), new ActionRow(),
            new ActionRow(), new ActionRow(), new ActionRow(), new ActionRow() };
        public ActionSound[] Sounds = Array.Empty<ActionSound>();
        public ActionPoseKey[] Poses = Array.Empty<ActionPoseKey>();
        public ActionEffectWindow[] Trails = Array.Empty<ActionEffectWindow>();
        public bool CustomHits;
        public bool UseAttackShapes;
        public ActionHitWindow[] Hits = Array.Empty<ActionHitWindow>();
        public ActionHurtboxWindow[] HurtboxWindows = Array.Empty<ActionHurtboxWindow>();
        public float ContentEnd;
        public BladeTrajectory WeaponTrajectory;
        public WeaponMarkers WeaponMarkers;
        public ActionBoneTrack[] BoneTracks = Array.Empty<ActionBoneTrack>();
        public ActionGameplayEvent[] GameplayEvents = Array.Empty<ActionGameplayEvent>();

        public bool RowEnabled(int row) => Rows == null || row >= Rows.Length || Rows[row] == null || Rows[row].Enabled;
        public static bool Enabled(ActionScore score, int row) => score == null || score.RowEnabled(row);
        public float Duration(float minimum, float contact, float windup)
        {
            float result = Mathf.Max(minimum, ContentEnd);
            foreach (var key in Poses) if (key.Enabled) result = Mathf.Max(result, key.Time);
            foreach (var trail in Trails) if (trail.Enabled) result = Mathf.Max(result, trail.End);
            foreach (var sound in Sounds) if (sound.Enabled) result = Mathf.Max(result, sound.Time + (sound.FollowContact ? contact : 0f) + .01f);
            if (Hits != null) foreach (var hit in Hits)
                if (hit != null && hit.Enabled) result = Mathf.Max(result, hit.End + (hit.FollowContact ? windup : 0f));
            if (HurtboxWindows != null) foreach (var window in HurtboxWindows)
                if (window != null && window.Enabled && float.IsFinite(window.End)) result = Mathf.Max(result, window.End);
            if (WeaponTrajectory != null && WeaponTrajectory.Enabled) result = Mathf.Max(result, WeaponTrajectory.End);
            result = BoneEnd(result);
            return GameplayEnd(result, windup);
        }

        internal float GameplayEnd(float result, float windup)
        {
            if (GameplayEvents != null) foreach (var entry in GameplayEvents)
                if (entry != null && entry.Enabled && float.IsFinite(entry.Time) && float.IsFinite(entry.Duration))
                    result = Mathf.Max(result, entry.Start(windup) + Mathf.Max(0f, entry.Duration));
            return result;
        }

        internal float BoneEnd(float minimum)
        {
            if (BoneTracks != null) foreach (var track in BoneTracks)
                if (track?.Keys != null) foreach (var key in track.Keys)
                    if (key != null) minimum = Mathf.Max(minimum, key.Time);
            return minimum;
        }

        public RigAdjustment SamplePose(float time)
        {
            if (!RowEnabled(1)) return default;
            ActionPoseKey before = null, after = null;
            foreach (var key in Poses)
            {
                if (!key.Enabled) continue;
                if (key.Time <= time && (before == null || key.Time > before.Time)) before = key;
                if (key.Time > time && (after == null || key.Time < after.Time)) after = key;
            }
            if (before == null) return default;
            if (after == null || before.Interpolation == PoseInterpolation.Hold) return before.Pose;
            float t = Mathf.InverseLerp(before.Time, after.Time, time);
            if (before.Interpolation == PoseInterpolation.Smooth) t = Mathf.SmoothStep(0, 1, t);
            var pose = RigAdjustment.Lerp(before.Pose, after.Pose, t);
            if (before.Interpolation == PoseInterpolation.Bezier)
            {
                float u = 1f - t;
                pose.RightHand = u * u * u * before.Pose.RightHand + 3 * u * u * t * (before.Pose.RightHand + before.HandOutTangent)
                    + 3 * u * t * t * (after.Pose.RightHand + after.HandInTangent) + t * t * t * after.Pose.RightHand;
            }
            return pose;
        }

        public bool TrailAt(float time)
        {
            if (!RowEnabled(6)) return false;
            foreach (var window in Trails)
                if (window.Enabled && time >= window.Start && time < window.End) return true;
            return false;
        }

        public static ActionScore FromLegacy(SwordMove move, SlashSettings settings, CombatPresentation presentation)
        {
            var score = new ActionScore();
            if (move != SwordMove.Spin && move != SwordMove.Wave)
                score.Sounds = new[] { new ActionSound { Cue = CombatAudioTimeline.BladeCue(move), Time =
                    CombatAudioTimeline.BladePassTime(move,settings,presentation) - settings.VisualContact } };
            Vector2 trail = FighterArt.TrailWindow(move, settings);
            score.Trails = new[] { new ActionEffectWindow { Start = trail.x, End = trail.y } };
            return score;
        }
    }
}
