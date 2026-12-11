using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        internal const string ExampleDish = "Assets/Settings/PetriDish.asset";
        [SerializeField] private PetriDishLayout petriLayout;
        [SerializeField] private int petriIndex;
        private bool placingCell;
        private Vector2 dragOffset, petriScroll;
        private int dragGroup;

        private void SelectDish(PetriDishLayout value)
        {
            petriLayout = value;
            petriIndex = 0;
            placingCell = false;
        }

        private PetriSeed SelectedCell => petriIndex == 0 ? petriLayout.Player : petriLayout.Others[petriIndex - 1];

        private void SetCell(PetriSeed seed, string undo)
        {
            Undo.RecordObject(petriLayout, undo);
            seed = PetriDishLayout.Constrain(seed);
            if (petriIndex == 0) petriLayout.Player = seed;
            else petriLayout.Others[petriIndex - 1] = seed;
            EditorUtility.SetDirty(petriLayout);
        }

        private void AddCell(PetriSeed seed)
        {
            Undo.RecordObject(petriLayout, "添加菌体");
            petriLayout.Others.Add(PetriDishLayout.Constrain(seed));
            petriIndex = petriLayout.Others.Count;
            EditorUtility.SetDirty(petriLayout);
        }

        private void DrawPetriPage()
        {
            if (!petriLayout) SelectDish(AssetDatabase.LoadAssetAtPath<PetriDishLayout>(ExampleDish));
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
                {
                    var next = (PetriDishLayout)EditorGUILayout.ObjectField(petriLayout, typeof(PetriDishLayout), false);
                    if (next && next != petriLayout) SelectDish(next);
                    using (new EditorGUI.DisabledScope(!petriLayout))
                    {
                        placingCell = GUILayout.Toggle(placingCell, "放置菌体", WorkbenchChrome.Compact);
                        if (GUILayout.Button("试玩", WorkbenchChrome.Compact)) PetriTrial.Play(petriLayout);
                    }
                }
                if (!petriLayout) { EditorGUILayout.HelpBox("请选择培养皿布局。", MessageType.Info); return; }
                petriIndex = Mathf.Clamp(petriIndex, 0, petriLayout.Others.Count);
                if (floatingBodySize.x < 510f)
                {
                    bool inspector = GUILayout.Toggle(petriCompactInspector, "菌体参数", WorkbenchChrome.Toggle);
                    petriCompactInspector = inspector;
                    if (!inspector) DrawDishCanvas(GUILayoutUtility.GetRect(100, 110, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)));
                    else DrawPetriInspectorPanel();
                }
                else using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
                {
                    Rect canvas = GUILayoutUtility.GetRect(100, 180, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                    DrawDishCanvas(canvas);
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Clamp(floatingBodySize.x * .34f, 182, 295))))
                        DrawPetriInspectorPanel();
                }
            }
        }

        private bool petriCompactInspector;
        private void DrawPetriInspectorPanel()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(petriScroll);
            petriScroll = scroll.scrollPosition;
            DrawDishInspector();
        }

        private void DrawDishInspector()
        {
            GUILayout.Label(petriIndex == 0 ? "玩家出生点" : "菌体 " + petriIndex, EditorStyles.boldLabel);
            var seed = SelectedCell;
            EditorGUI.BeginChangeCheck();
            seed.Position = EditorGUILayout.Vector2Field("位置", seed.Position);
            GUILayout.Label("半径");
            seed.Radius = EditorGUILayout.Slider(seed.Radius, .15f, PetriDishLayout.DishRadius / 3);
            if (petriIndex > 0)
            {
                seed.Kind = (PetriKind)WorkbenchChrome.Popup("原型", (int)seed.Kind, PetriKindNames);
                seed.DropOverride = (PetriPart)EditorGUILayout.EnumPopup("掉落覆盖", seed.DropOverride);
            }
            if (EditorGUI.EndChangeCheck()) SetCell(seed, "修改菌体");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("复制", WorkbenchChrome.Standard))
                {
                    seed.Position += Vector2.right * (seed.Radius * 2 + .15f);
                    AddCell(seed);
                }
                using (new EditorGUI.DisabledScope(petriIndex == 0))
                    if (GUILayout.Button("删除", WorkbenchChrome.Standard))
                    {
                        Undo.RecordObject(petriLayout, "删除菌体");
                        petriLayout.Others.RemoveAt(petriIndex - 1);
                        petriIndex = 0;
                        EditorUtility.SetDirty(petriLayout);
                    }
            }
            EditorGUILayout.Space();
            GUILayout.Label("游动与吞噬", EditorStyles.boldLabel);
            var settings = new SerializedObject(petriLayout);
            foreach (var field in PetriFields)
            {
                GUILayout.Label(field[1], EditorStyles.miniLabel);
                EditorGUILayout.PropertyField(settings.FindProperty(field[0]), GUIContent.none);
            }
            if (petriIndex > 0 && seed.Kind != PetriKind.Classic)
            {
                EditorGUILayout.Space();
                GUILayout.Label(PetriDishLayout.KindName(seed.Kind) + " · 共用原型", EditorStyles.boldLabel);
                var species = settings.FindProperty(seed.Kind.ToString());
                EditorGUILayout.PropertyField(species.FindPropertyRelative("Behavior"), new GUIContent("行为"));
                EditorGUILayout.PropertyField(species.FindPropertyRelative("Speed"), new GUIContent("游速倍率"));
                EditorGUILayout.PropertyField(species.FindPropertyRelative("FleeRange"), new GUIContent("逃离感知距离"));
                EditorGUILayout.PropertyField(species.FindPropertyRelative("HuntRange"), new GUIContent("追逐感知距离"));
                EditorGUILayout.PropertyField(species.FindPropertyRelative("Drop"), new GUIContent("吞噬掉落部件"));
            }
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(settings.FindProperty("Elements"), new GUIContent("元素与出生位置"), true);
            GUILayout.Label("部件数值", EditorStyles.boldLabel);
            foreach (var field in PetriPartFields)
            {
                GUILayout.Label(field[1], EditorStyles.miniLabel);
                EditorGUILayout.PropertyField(settings.FindProperty(field[0]), GUIContent.none);
            }
            settings.ApplyModifiedProperties();
            EditorGUILayout.HelpBox(placingCell ? "点击皿内空位添加菌体。" :
                "内色区分细胞原型。绿边可吞噬，红边有威胁，紫边体型相近。拖动可移动。", MessageType.None);
        }

        private static readonly string[] PetriKindNames = { "经典菌", "双叶 · 良性", "褶膜 · 良性", "棱刺 · 恶性", "梭刃 · 恶性" };
        private static readonly string[][] PetriPartFields = {
            new[] { "CiliaTurn", "纤毛 · 转速倍率" }, new[] { "FlagellumAcceleration", "推进鞭 · 加速倍率" },
            new[] { "FlagellumSpeed", "推进鞭 · 最高速度倍率" }, new[] { "FilterReach", "滤口 · 拾取半径加成" },
            new[] { "ReservoirSlowdown", "蓄能囊 · 急转减速倍率" },
            new[] { "DigestiveGrowth", "消化体 · 吞噬成长倍率" }
        };
        private static readonly string[][] PetriFields = {
            new[] { "Acceleration", "推进加速度" }, new[] { "TopSpeed", "最高速度" },
            new[] { "CoastDistance", "满速到点减速距离" }, new[] { "TurnSpeed", "转向速度（度/秒）" },
            new[] { "TurnSlowdown", "急转减速比例（0–1）" }, new[] { "EatRatio", "吞噬半径倍率" },
            new[] { "Growth", "吞噬面积吸收比例" }
        };

        private static void Disc(Vector2 center, float radius, Color color)
        {
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, 2 * radius, 2 * radius),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        private void DrawDishCanvas(Rect canvas)
        {
            var e = Event.current;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            float radius = Mathf.Max(1, Mathf.Min(canvas.width, canvas.height) / 2 - 10);
            float scale = radius / PetriDishLayout.DishRadius;
            Vector2 delta = (e.mousePosition - canvas.center) / scale;
            var point = new Vector2(delta.x, -delta.y);
            int hit = -1;
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(canvas, new Color(.025f, .056f, .075f));
                Disc(canvas.center, radius, new Color(.30f, .53f, .54f));
                Disc(canvas.center, Mathf.Max(0, radius - 2), new Color(.075f, .15f, .17f));
                foreach (var element in petriLayout.Elements)
                {
                    var marker = canvas.center + new Vector2(element.Position.x, -element.Position.y) * scale;
                    var color = PetriDishGame.ElementTint(element.Kind);
                    EditorGUI.DrawRect(new Rect(marker.x - 2, marker.y - 2, 4, 4), color);
                }
            }
            for (int i = 0; i <= petriLayout.Others.Count; i++)
            {
                var seed = i == 0 ? petriLayout.Player : petriLayout.Others[i - 1];
                float rr = seed.Radius * scale;
                Vector2 center = canvas.center + new Vector2(seed.Position.x, -seed.Position.y) * scale;
                if (Vector2.Distance(e.mousePosition, center) <= Mathf.Max(5, rr)) hit = i;
                if (e.type != EventType.Repaint) continue;
                var tint = PetriDishGame.CellColor(i, seed.Radius, petriLayout.Player.Radius, petriLayout.EatRatio);
                if (i == petriIndex) Disc(center, rr + 2, Color.white);
                Disc(center, rr, tint);
                Disc(center, rr * .81f, Color.Lerp(PetriDishGame.SpeciesTint(seed.Kind), Color.black, .25f));
                Disc(center + Vector2.right * rr * .37f, rr * .2f, tint);
            }
            if (!GUI.enabled) return;
            if (e.type == EventType.MouseDown && e.button == 0 && canvas.Contains(e.mousePosition) && delta.magnitude <= PetriDishLayout.DishRadius)
            {
                if (placingCell)
                {
                    AddCell(new PetriSeed(point.x, point.y, .43f));
                    placingCell = false;
                }
                else if (hit >= 0)
                {
                    petriIndex = hit;
                    dragOffset = SelectedCell.Position - point;
                    GUIUtility.hotControl = control;
                    Undo.IncrementCurrentGroup();
                    dragGroup = Undo.GetCurrentGroup();
                }
                GUI.FocusControl(null);
                e.Use();
                Repaint();
            }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag)
            {
                var seed = SelectedCell;
                seed.Position = point + dragOffset;
                SetCell(seed, "移动菌体");
                e.Use();
                Repaint();
            }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseUp)
            {
                Undo.CollapseUndoOperations(dragGroup);
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }
    }
}
