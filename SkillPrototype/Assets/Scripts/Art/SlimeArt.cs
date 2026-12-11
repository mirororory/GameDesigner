using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class SlimeArt : MonoBehaviour
    {
        private const float FlashDuration = .12f;
        private const float DefeatDuration = .32f;
        private const int CapSteps = 10;
        private readonly Vector3[] warningPoints = new Vector3[2 * (CapSteps + 1) + 1];
        private readonly Vector3[] arrowPoints = new Vector3[24];
        private ArenaArtParts parts;
        private SlimeKind kind;
        private float visualScale = 1f;
        private Transform body;
        private Transform mouth;
        private Transform leftSac;
        private Transform rightSac;
        private Transform shadow;
        private Transform warning;
        private Mesh warningMesh;
        private Mesh arrowMesh;
        private LineRenderer warningEdge;
        private Material warningFill;
        private Material warningMark;
        private MeshRenderer dashStreak;
        private Material skin;
        private Material dissolve;
        private MeshRenderer[] bodyRenderers;
        private Material[] bodyMaterials;
        private Color skinColor;
        private Color warningColor;
        private Vector3 mouthScale;
        private Vector3 sacScale;
        private float warningLength = -1f;
        private float warningWidth = -1f;
        private float tellStrength;
        private float clock;
        private float previousHeight;
        private float landing;
        private float flash;
        private float flashStrength = 1f;
        private float defeat;
        private Vector3 hitDirection;
        private float hitStrength;
        private Quaternion defeatRotation;
        private bool defeated;
        private bool defeatDirected;
        private bool dissolving;
        private SlimePhase previousPhase;
        public Vector3 MouthPosition => mouth.position;

        public void Build(SlimeKind slimeKind, EnemyArchetype archetype = null)
        {
            if (parts != null)
                return;

            kind = slimeKind;
            bool hopper = kind == SlimeKind.Hopper;
            parts = new ArenaArtParts();
            skinColor = hopper ? new Color32(212, 84, 49, 255) : new Color32(122, 89, 184, 255);
            warningColor = hopper ? new Color32(255, 146, 58, 255) : new Color32(213, 159, 255, 255);
            if (archetype)
            {
                skinColor = archetype.BodyColor;
                warningColor = archetype.WarningColor;
                visualScale = Mathf.Clamp(archetype.VisualScale, .5f, 2f);
            }
            skin = parts.Surface("Gel skin", skinColor, .32f);
            Material underbelly = parts.Surface("Deep gel", hopper ? new Color32(136, 46, 37, 255)
                : new Color32(56, 46, 120, 255), .22f);
            Material highlight = parts.Surface("Light gel", hopper ? new Color32(246, 151, 73, 255)
                : new Color32(160, 148, 231, 255), .37f);
            Material ink = parts.Surface("Face ink", new Color32(35, 24, 52, 255));
            Material eyeLight = parts.Surface("Eye glints", new Color32(255, 237, 192, 255));
            Material teeth = parts.Surface("Pale ridges", hopper ? new Color32(255, 204, 129, 255)
                : new Color32(204, 223, 247, 255), .2f);
            dissolve = parts.RibbonMaterial();
            dissolve.name = "Dissolving gel";

            body = ArenaArtParts.Pivot(transform, "Squash and stretch", Vector3.zero);
            float width = hopper ? 1.40f : 1.55f;
            float height = hopper ? 1.19f : 1.23f;
            float depth = hopper ? 1.30f : 1.43f;
            parts.Part(body, "Slime body", BuildGel(), Vector3.zero, new Vector3(width, height, depth), skin);
            parts.Round(body, "Skirt rim", new Vector3(0f, .13f, 0f), new Vector3(width, .24f, depth), underbelly);
            parts.Round(body, "Belly highlight", new Vector3(0f, .48f, .43f), new Vector3(.94f, .40f, .37f), highlight);
            Transform face = ArenaArtParts.Pivot(body, "Face", new Vector3(0f, hopper ? .83f : .87f, .50f));
            face.localRotation = Quaternion.Euler(-52f, 0f, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                float eyeX = side * .22f;
                parts.Round(face, side < 0 ? "Left eye" : "Right eye", new Vector3(eyeX, .06f, .021f),
                    new Vector3(hopper ? .19f : .217f, hopper ? .22f : .18f, .11f), ink);
                parts.Round(face, "Eye glint", new Vector3(eyeX - .027f, .109f, .069f),
                    new Vector3(.051f, .062f, .029f), eyeLight);
                if (hopper)
                {
                    MeshRenderer brow = parts.Block(face, "Brow", new Vector3(eyeX, .159f, .058f),
                        new Vector3(.235f, .067f, .070f), underbelly);
                    brow.transform.localRotation = Quaternion.Euler(0f, 0f, side * 13f);
                    BuildRamHorn(side, teeth, highlight);
                }
            }

            mouth = parts.Round(face, hopper ? "Snarl" : "Goo nozzle", new Vector3(0f, -.168f, .036f),
                hopper ? new Vector3(.36f, .10f, .12f) : new Vector3(.28f, .205f, .12f), ink).transform;
            mouthScale = mouth.localScale;
            if (hopper)
            {
                parts.Block(face, "Left tooth", new Vector3(-.105f, -.145f, .084f), new Vector3(.065f, .078f, .037f), teeth);
                parts.Block(face, "Right tooth", new Vector3(.105f, -.145f, .084f), new Vector3(.065f, .078f, .037f), teeth);
                parts.Round(body, "Crown stripe", new Vector3(0f, .95f, -.30f), new Vector3(.59f, .42f, .60f), highlight);
            }
            else
            {
                leftSac = BuildSac(-1, highlight, teeth);
                rightSac = BuildSac(1, highlight, teeth);
                sacScale = leftSac.localScale;
                parts.Round(body, "Crown bubble", new Vector3(0f, 1.16f, -.15f), new Vector3(.64f, .63f, .60f), highlight);
                parts.Round(body, "Crown sheen", new Vector3(-.15f, 1.388f, -.21f), new Vector3(.20f, .102f, .28f), teeth);
            }

            bodyRenderers = body.GetComponentsInChildren<MeshRenderer>();
            bodyMaterials = new Material[bodyRenderers.Length];
            for (int i = 0; i < bodyRenderers.Length; i++)
                bodyMaterials[i] = bodyRenderers[i].sharedMaterial;
            BuildPresentation(archetype);

            Material shade = parts.RibbonMaterial();
            shade.name = "Landing shadow";
            shade.color = new Color32(12, 15, 38, 105);
            MeshRenderer shadowRenderer = parts.Part(transform, "Landing shadow", GroundDisc(), Vector3.up * .018f,
                new Vector3(.77f, 1f, .62f), shade);
            ClearShadows(shadowRenderer);
            shadow = shadowRenderer.transform;
            BuildWarning();
            BuildDashStreak();
            ResetPose();
        }

        public void Pose(SlimePhase phase, float phase01, float hopHeight, Vector3 lockedAim, float dt,
            float hitAge = 1f, float wallPressure = 0f)
        {
            if (phase == SlimePhase.Dead && !defeated)
                Defeat(hitAge < 1f);

            if (defeated)
            {
                SampleDefeat(dt, defeatDirected ? hopHeight : previousHeight, hitAge, wallPressure);
                SamplePresentation(phase, phase01, Mathf.Clamp01(flash / FlashDuration));
                return;
            }

            clock += dt;
            if ((previousHeight > .035f && hopHeight < .025f)
                || previousPhase == SlimePhase.Lunge && phase == SlimePhase.Recover)
                landing = .15f;

            previousPhase = phase;
            previousHeight = hopHeight;
            float breathing = Mathf.Sin(clock * 4.5f);
            float air = Ease(hopHeight / .42f);
            float impact = Ease(landing / .15f);
            bool hopper = kind == SlimeKind.Hopper;
            bool winding = phase == SlimePhase.Telegraph;
            bool lunging = phase == SlimePhase.Lunge;
            float recovery = phase == SlimePhase.Recover ? 1f - Ease(phase01 / .44f) : 0f;
            float compress = winding && hopper ? Ease(phase01) : 0f;
            float pressure = winding && !hopper ? Ease(phase01) : 0f;
            float lunge = lunging ? 1f - Ease(phase01 * .74f) : 0f;
            if (hopper && phase is SlimePhase.Approach or SlimePhase.Patrol or SlimePhase.Retreat)
                compress = Mathf.Max(compress, (1f - air) * .22f);

            float width = 1f + .032f * breathing - .20f * air + .25f * impact + .28f * compress + .12f * pressure - .15f * lunge;
            float height = 1f + .034f * breathing + .33f * air - .29f * impact - .28f * compress + .11f * pressure - .16f * lunge;
            float depth = 1f - .022f * breathing - .10f * air + .19f * impact + .12f * compress + .34f * lunge + .12f * recovery;
            body.localPosition = Vector3.up * hopHeight;
            body.localScale = new Vector3(width, height, depth) * visualScale;
            body.localRotation = Quaternion.Euler(12f * lunge + 5f * compress - 9f * recovery, 0f, -7f * impact);
            ApplyHitShape(hitAge, wallPressure);
            shadow.localScale = new Vector3((.77f - .20f * air) * visualScale, 1f, (.62f - .14f * air) * visualScale);
            float pressureMouth = pressure + recovery * .55f;
            mouth.localScale = Vector3.Scale(mouthScale, new Vector3(1f - pressure * .40f, 1f + pressureMouth * .45f, 1f));
            if (leftSac != null)
            {
                float swelling = 1f + pressure * .47f;
                leftSac.localScale = sacScale * swelling;
                rightSac.localScale = sacScale * swelling;
            }

            Color tinted = Color.Lerp(skinColor, warningColor, compress * .33f + pressure * .26f);
            skin.color = Color.Lerp(tinted, Color.white, flashStrength * .85f * Mathf.Clamp01(flash / FlashDuration));
            SamplePresentation(phase, phase01, flashStrength * .85f * Mathf.Clamp01(flash / FlashDuration));
            tellStrength = winding ? Ease(phase01) : 0f;
            UpdateDashStreak(lunging, phase01, lockedAim);
            flash = Mathf.Max(0f, flash - dt);
            landing = Mathf.Max(0f, landing - dt);
        }

        public void SetTelegraph(Vector3 origin, Vector3 forward, float length, float halfWidth, bool visible)
        {
            bool show = visible && !defeated && length > 0f && halfWidth > 0f;
            if (warning.gameObject.activeSelf != show)
                warning.gameObject.SetActive(show);
            if (!show)
                return;

            forward.y = 0f;
            if (forward.sqrMagnitude < .001f)
                forward = transform.forward;

            warning.SetPositionAndRotation(origin + Vector3.up * .035f, Quaternion.LookRotation(forward));
            if (!Mathf.Approximately(warningLength, length) || !Mathf.Approximately(warningWidth, halfWidth))
                SetWarningShape(length, halfWidth);

            Color tint = warningColor;
            tint.a = Mathf.Lerp(.14f, .32f, tellStrength);
            warningFill.color = tint;
            tint.a = Mathf.Lerp(.69f, 1f, tellStrength);
            warningMark.color = tint;
        }

        internal void SampleWorkbenchWarning(float progress)
        {
            if (parts == null)
            {
                parts = new ArenaArtParts();
                warningColor = new Color32(255, 139, 66, 255);
                BuildWarning();
                SetWarningShape(2.7f, .62f);
            }
            warning.localPosition = Vector3.up * .035f;
            tellStrength = Ease(progress);
            Color tint = warningColor;
            tint.a = Mathf.Lerp(.14f, .32f, tellStrength);
            warningFill.color = tint;
            tint.a = Mathf.Lerp(.69f, 1f, tellStrength);
            warningMark.color = tint;
        }

        public void Hit(Vector3 direction = default, float strength = 0f, float flashAmount = 1f)
        {
            if (defeated)
                return;

            if (strength > 0f)
            {
                hitDirection = transform.InverseTransformDirection(direction);
                hitStrength = strength;
            }
            flash = FlashDuration;
            flashStrength = flashAmount;
            skin.color = Color.Lerp(skinColor, Color.white, .85f);
        }

        private void ApplyHitShape(float age, float wallPressure)
        {
            if (age >= 1f || hitStrength <= 0f)
                return;

            float squeeze = (1f - Ease(age / .25f)) * hitStrength;
            float lean = Ease(age / .19f) * (1f - Ease((age - .28f) / .53f)) * hitStrength;
            float rebound = Ease((age - .54f) / .19f) * (1f - Ease((age - .73f) / .27f)) * hitStrength;
            float crush = squeeze + lean * wallPressure * .70f;
            float carry = lean * (1f - .72f * wallPressure);
            Vector3 direction = hitDirection;
            Vector3 axis = Vector3.Cross(Vector3.up, direction);
            float stretchX = Mathf.Abs(direction.x), stretchZ = Mathf.Abs(direction.z);
            body.localScale = Vector3.Scale(body.localScale, new Vector3(
                1f + crush * (.24f - .59f * stretchX) + carry * .27f * stretchX,
                1f - crush * .28f + carry * .12f - rebound * .05f,
                1f + crush * (.24f - .59f * stretchZ) + carry * .27f * stretchZ));
            body.localPosition += direction * ((squeeze * .038f + carry * .105f) * (1f - wallPressure));
            body.localRotation = Quaternion.AngleAxis(squeeze * 15f + carry * 29f - rebound * 8f, axis) * body.localRotation;
        }

        public void Defeat(bool directed = false)
        {
            if (defeated)
                return;

            defeated = true;
            defeatDirected = directed;
            defeat = 0f;
            defeatRotation = body.localRotation;
            skin.color = Color.white;
            warning.gameObject.SetActive(false);
            dashStreak.enabled = false;
        }

        public void ResetPose()
        {
            clock = previousHeight = landing = flash = defeat = 0f;
            hitStrength = 0f;
            previousPhase = SlimePhase.Idle;
            defeated = false;
            if (dissolving)
            {
                for (int i = 0; i < bodyRenderers.Length; i++)
                {
                    bodyRenderers[i].sharedMaterial = bodyMaterials[i];
                    bodyRenderers[i].shadowCastingMode = ShadowCastingMode.On;
                }
                dissolving = false;
            }

            body.gameObject.SetActive(true);
            shadow.gameObject.SetActive(true);
            warning.gameObject.SetActive(false);
            dashStreak.enabled = false;
            Pose(SlimePhase.Idle, 0f, 0f, transform.forward, 0f);
        }

        private void BuildRamHorn(int side, Material ivory, Material baseColor)
        {
            Transform horn = ArenaArtParts.Pivot(body, side < 0 ? "Left ram crest" : "Right ram crest",
                new Vector3(side * .47f, .94f, .04f));
            horn.localRotation = Quaternion.Euler(-28f, -side * 11f, -side * 24f);
            parts.Round(horn, "Crest root", new Vector3(0f, .11f, 0f), new Vector3(.34f, .37f, .39f), baseColor);
            parts.Round(horn, "Crest ridge", new Vector3(0f, .25f, .01f), new Vector3(.235f, .36f, .25f), ivory);
            parts.Round(horn, "Crest point", new Vector3(side * .018f, .41f, -.067f), new Vector3(.124f, .29f, .146f), ivory)
                .transform.localRotation = Quaternion.Euler(-19f, 0f, -side * 18f);
        }

        private Transform BuildSac(int side, Material skinMaterial, Material sheen)
        {
            Transform sac = ArenaArtParts.Pivot(body, side < 0 ? "Left pressure sac" : "Right pressure sac",
                new Vector3(side * .58f, .43f, .18f));
            parts.Round(sac, "Pressure sac", Vector3.zero, new Vector3(.54f, .63f, .66f), skinMaterial);
            parts.Round(sac, "Bubble sheen", new Vector3(side * .092f, .18f, .072f), new Vector3(.13f, .11f, .23f), sheen);
            return sac;
        }

        private void SampleDefeat(float dt, float hopHeight, float hitAge, float wallPressure)
        {
            if (defeat >= DefeatDuration)
                return;

            defeat = Mathf.Min(DefeatDuration, defeat + dt);
            float collapse = Ease(defeat / DefeatDuration);
            body.localPosition = Vector3.up * Mathf.Lerp(hopHeight, -.04f, collapse);
            body.localScale = new Vector3(1f + .35f * collapse, 1f - .88f * collapse, 1f + .31f * collapse) * visualScale;
            body.localRotation = Quaternion.Slerp(defeatRotation, Quaternion.identity, collapse);
            ApplyHitShape(hitAge, wallPressure);
            if (defeat < .048f)
                return;

            if (!dissolving)
            {
                foreach (MeshRenderer renderer in bodyRenderers)
                {
                    renderer.sharedMaterial = dissolve;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                dissolving = true;
            }

            Color color = Color.Lerp(Color.white, skinColor, collapse);
            color.a = 1f - collapse;
            dissolve.color = color;
            if (defeat >= DefeatDuration)
            {
                body.gameObject.SetActive(false);
                shadow.gameObject.SetActive(false);
            }
        }

        private void BuildWarning()
        {
            warning = ArenaArtParts.Pivot(transform, "Locked attack path", Vector3.zero);
            warningFill = parts.RibbonMaterial();
            warningFill.name = "Attack warning fill";
            warningMark = parts.RibbonMaterial();
            warningMark.name = "Attack warning markings";

            warningMesh = parts.MakeMesh("Attack warning capsule");
            warningMesh.vertices = warningPoints;
            int count = warningPoints.Length - 1;
            var indices = new int[count * 3];
            for (int i = 0; i < count; i++)
            {
                indices[i * 3] = count;
                indices[i * 3 + 1] = i;
                indices[i * 3 + 2] = (i + 1) % count;
            }

            warningMesh.triangles = indices;
            ClearShadows(parts.Part(warning, "Warning fill", warningMesh, Vector3.zero, Vector3.one, warningFill));
            Transform border = ArenaArtParts.Pivot(warning, "Warning outline", Vector3.up * .008f);
            warningEdge = border.gameObject.AddComponent<LineRenderer>();
            warningEdge.sharedMaterial = warningMark;
            warningEdge.useWorldSpace = false;
            warningEdge.loop = true;
            warningEdge.widthMultiplier = kind == SlimeKind.Hopper ? .058f : .043f;
            warningEdge.positionCount = count;
            ClearShadows(warningEdge);

            arrowMesh = parts.MakeMesh("Advance direction");
            arrowMesh.vertices = arrowPoints;
            var arrowIndices = new int[36];
            for (int i = 0; i < arrowPoints.Length / 4; i++)
            {
                int vertex = i * 4;
                int index = i * 6;
                arrowIndices[index] = vertex;
                arrowIndices[index + 1] = vertex + 1;
                arrowIndices[index + 2] = vertex + 2;
                arrowIndices[index + 3] = vertex + 1;
                arrowIndices[index + 4] = vertex + 3;
                arrowIndices[index + 5] = vertex + 2;
            }
            arrowMesh.triangles = arrowIndices;
            ClearShadows(parts.Part(warning, "Forward chevrons", arrowMesh, Vector3.up * .013f, Vector3.one, warningMark));
        }

        private void SetWarningShape(float length, float halfWidth)
        {
            warningLength = length;
            warningWidth = halfWidth;
            for (int cap = 0; cap < 2; cap++)
            {
                float end = cap == 0 ? length : 0f;
                for (int step = 0; step <= CapSteps; step++)
                {
                    float angle = Mathf.PI * (cap + step / (float)CapSteps);
                    Vector3 point = new Vector3(Mathf.Cos(angle) * halfWidth, 0f, end + Mathf.Sin(angle) * halfWidth);
                    int i = cap * (CapSteps + 1) + step;
                    warningPoints[i] = point;
                    warningEdge.SetPosition(i, point);
                }
            }

            warningPoints[warningPoints.Length - 1] = Vector3.forward * (length * .5f);
            warningMesh.SetVertices(warningPoints);
            warningMesh.RecalculateBounds();

            for (int i = 0; i < 3; i++)
            {
                float center = length * (.28f + .25f * i);
                float tip = center + Mathf.Min(.24f, length * .1f);
                float spread = Mathf.Min(.54f * halfWidth, .26f);
                Vector3 point = new Vector3(0f, 0f, tip);
                SetArrowStroke(i * 8, new Vector3(-spread, 0f, center), point);
                SetArrowStroke(i * 8 + 4, new Vector3(spread, 0f, center), point);
            }

            arrowMesh.SetVertices(arrowPoints);
            arrowMesh.RecalculateBounds();
        }

        private void SetArrowStroke(int start, Vector3 from, Vector3 to)
        {
            Vector3 side = Vector3.Cross(Vector3.up, to - from).normalized * .026f;
            arrowPoints[start] = from - side;
            arrowPoints[start + 1] = from + side;
            arrowPoints[start + 2] = to - side;
            arrowPoints[start + 3] = to + side;
        }

        private void BuildDashStreak()
        {
            Mesh mesh = parts.MakeMesh("Tapered gel streak");
            mesh.vertices = new[]
            {
                new Vector3(-.44f, 0f, .04f), new Vector3(.44f, 0f, .04f),
                new Vector3(-.33f, 0f, -.79f), new Vector3(.33f, 0f, -.79f),
                new Vector3(0f, 0f, -1.8f)
            };
            Color clear = warningColor;
            clear.a = 0f;
            mesh.colors = new[] { warningColor, warningColor, warningColor * .63f, warningColor * .63f, clear };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3 };
            Material material = parts.RibbonMaterial();
            material.name = "Slime rush streak";
            dashStreak = parts.Part(transform, "Rush streak", mesh, Vector3.up * .03f, Vector3.one, material);
            ClearShadows(dashStreak);
        }

        private void UpdateDashStreak(bool lunging, float phase01, Vector3 forward)
        {
            dashStreak.enabled = lunging && kind == SlimeKind.Hopper;
            if (!dashStreak.enabled)
                return;

            forward.y = 0f;
            if (forward.sqrMagnitude > .001f)
                dashStreak.transform.rotation = Quaternion.LookRotation(forward);

            dashStreak.transform.localScale = new Vector3(1f, 1f, Mathf.Lerp(.30f, 1f, Ease(phase01 / .4f)));
            dashStreak.sharedMaterial.color = new Color(1f, 1f, 1f, .58f * (1f - Ease(phase01)));
        }

        private Mesh GroundDisc()
        {
            const int sides = 32;
            var points = new Vector3[sides + 1];
            var triangles = new int[sides * 3];
            for (int i = 0; i < sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                points[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = 1 + i;
                triangles[i * 3 + 2] = 1 + (i + 1) % sides;
            }
            Mesh mesh = parts.MakeMesh("Ground ellipse");
            mesh.vertices = points;
            mesh.triangles = triangles;
            return mesh;
        }

        private Mesh BuildGel()
        {
            const int sides = 20;
            float[] heights = { 0f, .07f, .25f, .49f, .71f, .89f, .97f };
            float[] radii = { .62f, .85f, 1f, .93f, .76f, .52f, .29f };
            int tip = sides * heights.Length;
            var points = new Vector3[tip + 1];
            var triangles = new int[sides * ((heights.Length - 1) * 6 + 3)];
            for (int ring = 0; ring < heights.Length; ring++)
            {
                for (int side = 0; side < sides; side++)
                {
                    int here = ring * sides + side;
                    float angle = 2f * Mathf.PI * side / sides;
                    float radius = radii[ring] * .5f * (1f + .028f * Mathf.Cos(3f * angle));
                    points[here] = new Vector3(Mathf.Sin(angle) * radius, heights[ring], Mathf.Cos(angle) * radius);
                    int next = ring * sides + (side + 1) % sides;
                    if (ring < heights.Length - 1)
                    {
                        int i = (ring * sides + side) * 6;
                        triangles[i] = here;
                        triangles[i + 1] = next;
                        triangles[i + 2] = here + sides;
                        triangles[i + 3] = here + sides;
                        triangles[i + 4] = next;
                        triangles[i + 5] = next + sides;
                    }
                    else
                    {
                        int i = triangles.Length - sides * 3 + side * 3;
                        triangles[i] = here;
                        triangles[i + 1] = next;
                        triangles[i + 2] = tip;
                    }
                }
            }

            points[tip] = Vector3.up;
            Mesh mesh = parts.MakeMesh("Gel shell");
            mesh.vertices = points;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void ClearShadows(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, value);

        private void OnDestroy()
        {
            if (attackGraph.IsValid()) attackGraph.Destroy();
            parts?.Release();
        }
    }
}
