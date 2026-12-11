using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public sealed class ActionBoneKey
    {
        public float Time;
        public Vector3 Position, Euler;
        public PoseInterpolation Interpolation;
    }

    [Serializable]
    public sealed class ActionBoneTrack
    {
        public string Path;
        public ActionBoneKey[] Keys = Array.Empty<ActionBoneKey>();

        public bool TrySample(float time, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            ActionBoneKey previous = null, next = null;
            if (Keys == null) return false;
            foreach (var key in Keys)
            {
                if (key == null) continue;
                if (key.Time <= time && (previous == null || key.Time >= previous.Time)) previous = key;
                if (key.Time > time && (next == null || key.Time < next.Time)) next = key;
            }
            if (previous == null) return false;
            float t = next != null && previous.Interpolation != PoseInterpolation.Hold
                ? Mathf.InverseLerp(previous.Time, next.Time, time) : 0f;
            if (previous.Interpolation == PoseInterpolation.Smooth) t = Mathf.SmoothStep(0f, 1f, t);
            position = next == null ? previous.Position : Vector3.Lerp(previous.Position, next.Position, t);
            rotation = next == null ? Quaternion.Euler(previous.Euler)
                : Quaternion.Slerp(Quaternion.Euler(previous.Euler), Quaternion.Euler(next.Euler), t);
            return true;
        }
    }
}
