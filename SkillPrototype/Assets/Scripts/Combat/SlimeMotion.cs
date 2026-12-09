using UnityEngine;

namespace BladeLab
{
    internal static class SlimeMotion
    {
        public const float FighterRadius = 0.29f;
        private const float BodyMargin = 0.72f;

        public static Vector3 Ground(Vector3 point)
        {
            return new Vector3(point.x, 0f, point.z);
        }

        public static Vector3 ClampBody(Vector3 point)
        {
            float halfWidth = PracticeGame.ArenaHalfWidth - BodyMargin;
            float halfDepth = PracticeGame.ArenaHalfDepth - BodyMargin;
            return new Vector3(Mathf.Clamp(point.x, -halfWidth, halfWidth), 0f,
                Mathf.Clamp(point.z, -halfDepth, halfDepth));
        }

        public static float TravelInsideArena(Vector3 origin, Vector3 forward, float requested, bool body)
        {
            float margin = body ? BodyMargin : 0f;
            float limitX = AxisDistance(origin.x, forward.x, PracticeGame.ArenaHalfWidth - margin);
            float limitZ = AxisDistance(origin.z, forward.z, PracticeGame.ArenaHalfDepth - margin);
            return Mathf.Max(0f, Mathf.Min(requested, Mathf.Min(limitX, limitZ)));
        }

        private static float AxisDistance(float origin, float direction, float extent)
        {
            if (Mathf.Abs(direction) < 0.0001f)
                return float.PositiveInfinity;
            return (Mathf.Sign(direction) * extent - origin) / direction;
        }

        public static bool SweptContact(Vector3 hazardStart, Vector3 hazardEnd, Vector3 playerStart, Vector3 playerEnd,
            float combinedRadius, float maxFootHeight, out float contact)
        {
            float entry = 0f;
            float exit = 1f;
            Vector3 separation = Ground(hazardStart - playerStart);
            Vector3 relativeTravel = Ground((hazardEnd - hazardStart) - (playerEnd - playerStart));
            float a = relativeTravel.sqrMagnitude;
            float c = separation.sqrMagnitude - combinedRadius * combinedRadius;
            if (a > 0.00000001f)
            {
                float b = Vector3.Dot(separation, relativeTravel);
                float discriminant = b * b - a * c;
                if (discriminant < 0f)
                {
                    contact = 0f;
                    return false;
                }
                float root = Mathf.Sqrt(discriminant);
                entry = Mathf.Max(0f, (-b - root) / a);
                exit = Mathf.Min(1f, (-b + root) / a);
            }
            else if (c > 0f)
            {
                contact = 0f;
                return false;
            }

            // Intersect the planar crossing with the time when the fighter's feet are low enough.
            if (playerStart.y > maxFootHeight && playerEnd.y > maxFootHeight)
            {
                contact = 0f;
                return false;
            }
            if (playerStart.y > maxFootHeight)
                entry = Mathf.Max(entry, (maxFootHeight - playerStart.y) / (playerEnd.y - playerStart.y));
            else if (playerEnd.y > maxFootHeight)
                exit = Mathf.Min(exit, (maxFootHeight - playerStart.y) / (playerEnd.y - playerStart.y));

            contact = entry;
            return entry <= exit;
        }
    }
}
