using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PetriDishGame
    {
        private Sprite[] cellSprites, elementSprites, partSprites;
        private SpriteRenderer[] mounted;
        private readonly List<SpriteRenderer> pickupViews = new List<SpriteRenderer>();
        private bool assembling, releasedAfterPanel = true;
        private PetriPart draggedOrganelle;
        private Vector2 organelleGrabOffset;

        public static Color SpeciesTint(PetriKind kind)
        {
            switch (kind)
            {
                case PetriKind.Ribbon: return new Color(.40f, 1f, .80f);
                case PetriKind.Fold: return new Color(.54f, .81f, 1f);
                case PetriKind.Thorn: return new Color(1f, .56f, .50f);
                case PetriKind.Pike: return new Color(.92f, .52f, .91f);
                default: return new Color(.44f, .92f, .85f);
            }
        }

        public static Color ElementTint(PetriElement kind) => kind == PetriElement.Crystal ? new Color(.42f, .86f, 1f) :
            kind == PetriElement.Bead ? new Color(1f, .81f, .42f) : new Color(.81f, .57f, 1f);

        private static readonly string[] ElementNames = { "晶片", "微珠", "枝晶" };
        private static readonly string[] PartNames = { "", "摆动纤毛", "推进鞭", "滤口", "蓄能囊", "消化体" };
        private static readonly string[] SlotNames = { "运动", "摄取", "内部", "内部" };

        private void PrepareEcology()
        {
            cellSprites = new Sprite[5];
            cellSprites[0] = membrane;
            for (int i = 1; i < cellSprites.Length; i++) cellSprites[i] = MakeEcologySprite(i, 0);
            elementSprites = new Sprite[3];
            for (int i = 0; i < elementSprites.Length; i++) elementSprites[i] = MakeEcologySprite(i, 1);
            partSprites = new Sprite[PartNames.Length];
            for (int i = 1; i < partSprites.Length; i++) partSprites[i] = MakeEcologySprite(i, 2);
            mounted = new SpriteRenderer[4];
            for (int i = 0; i < mounted.Length; i++)
                mounted[i] = MakeRenderer("装配部件", null, i == 0 ? 4 : 6);
        }

        private static Sprite MakeEcologySprite(int variant, int group)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((2f * x + 1) / size - 1, (2f * y + 1) / size - 1);
                float a = Mathf.Atan2(p.y, p.x), r = p.magnitude;
                float d;
                if (group == 0)
                {
                    switch (variant)
                    {
                        case 1: d = Mathf.Min((p - new Vector2(.38f, .12f)).magnitude / .58f,
                            (p + new Vector2(.40f, .12f)).magnitude / .52f); break;
                        case 2: d = new Vector2(p.x, p.y * 1.45f).magnitude / (.91f + .045f * Mathf.Cos(a * 13f)); break;
                        case 3: d = r / (.70f + .24f * Mathf.Pow(.5f + .5f * Mathf.Cos(a * 9f), 3)); break;
                        default: d = Mathf.Abs(p.x) * 1.04f + Mathf.Abs(p.y) * 1.55f +
                            (p.x > .42f && Mathf.Abs(p.y) < .095f ? .68f : 0); break;
                    }
                }
                else if (group == 1)
                {
                    d = variant == 0 ? Mathf.Abs(p.x) + Mathf.Abs(p.y) * .74f :
                        variant == 1 ? r : r / (.32f + .62f * Mathf.Pow(.5f + .5f * Mathf.Cos(a * 3f), 4));
                }
                else
                {
                    switch (variant)
                    {
                        case 1: d = Mathf.Min(r / .62f, r / (.55f + .40f * Mathf.Pow(.5f + .5f * Mathf.Cos(a * 18f + r * 6f), 6))); break;
                        case 2: d = Mathf.Max(Mathf.Abs(p.x) * 1.08f, Mathf.Abs(p.y - .27f * Mathf.Sin(p.x * 5f)) * (5f + 3f * (1f - p.x))); break;
                        case 3: d = Mathf.Max(r * 1.08f, (1f - r) * 2.25f); break;
                        case 5: d = r / (.70f + .19f * Mathf.Cos(a * 3)); break;
                        default: d = new Vector2(p.x * .95f, p.y * 1.38f).magnitude * 1.18f; break;
                    }
                }
                float tone = .48f + .19f * Mathf.PerlinNoise(x * .095f + variant * 12, y * .095f) +
                    .10f * Mathf.Sin((p.x + p.y) * (13 + variant * 3)) + Mathf.Max(0, .14f - (p - new Vector2(.25f, .20f)).sqrMagnitude);
                if (d > .88f) tone = .91f;
                else if (group != 0) tone = Mathf.Max(.72f, tone + .2f);
                pixels[y * size + x] = new Color(tone, tone, tone, Mathf.Clamp01((1f - d) * 46f));
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
        }

        private void DrawEcology()
        {
            var player = game.Cells[0];
            float time = Time.time;
            while (pickupViews.Count < game.Pickups.Count)
                pickupViews.Add(MakeRenderer("可拾取物", null, 1));
            for (int i = 0; i < pickupViews.Count; i++)
            {
                var view = pickupViews[i];
                view.enabled = i < game.Pickups.Count && game.Pickups[i].Absorb != 0f;
                if (!view.enabled) continue;
                var pickup = game.Pickups[i];
                bool part = pickup.Part != PetriPart.None;
                view.sprite = part ? partSprites[(int)pickup.Part] : elementSprites[(int)pickup.Element];
                var tint = part ? new Color(.99f, .80f, .65f) : ElementTint(pickup.Element);
                float pulse = Mathf.Sin(time * (2f + (int)pickup.Element) + i);
                float scale = (part ? .55f : .32f) * (1 + .13f * pulse);
                tint.a = pickup.Absorb >= 0 ? Mathf.Clamp01(pickup.Absorb / .23f) : .94f;
                view.color = tint;
                float angle = pickup.Absorb >= 0 ? Vector2.SignedAngle(Vector2.right, player.Position - pickup.Position) :
                    !part && pickup.Element == PetriElement.Crystal ? time * 60 : 0;
                view.transform.SetPositionAndRotation(pickup.Position + Vector2.up * (.04f * pulse),
                    Quaternion.Euler(0, 0, angle));
                view.transform.localScale = new Vector3(scale * (pickup.Absorb >= 0 ? 1.65f : 1), scale, 1);
            }
            for (int slot = 0; slot < mounted.Length; slot++)
            {
                var renderer = mounted[slot];
                var part = game.Equipped[slot];
                renderer.enabled = player.Alive && part != PetriPart.None;
                if (!renderer.enabled) continue;
                renderer.sprite = partSprites[(int)part];
                float offset = part == PetriPart.Flagellum ? -.98f : slot == 1 ? .78f : 0;
                Vector2 side = new Vector2(-player.Heading.y, player.Heading.x);
                Vector2 local = slot >= 2 ? game.PartPositions[slot] : Vector2.right * offset;
                renderer.transform.position = player.Position + (player.Heading * local.x + side * local.y) * player.Radius;
                float motion = slot == 0 ? 13 * Mathf.Sin(time * (6 + player.Velocity.magnitude * 3)) : 0;
                renderer.transform.rotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.right, player.Heading) + motion);
                float size = slot == 0 ? 2.4f : slot == 1 ? .86f + game.FilterPulse : 2 * PetriSimulation.OrganelleRadius;
                renderer.transform.localScale = Vector3.one * (size * player.Radius);
                renderer.color = slot == 2 ? Color.Lerp(new Color(.56f, .43f, .91f, .9f), Color.white,
                    Mathf.Clamp01(player.Velocity.magnitude / rules.TopSpeed)) :
                    slot == 3 ? new Color(.98f, .73f, .39f) : new Color(.84f, .99f, .94f);
            }
        }

        private string PartEffect(PetriPart part)
        {
            switch (part)
            {
                case PetriPart.Cilia: return $"转向 ×{rules.CiliaTurn:0.##}";
                case PetriPart.Flagellum: return $"加速度 ×{rules.FlagellumAcceleration:0.##}　最高速度 ×{rules.FlagellumSpeed:0.##}";
                case PetriPart.Filter: return $"拾取半径 +{rules.FilterReach:0.##}";
                case PetriPart.Digestive: return $"吞噬成长 ×{rules.DigestiveGrowth:0.##}";
                default: return $"急转减速 ×{rules.ReservoirSlowdown:0.##}";
            }
        }

        private void DrawAssembly()
        {
            string inventory = $"晶片 {game.Elements[0]}　微珠 {game.Elements[1]}　枝晶 {game.Elements[2]}";
            GUI.Label(new Rect(14, 36, 340, 22), inventory);
            if (!assembling) return;
            float width = Mathf.Min(520, Screen.width - 20f);
            var panel = new Rect((Screen.width - width) * .5f, (Screen.height - 342) * .5f, width, 342);
            GUI.Box(panel, GUIContent.none, GUI.skin.window);
            GUILayout.BeginArea(new Rect(panel.x + 14, panel.y + 10, panel.width - 28, 324));
            GUILayout.Label("细胞装配　·　" + inventory);
            using (new GUILayout.HorizontalScope())
            {
                var preview = GUILayoutUtility.GetRect(144, 218, GUILayout.Width(144));
                var disc = new Rect(preview.x + 16, preview.center.y - 54, 108, 108);
                GUI.DrawTexture(disc, membrane.texture, ScaleMode.StretchToFill, true, 0, SpeciesTint(PetriKind.Classic), 0, 0);
                for (int i = 0; i < mounted.Length; i++)
                {
                    var part = game.Equipped[i];
                    if (part == PetriPart.None || part == draggedOrganelle) continue;
                    float size = i == 0 ? 120 : i == 1 ? 42 : disc.width * PetriSimulation.OrganelleRadius;
                    Vector2 local = game.PartPositions[i];
                    Vector2 center = i >= 2 ? disc.center + new Vector2(local.x, -local.y) * (disc.width / 2) :
                        disc.center + Vector2.right * (part == PetriPart.Flagellum ? -46 : i == 1 ? 42 : 0);
                    DrawPartIcon(part, center, size, i < 2 ? Color.white : i == 2 ? new Color(.68f, .54f, .98f) : new Color(.98f, .73f, .39f));
                }
                HandleOrganelleDrag(disc);
                using (new GUILayout.VerticalScope())
                {
                    for (int i = 1; i < PartNames.Length; i++)
                    {
                        var part = (PetriPart)i;
                        int slot = PetriSimulation.Slot(part);
                        bool equipped = game.Equipped[slot] == part;
                        GUI.enabled = equipped || game.CanEquip(part);
                        string cost = game.Unlocked[i] ? "" : " · " + ElementNames[(int)PetriSimulation.Cost(part)] + " ×1";
                        using (new GUILayout.HorizontalScope())
                        {
                            string label = PartNames[i] + (equipped ? " · 已装配" : cost);
                            if (slot >= 2) DrawOrganelleSource(part, label);
                            else if (GUILayout.Button(label)) game.TogglePart(part);
                            if (slot >= 2 && equipped && GUILayout.Button("取下", GUILayout.Width(44)))
                                game.TogglePart(part);
                        }
                        GUI.enabled = true;
                        GUILayout.Label(SlotNames[slot] + " · " + PartEffect(part));
                    }
                }
            }
            GUILayout.Label(draggedOrganelle == PetriPart.None ? "把细胞器拖进细胞；已装好的细胞器可直接拖动。" :
                "在细胞内松手放置。红色表示位置无效。");
            if (GUILayout.Button("继续游动　Tab")) { assembling = false; releasedAfterPanel = false; draggedOrganelle = PetriPart.None; }
            GUILayout.EndArea();
        }

        private void DrawOrganelleSource(PetriPart part, string label)
        {
            var content = new GUIContent(label, "按住左键拖到左侧细胞内部");
            var row = GUILayoutUtility.GetRect(content, GUI.skin.button);
            GUI.Box(row, content, GUI.skin.button);
            var e = Event.current;
            if (!GUI.enabled || e.type != EventType.MouseDown || e.button != 0 || !row.Contains(e.mousePosition)) return;
            draggedOrganelle = part;
            organelleGrabOffset = Vector2.zero;
            e.Use();
        }

        private void HandleOrganelleDrag(Rect disc)
        {
            var e = Event.current;
            Vector2 delta = (e.mousePosition - disc.center) / (disc.width / 2);
            var pointer = new Vector2(delta.x, -delta.y);
            if (draggedOrganelle == PetriPart.None)
            {
                if (e.type != EventType.MouseDown || e.button != 0) return;
                for (int i = 2; i < game.Equipped.Length; i++)
                {
                    if (game.Equipped[i] == PetriPart.None ||
                        Vector2.Distance(pointer, game.PartPositions[i]) > PetriSimulation.OrganelleRadius) continue;
                    draggedOrganelle = game.Equipped[i];
                    organelleGrabOffset = game.PartPositions[i] - pointer;
                    e.Use();
                    break;
                }
                return;
            }

            Vector2 position = pointer + organelleGrabOffset;
            Vector2 center = disc.center + new Vector2(position.x, -position.y) * (disc.width / 2);
            bool valid = game.CanPlace(draggedOrganelle, position);
            if (e.type == EventType.Repaint)
                DrawPartIcon(draggedOrganelle, center, disc.width * PetriSimulation.OrganelleRadius,
                    valid ? new Color(.63f, 1f, .77f, .8f) : new Color(1f, .39f, .37f, .8f));
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                if (valid) game.Place(draggedOrganelle, position);
                draggedOrganelle = PetriPart.None;
                e.Use();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) draggedOrganelle = PetriPart.None;
        }

        private void DrawPartIcon(PetriPart part, Vector2 center, float size, Color tint)
        {
            var rect = new Rect(center.x - size / 2, center.y - size / 2, size, size);
            GUI.DrawTexture(rect, partSprites[(int)part].texture, ScaleMode.StretchToFill, true, 0, tint, 0, 0);
        }

        private void ReleaseEcology()
        {
            foreach (var set in new[] { cellSprites, elementSprites, partSprites })
            {
                if (set == null) continue;
                foreach (var sprite in set)
                    if (sprite && sprite != membrane) { Destroy(sprite.texture); Destroy(sprite); }
            }
        }
    }
}
