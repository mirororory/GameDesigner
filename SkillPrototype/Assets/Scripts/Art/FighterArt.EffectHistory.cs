using System.Collections.Generic;
using UnityEngine;
using EffectPose = UnityEngine.Pose;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private struct EffectPoseFrame
        {
            internal float Time;
            internal EffectAnchor RightHand, LeftHand, Head, Body, Muzzle, Weapon, Ground;

            internal EffectAnchor For(VisualSocket socket) => socket switch
            {
                VisualSocket.RightHand => RightHand,
                VisualSocket.LeftHand => LeftHand,
                VisualSocket.Head => Head,
                VisualSocket.Body => Body,
                VisualSocket.Muzzle => Muzzle,
                VisualSocket.Weapon => Weapon,
                _ => Ground
            };
        }

        private readonly struct EffectAnchor
        {
            internal readonly Vector3 Position, Scale;
            internal readonly Quaternion Rotation;
            internal EffectAnchor(Vector3 position, Quaternion rotation, Vector3 scale)
            {
                Position = position;
                Rotation = rotation;
                Scale = scale;
            }
        }

        private readonly List<EffectPoseFrame> effectHistory = new List<EffectPoseFrame>();

        internal void ClearEffectHistory() => effectHistory.Clear();

        internal int FirstEffectHistoryFrame(int frame)
        {
            int first = int.MaxValue;
            if (VisualSequence == null) return first;
            foreach (var layer in VisualSequence.Objects)
            {
                if (layer.Target != VisualTarget.Effect || !layer.EffectEnabled || !layer.Model) continue;
                int start = int.MaxValue;
                foreach (var span in layer.Windows)
                    if (span.Contains(frame)) start = Mathf.Min(span.First, start);
                if (start >= first) continue;
                foreach (var system in layer.Model.GetComponentsInChildren<ParticleSystem>(true))
                    if (WorkbenchEffectInstance.UsesHistory(system))
                    {
                        first = start;
                        break;
                    }
            }
            return first;
        }

        internal void CaptureEffectPose()
        {
            EffectAnchor At(VisualSocket socket)
            {
                var target = SocketTransform(socket);
                return new EffectAnchor(target.position, target.rotation, target.lossyScale);
            }
            int count = effectHistory.Count;
            if (count != 0 && VisualTime < effectHistory[count - 1].Time)
            {
                effectHistory.Clear();
                count = 0;
            }
            Vector3 floor = transform.position;
            floor.y = 0f;
            var frame = new EffectPoseFrame
            {
                Time = VisualTime,
                RightHand = At(VisualSocket.RightHand), LeftHand = At(VisualSocket.LeftHand),
                Head = At(VisualSocket.Head), Body = At(VisualSocket.Body), Muzzle = At(VisualSocket.Muzzle),
                Weapon = At(VisualSocket.Weapon), Ground = new EffectAnchor(floor, Quaternion.Euler(0, transform.eulerAngles.y, 0), Vector3.one)
            };
            if (count != 0 && Mathf.Abs(effectHistory[count - 1].Time - VisualTime) < .00001f)
                effectHistory[count - 1] = frame;
            else effectHistory.Add(frame);
        }

        private EffectPose HistoricalEffectPose(float time, VisualAttachment layer)
        {
            int lo = 0, hi = effectHistory.Count - 1;
            while (hi - lo > 1)
            {
                int middle = (lo + hi) / 2;
                if (effectHistory[middle].Time < time) lo = middle;
                else hi = middle;
            }
            var from = effectHistory[lo];
            var until = effectHistory[hi];
            float blend = Mathf.InverseLerp(from.Time, until.Time, time);
            EffectAnchor start = from.For(layer.Socket), end = until.For(layer.Socket);
            Quaternion rotation = Quaternion.Slerp(start.Rotation, end.Rotation, blend);
            Vector3 position = Vector3.Lerp(start.Position, end.Position, blend);
            Vector3 scale = Vector3.Lerp(start.Scale, end.Scale, blend);
            return new EffectPose(position + rotation * Vector3.Scale(layer.LocalOrigin, scale), rotation * Quaternion.Euler(layer.Euler));
        }
    }
}
