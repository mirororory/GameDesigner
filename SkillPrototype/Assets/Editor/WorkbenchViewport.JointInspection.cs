using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        internal bool JointInspection;
        internal IReadOnlyList<WorkbenchTrialRecord> ReceiptEffectContacts;
        private bool showSkeleton, showCollision = true, showHitWindow = true, showProjectile = true;
        private readonly LineRenderer[] flightGuides = new LineRenderer[3];
        private readonly Dictionary<string, Vector2> projectedBones = new Dictionary<string, Vector2>();
        private string inspectionGeometry, inspectionWindow;

        private void DrawJointGuideToggles(Rect row)
        {
            row.width /= 4f;
            showSkeleton = GUI.Toggle(row, showSkeleton, "骨架", EditorStyles.toolbarButton);
            row.x += row.width;
            showCollision = GUI.Toggle(row, showCollision, "近战碰撞体", EditorStyles.toolbarButton);
            row.x += row.width;
            showHitWindow = GUI.Toggle(row, showHitWindow, "命中窗口", EditorStyles.toolbarButton);
            row.x += row.width;
            showProjectile = GUI.Toggle(row, showProjectile, "弹体轨迹", EditorStyles.toolbarButton);
        }

        private void SampleReceiptContacts(float seconds)
        {
            fighter.EffectContacts.Clear();
            EffectPreviewContact = default;
            foreach (var receipt in ReceiptEffectContacts)
            {
                float time = ActionVisuals.Frame(receipt.TimelineSeconds) / 60f;
                if (time > seconds) continue;
                var local = receipt.TargetLocal;
                var point = new Vector3(local.x, receipt.TargetPosition.y, local.y);
                var contact = new WorkbenchEffectContact(time, point, fighter.transform.forward, identity: receipt.Sequence);
                fighter.EffectContacts.Add(contact);
                EffectPreviewContact = contact;
            }
            fighter.VisualContact = EffectPreviewContact;
        }

        private void UpdateJointGuides(bool sword, SwordMove move, PracticeSettingsData data, float seconds)
        {
            var flight = game.WorkbenchFlightGuide;
            bool drawFlight = JointInspection && showProjectile && sword && flight.HasValue;
            for (int i = 0; i < flightGuides.Length; i++)
            {
                if (drawFlight && !flightGuides[i])
                    flightGuides[i] = NewGuide(game.transform, "Projectile path", ShotColor, i == 0 ? .028f : .013f, 2, false);
                var line = flightGuides[i];
                if (!line) continue;
                line.enabled = drawFlight;
                if (!drawFlight) continue;
                var path = flight.Value;
                Vector3 side = Vector3.Cross(Vector3.up, (path.To - path.From).normalized);
                Vector3 offset = side * (i == 0 ? 0f : i == 1 ? -path.HalfWidth : path.HalfWidth);
                line.SetPosition(0, path.From + offset);
                line.SetPosition(1, path.To + offset);
            }
            inspectionGeometry = inspectionWindow = null;
            if (!JointInspection || !sword) return;

            bool projectile = move == SwordMove.Wave || game.WorkbenchPreviewArrow;
            var settings = data.Get(move);
            if (showCollision && !projectile && settings.Score?.UseAttackShapes != true)
                inspectionGeometry = game.WorkbenchMeleeOverlap() ? "预览几何 · 重叠" : "预览几何 · 未重叠";
            if (!showHitWindow) return;

            int frame = ActionVisuals.Frame(seconds);
            if (!ActionScore.Enabled(settings.Score, 2)) inspectionWindow = "命中轨已停用";
            else if (projectile)
                inspectionWindow = $"发射帧 {ActionVisuals.Frame(settings.Windup)}f";
            else if (move == SwordMove.Spin)
                inspectionWindow = $"落地判定 {ActionVisuals.Frame(settings.ChargeSeconds + PracticeGame.SpinLandingSeconds(settings))}f";
            else if (settings.Score?.CustomHits == true || settings.Score?.UseAttackShapes == true)
            {
                inspectionWindow = "命中窗口 · 当前关闭";
                foreach (var hit in settings.Score.Hits ?? System.Array.Empty<ActionHitWindow>())
                {
                    if (!hit.Enabled) continue;
                    int first = ActionVisuals.Frame(hit.From(settings));
                    int end = Mathf.Max(first + 1, ActionVisuals.Frame(hit.Until(settings)));
                    if (frame < first || frame >= end) continue;
                    inspectionWindow = $"命中窗口 · [{first}, {end})f";
                    break;
                }
            }
            else
            {
                int first = ActionVisuals.Frame(settings.Windup);
                int end = Mathf.Max(first + 1, ActionVisuals.Frame(settings.HitEnd));
                inspectionWindow = $"命中窗口 · [{first}, {end})f · {(frame >= first && frame < end ? "已开" : "已关")}";
            }
        }

        private void DrawJointGuides(Rect view)
        {
            if (showSkeleton)
            {
                projectedBones.Clear();
                Handles.BeginGUI();
                Color previous = Handles.color;
                Handles.color = new Color(.53f, .88f, .98f);
                foreach (var bone in PoseBones)
                {
                    if (!bone.Joint) continue;
                    Vector2 point = Project(view, bone.Joint.position);
                    projectedBones[bone.Key] = point;
                    if (view.Contains(point) && !string.IsNullOrEmpty(bone.Parent) &&
                        projectedBones.TryGetValue(bone.Parent, out var parent) && view.Contains(parent))
                        Handles.DrawLine(parent, point, 2f);
                }
                Handles.color = previous;
                Handles.EndGUI();
            }
            if (view.width < 140f) return;
            var label = new Rect(view.x + 8f, view.y + 4f, view.width - 16f, 18f);
            if (inspectionGeometry != null)
            {
                GUI.Label(label, inspectionGeometry, EditorStyles.whiteMiniLabel);
                label.y += label.height;
            }
            if (inspectionWindow != null) GUI.Label(label, inspectionWindow, EditorStyles.whiteMiniLabel);
        }

        internal void VerifyJointReceiptSampling()
        {
            int health = game.Health;
            int records = game.WorkbenchRecords.Count;
            ReceiptEffectContacts = new[] { new WorkbenchTrialRecord
            {
                Sequence = 17, SettledHit = true, TimelineSeconds = 8.2f / 60f, TrialSeconds = 2.3f, TargetId = "木桩"
            } };
            try
            {
                SampleReceiptContacts(8 / 60f);
                Verify(EffectPreviewContact.Valid && !EffectPreviewContact.Simulated && EffectPreviewContact.Identity == 17,
                    "Recorded contacts use the stored local timeline frame and sequence");
                SampleReceiptContacts(7 / 60f);
                Verify(!EffectPreviewContact.Valid && fighter.EffectContacts.Count == 0,
                    "Seeking before the receipt clears the sampled contact");
                Verify(game.Health == health && game.WorkbenchRecords.Count == records,
                    "Sampling a receipt does not run damage settlement");
            }
            finally { ReceiptEffectContacts = null; }
        }
    }
}
