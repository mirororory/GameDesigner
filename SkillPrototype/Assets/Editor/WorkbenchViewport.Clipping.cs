using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        internal readonly struct ClipInterval
        {
            internal readonly string Source, Target, Key;
            internal readonly int First, End, PeakFrame;
            internal readonly float Depth;

            internal ClipInterval(string source, string target, string key, int first, int end, int peakFrame, float depth)
            {
                Source = source; Target = target; Key = key;
                First = first; End = end; PeakFrame = peakFrame; Depth = depth;
            }
        }

        internal ClipInterval[] ClippingResults { get; private set; } = Array.Empty<ClipInterval>();
        internal string ClippingReport { get; private set; }
        private (int first, int end, LevelLayoutData layout, string level, HashSet<string> ignore)? pendingClipScan;

        internal void ScanClipping(int first, int end, LevelLayout level, string[] ignore = null)
        {
            pendingClipScan = (first, end, level ? WorkbenchDocumentStore.Edit(level).Data.Copy() : null,
                level ? level.name : "", new HashSet<string>(ignore ?? Array.Empty<string>(), StringComparer.Ordinal));
            ClippingResults = Array.Empty<ClipInterval>();
            ClippingReport = "正在采样碰撞代理…";
        }

        private void CompleteClippingScan(PracticeSettingsData data, string action, GunKind gun, bool sword,
            SwordMove move, GunPreviewOptions options, Vector3 direction, Vector3 target, float charge)
        {
            if (!pendingClipScan.HasValue) return;
            var scan = pendingClipScan.Value;
            pendingClipScan = null;
            var attack = sword ? data.Get(move).Score?.Hits?.Where(w => w != null && w.Enabled)
                .SelectMany(w => w.AttackShapes ?? Array.Empty<CombatShape>())
                .Where(s => !s.Disabled && s.Validate(out _)).GroupBy(s => s.Id).Select(g => g.First()).ToArray() : null;
            if (attack == null || attack.Length == 0)
            {
                ClippingReport = "给动作添加至少一个攻击体作为武器检查代理。";
                return;
            }

            var elements = scan.layout?.Elements ?? Array.Empty<LevelElement>();
            var spawn = Array.Find(elements, e => e.Kind == LevelElementKind.PlayerSpawn);
            var toPreview = Quaternion.Inverse(spawn.Orientation);
            var environmentShapes = elements.Where(e => e.IsSolid).Select(e =>
            {
                var shape = new CombatShape { Kind = CombatShapeKind.Box, Size = e.Size };
                return (e.DisplayName, new CombatShapePose(shape, toPreview * (e.Centre - spawn.Position),
                    toPreview * e.Orientation), e.Id);
            }).ToArray();
            var body = spawn.OverrideCollision && spawn.ActorCollision.Enabled
                ? spawn.ActorCollision.Hurtboxes ?? Array.Empty<CombatShape>()
                : new[]
                {
                    new CombatShape { Id = "torso", Label = "躯干代理", Anchor = "Root", Kind = CombatShapeKind.Capsule,
                        Center = new Vector3(0f, .91f, 0f), Radius = .20f, Height = .92f },
                    new CombatShape { Id = "head", Label = "头部代理", Anchor = "Head", Kind = CombatShapeKind.Sphere,
                        Radius = .14f }
                };
            var ownBody = body.Where(s => !s.Disabled && s.Validate(out _) &&
                s.Anchor != "RightHand" && s.Anchor != "LeftHand" && s.Anchor != "Weapon").ToArray();
            var rows = new List<ClipInterval>();
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            int scannedEnd = scan.first;
            bool showProgress = !Application.isBatchMode && scan.end - scan.first > 120;
            // Probe colliders live only in the isolated preview scene.
            var probes = new GameObject("穿模检查代理") { hideFlags = HideFlags.HideAndDontSave };
            renderer.AddSingleGO(probes);
            try
            {
                var a = new ClipProbe(probes);
                var b = new ClipProbe(probes);
                for (int frame = scan.first; frame < scan.end; frame++)
                {
                    if (showProgress && (frame - scan.first) % 32 == 0 &&
                        EditorUtility.DisplayCancelableProgressBar("扫描穿模", $"采样 {frame}f",
                            (frame - scan.first) / (float)(scan.end - scan.first))) break;
                    scannedEnd = frame + 1;
                    SampleTake(data, action, gun, sword, move, options, direction, target, charge, frame / 60f, false);
                    foreach (var shape in attack)
                    {
                        var anchor = fighter.CollisionAnchor(shape.Anchor);
                        if (!anchor) continue;
                        var pose = new CombatShapePose(shape, anchor);
                        var collider = a.Configure(pose);
                        for (int index = 0; index < environmentShapes.Length; index++)
                        {
                            var other = environmentShapes[index];
                            Check(other.Item1, "level:" + scan.level + "/" + other.Id, other.Item2);
                        }
                        foreach (var volume in ownBody)
                        {
                            var bone = fighter.CollisionAnchor(string.IsNullOrEmpty(volume.Anchor) ? "Root" : volume.Anchor);
                            if (bone) Check(volume.DisplayName, "body:" + volume.Id, new CombatShapePose(volume, bone));
                        }

                        void Check(string label, string id, CombatShapePose other)
                        {
                            string key = shape.Id + "|" + id;
                            if (scan.ignore.Contains(key)) return;
                            if (!Physics.ComputePenetration(collider, pose.Center, pose.Rotation, b.Configure(other),
                                other.Center, other.Rotation, out _, out float depth) || depth < .02f) return;
                            if (last.TryGetValue(key, out int previous) && rows[previous].End == frame)
                            {
                                var existing = rows[previous];
                                rows[previous] = new ClipInterval(existing.Source, label, key, existing.First, frame + 1,
                                    depth > existing.Depth ? frame : existing.PeakFrame, Mathf.Max(existing.Depth, depth));
                            }
                            else
                            {
                                last[key] = rows.Count;
                                rows.Add(new ClipInterval(shape.DisplayName, label, key, frame, frame + 1, frame, depth));
                            }
                        }
                    }
                }
            }
            finally
            {
                if (showProgress) EditorUtility.ClearProgressBar();
                UnityEngine.Object.DestroyImmediate(probes);
            }
            ClippingResults = rows.OrderBy(row => row.First).ThenByDescending(row => row.Depth).ToArray();
            ClippingReport = $"{(scannedEnd < scan.end ? "已取消，保留" : "扫描")} [{scan.first}, {scannedEnd})f · {ClippingResults.Length} 段超过 2 cm 的重叠" +
                (string.IsNullOrEmpty(scan.level) ? " · 角色代理" : $" · {scan.level}（以玩家出生点对齐）");
        }

        private sealed class ClipProbe
        {
            private readonly SphereCollider sphere;
            private readonly CapsuleCollider capsule;
            private readonly BoxCollider box;

            internal ClipProbe(GameObject root)
            {
                sphere = root.AddComponent<SphereCollider>();
                capsule = root.AddComponent<CapsuleCollider>();
                box = root.AddComponent<BoxCollider>();
                sphere.isTrigger = capsule.isTrigger = box.isTrigger = true;
            }

            internal Collider Configure(CombatShapePose pose)
            {
                switch (pose.Kind)
                {
                    case CombatShapeKind.Sphere:
                        sphere.radius = pose.Radius;
                        return sphere;
                    case CombatShapeKind.Capsule:
                        capsule.radius = pose.Radius;
                        capsule.height = pose.Height;
                        return capsule;
                    default:
                        box.size = pose.Size;
                        return box;
                }
            }
        }

        internal static void VerifyClippingScan()
        {
            using var viewport = new WorkbenchViewport();
            var data = PracticeSettingsData.FromShared(SlashSettings.Default, false);
            var settings = data.Get(SwordMove.Horizontal);
            var shape = CombatShape.Create(CombatShapeKind.Sphere, "穿模检查球", "Root");
            shape.Radius = .28f;
            shape.Center = Vector3.up * .92f;
            settings.Score = new ActionScore
            {
                UseAttackShapes = true,
                Hits = new[] { new ActionHitWindow { Start = 0f, End = .1f, AttackShapes = new[] { shape } } }
            };
            data.Set(SwordMove.Horizontal, settings);
            viewport.EnsureScene(data);
            viewport.ScanClipping(0, 4, null);
            viewport.CompleteClippingScan(data, "Horizontal", GunKind.None, true, SwordMove.Horizontal, default,
                Vector3.forward, Vector3.forward * 2f, 0f);
            if (!viewport.ClippingResults.Any(row => row.Target == "躯干代理" && row.First == 0 && row.End == 4 && row.Depth >= .02f))
                throw new InvalidOperationException("穿模扫描应合并连续帧并保留最深帧。");
        }
    }
}
