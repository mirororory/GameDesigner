using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed class DummyArt : MonoBehaviour
    {
        private static readonly int TintProperty = Shader.PropertyToID("_Color");
        private const float ImpactDuration = 0.42f;
        private const int ChipCount = 8;
        private ArenaArtParts parts;
        private Transform dummyBody;
        private Renderer[] flashTargets;
        private Color[] originalColors;
        private MaterialPropertyBlock tint;
        private readonly Transform[] chips = new Transform[ChipCount];
        private readonly Vector3[] chipVelocities = new Vector3[ChipCount];
        private float impactAge = ImpactDuration;
        private float strikeWeight;
        private float strikeMotion = 1f;
        private float flashAmount = 1f;
        private float impactDuration = ImpactDuration;
        private float chipDuration = ImpactDuration;
        private float chipSize = 1f;
        private bool showChips = true;
        private Vector3 strikeDirection = Vector3.forward;

        public void Build(bool scarecrow = false)
        {
            if (parts != null)
                return;

            parts = new ArenaArtParts();
            Material iron = parts.Surface("Dark forged iron", new Color32(40, 57, 64, 255), 0.28f);
            Material plank = parts.Surface("Chestnut planks", new Color32(160, 99, 59, 255));
            Material grain = parts.Surface("End grain", new Color32(197, 127, 72, 255));
            Material woodShade = parts.Surface("Dark wood corners", new Color32(93, 59, 41, 255));
            Material ring = parts.Surface("Target edge", new Color32(243, 216, 154, 255));
            Material red = parts.Surface("Oxide target paint", new Color32(188, 68, 49, 255));
            Material sparks = parts.Surface("Gold impact chips", new Color32(255, 210, 107, 255), 0.35f);

            parts.Cylinder(transform, "Dummy foot", Vector3.up * 0.066f, new Vector3(1.01f, 0.124f, 1.01f), iron);
            parts.Cylinder(transform, "Beveled plinth", Vector3.up * 0.138f, new Vector3(0.84f, 0.095f, 0.84f), woodShade);
            parts.Cylinder(transform, "Plinth top", Vector3.up * 0.189f, new Vector3(0.73f, 0.061f, 0.73f), grain);
            for (int bolt = 0; bolt < 4; bolt++)
            {
                float radians = (bolt + 0.5f) * Mathf.PI / 2f;
                Vector3 position = new Vector3(Mathf.Sin(radians) * 0.35f, 0.205f, Mathf.Cos(radians) * 0.35f);
                parts.Cylinder(transform, "Anchor rivet", position, new Vector3(0.068f, 0.031f, 0.068f), iron);
            }

            dummyBody = ArenaArtParts.Pivot(transform, "Sprung practice post", Vector3.up * 0.21f);
            parts.Block(dummyBody, "Post", Vector3.up * 0.47f, new Vector3(0.23f, 0.94f, 0.23f), woodShade);
            parts.Cylinder(dummyBody, "Spring cuff", Vector3.up * 0.125f, new Vector3(0.33f, 0.23f, 0.33f), iron);
            parts.Cylinder(dummyBody, "Cuff edge", Vector3.up * 0.223f, new Vector3(0.35f, 0.042f, 0.35f), grain);
            parts.Block(dummyBody, "Wooden shoulders", Vector3.up * 0.83f, new Vector3(1.21f, 0.16f, 0.179f), plank);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 hand = new Vector3(side * 0.57f, 0.81f, 0f);
                parts.Block(dummyBody, "Cloth bound shoulder", hand, new Vector3(0.19f, 0.236f, 0.204f), grain)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, side * 12f);
                parts.Block(dummyBody, "Shoulder iron", hand, new Vector3(0.12f, 0.252f, 0.219f), iron)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, side * 12f);
            }
            parts.Block(dummyBody, "Backboard", Vector3.up * 0.77f, new Vector3(0.66f, 0.61f, 0.40f), woodShade);
            parts.Block(dummyBody, "Carved chest", new Vector3(0f, 0.77f, -0.093f), new Vector3(0.61f, 0.55f, 0.31f), plank);
            parts.Block(dummyBody, "Upper iron strap", new Vector3(0f, 0.992f, 0f), new Vector3(0.655f, 0.095f, 0.448f), iron);
            parts.Block(dummyBody, "Lower iron strap", new Vector3(0f, 0.53f, 0f), new Vector3(0.63f, 0.083f, 0.45f), iron);
            parts.Round(dummyBody, "Wooden head", Vector3.up * 1.27f, new Vector3(0.42f, 0.42f, 0.37f), grain);
            parts.Block(dummyBody, "Headband", new Vector3(0f, 1.36f, 0f), new Vector3(0.375f, 0.12f, 0.36f), red);
            parts.Block(dummyBody, "Left eye", new Vector3(-0.086f, 1.269f, -0.178f), new Vector3(0.064f, 0.036f, 0.032f), woodShade);
            parts.Block(dummyBody, "Right eye", new Vector3(0.086f, 1.269f, -0.178f), new Vector3(0.064f, 0.036f, 0.032f), woodShade);

            AddTargetDisk("Bullseye rim", -0.240f, 0.49f, 0.064f, ring);
            AddTargetDisk("Bullseye outer paint", -0.273f, 0.403f, 0.025f, red);
            AddTargetDisk("Bullseye inner ring", -0.291f, 0.27f, 0.021f, ring);
            AddTargetDisk("Bullseye center", -0.305f, 0.15f, 0.019f, red);

            if (scarecrow)
            {
                var straw = parts.Surface("麦秆", new Color32(232,174,76,255));
                parts.Cylinder(dummyBody,"草帽檐",Vector3.up*1.435f,new Vector3(.74f,.056f,.74f),straw);
                parts.Cylinder(dummyBody,"草帽",Vector3.up*1.52f,new Vector3(.39f,.16f,.39f),straw);
                parts.Cylinder(dummyBody,"帽带",Vector3.up*1.48f,new Vector3(.40f,.06f,.40f),red);
                for(int i=-3;i<=3;i++)
                {
                    parts.Block(dummyBody,"草束",new Vector3(.073f*i,.44f,0),new Vector3(.08f,.34f,.31f),straw)
                        .transform.localRotation=Quaternion.Euler(0,0,i*5);
                    foreach(int side in new[]{-1,1})
                        parts.Block(dummyBody,"袖口",new Vector3(.7f*side,.81f+i*.03f,0),new Vector3(.18f,.032f,.1f),straw)
                            .transform.localRotation=Quaternion.Euler(0,0,i*side*6);
                }
            }
            flashTargets = dummyBody.GetComponentsInChildren<Renderer>();
            originalColors = new Color[flashTargets.Length];
            for (int i = 0; i < flashTargets.Length; i++)
                originalColors[i] = flashTargets[i].sharedMaterial.color;
            tint = new MaterialPropertyBlock();

            BuildChips(ring, sparks);
        }

        private void BuildChips(Material ring, Material sparks)
        {
            for (int i = 0; i < chips.Length; i++)
            {
                var renderer = parts.Block(transform, "Impact chip", Vector3.zero, Vector3.one, i % 3 == 0 ? ring : sparks);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                chips[i] = renderer.transform;
                chips[i].gameObject.SetActive(false);
                float angle = (i + 0.28f) * 2f * Mathf.PI / chips.Length;
                chipVelocities[i] = new Vector3(Mathf.Sin(angle) * 1.85f, 1.4f + i % 3 * 0.59f, Mathf.Cos(angle) * 1.85f);
            }
        }

        internal void SampleWorkbenchChips(float age, float duration, float size)
        {
            if (parts == null)
            {
                parts = new ArenaArtParts();
                BuildChips(parts.Surface("Target edge", new Color32(243, 216, 154, 255)),
                    parts.Surface("Gold impact chips", new Color32(255, 210, 107, 255), .35f));
            }
            impactAge = age;
            chipDuration = duration;
            chipSize = size;
            strikeWeight = .58f;
            DrawChips();
        }

        public void Strike(Vector3 force, float flash = 1f, TimedEffect chipEffect = null, bool showKick = true)
        {
            Vector3 direction = transform.InverseTransformDirection(force);
            direction.y = 0f;
            strikeWeight = Mathf.InverseLerp(.25f, 1.55f, direction.magnitude);
            strikeMotion = showKick ? 1f : 0f;
            flashAmount = flash;
            showChips = chipEffect == null || chipEffect.Enabled;
            chipDuration = Mathf.Max(.02f, chipEffect?.Duration ?? ImpactDuration);
            chipSize = chipEffect?.Size ?? 1f;
            impactDuration = showChips ? Mathf.Max(ImpactDuration, chipDuration) : ImpactDuration;
            if (direction.sqrMagnitude > .000001f) strikeDirection = direction.normalized;
            impactAge = 0f;
            DrawImpact();
        }

        public void Tick(float dt)
        {
            if (impactAge >= impactDuration)
                return;

            impactAge = Mathf.Min(impactDuration, impactAge + dt);
            if (impactAge >= impactDuration)
                ResetPose();
            else
                DrawImpact();
        }

        public void ResetPose()
        {
            impactAge = impactDuration;
            dummyBody.localRotation = Quaternion.identity;
            foreach (Renderer target in flashTargets)
                target.SetPropertyBlock(null);
            foreach (Transform chip in chips)
                chip.gameObject.SetActive(false);
        }

        private void DrawImpact()
        {
            float flash = flashAmount * Mathf.Clamp01(1f - impactAge / Mathf.Lerp(.05f, .10f, strikeWeight));
            float kick = impactAge < ImpactDuration
                ? strikeMotion * Mathf.Exp(-impactAge * 9.5f) * Mathf.Sin(impactAge * 28f + .15f) * Mathf.Lerp(9f, 34f, strikeWeight)
                : 0f;
            dummyBody.localRotation = Quaternion.AngleAxis(kick, Vector3.Cross(Vector3.up, strikeDirection));
            for (int i = 0; i < flashTargets.Length; i++)
            {
                tint.SetColor(TintProperty, Color.Lerp(originalColors[i], Color.white, flash * 0.87f));
                flashTargets[i].SetPropertyBlock(tint);
            }

            DrawChips();
        }

        private void DrawChips()
        {
            Vector3 burstCenter = Vector3.up * .98f - strikeDirection * .24f;
            float scale = chipSize * (1f - impactAge / chipDuration) * Mathf.Lerp(.07f, .16f, strikeWeight);
            for (int i = 0; i < chips.Length; i++)
            {
                Transform chip = chips[i];
                if (!showChips || impactAge >= chipDuration)
                {
                    if (chip.gameObject.activeSelf) chip.gameObject.SetActive(false);
                    continue;
                }
                if (!chip.gameObject.activeSelf)
                    chip.gameObject.SetActive(true);
                Vector3 velocity = chipVelocities[i] * Mathf.Lerp(.62f, 1.30f, strikeWeight) + strikeDirection * strikeWeight;
                chip.localPosition = burstCenter + velocity * (.025f + impactAge) + Vector3.down * (3f * impactAge * impactAge);
                chip.localScale = new Vector3(scale * 0.46f, scale, scale * 0.6f);
                chip.localRotation = Quaternion.Euler(i * 31f, i * 37f, -i * 39f + impactAge * 330f);
            }
        }

        private void AddTargetDisk(string name, float z, float diameter, float depth, Material material)
        {
            parts.Cylinder(dummyBody, name, new Vector3(0f, 0.77f, z), new Vector3(diameter, depth, diameter), material)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        internal void ReleaseArt()
        {
            parts?.Release();
        }

        private void OnDestroy() => ReleaseArt();
    }
}
