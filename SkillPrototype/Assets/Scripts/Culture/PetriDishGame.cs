using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeLab
{
    public sealed partial class PetriDishGame : MonoBehaviour
    {
        [SerializeField] private PetriDishLayout layout;
        private PetriDishLayout rules;
        private PetriSimulation game;
        private Camera view;
        private Sprite membrane, dish;
        private SpriteRenderer[] bodies, rims, wakes;

        public static Color CellColor(int index, float radius, float playerRadius, float ratio)
        {
            if (index == 0) return new Color(.26f, .95f, .85f);
            if (radius >= playerRadius * ratio) return new Color(1f, .39f, .35f);
            if (playerRadius >= radius * ratio) return new Color(.75f, .94f, .38f);
            return new Color(.69f, .65f, .88f);
        }

        // The editor can supply an unsaved layout before the trial's Start callback.
        public void UseLayout(PetriDishLayout source)
        {
            if (rules) Destroy(rules);
            rules = Instantiate(source);
        }

        private void Start()
        {
            if (!rules) UseLayout(layout);
            view = gameObject.AddComponent<Camera>();
            view.transform.position = new Vector3(0, 0, -12);
            view.orthographic = true;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.023f, .048f, .066f);
            FitCamera();
            membrane = MakeSprite(false);
            dish = MakeSprite(true);
            var floor = MakeRenderer("培养皿", dish, -3);
            floor.transform.position = Vector3.zero;
            floor.transform.localScale = Vector3.one * (2 * PetriDishLayout.DishRadius);
            bodies = new SpriteRenderer[1 + rules.Others.Count];
            rims = new SpriteRenderer[bodies.Length];
            wakes = new SpriteRenderer[bodies.Length];
            PrepareEcology();
            for (int i = 0; i < bodies.Length; i++)
            {
                var sprite = i == 0 ? membrane : cellSprites[(int)rules.Others[i - 1].Kind];
                bodies[i] = MakeRenderer(i == 0 ? "玩家菌" : "菌体", sprite, i == 0 ? 5 : 3);
                rims[i] = MakeRenderer("体型提示", sprite, i == 0 ? 4 : 2);
                wakes[i] = MakeRenderer("游迹", membrane, -1);
            }
            Restart();
        }

        private void Restart()
        {
            game = new PetriSimulation(rules);
            assembling = false;
            draggedOrganelle = PetriPart.None;
            DrawCells();
            DrawEcology();
        }

        private SpriteRenderer MakeRenderer(string label, Sprite sprite, int order)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform, false);
            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        private static Sprite MakeSprite(bool background)
        {
            int size = background ? 512 : 96;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((2f * x + 1) / size - 1, (2f * y + 1) / size - 1);
                float r = p.magnitude;
                Color color;
                if (background)
                {
                    float grain = Mathf.PerlinNoise(x * .07f, y * .07f);
                    color = Color.Lerp(new Color(.04f, .11f, .14f), new Color(.11f, .24f, .26f),
                        .35f * grain + .5f * (1 - r));
                    if (r > .981f || Mathf.Abs(r - .956f) < .003f) color = new Color(.30f, .53f, .54f);
                }
                else
                {
                    float tone = .63f + .15f * Mathf.PerlinNoise(x * .12f, y * .12f) - .14f * r;
                    if (r > .82f) tone = .93f;
                    if ((p - new Vector2(.39f, 0)).sqrMagnitude < .053f) tone = 1;
                    if ((p + new Vector2(.25f, .23f)).sqrMagnitude < .035f) tone = .43f;
                    color = new Color(tone, tone, tone);
                }
                color.a = Mathf.Clamp01((1 - r) * size * .5f);
                pixels[y * size + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
        }

        private void FitCamera() => view.orthographicSize =
            (PetriDishLayout.DishRadius + .8f) / Mathf.Min(1f, Mathf.Max(.01f, view.aspect));

        private void Update()
        {
            FitCamera();
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame) { Restart(); return; }
            if (game.HasParts && game.Cells[0].Alive && keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                assembling = !assembling;
                draggedOrganelle = PetriPart.None;
            }
            var mouse = Mouse.current;
            if (!assembling && mouse != null && mouse.leftButton.wasPressedThisFrame && releasedAfterPanel)
            {
                Vector2 pixel = mouse.position.ReadValue();
                game.SetDestination(view.ScreenToWorldPoint(new Vector3(pixel.x, pixel.y, 12)));
            }
            if (mouse == null || !mouse.leftButton.isPressed) releasedAfterPanel = true;
        }

        private void FixedUpdate()
        {
            if (game == null || assembling) return;
            game.Step(Time.fixedDeltaTime);
            DrawCells();
            DrawEcology();
        }

        private void DrawCells()
        {
            for (int i = 0; i < game.Cells.Length; i++)
            {
                var cell = game.Cells[i];
                var body = bodies[i];
                var rim = rims[i];
                var wake = wakes[i];
                body.enabled = cell.Alive;
                rim.enabled = cell.Alive && i != 0;
                wake.enabled = cell.Alive && cell.Velocity.sqrMagnitude > .04f;
                if (!cell.Alive) continue;
                body.transform.position = cell.Position;
                body.transform.right = cell.Heading;
                body.transform.localScale = Vector3.one * (cell.Radius * 2);
                if (cell.Kind == PetriKind.Pike)
                    body.transform.localScale = new Vector3(1, 1 + .10f * Mathf.Sin(Time.time * 5 + i), 1) * (cell.Radius * 2);
                var tint = CellColor(i, cell.Radius, game.Cells[0].Radius, rules.EatRatio);
                body.color = SpeciesTint(cell.Kind);
                rim.color = tint;
                rim.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
                rim.transform.localScale = body.transform.localScale * 1.11f;
                if (!wake.enabled) continue;
                float length = Mathf.Min(cell.Radius * 2, cell.Velocity.magnitude * .25f);
                Vector2 along = cell.Velocity.normalized;
                wake.transform.position = cell.Position - along * (cell.Radius + length * .32f);
                wake.transform.right = along;
                wake.transform.localScale = new Vector3(length, cell.Radius * .5f, 1);
                tint.a = .35f;
                wake.color = tint;
            }
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(14, 10, 540, 28), game != null && game.HasParts ?
                "左键移动　Tab 装配　R 重试" : "左键移动　R 重试");
            if (game != null) DrawAssembly();
            if (game == null || game.Cells[0].Alive) return;
            if (GUI.Button(new Rect(Screen.width / 2f - 90, Screen.height / 2f - 20, 180, 40),
                    "已被吞噬 · 重新开始")) Restart();
        }

        private void OnDestroy()
        {
            if (rules) Destroy(rules);
            foreach (var sprite in new[] { membrane, dish })
                if (sprite) { Destroy(sprite.texture); Destroy(sprite); }
            ReleaseEcology();
        }
    }
}
