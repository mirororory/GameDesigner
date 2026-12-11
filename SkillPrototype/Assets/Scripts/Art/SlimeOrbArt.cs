using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed class SlimeOrbArt : MonoBehaviour
    {
        private const int DropCount = 7;
        private static readonly Color GooColor = new Color32(208, 165, 255, 255);
        private readonly Transform[] drops = new Transform[DropCount];
        private readonly Vector3[] dropDirections = new Vector3[DropCount];
        private ArenaArtParts parts;
        private Transform flight;
        private Transform core;
        private Transform tail;
        private Transform splash;
        private LineRenderer ring;
        private Material splashMaterial;
        private float splashTime, splashDuration;
        private bool impact;

        public void Build(GameObject projectile = null)
        {
            if (parts != null)
                return;

            parts = new ArenaArtParts();
            Material shell = parts.Surface("Violet pressure gel", new Color32(140, 104, 227, 255), .35f);
            Material light = parts.Surface("Goo highlight", new Color32(234, 211, 255, 255), .31f);
            Material tailGel = parts.Surface("Goo tail", new Color32(115, 89, 177, 255), .22f);

            flight = ArenaArtParts.Pivot(transform, "Airborne goo", Vector3.zero);
            core = ArenaArtParts.Pivot(flight, "Orb core", Vector3.zero);
            tail = ArenaArtParts.Pivot(flight, "Trailing drops", Vector3.back * .45f);
            if (projectile)
                SlimeArt.InstantiatePresentation(projectile, flight);
            else
            {
                AddDrop(core, "Orb shell", Vector3.zero, new Vector3(.36f, .34f, .47f), shell);
                AddDrop(core, "Upper shine", new Vector3(-.042f, .106f, .086f), new Vector3(.19f, .15f, .22f), light);
                AddDrop(core, "Orb wake", Vector3.back * .228f, new Vector3(.25f, .23f, .37f), shell);
                AddDrop(tail, "Large drop", new Vector3(.036f, -.016f, -.053f), new Vector3(.15f, .16f, .20f), tailGel);
                AddDrop(tail, "Small drop", new Vector3(-.07f, -.08f, -.25f), new Vector3(.075f, .084f, .13f), shell);
            }

            splashMaterial = parts.RibbonMaterial();
            splashMaterial.name = "Dispersing goo";
            splash = ArenaArtParts.Pivot(transform, "Orb impact splash", Vector3.zero);
            for (int i = 0; i < DropCount; i++)
            {
                float angle = (i + .35f) * 2f * Mathf.PI / DropCount;
                dropDirections[i] = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                drops[i] = AddDrop(splash, "Splash droplet", Vector3.zero, Vector3.one, splashMaterial).transform;
                drops[i].localRotation = Quaternion.LookRotation(dropDirections[i]);
            }

            Transform loop = ArenaArtParts.Pivot(splash, "Spreading Goo", Vector3.up * .015f);
            ring = loop.gameObject.AddComponent<LineRenderer>();
            ring.sharedMaterial = splashMaterial;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = .05f;
            ring.positionCount = 27;
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = 2f * Mathf.PI * i / ring.positionCount;
                ring.SetPosition(i, new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)));
            }
            splash.gameObject.SetActive(false);
        }

        public void Track(Vector3 worldPosition, Vector3 forward, float age)
        {
            if (impact)
                return;

            if (forward.sqrMagnitude > .001f)
                transform.SetPositionAndRotation(worldPosition, Quaternion.LookRotation(forward));
            else
                transform.position = worldPosition;

            float pulse = Mathf.Sin(age * 27f);
            core.localScale = new Vector3(1f + pulse * .075f, 1f - pulse * .085f, 1f + pulse * .061f);
            core.localRotation = Quaternion.Euler(0f, 0f, age * 225f);
            tail.localRotation = Quaternion.Euler(Mathf.Sin(age * 21f) * 16f, Mathf.Cos(age * 27f) * 9f, 0f);
            tail.localScale = new Vector3(1f, 1f, 1f + pulse * .14f);
        }

        public void Impact(float duration = .24f, float size = 1f)
        {
            if (impact)
                return;

            impact = true;
            splashTime = 0f;
            splashDuration = Mathf.Max(.02f, duration);
            flight.gameObject.SetActive(false);
            Vector3 position = transform.position;
            splash.SetPositionAndRotation(new Vector3(position.x, .03f, position.z), Quaternion.identity);
            splash.localScale = Vector3.one * size;
            splash.gameObject.SetActive(true);
            TickImpact(0f);
        }

        public void TickImpact(float dt)
        {
            if (!impact)
                return;

            splashTime = Mathf.Min(splashDuration, splashTime + Mathf.Max(0f, dt));
            float progress = splashTime / splashDuration;
            float spread = Mathf.SmoothStep(0f, 1f, progress);
            ring.transform.localScale = new Vector3(.12f + .52f * spread, 1f, .12f + .52f * spread);
            ring.widthMultiplier = Mathf.Lerp(.055f, .027f, progress);
            for (int i = 0; i < DropCount; i++)
            {
                float offset = (i % 3) * .086f;
                float elevation = Mathf.Sin(progress * Mathf.PI) * (.30f + offset) + .10f * (1f - progress);
                drops[i].localPosition = dropDirections[i] * (.11f + spread * (.45f + offset))
                    + Vector3.up * elevation;
                float diameter = Mathf.Lerp(.15f + offset * .33f, .045f, progress);
                drops[i].localScale = new Vector3(diameter, diameter * .77f, diameter * 1.4f);
            }

            Color tint = GooColor;
            tint.a = 1f - spread;
            splashMaterial.color = tint;
        }

        internal void SampleWorkbenchSplash(float age, float duration, float size)
        {
            Build();
            impact = true;
            splashTime = 0f;
            splashDuration = duration;
            flight.gameObject.SetActive(false);
            splash.localPosition = Vector3.up * .03f;
            splash.localScale = Vector3.one * size;
            splash.gameObject.SetActive(true);
            TickImpact(age);
        }

        private MeshRenderer AddDrop(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            MeshRenderer renderer = parts.Round(parent, name, center, size, material);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void OnDestroy()
        {
            parts?.Release();
        }
    }
}
