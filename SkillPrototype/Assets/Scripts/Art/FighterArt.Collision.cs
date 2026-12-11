using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal Transform CollisionAnchor(string anchor)
        {
            if (string.IsNullOrEmpty(anchor) || anchor == "Weapon") return trajectoryWeapon ? trajectoryWeapon : SocketTransform(VisualSocket.Weapon);
            if (anchor == "Root") return transform;
            if (Enum.TryParse<VisualSocket>(anchor, out var socket) && Enum.IsDefined(typeof(VisualSocket), socket))
                return SocketTransform(socket);
            _ = PoseBones;
            return poseBoneByKey.TryGetValue(anchor, out Transform joint) ? joint : null;
        }

        internal void SampleCollisionPose(float time, SwordMove move, SlashSettings authored, ActionVisuals visuals)
        {
            RestoreGraphBlend();
            RestoreBoneOffsets();
            RestoreAnimationGraphClip();
            float contact = authored.VisualContact;
            PoseGraphInput(new GraphPoseInput
            {
                Elapsed = time, Windup = contact, Recovery = authored.Duration - contact, Attacking = true,
                Move = move, WaveOffset = authored.PoseOffset, Settings = authored, Visuals = visuals, VisualTime = time
            }, 0f, null, false);
            PrepareTrajectoryWeapon(authored.Score);
            SyncEquipment();
            if (visuals != null)
            {
                int frame = ActionVisuals.Frame(time);
                foreach (var obj in visuals.Objects)
                {
                    if (obj.Target != VisualTarget.Model || obj.Socket != VisualSocket.RightHand ||
                        !obj.Visible(frame) || !attachments.TryGetValue(obj.Id, out var attachment) ||
                        !attachment.Instance || attachment.Particles.Length != 0) continue;
                    Transform model = attachment.Instance.transform;
                    SetAttachmentPose(obj, model, CurrentAdjustment, true);
                    MarkTrajectoryAttachment(obj, model);
                }
            }
            ApplyBladeTrajectory(authored.Score?.WeaponTrajectory, time);
        }
    }
}
