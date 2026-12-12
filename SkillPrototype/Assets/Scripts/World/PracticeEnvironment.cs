using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public interface IPracticeEnvironment
    {
        bool GroundAt(Vector3 position, out RaycastHit ground);
        float Sweep(Vector3 position, Vector3 direction, float distance);
        bool Aim(Ray ray, out Vector3 point);
    }

    [Serializable]
    public struct LevelCollisionBlocker
    {
        public string BlockerId;
        public BoxCollider Collider;
        public InteractionSurface Interaction;
        public LevelCollisionChannel Channels;
    }

    public readonly struct LevelCollisionHit
    {
        public readonly string BlockerId;
        public readonly Vector3 Point, Normal;
        public readonly float Fraction;

        public LevelCollisionHit(string blockerId, Vector3 point, Vector3 normal, float fraction)
        {
            BlockerId = blockerId;
            Point = point;
            Normal = normal;
            Fraction = fraction;
        }
    }

    public sealed partial class PracticeEnvironment : MonoBehaviour, IPracticeEnvironment
    {
        private const float Skin = .015f;
        private const float WalkSample = .12f;
        [Range(.01f, 1f)] public float StepHeight = .3f;
        [Range(0f, 70f)] public float MaxSlope = 45f;
        [Range(.1f, .8f)] public float PlayerRadius = .28f;
        [Range(.7f, 3f)] public float PlayerHeight = 1.7f;
        public LayerMask GroundLayers = ~0, ObstacleLayers = ~0;
        [SerializeField] private LevelCollisionBlocker[] authoredBlockers = Array.Empty<LevelCollisionBlocker>();
        private Dictionary<Collider, LevelCollisionBlocker> blockers;
        private CapsuleCollider penetrationCapsule;

        public IReadOnlyList<LevelCollisionBlocker> AuthoredBlockers => authoredBlockers;

        public void ConfigureBlockers(LevelCollisionBlocker[] value)
        {
            authoredBlockers = value ?? Array.Empty<LevelCollisionBlocker>();
            blockers = null;
        }

        private bool Matches(Collider collider, LevelCollisionChannel channel, out string id)
        {
            id = collider.name;
            if (authoredBlockers.Length == 0) return true;
            if (blockers == null)
            {
                blockers = new Dictionary<Collider, LevelCollisionBlocker>();
                foreach (var blocker in authoredBlockers)
                    if (blocker.Collider) blockers[blocker.Collider] = blocker;
            }
            if (!blockers.TryGetValue(collider, out var found)) return false;
            id = found.BlockerId;
            return (found.Channels & channel) != 0;
        }

        public readonly struct GroundLimits
        {
            public readonly float Step, NormalY;
            public GroundLimits(float step, float slope)
            {
                Step = step;
                NormalY = Mathf.Cos(slope * Mathf.Deg2Rad);
            }
            public bool Walkable(Vector3 normal) => normal.y + 1e-5f >= NormalY;
        }

        public GroundLimits DefaultLimits => new GroundLimits(StepHeight, MaxSlope);

        public bool GroundAt(Vector3 position, out RaycastHit ground) => GroundAt(position, out ground, DefaultLimits);

        private bool GroundAt(Vector3 position, out RaycastHit ground, GroundLimits limits)
        {
            ground = default;
            float nearest = float.PositiveInfinity;
            var ray = new Ray(position + Vector3.up * (limits.Step + .1f), Vector3.down);
            foreach (var hit in Physics.RaycastAll(ray, 30f, GroundLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest || !Matches(hit.collider, LevelCollisionChannel.Movement, out _)) continue;
                ground = hit;
                nearest = hit.distance;
            }
            return ground.collider && limits.Walkable(ground.normal);
        }

        public bool GroundForCapsule(Vector3 feet, float radius, out RaycastHit ground, GroundLimits? options = null)
        {
            var limits = options ?? DefaultLimits;
            bool found = GroundAt(feet, out ground, limits);
            // A round capsule reaches an incline before the ray under its centre does.
            // Sweep from above the step limit so an existing overlap cannot hide the true surface normal.
            bool centerSupported = found && ground.point.y >= feet.y - Skin;
            float lift = limits.Step + Skin * 2f;
            Vector3 origin = feet + Vector3.up * (radius + lift);
            int count = GroundSweep(origin, radius, lift + limits.Step);
            for (int i=0; i<count; i++)
            {
                var hit = groundHits[i];
                if (hit.distance <= .00001f || hit.normal.y <= .00001f ||
                    !Matches(hit.collider, LevelCollisionChannel.Movement, out _)) continue;
                if (limits.Walkable(hit.normal) && hit.normal.y < .99999f)
                {
                    // Sphere casts at the edges of level steps report a bevel. Only lift on an actual plane.
                    var ray = new Ray(hit.point + Vector3.up * .05f, Vector3.down);
                    if (hit.collider.Raycast(ray, out var plane, .1f) && plane.normal.y < .99999f &&
                        limits.Walkable(plane.normal) && Vector3.Dot(plane.normal,hit.normal)>.999f)
                    {
                        var point = feet;
                        point.y = origin.y - hit.distance - radius;
                        hit.point = point;
                        hit.normal = plane.normal;
                    }
                    else if (centerSupported) continue;
                }
                else if (centerSupported) continue;
                if (found && hit.point.y <= ground.point.y) continue;
                if (!limits.Walkable(hit.normal))
                {
                    // A rounded foot can touch the edge of a flat step with a steep contact normal.
                    Vector3 inset = hit.point - Vector3.ProjectOnPlane(hit.normal, Vector3.up) * Skin;
                    if (!GroundAt(inset, out var top, limits) || top.collider != hit.collider ||
                        Mathf.Abs(top.point.y - hit.point.y) > Skin * 2f) continue;
                }
                ground = hit;
                found = true;
            }
            return found;
        }

        private static void Capsule(Vector3 feet, float radius, float height, out Vector3 bottom, out Vector3 top)
        {
            bottom = feet + Vector3.up * (radius + Skin);
            top = feet + Vector3.up * Mathf.Max(radius + Skin, height - radius + Skin);
        }

        private bool CapsuleContact(Vector3 feet, Vector3 delta, float radius, float height, bool horizontal,
            out LevelCollisionHit contact, GroundLimits limits)
        {
            contact = default;
            float distance = delta.magnitude;
            if (distance < .000001f) return false;
            Capsule(feet, radius, height, out Vector3 bottom, out Vector3 top);
            return Closest(Physics.CapsuleCastAll(bottom, top, radius, delta / distance, distance,
                ObstacleLayers, QueryTriggerInteraction.Ignore), distance, LevelCollisionChannel.Movement, horizontal, out contact, limits);
        }

        private bool Closest(RaycastHit[] hits, float distance, LevelCollisionChannel channel, bool ignoreWalkable,
            out LevelCollisionHit contact, GroundLimits limits)
        {
            contact = default;
            float nearest = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if ((ignoreWalkable && limits.Walkable(hit.normal) || hit.distance > nearest) ||
                    !Matches(hit.collider, channel, out string id)) continue;
                if (hit.distance == nearest && string.CompareOrdinal(id, contact.BlockerId) >= 0) continue;
                nearest = hit.distance;
                contact = new LevelCollisionHit(id, hit.point, hit.normal, distance > 0f ? hit.distance / distance : 0f);
            }
            return nearest < float.PositiveInfinity;
        }

        internal bool CanOccupy(Vector3 feet, float radius, float height)
        {
            Capsule(feet, radius, height, out var bottom, out var top);
            foreach (Collider other in Physics.OverlapCapsule(bottom, top, radius, ObstacleLayers, QueryTriggerInteraction.Ignore))
                if (Matches(other, LevelCollisionChannel.Movement, out _)) return false;
            return true;
        }

        public Vector3 ResolveOverlap(Vector3 feet, float radius, float height, out LevelCollisionHit contact)
        {
            contact = default;
            Capsule(feet, radius, height, out Vector3 bottom, out Vector3 top);
            var overlaps = Physics.OverlapCapsule(bottom, top, radius, ObstacleLayers, QueryTriggerInteraction.Ignore);
            if (overlaps.Length == 0) return feet;
            if (!penetrationCapsule)
            {
                var probe = new GameObject("Movement collision probe") { hideFlags = HideFlags.HideAndDontSave, layer = 2 };
                probe.transform.SetParent(transform, false);
                probe.transform.position = new Vector3(0f, -10000f, 0f);
                penetrationCapsule = probe.AddComponent<CapsuleCollider>();
                penetrationCapsule.isTrigger = true;
            }
            penetrationCapsule.radius = radius;
            penetrationCapsule.height = height;
            penetrationCapsule.center = Vector3.up * (height * .5f + Skin);
            for (int i = 0; i < 6 && overlaps.Length > 0; i++)
            {
                float deepest = 0f;
                Vector3 direction = Vector3.zero;
                foreach (Collider other in overlaps)
                {
                    if (!Matches(other, LevelCollisionChannel.Movement, out string id)) continue;
                    if (!Physics.ComputePenetration(penetrationCapsule, feet, Quaternion.identity, other,
                            other.transform.position, other.transform.rotation, out var normal, out float depth)) continue;
                    if (depth < deepest || depth == deepest && string.CompareOrdinal(id, contact.BlockerId) >= 0) continue;
                    deepest = depth;
                    direction = normal;
                    contact = new LevelCollisionHit(id, other.ClosestPoint(feet + Vector3.up * (height * .5f)), normal, 0f);
                }
                if (deepest <= .00001f) break;
                feet += direction * (deepest + Skin);
                Capsule(feet, radius, height, out bottom, out top);
                overlaps = Physics.OverlapCapsule(bottom, top, radius, ObstacleLayers, QueryTriggerInteraction.Ignore);
            }
            return feet;
        }

        public Vector3 MoveCapsule(Vector3 feet, Vector3 delta, float radius, float height, bool grounded,
            bool requireGround, bool slide, out LevelCollisionHit contact, GroundLimits? options = null)
        {
            var limits = options ?? DefaultLimits;
            contact = default;
            bool horizontal = Mathf.Abs(delta.y) < .000001f;
            if (delta.sqrMagnitude < .000000000001f) return feet;
            if (!horizontal)
            {
                if (!CapsuleContact(feet, delta, radius, height, false, out contact, limits)) return feet + delta;
                return feet + delta.normalized * Mathf.Max(0f, delta.magnitude * contact.Fraction - Skin);
            }

            float length = delta.magnitude;
            int count = grounded ? Mathf.CeilToInt(length / WalkSample) : 1;
            Vector3 increment = delta / count;
            for (int i = 0; i < count; i++)
            {
                Vector3 next = feet + increment;
                if (CapsuleContact(feet, increment, radius, height, true, out var hit, limits))
                {
                    if (grounded && TryStep(feet, increment, radius, height, out var stepped, limits))
                    {
                        feet = stepped;
                        continue;
                    }
                    if (contact.BlockerId == null)
                        contact = new LevelCollisionHit(hit.BlockerId, hit.Point, hit.Normal, (i + hit.Fraction) / count);
                    float fraction = Mathf.Max(0f, hit.Fraction - Skin / increment.magnitude);
                    next = feet + increment * fraction;
                    if (slide)
                    {
                        Vector3 planarNormal = Vector3.ProjectOnPlane(hit.Normal, Vector3.up).normalized;
                        Vector3 remaining = increment * (1f - fraction);
                        Vector3 sideways = remaining - planarNormal * Mathf.Min(0f, Vector3.Dot(remaining, planarNormal));
                        if (CapsuleContact(next, sideways, radius, height, true, out var slideHit, limits))
                            sideways = sideways.normalized * Mathf.Max(0f, sideways.magnitude * slideHit.Fraction - Skin);
                        next += sideways;
                    }
                    else
                    {
                        if (grounded && TryFollowGround(feet, ref next, radius, limits)) feet = next;
                        return !grounded ? next : feet;
                    }
                }
                bool supported = grounded && TryFollowGround(feet, ref next, radius, limits);
                if (requireGround && !supported) break;
                if (grounded && !supported && GroundAt(next, out var surface, limits) && surface.point.y > feet.y + limits.Step)
                    break;
                feet = next;
                grounded = supported;
            }
            return feet;
        }

        private bool TryFollowGround(Vector3 from, ref Vector3 candidate, float radius, GroundLimits limits)
        {
            if (!GroundForCapsule(candidate, radius, out var surface, limits) || Mathf.Abs(surface.point.y - from.y) > limits.Step + Skin) return false;
            candidate.y = surface.point.y;
            return true;
        }

        private bool TryStep(Vector3 feet, Vector3 increment, float radius, float height, out Vector3 stepped, GroundLimits limits)
        {
            stepped = feet;
            Vector3 candidate = feet + increment;
            if (!TryFollowGround(feet, ref candidate, radius, limits)) return false;
            if (candidate.y <= feet.y + Skin)
            {
                // The foot centre can still be on the lower surface as the round toe reaches a step edge.
                Vector3 toe = candidate + increment.normalized * radius;
                if (!TryFollowGround(feet, ref toe, radius, limits) || toe.y <= feet.y + Skin) return false;
                candidate.y = toe.y;
            }
            Vector3 rise = Vector3.up * (candidate.y - feet.y + Skin);
            if (CapsuleContact(feet, rise, radius, height, false, out _, limits) ||
                CapsuleContact(feet + rise, increment, radius, height, true, out _, limits)) return false;
            stepped = candidate;
            return true;
        }

        public float Sweep(Vector3 position, Vector3 direction, float distance)
        {
            Vector3 end = MoveCapsule(position, direction * distance, PlayerRadius, PlayerHeight,
                true, false, false, out _);
            return Mathf.Clamp(Vector3.Dot(end - position, direction), 0f, distance);
        }

        internal OcclusionController Visibility;
        private RaycastHit[] aimHits = new RaycastHit[32];

        public bool Aim(Ray ray, out Vector3 point)
        {
            int mask = GroundLayers | ObstacleLayers;
            bool found = Physics.Raycast(ray, out var hit, 150f, mask, QueryTriggerInteraction.Ignore);
            point = hit.point;
            if (!found || Visibility == null || !Visibility.HiddenAt(hit.collider, point)) return found;

            // Only pointer picking skips a cut surface. Movement and contacts use the original colliders.
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, aimHits, 150f, mask, QueryTriggerInteraction.Ignore)) == aimHits.Length)
                Array.Resize(ref aimHits, aimHits.Length * 2);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var candidate = aimHits[i];
                if (candidate.distance >= nearest || Visibility.HiddenAt(candidate.collider, candidate.point)) continue;
                point = candidate.point;
                nearest = candidate.distance;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        public bool Contact(Vector3 from, Vector3 to, float radius, LevelCollisionChannel channel, out LevelCollisionHit hit)
        {
            hit = default;
            bool overlapping = false;
            foreach (var collider in Physics.OverlapSphere(from, Mathf.Max(.0001f, radius), ObstacleLayers, QueryTriggerInteraction.Ignore))
            {
                if (!Matches(collider, channel, out string id)) continue;
                if (overlapping && string.CompareOrdinal(id, hit.BlockerId) >= 0) continue;
                hit = new LevelCollisionHit(id, collider.ClosestPoint(from), Vector3.zero, 0f);
                overlapping = true;
            }
            if (overlapping) return true;
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < .000001f) return false;
            var ray = new Ray(from, delta / length);
            RaycastHit[] hits = radius > 0f
                ? Physics.SphereCastAll(ray, radius, length, ObstacleLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastAll(ray, length, ObstacleLayers, QueryTriggerInteraction.Ignore);
            return Closest(hits, length, channel, false, out hit, DefaultLimits);
        }

        public bool LineBlocked(Vector3 from, Vector3 to) => Contact(from, to, 0f, LevelCollisionChannel.Melee, out _);

        public bool ProjectileContact(GunTrajectory path, float from, float until, out float distance) =>
            ProjectileContact(path, from, until, out distance, out _);

        public bool ProjectileContact(GunTrajectory path, float from, float until, out float distance, out LevelCollisionHit hit)
        {
            distance = until;
            hit = default;
            int samples = Mathf.Max(1, Mathf.CeilToInt((until - from) / .15f));
            for (int i = 0; i < samples; i++)
            {
                float start = Mathf.Lerp(from, until, i / (float)samples);
                float end = Mathf.Lerp(from, until, (i + 1) / (float)samples);
                if (!Contact(path.Position(start), path.Position(end), .04f, LevelCollisionChannel.Projectile, out var local))
                    continue;
                distance = Mathf.Lerp(start, end, local.Fraction);
                hit = new LevelCollisionHit(local.BlockerId, local.Point, local.Normal, (i + local.Fraction) / samples);
                return true;
            }
            return false;
        }
    }
}
