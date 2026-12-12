using UnityEngine;

namespace BladeLab
{
    public static class CharacterIK
    {
        public static void SolveLimb(Vector3 start, Vector3 pole, Vector3 target, float upper, float lower, Vector3 bendFallback,
            out Vector3 joint, out Vector3 end)
        {
            Vector3 offset = target - start;
            Vector3 direction = offset.sqrMagnitude > .00000001f ? offset.normalized : Vector3.forward;
            float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(upper - lower) + .00001f, upper + lower - .00001f);
            Vector3 bend = Vector3.ProjectOnPlane(pole - start, direction);
            if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(bendFallback, direction);
            if (bend.sqrMagnitude < .000001f)
                bend = Vector3.Cross(direction, Mathf.Abs(direction.y) < .9f ? Vector3.up : Vector3.right);
            float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            joint = start + direction * along + bend.normalized * height;
            end = start + direction * distance;
        }
    }
}
