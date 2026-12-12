using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeEnvironment
    {
        RaycastHit[] probes = new RaycastHit[16];
        RaycastHit[] groundHits = new RaycastHit[16];
        int GroundSweep(Vector3 origin, float radius, float range)
        {
            int count;
            while ((count=Physics.SphereCastNonAlloc(origin,radius,Vector3.down,groundHits,range,GroundLayers,
                       QueryTriggerInteraction.Ignore))==groundHits.Length)
                Array.Resize(ref groundHits, groundHits.Length*2);
            return count;
        }

        internal bool Probe(Vector3 origin, Vector3 direction, float length, out RaycastHit nearest, float radius = 0)
        {
            nearest = default;
            int count;
            int mask = GroundLayers | ObstacleLayers;
            do
            {
                count = radius > 0
                    ? Physics.SphereCastNonAlloc(origin,radius,direction,probes,length,mask,QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(origin,direction,probes,length,mask,QueryTriggerInteraction.Ignore);
                if (count < probes.Length) break;
                Array.Resize(ref probes, probes.Length*2);
            } while (true);
            string key = null;
            for (int i=0;i<count;i++)
            {
                var hit = probes[i];
                if (hit.distance <= 0 || !Matches(hit.collider, LevelCollisionChannel.Movement, out var id)) continue;
                if (nearest.collider && (hit.distance > nearest.distance ||
                    hit.distance == nearest.distance && string.CompareOrdinal(id,key) >= 0)) continue;
                nearest = hit;
                key = id;
            }
            return nearest.collider;
        }

        internal bool Walkable(Vector3 normal) => DefaultLimits.Walkable(normal);
        internal Transform FindSupport(string id)
        {
            foreach (var block in authoredBlockers)
                if (block.BlockerId == id && block.Collider) return block.Collider.transform;
            return null;
        }

        internal string SupportId(Collider item)
        {
            if (!item || !Matches(item, LevelCollisionChannel.Movement, out var id)) return "";
            return id;
        }
    }

    internal static class CharacterSensors
    {
        internal static bool Foot(PracticeEnvironment world, Vector3 sole, Vector3 forward, float length,
            out RaycastHit contact, out Vector3 normal)
        {
            float lift = world.StepHeight + .1f;
            bool Ground(Vector3 at, out RaycastHit h) =>
                world.Probe(at + Vector3.up * lift, Vector3.down, lift * 2, out h) && world.Walkable(h.normal);
            normal = Vector3.up;
            if (!Ground(sole, out contact)) return false;
            normal = contact.normal;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            if (Ground(sole - forward * (.3f*length),out var heel) &&
                Ground(sole + forward * (.55f*length),out var toe) &&
                Ground(sole + side * (.28f*length),out var edge) &&
                heel.collider == contact.collider && toe.collider == contact.collider && edge.collider == contact.collider)
            {
                Vector3 cross = Vector3.Cross(toe.point-heel.point,edge.point-heel.point).normalized;
                if (world.Walkable(cross)) normal = cross;
            }
            return true;
        }
    }
}
