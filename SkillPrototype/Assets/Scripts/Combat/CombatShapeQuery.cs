using UnityEngine;

namespace BladeLab
{
    public readonly struct CombatShapePose
    {
        public readonly CombatShapeKind Kind;
        public readonly Vector3 Center, Size;
        public readonly Quaternion Rotation;
        public readonly float Radius, Height;

        public CombatShapePose(CombatShape shape, Vector3 position, Quaternion rotation)
            : this(shape.Kind, position + rotation * shape.Center, rotation * Quaternion.Euler(shape.Euler),
                shape.Size, shape.Radius, shape.Height) { }

        public CombatShapePose(CombatShape shape, Transform anchor)
            : this(shape.Kind, anchor.TransformPoint(shape.Center), anchor.rotation * Quaternion.Euler(shape.Euler),
                Vector3.Scale(shape.Size, Abs(anchor.lossyScale)), shape.Radius * Largest(Abs(anchor.lossyScale)),
                shape.Height * Mathf.Abs(anchor.lossyScale.y)) { }

        private CombatShapePose(CombatShapeKind kind, Vector3 center, Quaternion rotation, Vector3 size, float radius, float height)
        {
            Kind = kind;
            Center = center;
            Rotation = rotation;
            Size = size;
            Radius = radius;
            Height = height;
        }

        internal static CombatShapePose Lerp(CombatShapePose from, CombatShapePose to, float fraction) =>
            new CombatShapePose(from.Kind, Vector3.LerpUnclamped(from.Center, to.Center, fraction),
                Quaternion.SlerpUnclamped(from.Rotation, to.Rotation, fraction), from.Size, from.Radius, from.Height);

        internal float Bound => Kind == CombatShapeKind.Box ? Size.magnitude * .5f :
            Kind == CombatShapeKind.Capsule ? Mathf.Max(Height * .5f, Radius) : Radius;

        internal Vector3 Axis => Kind == CombatShapeKind.Capsule
            ? Rotation * Vector3.up * Mathf.Max(0f, Height * .5f - Radius) : Vector3.zero;

        private static Vector3 Abs(Vector3 scale) => new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        private static float Largest(Vector3 scale) => Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
    }

    public readonly struct CombatShapeContact
    {
        public readonly float Fraction;
        public readonly Vector3 Point;
        public CombatShapeContact(float fraction, Vector3 point) { Fraction = fraction; Point = point; }
    }

    public static class CombatShapeQuery
    {
        private const float Tolerance = .00005f;

        public static bool Sweep(CombatShapePose from, CombatShapePose to, CombatShapePose targetFrom,
            CombatShapePose targetTo, out CombatShapeContact contact)
        {
            contact = default;
            Vector3 relativeFrom = from.Center - targetFrom.Center;
            Vector3 relativeTravel = to.Center - targetTo.Center - relativeFrom;
            float travelSquared = relativeTravel.sqrMagnitude;
            float closest = travelSquared > 0f
                ? Mathf.Clamp01(-Vector3.Dot(relativeFrom, relativeTravel) / travelSquared) : 0f;
            float bound = from.Bound + targetFrom.Bound + Tolerance;
            if ((relativeFrom + relativeTravel * closest).sqrMagnitude > bound * bound) return false;

            // The separating gap cannot close faster than relative translation plus the angular displacement
            // of the furthest point on each shape. Never step beyond that conservative bound.
            float motion = Mathf.Sqrt(travelSquared) + Mathf.Deg2Rad *
                (Quaternion.Angle(from.Rotation, to.Rotation) * from.Bound +
                    Quaternion.Angle(targetFrom.Rotation, targetTo.Rotation) * targetFrom.Bound);
            float fraction = 0f;
            for (int iteration = 0; iteration < 128; iteration++)
            {
                var a = CombatShapePose.Lerp(from, to, fraction);
                var b = CombatShapePose.Lerp(targetFrom, targetTo, fraction);
                float gap = Gap(a, b, out Vector3 point);
                if (gap <= Tolerance)
                {
                    contact = new CombatShapeContact(fraction, point);
                    return true;
                }
                if (motion <= Tolerance || gap > motion * (1f - fraction) + Tolerance) return false;
                fraction = Mathf.Min(1f, fraction + gap / motion);
            }
            return false;
        }

        private static float Gap(CombatShapePose a, CombatShapePose b, out Vector3 point)
        {
            if (a.Kind == CombatShapeKind.Box && b.Kind == CombatShapeKind.Box)
            {
                point = ClosestBoxPoint(b, a.Center);
                return BoxGap(a, b);
            }
            if (a.Kind == CombatShapeKind.Box || b.Kind == CombatShapeKind.Box)
            {
                var box = a.Kind == CombatShapeKind.Box ? a : b;
                var rounded = a.Kind == CombatShapeKind.Box ? b : a;
                Vector3 axis = rounded.Axis;
                Vector3 first = rounded.Center - axis;
                Vector3 last = rounded.Center + axis;
                // Squared distance to a convex box is convex along the capsule axis.
                var inverse = Quaternion.Inverse(box.Rotation);
                Vector3 start = inverse * (first - box.Center);
                Vector3 step = inverse * (last - first);
                Vector3 half = box.Size * .5f;
                float low = 0f, high = 1f;
                for (int i = 0; step.sqrMagnitude > 0f && i < 32; i++)
                {
                    float left = (low * 2f + high) / 3f, right = (low + high * 2f) / 3f;
                    if (BoxDistanceSquared(start + step * left, half) <= BoxDistanceSquared(start + step * right, half))
                        high = right;
                    else low = left;
                }
                Vector3 onAxis = Vector3.Lerp(first, last, (low + high) * .5f);
                Vector3 onBox = ClosestBoxPoint(box, onAxis);
                Vector3 towardsBox = onBox - onAxis;
                point = a.Kind == CombatShapeKind.Box ? onAxis + towardsBox.normalized * rounded.Radius : onBox;
                return towardsBox.magnitude - rounded.Radius;
            }

            Vector3 axisA = a.Axis, axisB = b.Axis;
            ClosestSegments(a.Center - axisA, axisA * 2f, b.Center - axisB, axisB * 2f, out var p, out var q);
            Vector3 separation = q - p;
            point = q - separation.normalized * b.Radius;
            return separation.magnitude - a.Radius - b.Radius;
        }

        private static Vector3 ClampBox(Vector3 point, Vector3 half) => new Vector3(
            Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y), Mathf.Clamp(point.z, -half.z, half.z));

        private static float BoxDistanceSquared(Vector3 point, Vector3 half) => (point - ClampBox(point, half)).sqrMagnitude;

        private static Vector3 ClosestBoxPoint(CombatShapePose box, Vector3 point) => box.Center +
            box.Rotation * ClampBox(Quaternion.Inverse(box.Rotation) * (point - box.Center), box.Size * .5f);

        private static void ClosestSegments(Vector3 a, Vector3 u, Vector3 b, Vector3 v, out Vector3 p, out Vector3 q)
        {
            Vector3 offset = a - b;
            float uu = u.sqrMagnitude, vv = v.sqrMagnitude;
            float uv = Vector3.Dot(u, v), uo = Vector3.Dot(u, offset), vo = Vector3.Dot(v, offset);
            float determinant = uu * vv - uv * uv;
            float s = determinant > 1e-12f ? Mathf.Clamp01((uv * vo - vv * uo) / determinant) : 0f;
            float t = vv > 1e-12f ? (uv * s + vo) / vv : 0f;
            if (t < 0f || t > 1f || vv <= 1e-12f)
            {
                t = Mathf.Clamp01(t);
                s = uu > 1e-12f ? Mathf.Clamp01((uv * t - uo) / uu) : 0f;
            }
            p = a + u * s;
            q = b + v * t;
        }

        private static float BoxGap(CombatShapePose a, CombatShapePose b)
        {
            Vector3 ax = a.Rotation * Vector3.right, ay = a.Rotation * Vector3.up, az = a.Rotation * Vector3.forward;
            Vector3 bx = b.Rotation * Vector3.right, by = b.Rotation * Vector3.up, bz = b.Rotation * Vector3.forward;
            Vector3 relative = b.Center - a.Center;
            Vector3 ah = a.Size * .5f, bh = b.Size * .5f;
            float largestGap = float.NegativeInfinity;
            void Test(Vector3 axis)
            {
                if (axis.sqrMagnitude < 1e-12f) return;
                axis.Normalize();
                float ar = Mathf.Abs(Vector3.Dot(axis, ax)) * ah.x + Mathf.Abs(Vector3.Dot(axis, ay)) * ah.y
                    + Mathf.Abs(Vector3.Dot(axis, az)) * ah.z;
                float br = Mathf.Abs(Vector3.Dot(axis, bx)) * bh.x + Mathf.Abs(Vector3.Dot(axis, by)) * bh.y
                    + Mathf.Abs(Vector3.Dot(axis, bz)) * bh.z;
                largestGap = Mathf.Max(largestGap, Mathf.Abs(Vector3.Dot(relative, axis)) - ar - br);
            }
            Test(ax); Test(ay); Test(az);
            Test(bx); Test(by); Test(bz);
            Test(Vector3.Cross(ax, bx)); Test(Vector3.Cross(ax, by)); Test(Vector3.Cross(ax, bz));
            Test(Vector3.Cross(ay, bx)); Test(Vector3.Cross(ay, by)); Test(Vector3.Cross(ay, bz));
            Test(Vector3.Cross(az, bx)); Test(Vector3.Cross(az, by)); Test(Vector3.Cross(az, bz));
            return largestGap;
        }
    }
}
