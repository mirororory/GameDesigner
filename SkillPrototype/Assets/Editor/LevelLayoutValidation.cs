using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed class LevelValidationReport
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public int ReachableSamples { get; internal set; }
        public bool CanPlay => Errors.Count == 0;
    }

    public static class LevelLayoutValidation
    {
        private const float Grid = .28f;
        private const float StepHeight = .30f;
        private const float PlayerRadius = .28f;
        private const float PlayerHeight = 1.7f;
        private const int GridLimit = 260;
        private static readonly Vector2Int[] Neighbours =
        {
            Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down,
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1)
        };

        private readonly struct Solid
        {
            private readonly Quaternion inverse;
            private readonly Vector3 centre, half;
            private readonly Vector3 top, normal;
            private readonly bool walking;

            public Solid(LevelElement element)
            {
                Quaternion rotation = element.Orientation;
                centre = element.Centre;
                half = element.Size * .5f;
                inverse = Quaternion.Inverse(rotation);
                normal = rotation * Vector3.up;
                top = centre + normal * half.y;
                walking = element.Kind != LevelElementKind.Wall && normal.y >= Mathf.Cos(45f * Mathf.Deg2Rad);
            }

            public bool Surface(float x, float z, out float y)
            {
                if (!walking) { y = 0f; return false; }
                y = top.y - (normal.x * (x - top.x) + normal.z * (z - top.z)) / normal.y;
                Vector3 local = inverse * (new Vector3(x, y, z) - centre);
                return Mathf.Abs(local.x) <= half.x + .0001f && Mathf.Abs(local.z) <= half.z + .0001f;
            }

            public bool Pick(Ray ray, out float distance)
            {
                var plane = new Plane(normal, top);
                if (walking && plane.Raycast(ray, out distance))
                {
                    Vector3 local = inverse * (ray.GetPoint(distance) - centre);
                    return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z;
                }
                distance = 0f;
                return false;
            }

            public bool Intersects(Vector3 centreOfSphere, float radius)
            {
                Vector3 local = inverse * (centreOfSphere - centre);
                Vector3 closest = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, -half.y, half.y),
                    Mathf.Clamp(local.z, -half.z, half.z));
                return (local - closest).sqrMagnitude < radius * radius - .000001f;
            }
        }

        public static bool TrySnap(LevelLayoutData data, Vector3 point, string excludedId, out Vector3 snapped)
        {
            snapped = point;
            if (data?.Elements == null) return false;
            float closest = float.PositiveInfinity;
            foreach (LevelElement element in data.Elements)
            {
                if (!BlocksMovement(element) || element.Id == excludedId || !new Solid(element).Surface(point.x, point.z, out float y)) continue;
                float distance = Mathf.Abs(y - point.y);
                if (distance >= closest) continue;
                closest = distance;
                snapped.y = y;
            }
            return !float.IsPositiveInfinity(closest);
        }

        internal static bool TryPick(LevelLayoutData data, Ray ray, out Vector3 point)
        {
            float closest = float.PositiveInfinity;
            foreach (LevelElement element in data.Elements)
                if (BlocksMovement(element) && new Solid(element).Pick(ray, out float hit)) closest = Mathf.Min(closest, hit);
            if (!float.IsPositiveInfinity(closest))
            {
                point = ray.GetPoint(closest);
                return true;
            }
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float ground))
            {
                point = ray.GetPoint(ground);
                return true;
            }
            point = default;
            return false;
        }

        public static LevelValidationReport Check(LevelLayoutData data) => Check(data, true);

        internal static LevelValidationReport Check(LevelLayoutData data, bool validateEnemyArchetypes)
        {
            var report = new LevelValidationReport();
            report.Errors.AddRange(LevelLayoutDraft.Validate(data, validateEnemyArchetypes));
            if (!report.CanPlay) return report;
            LevelElement[] elements = data.Elements;
            Solid[] solids = elements.Where(BlocksMovement).Select(element => new Solid(element)).ToArray();
            LevelElement spawn = Array.Find(elements, element => element.Kind == LevelElementKind.PlayerSpawn);
            CombatBody player = spawn.GetActorCollision(PlayerRadius, PlayerHeight);
            if (string.IsNullOrEmpty(spawn.Id)) report.Errors.Add("需要一个玩家出生点。");
            if (solids.Length == 0) report.Errors.Add("需要可站立的灰盒地面。");
            if (!elements.Any(element => element.Kind == LevelElementKind.Exit)) report.Warnings.Add("关卡没有出口。");
            if (!report.CanPlay) return report;
            if (!Supported(solids, spawn.Position, .08f) || !Clear(solids, spawn.Position, player))
            {
                report.Errors.Add(spawn.DisplayName + " 缺少地面或出生空间不足。");
                return report;
            }

            List<Vector3> reachable = Flood(solids, spawn.Position, player);
            report.ReachableSamples = reachable.Count;
            if (reachable.Count < 18) report.Warnings.Add("出生点周围的可走空间小于约 1.5 平方米。");
            foreach (LevelElement element in elements)
            {
                if (element.Kind == LevelElementKind.Ramp &&
                    Vector3.Angle(element.Orientation * Vector3.up, Vector3.up) > 45f)
                    report.Warnings.Add(element.DisplayName + " 的坡度超出角色行走上限。");
                if (element.IsVolume)
                {
                    bool reached = reachable.Any(feet => element.Contains(feet + Vector3.up * .14f));
                    if (!reached) report.Warnings.Add(element.DisplayName + " 从出生点步行不可达。");
                    if (element.Kind == LevelElementKind.Encounter && !elements.Any(candidate =>
                        candidate.Kind == LevelElementKind.EnemySpawn && candidate.EncounterId == element.Id))
                        report.Warnings.Add(element.DisplayName + " 未分配敌人。");
                    if (element.Kind == LevelElementKind.Checkpoint &&
                        (!Supported(solids, element.Position, .08f) || !Clear(solids, element.Position, player)))
                        report.Warnings.Add(element.DisplayName + " 的重生位置缺少地面或角色净空。");
                    if (Mathf.Min(element.Size.x, element.Size.z) < player.Radius * 2f)
                        report.Warnings.Add(element.DisplayName + $" 的有效宽度小于角色直径 {player.Radius * 2f:0.##} 米。");
                }
                if (element.Kind == LevelElementKind.EnemySpawn)
                {
                    float radius = element.Enemy && element.Enemy.Tuning != null
                        ? element.Enemy.Tuning.BodyRadius : SlimeTuning.Default(element.EnemyKind).BodyRadius;
                    CombatBody enemy = element.GetActorCollision(radius, 1f);
                    if (!Supported(solids, element.Position, .10f) || !Clear(solids, element.Position, enemy))
                        report.Warnings.Add(element.DisplayName + " 的敌人出生位置缺少地面或净空。");
                    if (!reachable.Any(feet => Close(feet, element.Position, .65f)))
                        report.Warnings.Add(element.DisplayName + " 超出从出生点步行可接近的区域。");
                    if (reachable.Count(feet => Close(feet, element.Position, 1.45f)) < 32)
                        report.Warnings.Add(element.DisplayName + " 周围的近战活动空间较小。");
                }
            }
            if (reachable.Any(feet => Pinched(solids, feet, Vector3.right, player) || Pinched(solids, feet, Vector3.forward, player)))
                report.Warnings.Add($"可走区域有低于 {player.Radius * 2f + .20f:0.##} 米的走位净空，请检查靠墙路径与窄通道。");
            return report;
        }

        private static bool BlocksMovement(LevelElement element) => (element.EffectiveBlocking & LevelCollisionChannel.Movement) != 0;

        private static List<Vector3> Flood(Solid[] solids, Vector3 origin, CombatBody player)
        {
            var sampled = new Dictionary<Vector2Int, List<Vector3>>();
            var reached = new HashSet<Vector3>();
            var queue = new Queue<Vector3>();
            queue.Enqueue(origin);
            reached.Add(origin);
            while (queue.Count > 0)
            {
                Vector3 from = queue.Dequeue();
                Vector2Int cell = GridCell(from, origin);
                foreach (Vector2Int step in Neighbours)
                {
                    Vector2Int next = cell + step;
                    if (Mathf.Abs(next.x) > GridLimit || Mathf.Abs(next.y) > GridLimit) continue;
                    if (!sampled.TryGetValue(next, out List<Vector3> surfaces))
                    {
                        surfaces = new List<Vector3>();
                        float x = origin.x + next.x * Grid, z = origin.z + next.y * Grid;
                        foreach (Solid solid in solids)
                        {
                            if (!solid.Surface(x, z, out float y)) continue;
                            var point = new Vector3(x, y, z);
                            if (Clear(solids, point, player, StepHeight) &&
                                !surfaces.Any(other => Mathf.Abs(other.y - y) < .025f)) surfaces.Add(point);
                        }
                        sampled.Add(next, surfaces);
                    }
                    foreach (Vector3 to in surfaces)
                    {
                        if (reached.Contains(to) || Mathf.Abs(from.y - to.y) > StepHeight + .02f) continue;
                        Vector3 middle = (from + to) * .5f;
                        if (!Supported(solids, middle, StepHeight * .55f) || !Clear(solids, middle, player, StepHeight)) continue;
                        reached.Add(to);
                        queue.Enqueue(to);
                    }
                }
            }
            return reached.ToList();
        }

        private static bool Supported(Solid[] solids, Vector3 feet, float tolerance)
        {
            foreach (Solid solid in solids)
                if (solid.Surface(feet.x, feet.z, out float y) && Mathf.Abs(feet.y - y) <= tolerance) return true;
            return false;
        }

        private static bool Clear(Solid[] solids, Vector3 feet, CombatBody body, float step = 0f)
        {
            float bottom = step + body.Radius + .015f;
            float top = Mathf.Max(bottom, body.Height - body.Radius + .015f);
            foreach (Solid solid in solids)
                for (int i = 0; i < 4; i++)
                    if (solid.Intersects(feet + Vector3.up * Mathf.Lerp(bottom, top, i / 3f), body.Radius))
                        return false;
            return true;
        }

        private static bool Pinched(Solid[] solids, Vector3 feet, Vector3 across, CombatBody body)
        {
            Vector3 gap = across * .10f;
            return !Clear(solids, feet - gap, body, StepHeight) && !Clear(solids, feet + gap, body, StepHeight);
        }

        private static bool Close(Vector3 point, Vector3 target, float radius)
        {
            float dy = point.y - target.y;
            point.y = target.y;
            return Mathf.Abs(dy) < .35f && (point - target).sqrMagnitude <= radius * radius;
        }

        private static Vector2Int GridCell(Vector3 point, Vector3 origin) =>
            new Vector2Int(Mathf.RoundToInt((point.x - origin.x) / Grid), Mathf.RoundToInt((point.z - origin.z) / Grid));
    }
}
