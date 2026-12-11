using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed class GunShotArt : MonoBehaviour
    {
        public const float ImpactDuration = .20f;
        private static Material boltSurface;
        private static Mesh pistolBolt;
        private static Mesh machineBolt;
        private static int viewCount;
        private MeshFilter filter;
        private MeshRenderer view;
        private Mesh bolt;
        private Mesh sparks;
        private Color tint;
        private bool hit;
        private float impactAge = ImpactDuration;
        private float effectDuration = ImpactDuration;
        private List<Vector3> points;
        private List<Color> colors;
        private List<int> triangles;

        // The weapon pool may rent the same object for a different weapon on its next shot.
        public void Build(GunKind kind)
        {
            if (filter == null)
            {
                if (boltSurface == null)
                {
                    boltSurface = new Material(Shader.Find("Sprites/Default")) { name = "Energy rounds" };
                    pistolBolt = BuildTracer(false);
                    machineBolt = BuildTracer(true);
                }
                viewCount++;
                filter = gameObject.AddComponent<MeshFilter>();
                view = gameObject.AddComponent<MeshRenderer>();
                view.sharedMaterial = boltSurface;
                view.shadowCastingMode = ShadowCastingMode.Off;
                view.receiveShadows = false;
            }

            bool machine = kind != GunKind.Pistol;
            tint = machine ? new Color(.32f, .92f, 1f) : new Color(1f, .72f, .32f);
            bolt = machine ? machineBolt : pistolBolt;
            ResetForShot();
        }

        public void ResetForShot()
        {
            filter.sharedMesh = bolt;
            impactAge = ImpactDuration;
            view.enabled = true;
            transform.localScale = Vector3.one;
        }

        public void Track(Vector3 position, Vector3 forward, float travelSeconds, bool visible = true, float size = 1f)
        {
            view.enabled = visible;
            transform.SetPositionAndRotation(position, Face(forward));
            float length = Mathf.Lerp(.38f, 1f, Mathf.SmoothStep(0f, 1f, travelSeconds / .040f));
            transform.localScale = new Vector3(size, size, length * size);
        }

        public void Impact(Vector3 point, Vector3 forward, bool hit, TimedEffect effect = null)
        {
            view.enabled = effect == null || effect.Enabled;
            if (!view.enabled) return;
            this.hit = hit;
            impactAge = 0f;
            effectDuration = Mathf.Max(.02f, effect?.Duration ?? ImpactDuration);
            forward.y = 0f;
            transform.SetPositionAndRotation(point, Face(forward));
            transform.localScale = Vector3.one * (effect?.Size ?? 1f);
            if (sparks == null)
            {
                sparks = new Mesh { name = "Round impact" };
                sparks.MarkDynamic();
                points = new List<Vector3>(108);
                colors = new List<Color>(108);
                triangles = new List<int>(196);
            }
            filter.sharedMesh = sparks;
            SampleImpact();
        }

        public bool TickImpact(float dt)
        {
            if (!view.enabled) return false;
            impactAge = Mathf.Min(effectDuration, impactAge + Mathf.Max(0f, dt));
            if (impactAge >= effectDuration)
                return false;

            SampleImpact();
            return true;
        }

        private void SampleImpact()
        {
            float time = impactAge / effectDuration;
            float spread = Mathf.SmoothStep(0f, 1f, time);
            float glow = (hit ? .97f : .42f) * (1f - spread);
            float reach = (hit ? .25f : .14f) + spread * .32f;
            points.Clear();
            colors.Clear();
            triangles.Clear();

            for (int i = 0; i < (hit ? 7 : 5); i++)
            {
                float angle = (i * 52f + 13f) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 side = new Vector3(radial.z, 0f, -radial.x);
                Vector3 start = radial * (reach * .35f) + Vector3.up * .011f;
                Vector3 endpoint = radial * (reach * (.72f + i % 3 * .18f))
                    + Vector3.up * ((hit ? .17f : .068f) * (.45f + spread));
                int first = points.Count;
                Add(start - side * .026f, Color.white, glow);
                Add(start + side * .038f, tint, glow);
                Add(endpoint, tint, 0f);
                AddTriangle(first, first + 1, first + 2);
            }

            const int sides = 20;
            for (int index = 0; index <= sides; index++)
            {
                float angle = 2f * Mathf.PI * index / sides;
                Vector3 radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                int first = points.Count;
                Add(radial * (reach * .45f) + Vector3.up * .021f, tint, glow * .55f);
                Add(radial * (reach * .91f) + Vector3.up * .031f, tint, 0f);
                if (index == 0) continue;
                AddTriangle(first, first + 1, first - 1);
                AddTriangle(first, first - 1, first - 2);
            }
            sparks.Clear(false);
            sparks.SetVertices(points);
            sparks.SetColors(colors);
            sparks.SetTriangles(triangles, 0);
        }

        private void Add(Vector3 point, Color color, float alpha)
        {
            color.a = alpha;
            points.Add(point);
            colors.Add(color);
        }

        private void AddTriangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private static Mesh BuildTracer(bool machine)
        {
            var vertices = new Vector3[20];
            var colors = new Color[20];
            var triangles = new int[54];
            float width = machine ? .077f : .066f;
            float tail = machine ? .40f : .61f;
            Color edge = machine ? new Color(.30f, .89f, 1f) : new Color(1f, .71f, .32f);
            for (int face = 0; face < 2; face++)
            {
                Vector3 across = face == 0 ? Vector3.right : Vector3.up;
                int first = face * 10;
                vertices[first] = Vector3.forward * .125f;
                vertices[first + 1] = across * width + Vector3.back * .057f;
                vertices[first + 2] = Vector3.back * tail + across * (width * .18f);
                vertices[first + 3] = Vector3.back * (tail * .80f) - across * (width * .27f);
                vertices[first + 4] = -across * width + Vector3.back * .045f;
                vertices[first + 5] = Vector3.back * .027f;
                vertices[first + 6] = Vector3.forward * .080f;
                vertices[first + 7] = across * width * .36f + Vector3.back * .067f;
                vertices[first + 8] = Vector3.back * (tail * .50f);
                vertices[first + 9] = -across * width * .36f + Vector3.back * .067f;
                colors[first] = edge;
                colors[first + 1] = colors[first + 4] = new Color(edge.r, edge.g, edge.b, .13f);
                colors[first + 2] = colors[first + 3] = new Color(edge.r, edge.g, edge.b, 0f);
                colors[first + 5] = new Color(edge.r, edge.g, edge.b, .90f);
                colors[first + 6] = Color.white;
                colors[first + 7] = colors[first + 9] = new Color(1f, 1f, 1f, .29f);
                colors[first + 8] = new Color(edge.r, edge.g, edge.b, .29f);

                int triangle = face * 27;
                for (int i = 0; i < 5; i++)
                {
                    triangles[triangle + i * 3] = first + 5;
                    triangles[triangle + i * 3 + 1] = first + i;
                    triangles[triangle + i * 3 + 2] = first + (i + 1) % 5;
                }
                for (int i = 0; i < 4; i++)
                {
                    triangles[triangle + 15 + i * 3] = first + 5;
                    triangles[triangle + 15 + i * 3 + 1] = first + 6 + i;
                    triangles[triangle + 15 + i * 3 + 2] = first + 6 + (i + 1) % 4;
                }
            }
            var result = new Mesh { name = machine ? "Machine round trail" : "Pistol round trail" };
            result.SetVertices(vertices);
            result.SetColors(colors);
            result.SetIndices(triangles, MeshTopology.Triangles, 0);
            return result;
        }

        private static Quaternion Face(Vector3 direction)
        {
            if (direction.sqrMagnitude < .0001f) return Quaternion.identity;
            Vector3 up = Mathf.Abs(direction.normalized.y) > .99f ? Vector3.right : Vector3.up;
            return Quaternion.LookRotation(direction, up);
        }

        internal void ReleaseArt()
        {
            ArenaArtParts.DestroyOwned(sparks);
            sparks = null;
            if (filter == null) return;
            filter = null;
            if (--viewCount != 0) return;
            ArenaArtParts.DestroyOwned(boltSurface);
            ArenaArtParts.DestroyOwned(pistolBolt);
            ArenaArtParts.DestroyOwned(machineBolt);
            boltSurface = null;
            pistolBolt = machineBolt = null;
        }

        private void OnDestroy() => ReleaseArt();
    }
}
