using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private readonly LineRenderer[] chargeLines = new LineRenderer[2];
        private static readonly int GlowColor = Shader.PropertyToID("_Color");
        private MeshRenderer readyGlint;
        private MaterialPropertyBlock glintProperties;

        private void BuildChargeGlow(Transform sword)
        {
            Material glowMaterial = parts.RibbonMaterial();
            for (int i = 0; i < chargeLines.Length; i++)
            {
                var line = new GameObject("Blade charge fill").AddComponent<LineRenderer>();
                line.transform.SetParent(sword, false);
                line.sharedMaterial = glowMaterial;
                line.useWorldSpace = false;
                line.positionCount = 2;
                line.numCapVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                chargeLines[i] = line;
            }

            // Crossed faces preserve the full-charge glint when the point foreshortens.
            var vertices = new Vector3[18];
            var colors = new Color[vertices.Length];
            var triangles = new int[48];
            for (int face = 0; face < 2; face++)
            {
                Vector3 height = face == 0 ? Vector3.up : Vector3.forward;
                int start = face * 9;
                colors[start] = Color.white;
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4f;
                    float radius = i % 2 == 0 ? .17f : .041f;
                    vertices[start + i + 1] = Vector3.right * Mathf.Sin(angle) * radius * .72f + height * Mathf.Cos(angle) * radius;
                    colors[start + i + 1] = new Color(1f, .98f, .89f, i % 2 == 0 ? .24f : .94f);
                    int triangle = (face * 8 + i) * 3;
                    triangles[triangle] = start;
                    triangles[triangle + 1] = start + i + 1;
                    triangles[triangle + 2] = start + ((i + 1) % 8) + 1;
                }
            }
            Mesh glint = parts.MakeMesh("Full charge point");
            glint.SetVertices(vertices);
            glint.SetColors(colors);
            glint.SetIndices(triangles, MeshTopology.Triangles, 0);
            readyGlint = parts.Part(sword, "Full charge point", glint,
                new Vector3(0f, 0.045f, BladeTip), Vector3.one, glowMaterial);
            readyGlint.shadowCastingMode = ShadowCastingMode.Off;
            readyGlint.receiveShadows = false;
            glintProperties = new MaterialPropertyBlock();
        }

        private void ApplyChargeGlow(float charge, float recovery, Color powerTint)
        {
            bool draw = charge > .015f && recovery < .76f;
            float glow = (1f - Ease(recovery / .76f)) * (.43f + charge * .57f);
            for (int i = 0; i < chargeLines.Length; i++)
            {
                LineRenderer line = chargeLines[i];
                line.enabled = draw;
                if (!draw) continue;
                float y = i == 0 ? .055f : -.038f;
                line.SetPosition(0, new Vector3(0f, y, .17f));
                line.SetPosition(1, new Vector3(0f, y, Mathf.Lerp(.17f, BladeTip, charge)));
                line.startWidth = .072f + charge * .026f;
                line.endWidth = .052f + charge * .021f;
                line.startColor = new Color(powerTint.r, powerTint.g, powerTint.b, glow * .8f);
                line.endColor = new Color(1f, .99f, .96f, glow);
            }

            bool fullyCharged = charging && charge >= .999f;
            if (fullyCharged)
            {
                glintProperties.SetColor(GlowColor, Color.Lerp(powerTint, Color.white, .65f));
                readyGlint.SetPropertyBlock(glintProperties);
            }
            readyGlint.enabled = fullyCharged;
        }
    }
}
