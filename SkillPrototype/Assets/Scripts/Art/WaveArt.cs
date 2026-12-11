using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed class WaveArt : MonoBehaviour
    {
        public const float ImpactDuration = 0.32f;
        public const float TailDuration = 0.32f;
        private const float GroundLift = 0.024f;
        private const float FissureSpacing = 0.22f;
        private static readonly Color CrestTeal = new Color(0.10f, 0.81f, 0.92f);
        private static readonly Color CrestWhite = new Color(0.87f, 0.99f, 1f);
        private static readonly Color Dust = new Color(0.64f, 0.84f, 0.82f);
        private static readonly Color Crack = new Color(0.025f, 0.14f, 0.17f);
        private static Material sharedSurface;
        private static int surfaceUsers;
        private readonly List<Vector3> vertices = new List<Vector3>(640);
        private readonly List<Color> colors = new List<Color>(640);
        private readonly List<int> indices = new List<int>(1120);
        private Mesh mesh;

        public void Initialize()
        {
            if (mesh != null)
                return;

            if (sharedSurface == null)
            {
                sharedSurface = new Material(Shader.Find("Sprites/Default"))
                {
                    name = "Sword wave energy",
                    renderQueue = (int)RenderQueue.Transparent
                };
            }
            surfaceUsers++;
            mesh = new Mesh { name = "Sword wave geometry" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sharedSurface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Sample(Vector3 origin, Vector3 forward, float distance, float range, float speed, float charge, Vector3 muzzle,
            float entryLength, CombatEffectsSettings effects = null)
        {
            Initialize();
            distance = Mathf.Clamp(distance, 0f, range);
            speed = Mathf.Max(0.01f, speed);
            float age = distance / speed;
            float grounded = Ease(age / 0.105f);
            float strength = Mathf.Clamp01(charge);
            float halfWidth = SwordMoves.HalfWidth(SwordMove.Wave, 0f) * SwordMoves.WidthMultiplier(strength);
            float endFade = 1f - Ease(Mathf.InverseLerp(range * 0.82f, range, distance)) * 0.72f;
            Vector3 releasePoint = PlaceTravel(origin, forward, distance, range, effects, 1f);
            BeginMesh();

            Vector3 source = transform.InverseTransformPoint(muzzle + releasePoint);
            float lift = Mathf.Lerp(Mathf.Clamp(source.y, GroundLift, 2.6f), GroundLift, grounded);
            Vector3 leadingPoint = Vector3.up * lift;
            DrawContactLine(halfWidth, endFade * (.57f + .24f * strength));
            if (grounded < 1f)
                DrawRelease(source, leadingPoint, distance, entryLength, halfWidth, grounded, strength);

            DrawGroundLight(new Vector3(0f, GroundLift * .75f, -.44f), .68f + .19f * strength,
                .44f, endFade * grounded * (.22f + .18f * strength));
            DrawFissure(distance, speed, strength);
            DrawDust(distance, speed, strength);
            DrawWake(leadingPoint, grounded, strength, endFade);
            DrawCrest(leadingPoint, halfWidth * (effects?.WaveWidth ?? 1f), grounded, endFade, strength);
            CommitMesh();
        }

        public void SampleImpact(Vector3 position, Vector3 forward, float elapsed, float charge,
            float duration = ImpactDuration, float size = 1f)
        {
            Initialize();
            Place(position, forward);
            transform.localScale = Vector3.one * size;
            BeginMesh();
            float life = Mathf.Clamp01(elapsed / Mathf.Max(.02f, duration));
            float strength = Mathf.Clamp01(charge);
            float spread = Ease(life);
            float light = (1f - spread) * (0.83f + strength * 0.17f);
            DrawGroundLight(Vector3.up * GroundLift, .36f + spread * .73f, .45f + spread * .71f, light * .65f);
            for (int ray = 0; ray < 9; ray++)
            {
                float angle = (ray * 40f + 13f) * Mathf.Deg2Rad;
                Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 side = new Vector3(direction.z, 0f, -direction.x);
                float rayLength = (0.32f + Noise(ray) * 0.45f) * (1f + 0.35f * strength);
                Vector3 root = Vector3.up * GroundLift;
                Vector3 outer = root + direction * (rayLength * (0.68f + spread * 0.73f));
                Vector3 middle = Vector3.Lerp(root, outer, 0.54f) + side * ((ray % 2 == 0 ? 1f : -1f) * 0.085f);
                Strip(root, middle, 0.025f, Tint(CrestTeal, light * 0.74f), Tint(CrestTeal, light));
                Strip(middle, outer, 0.018f, Tint(CrestTeal, light), Tint(CrestTeal, 0f));

                Vector3 rising = outer + Vector3.up * ((0.42f + Noise(ray + 5) * 0.71f) * (0.47f + spread));
                Vector3 heel = Vector3.Lerp(middle, outer, 0.32f) + Vector3.up * (0.1f + spread * 0.13f);
                Triangle(heel - side * .055f, heel + side * .055f, rising,
                    Tint(CrestWhite, light), Tint(CrestTeal, light), Tint(CrestWhite, light * .22f));
            }
            CommitMesh();
        }

        public void SampleTail(Vector3 origin, Vector3 forward, float range, float speed, float charge, float elapsed,
            float duration = TailDuration, float size = 1f, CombatEffectsSettings effects = null)
        {
            Initialize();
            PlaceTravel(origin, forward, range, range, effects, size);
            BeginMesh();
            float strength = Mathf.Clamp01(charge);
            elapsed *= TailDuration / Mathf.Max(.02f, duration);
            DrawFissure(range, Mathf.Max(.01f, speed), strength, elapsed);
            DrawDust(range, Mathf.Max(.01f, speed), strength, elapsed);
            CommitMesh();
        }

        private void DrawContactLine(float halfWidth, float brightness)
        {
            // The bright ground edge occupies the same plane and width as the crossing test.
            int start = vertices.Count;
            Add(new Vector3(-halfWidth, GroundLift, 0f), Tint(CrestWhite, brightness));
            Add(new Vector3(halfWidth, GroundLift, 0f), Tint(CrestWhite, brightness));
            Add(new Vector3(halfWidth, GroundLift, -.054f), Tint(CrestTeal, brightness * .69f));
            Add(new Vector3(-halfWidth, GroundLift, -.054f), Tint(CrestTeal, brightness * .69f));
            Quad(start, start + 1, start + 2, start + 3);
        }

        private void DrawCrest(Vector3 center, float halfWidth, float formation, float endFade, float charge)
        {
            const int divisions = 20;
            float size = Mathf.Lerp(.70f, 1f, formation);
            float brightness = (0.78f + 0.22f * charge) * endFade;
            int previous = -1;
            for (int i = 0; i <= divisions; i++)
            {
                float side = i * 2f / divisions - 1f;
                float arch = 1f - side * side;
                Vector3 nose = center + new Vector3(side * halfWidth * size,
                    (.042f + arch * (.12f + charge * .12f) + side * .10f * (1f - formation)) * size,
                    (arch - 1f) * .42f * size);
                float opacity = brightness * Ease(arch * 4f);
                int row = vertices.Count;
                Add(nose + new Vector3(0f, -0.02f, -0.18f * size), Tint(CrestTeal, 0f));
                Add(nose + new Vector3(0f, 0.012f, -(0.086f + charge * 0.032f) * size), Tint(CrestTeal, opacity));
                Add(nose, Tint(CrestWhite, opacity));
                Add(nose + new Vector3(0f, .048f * size, -.03f * size), Tint(CrestWhite, 0f));
                if (previous >= 0)
                    for (int band = 0; band < 3; band++)
                        Quad(previous + band, previous + band + 1, row + band + 1, row + band);
                previous = row;
            }
        }

        // Long translucent vanes fold back from the pressure front. Their thin white edge reads
        // from the normal game camera, even when the wave is moving toward the screen.
        private void DrawWake(Vector3 head, float formed, float power, float fade)
        {
            float opacity = formed * fade;
            float length = .67f + power * .69f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 root = head + new Vector3(side * .06f, .18f, -.03f);
                Vector3 ridge = head + new Vector3(side * .42f, .33f + .16f * power, -.29f);
                Vector3 edge = head + new Vector3(side * .55f, .07f, -.24f);
                Vector3 tip = head + new Vector3(side * (.55f + .22f * power), .14f + .07f * power, -length);
                Triangle(root, ridge, edge, Tint(CrestWhite, opacity * .81f), Tint(CrestTeal, opacity * .95f),
                    Tint(CrestTeal, opacity * .23f));
                Triangle(ridge, tip, edge, Tint(CrestTeal, opacity * .89f), Tint(CrestTeal, opacity * .04f),
                    Tint(CrestTeal, opacity * .23f));
                Strip(ridge, tip, .021f + power * .012f, Tint(CrestWhite, opacity), Tint(CrestTeal, 0f));
            }
        }

        private void DrawGroundLight(Vector3 center, float width, float length, float strength)
        {
            const int segments = 16;
            int hub = vertices.Count;
            Add(center, Tint(CrestTeal, strength));
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * (2f * Mathf.PI / segments);
                Add(center + new Vector3(Mathf.Cos(angle) * width, 0f, Mathf.Sin(angle) * length), Tint(CrestTeal, 0f));
                if (i == 0) continue;
                indices.Add(hub);
                indices.Add(hub + i);
                indices.Add(hub + i + 1);
            }
        }

        private void DrawRelease(Vector3 source, Vector3 head, float travelled, float entryLength, float halfWidth,
            float grounded, float charge)
        {
            float light = (1f - grounded) * (.76f + .24f * charge);
            Vector3 leftFray = source + new Vector3(-.62f, -.06f, -.21f);
            Vector3 rightRim = Vector3.Lerp(source, head, .53f) + new Vector3(.37f, .10f, -.10f);
            Strip(leftFray, source, .047f, Tint(CrestTeal, 0f), Tint(CrestWhite, light));
            Strip(source, rightRim, .052f, Tint(CrestWhite, light), Tint(CrestTeal, light * .72f));
            Strip(rightRim, head, .037f, Tint(CrestTeal, light * .72f), Tint(CrestWhite, light * .39f));

            // At release the blade also sweeps the near end of the corridor before its front travels.
            Vector3 start = new Vector3(0f, GroundLift * .95f, -(entryLength + travelled));
            Vector3 end = new Vector3(0f, start.y, -travelled);
            Strip(start, end, halfWidth, Tint(CrestTeal, light * .14f), Tint(CrestTeal, light * .37f));
        }

        private void DrawFissure(float distance, float speed, float charge, float elapsed = 0f)
        {
            int first = Mathf.CeilToInt(Mathf.Max(0f, distance - speed * Mathf.Max(0f, TailDuration - elapsed)) / FissureSpacing);
            int last = Mathf.FloorToInt(distance / FissureSpacing);
            for (int i = first; i < last; i++)
            {
                Vector3 a = FissurePoint(i, distance);
                Vector3 b = FissurePoint(i + 1, distance);
                float strength = 1f - Ease(((distance - i * FissureSpacing) / speed + elapsed) / TailDuration);
                float thickness = (0.021f + Noise(i * 3) * 0.065f) * (1f + charge * 0.3f);
                Strip(a, b, thickness, Tint(Crack, strength * .68f), Tint(Crack, strength * .68f));
                Strip(a + Vector3.up * 0.006f, b + Vector3.up * 0.006f, thickness * .29f,
                    Tint(CrestTeal, strength * .61f), Tint(CrestTeal, strength * (.64f + charge * .18f)));
                if (i % 3 == 1)
                {
                    float side = (i % 2 == 0 ? 1f : -1f);
                    Vector3 fork = a + new Vector3(side * .20f, 0f, .055f);
                    Vector3 tip = fork + new Vector3(side * .16f, 0f, .21f);
                    Strip(a, fork, .028f, Tint(Crack, strength * .72f), Tint(Crack, strength * .64f));
                    Strip(fork, tip, .016f, Tint(Crack, strength * .64f), Tint(Crack, 0f));
                }
            }
        }

        private void DrawDust(float distance, float speed, float charge, float elapsed = 0f)
        {
            const float spacing = 0.34f;
            int latest = Mathf.FloorToInt(distance / spacing);
            for (int mark = latest; mark >= Mathf.Max(0, latest - 10); mark--)
            {
                float depth = mark * spacing - distance;
                float age = -depth / speed + elapsed;
                float life = age / .21f;
                if (life >= 1f)
                    break;
                for (int side = -1; side <= 1; side += 2)
                {
                    float noise = Noise(mark * 9 + side + 2);
                    Vector3 center = new Vector3(side * (.34f + life * .38f + noise * .13f),
                        .045f + Mathf.Sin(life * Mathf.PI) * (.11f + noise * .2f), depth - life * .27f);
                    float alpha = (1f - Ease(life)) * (.24f + charge * .19f);
                    float size = (.055f + life * .13f) * (.6f + noise);
                    Vector3 tip = center + new Vector3(side * size, size * .54f, -size * 1.9f);
                    Triangle(center + Vector3.left * size, center + Vector3.right * size, tip,
                        Tint(Dust, 0f), Tint(Dust, alpha), Tint(Dust, 0f));
                    if ((mark + side + 1) % 3 != 0) continue;
                    // A lit face and a shadow face give the broken stone volume in the fixed camera.
                    Vector3 chip = center + Vector3.up * (.09f + (1f - life) * .09f);
                    Vector3 peak = chip + new Vector3(side * size * .64f, size * 1.5f, size * .2f);
                    Vector3 baseEdge = chip - Vector3.forward * size * .7f;
                    float solid = (1f - life) * (.65f + .3f * charge);
                    Triangle(chip - Vector3.right * size * .64f, baseEdge, peak,
                        Tint(Crack, solid), Tint(Crack, solid), Tint(Dust, solid));
                    Triangle(baseEdge, chip + Vector3.right * size * .75f, peak,
                        Tint(Crack, solid), Tint(Dust, solid), Tint(CrestWhite, solid));
                }
            }
        }

        private static Vector3 FissurePoint(int mark, float distance)
        {
            return new Vector3((Noise(mark * 29) - .5f) * .18f, GroundLift, mark * FissureSpacing - distance);
        }

        private void Strip(Vector3 a, Vector3 b, float width, Color near, Color far)
        {
            Vector3 lateral = Vector3.Cross(Vector3.up, b - a).normalized;
            if (lateral.sqrMagnitude < .5f) lateral = Vector3.right;
            lateral *= width;
            int index = vertices.Count;
            Add(a - lateral, near);
            Add(a + lateral, near);
            Add(b + lateral, far);
            Add(b - lateral, far);
            Quad(index, index + 1, index + 2, index + 3);
        }

        private void Triangle(Vector3 first, Vector3 second, Vector3 third, Color firstColor, Color secondColor, Color thirdColor)
        {
            int index = vertices.Count;
            Add(first, firstColor);
            Add(second, secondColor);
            Add(third, thirdColor);
            indices.Add(index);
            indices.Add(index + 1);
            indices.Add(index + 2);
        }

        private void Quad(int a, int b, int c, int d)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
            indices.Add(a);
            indices.Add(c);
            indices.Add(d);
        }

        private void Add(Vector3 point, Color color)
        {
            vertices.Add(point);
            colors.Add(color);
        }

        private void Place(Vector3 position, Vector3 forward)
        {
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(FlatDirection(forward), Vector3.up));
        }

        private Vector3 PlaceTravel(Vector3 origin, Vector3 forward, float distance, float range,
            CombatEffectsSettings effects, float size)
        {
            Vector3 flat = FlatDirection(forward);
            Quaternion cast = Quaternion.LookRotation(flat, Vector3.up);
            Vector3 startOffset = cast * (effects?.WaveStartOffset ?? Vector3.zero);
            Vector3 endOffset = cast * (effects?.WaveEndOffset ?? Vector3.zero);
            Vector3 path = flat * range + endOffset - startOffset;
            float length = path.magnitude;
            Vector3 direction = length > .001f ? path / length : flat;
            Vector3 up = Mathf.Abs(direction.y) < .999f ? Vector3.up : cast * Vector3.right;
            float progress = range > .001f ? distance / range : 0f;
            Vector3 position = origin + startOffset + path * progress;
            Quaternion rotation = Quaternion.LookRotation(direction, up) * Quaternion.Euler(effects?.WaveEuler ?? Vector3.zero);
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = new Vector3(size, size, range > .001f ? Mathf.Max(.001f, length / range) : 1f);
            return startOffset;
        }

        private static Vector3 FlatDirection(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }

        private static Color Tint(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static float Noise(int index)
        {
            uint bits = unchecked((uint)(index + 1) * 747796405u + 2891336453u);
            return ((bits ^ (bits >> 15)) & 1023u) / 1023f;
        }

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

        private void BeginMesh()
        {
            vertices.Clear();
            colors.Clear();
            indices.Clear();
        }

        private void CommitMesh()
        {
            mesh.Clear(false);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        internal void ReleaseArt()
        {
            if (mesh == null)
                return;
            ArenaArtParts.DestroyOwned(mesh);
            mesh = null;
            if (--surfaceUsers == 0 && sharedSurface != null)
            {
                ArenaArtParts.DestroyOwned(sharedSurface);
                sharedSurface = null;
            }
        }

        private void OnDestroy() => ReleaseArt();
    }
}
