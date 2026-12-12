using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum VisualTarget { Model, EquippedWeapon, Character, BladeTrail, Effect, PracticeTarget }
    public enum VisualSocket { RightHand, LeftHand, Head, Body, Ground, Contact, Muzzle, Weapon }

    [Serializable]
    public sealed class FrameSpan
    {
        public int First, End;
        public bool Contains(int frame) => frame >= First && frame < End;
    }

    [Serializable]
    public sealed class VisualAttachment
    {
        public string Id = Guid.NewGuid().ToString("N"), Name;
        public GameObject Model;
        public VisualTarget Target;
        public VisualSocket Socket;
        public BuiltinWorkbenchEffect BuiltinEffect;
        public WorkbenchEffectTrigger EffectTrigger;
        public WorkbenchEffectPlayback EffectPlayback;
        public bool EffectEnabled = true;
        public float EffectDuration = .5f;
        public Vector3 Position, Euler, Pivot, Scale = Vector3.one;
        public WeaponMarkers Markers;
        public List<FrameSpan> Windows = new List<FrameSpan>();
        public bool Visible(int frame)
        {
            if (Windows == null || Windows.Count == 0) return true;
            foreach (var span in Windows) if (span.Contains(frame)) return true;
            return false;
        }
        public Vector3 LocalOrigin => Position - Quaternion.Euler(Euler) * Vector3.Scale(Pivot, Scale);
    }

    [Serializable]
    public sealed class VisualClip
    {
        public string Id = Guid.NewGuid().ToString("N");
        public AnimationClip Animation;
        public AudioClip Sound;
        public int First;
        public float Length => Animation ? Animation.length : Sound ? Sound.length : 0;
    }

    [Serializable]
    public sealed class VisualGroup
    {
        public List<string> Members = new List<string>();
    }

    [Serializable]
    public sealed class ActionVisuals
    {
        public string Key;
        public List<VisualAttachment> Objects = new List<VisualAttachment>();
        public List<LimbContactTrack> Contacts = new List<LimbContactTrack>();
        public List<VisualClip> Clips = new List<VisualClip>();
        public List<VisualGroup> Groups = new List<VisualGroup>();
        public ActionScore Pose = new ActionScore();
        internal bool ReplacesEffect(BuiltinWorkbenchEffect effect)
        {
            foreach (var item in Objects)
            {
                if (item.Target != VisualTarget.Effect || !item.EffectEnabled) continue;
                if (item.BuiltinEffect == effect) return true;
                if (!item.Model) continue;
                foreach (var component in item.Model.GetComponentsInChildren<WorkbenchBuiltinEffect>(true))
                    if (component.Effect == effect && component.enabled) return true;
            }
            return false;
        }
        internal float EffectEnd()
        {
            int end = 0;
            foreach (var item in Objects)
                if (item.Target == VisualTarget.Effect && item.EffectEnabled)
                    foreach (var span in item.Windows) end = Mathf.Max(end, span.End);
            return Pose.BoneEnd(end / 60f);
        }
        public static int Frame(float time) => Mathf.Max(0, Mathf.FloorToInt(time * 60f + .0001f));
        public float ContentEnd()
        {
            int end = 0;
            foreach (var obj in Objects)
                foreach (var span in obj.Windows) end = Mathf.Max(end, span.End);
            foreach (var clip in Clips) end = Mathf.Max(end, clip.First + Mathf.CeilToInt(clip.Length * 60));
            if (Contacts != null) foreach (var track in Contacts) end=Mathf.Max(end,track.End);
            foreach (var key in Pose.Poses) end = Mathf.Max(end, Mathf.CeilToInt(key.Time * 60));
            return end / 60f;
        }
    }
}
