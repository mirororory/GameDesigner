using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    internal sealed class SectorPreview
    {
        private const int Segments = 40;
        private const float GroundOffset = 0.03f;
        private static readonly Color PreviewTint = new Color(0.34f, 0.88f, 0.82f);
        private static readonly Color AttackTint = new Color(1f, 0.72f, 0.36f);
        private static readonly Color HitTint = new Color(0.45f, 1f, 0.62f);
        private static readonly Color MissTint = new Color(1f, 0.43f, 0.34f);
        private static readonly Color TargetTint = new Color(1f, 0.77f, 0.46f, 0.82f);
        private static readonly int TintProperty = Shader.PropertyToID("_Color");

        private readonly Transform root;
        private readonly Mesh fill;
        private readonly MeshRenderer surface;
        private readonly LineRenderer outline;
        private readonly LineRenderer targetRing;
        private readonly LineRenderer stepArrow;
        private readonly LineRenderer strikeRipple;
        private readonly Material material;
        private readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        private readonly Vector3[] vertices = new Vector3[Segments + 2];
        private readonly Vector3[] edge = new Vector3[Segments + 3];
        private float lastRadius;
        private float lastAngle;
        private float lastHalfWidth;
        private SwordMove lastMove;

        public SectorPreview(Transform parent)
        {
            root = ArenaArtParts.Child(parent, "Attack footprint preview").transform;
            material = new Material(Resources.Load<Shader>("PracticeSector"));
            surface = root.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial = material;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;

            fill = new Mesh { name = "Attack sector" };
            fill.MarkDynamic();
            var triangles = new int[Segments * 3];
            for (int segment = 0; segment < Segments; segment++)
            {
                int index = segment * 3;
                triangles[index] = 0;
                triangles[index + 1] = segment + 1;
                triangles[index + 2] = segment + 2;
            }
            fill.vertices = vertices;
            fill.triangles = triangles;
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = fill;

            outline = CreateLine("Sector edges", root, 0.024f);
            outline.positionCount = edge.Length;
            targetRing = CreateLine("Dummy ground anchor", parent, 0.024f);
            targetRing.positionCount = Segments;
            targetRing.loop = true;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                targetRing.SetPosition(i, new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 0.45f);
            }
            SetTint(targetRing, TargetTint);

            stepArrow = CreateLine("Charged sword step", parent, .026f);
            stepArrow.useWorldSpace = true;
            stepArrow.positionCount = 5;
            SetTint(stepArrow, new Color(.98f, .75f, .47f, .82f));
            stepArrow.enabled = false;

            strikeRipple = CreateLine("Charged sword impact", parent, .048f);
            strikeRipple.positionCount = Segments;
            strikeRipple.loop = true;
            for (int i = 0; i < Segments; i++)
            {
                float radians = i * 2f * Mathf.PI / Segments;
                strikeRipple.SetPosition(i, new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians)));
            }
            strikeRipple.enabled = false;
        }

        public void Draw(bool visible, Vector3 origin, Vector3 facing, SwordMove move, SwordFootprint footprint,
            Vector3 target, bool casting, float flashSeconds, bool hit, bool showDummy)
        {
            root.gameObject.SetActive(visible);
            targetRing.gameObject.SetActive(visible && showDummy);
            if (!visible)
                return;

            root.SetPositionAndRotation(origin + Vector3.up * GroundOffset, Quaternion.LookRotation(facing));
            targetRing.transform.position = target + Vector3.up * (GroundOffset + 0.013f);
            if (lastMove != move || lastRadius != footprint.Reach || lastAngle != footprint.Angle
                || lastHalfWidth != footprint.HalfWidth)
                Shape(move, footprint);

            Color color = flashSeconds > 0f ? (hit ? HitTint : MissTint) : (casting ? AttackTint : PreviewTint);
            color.a = flashSeconds > 0f ? 0.26f : (casting ? 0.155f : 0.075f);
            SetTint(surface, color);
            color.a = casting || flashSeconds > 0f ? 0.92f : 0.72f;
            SetTint(outline, color);
            SetTint(targetRing, flashSeconds > 0f ? color : TargetTint);
        }

        public void DrawStep(bool visible, Vector3 origin, Vector3 end)
        {
            stepArrow.enabled = visible && (end - origin).sqrMagnitude > .0004f;
            if (!stepArrow.enabled) return;
            Vector3 travel = end - origin;
            Vector3 forward = travel.normalized;
            float head = Mathf.Min(.16f, travel.magnitude * .35f);
            Vector3 side = Vector3.Cross(Vector3.up, forward) * (.56f * head);
            Vector3 lift = Vector3.up * (GroundOffset + .030f);
            Vector3 tip = end + lift;
            Vector3 baseOfHead = tip - forward * head;
            stepArrow.SetPosition(0, origin + lift);
            stepArrow.SetPosition(1, tip);
            stepArrow.SetPosition(2, baseOfHead + side);
            stepArrow.SetPosition(3, tip);
            stepArrow.SetPosition(4, baseOfHead - side);
        }

        internal void HideTarget() => targetRing.gameObject.SetActive(false);

        public void DrawImpact(bool visible, Vector3 origin, Vector3 forward, SwordFootprint footprint,
            float charge, float remaining01, bool hit)
        {
            strikeRipple.enabled = visible;
            if (!visible) return;

            float edge = Mathf.Lerp(.24f, .86f, 1f - remaining01) * Mathf.Lerp(.72f, 1.15f, charge);
            strikeRipple.transform.SetPositionAndRotation(origin + forward * (footprint.Reach * .53f)
                + Vector3.up * .052f, Quaternion.LookRotation(forward));
            strikeRipple.transform.localScale = new Vector3(edge, 1f, edge * .68f);
            Color color = hit ? HitTint : AttackTint;
            color.a = remaining01 * charge * (hit ? .56f : .28f);
            SetTint(strikeRipple, color);
        }

        public void Dispose()
        {
            ArenaArtParts.DestroyOwned(fill);
            ArenaArtParts.DestroyOwned(material);
        }

        private LineRenderer CreateLine(string name, Transform parent, float width)
        {
            var line = ArenaArtParts.Child(parent, name).AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void Shape(SwordMove move, SwordFootprint footprint)
        {
            float radius = footprint.Reach;
            float angle = footprint.Angle;
            float width = footprint.HalfWidth;
            lastMove = move;
            lastRadius = radius;
            lastAngle = angle;
            lastHalfWidth = width;
            bool fan = move == SwordMove.Horizontal;
            bool circle = move == SwordMove.Spin;
            vertices[0] = fan || circle ? Vector3.zero : Vector3.forward * (radius * 0.5f);
            for (int i = 0; i <= Segments; i++)
            {
                Vector3 point;
                if (fan || circle)
                {
                    float radians = (i / (float)Segments - 0.5f) * (circle ? Mathf.PI * 2f : angle * Mathf.Deg2Rad);
                    point = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians)) * radius;
                }
                else if (move == SwordMove.Wave)
                {
                    point = PathEdgePoint(i % Segments, radius, width);
                }
                else
                {
                    point = CapsuleEdgePoint(i % Segments, radius, width);
                }
                vertices[i + 1] = point;
                edge[i + 1] = point;
            }
            edge[0] = fan ? Vector3.zero : vertices[1];
            edge[edge.Length - 1] = edge[0];
            fill.vertices = vertices;
            fill.RecalculateBounds();
            outline.SetPositions(edge);
        }

        private static Vector3 CapsuleEdgePoint(int index, float length, float width)
        {
            int pointsOnArc = Segments / 2;
            bool farArc = index < pointsOnArc;
            float progress = (index % pointsOnArc) / (float)(pointsOnArc - 1);
            float radians = (progress + (farArc ? -0.5f : 0.5f)) * Mathf.PI;
            float cap = farArc ? length - width : width;
            return new Vector3(Mathf.Sin(radians) * width, 0f, cap + Mathf.Cos(radians) * width);
        }

        private static Vector3 PathEdgePoint(int index, float length, float width)
        {
            int pointsOnSide = Segments / 4;
            float progress = (index % pointsOnSide) / (float)pointsOnSide;
            switch (index / pointsOnSide)
            {
                case 0: return new Vector3(Mathf.Lerp(-width, width, progress), 0f, 0f);
                case 1: return new Vector3(width, 0f, length * progress);
                case 2: return new Vector3(Mathf.Lerp(width, -width, progress), 0f, length);
                default: return new Vector3(-width, 0f, length * (1f - progress));
            }
        }

        private void SetTint(Renderer renderer, Color color)
        {
            tint.SetColor(TintProperty, color);
            renderer.SetPropertyBlock(tint);
        }
    }
}
