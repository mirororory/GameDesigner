using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        [SerializeField] private EnemyArchetype paletteEnemy;
        [SerializeField] private SlimeKind paletteEnemyKind;
        internal void PickEnemyPalette(EnemyArchetype enemy)
        {
            palette = LevelElementKind.EnemySpawn;
            paletteEnemy = enemy;
            Repaint();
        }
        private static readonly string[] KindNames =
        {
            "地板", "墙", "坡道", "台阶", "玩家出生点", "敌人出生点", "出口", "触发器", "遭遇", "检查点", "局部灯"
        };

        internal static LevelLayoutData StarterLayout()
        {
            LevelElement Add(LevelElementKind kind, string id, string label, Vector3 position)
            {
                LevelElement element = DefaultElement(kind);
                element.Id = id;
                element.Label = label;
                element.Position = position;
                return element;
            }
            LevelElement ground = Add(LevelElementKind.Floor, "ground", "主地板", new Vector3(0f, -.25f, 0f));
            ground.Size = new Vector3(16f, .25f, 14f);
            LevelElement spawn = Add(LevelElementKind.PlayerSpawn, "player", "入场", new Vector3(0f, 0f, -4.3f));
            LevelElement checkpoint = Add(LevelElementKind.Checkpoint, "checkpoint", "交战前", new Vector3(0f, 0f, -2.2f));
            LevelElement encounter = Add(LevelElementKind.Encounter, "entry", "中央遭遇", new Vector3(0f, 0f, -.4f));
            encounter.Size = new Vector3(5.8f, 2.1f, 1.2f);
            LevelElement enemy = Add(LevelElementKind.EnemySpawn, "hopper", "中央冲撞怪", new Vector3(1.15f, 0f, 2.3f));
            enemy.EncounterId = encounter.Id;
            LevelElement exit = Add(LevelElementKind.Exit, "exit", "另一侧出口", new Vector3(0f, 0f, 4.8f));
            exit.EncounterId = encounter.Id;
            return new LevelLayoutData { Elements = new[] { ground, spawn, checkpoint, encounter, enemy, exit } };
        }

        internal static LevelElement DefaultElement(LevelElementKind kind)
        {
            var e = new LevelElement
            {
                Kind = kind, Label = KindNames[(int)kind], Size = new Vector3(1.5f, 1.7f, 1.5f),
                WorkLayer = kind <= LevelElementKind.Step ? LevelWorkLayer.Terrain :
                    kind == LevelElementKind.Light ? LevelWorkLayer.Decoration :
                    kind == LevelElementKind.EnemySpawn ? LevelWorkLayer.Enemies : LevelWorkLayer.Interaction,
                Color = new Color(.26f, .65f, .81f), LightIntensity = 1.25f
            };
            switch (kind)
            {
                case LevelElementKind.Floor:
                    e.Size = new Vector3(5f, .25f, 4f);
                    e.Color = new Color(.36f, .43f, .47f);
                    break;
                case LevelElementKind.Wall:
                    e.Size = new Vector3(3f, 2.1f, .24f);
                    e.Color = new Color(.48f, .38f, .31f);
                    break;
                case LevelElementKind.Ramp:
                    e.Size = new Vector3(2.25f, .22f, 3f);
                    e.Rotation = new Vector3(-15f, 0f, 0f);
                    e.Color = new Color(.35f, .54f, .48f);
                    break;
                case LevelElementKind.Step:
                    e.Size = new Vector3(1.8f, .22f, .75f);
                    e.Color = new Color(.43f, .51f, .58f);
                    break;
                case LevelElementKind.PlayerSpawn:
                    e.Color = new Color(.35f, .78f, 1f);
                    break;
                case LevelElementKind.EnemySpawn:
                    e.Color = new Color(1f, .48f, .32f);
                    break;
                case LevelElementKind.Exit:
                    e.Color = new Color(.48f, .85f, .43f);
                    break;
                case LevelElementKind.Trigger:
                    e.Color = new Color(.91f, .65f, .27f);
                    break;
                case LevelElementKind.Encounter:
                    e.Color = new Color(.9f, .46f, .64f);
                    break;
                case LevelElementKind.Checkpoint:
                    e.Color = new Color(.53f, .65f, 1f);
                    break;
                case LevelElementKind.Light:
                    e.Size = Vector3.one * 5f;
                    e.Color = new Color(1f, .83f, .57f);
                    break;
            }
            return e;
        }

        private Vector3 DefaultPlacement()
        {
            if (SelectedIndex >= 0) return Elements[SelectedIndex].Position + Vector3.right * 1.5f;
            Vector3 position = SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            position.y = 0f;
            return position;
        }

        private static void DrawBlocking(ref LevelElement element)
        {
            ref var interaction=ref element.Interaction;
            interaction.Use=(SurfaceUse)EditorGUILayout.Popup("生活交互",(int)interaction.Use,
                new[]{"几何自动判断","椅凳","长椅","沙发","围墙与台沿","墙面倚靠","栏杆","桌面","床榻","禁止坐靠"});
            if (interaction.Use!=SurfaceUse.Disabled)
            {
                interaction.ManualOnly=EditorGUILayout.Toggle("仅主动选择",interaction.ManualOnly);
                if (interaction.Furniture)
                {
                    EditorGUILayout.HelpBox("座面顶为基准，局部 +Z 指向座椅前方。下列尺寸以米为单位。",MessageType.Info);
                    interaction.BackHeight=Mathf.Max(0,EditorGUILayout.FloatField("靠背高度",interaction.BackHeight));
                    interaction.BackAngle=EditorGUILayout.Slider("靠背后倾",interaction.BackAngle,0,18);
                    interaction.ArmHeight=Mathf.Max(0,EditorGUILayout.FloatField("扶手高度",interaction.ArmHeight));
                    interaction.FootRest=Mathf.Max(0,EditorGUILayout.FloatField("脚踏离地",interaction.FootRest));
                }
                interaction.Offset=EditorGUILayout.Vector3Field("局部落点微调",interaction.Offset);
            }
            LevelCollisionChannel original = element.EffectiveBlocking;
            element.OverrideBlocking = EditorGUILayout.Toggle("自定义环境阻挡", element.OverrideBlocking);
            if (!element.OverrideBlocking) return;
            element.Blocking = LevelCollisionChannel.None;
            if (EditorGUILayout.Toggle("阻挡角色移动", (original & LevelCollisionChannel.Movement) != 0))
                element.Blocking |= LevelCollisionChannel.Movement;
            if (EditorGUILayout.Toggle("阻挡近战", (original & LevelCollisionChannel.Melee) != 0))
                element.Blocking |= LevelCollisionChannel.Melee;
            if (EditorGUILayout.Toggle("阻挡投射物", (original & LevelCollisionChannel.Projectile) != 0))
                element.Blocking |= LevelCollisionChannel.Projectile;
        }

        private void DrawPlayerCollision(ref LevelElement element)
        {
            bool previous = element.OverrideCollision;
            element.OverrideCollision = EditorGUILayout.Toggle("自定义玩家碰撞体", previous);
            if (!element.OverrideCollision) return;
            if (!previous) element.ActorCollision = element.GetActorCollision(.28f, 1.7f);
            CombatShapeAuthoring.DrawBody(ref element.ActorCollision, ref selectedActorShape,
                new[] { "", "Root", "Body", "Head", "RightHand", "LeftHand" });
        }

        private void Add(Vector3 position)
        {
            LevelElement element = DefaultElement(palette);
            element.Id = Guid.NewGuid().ToString("N");
            element.Position = position;
            if (palette == LevelElementKind.EnemySpawn)
            {
                element.Enemy = paletteEnemy;
                element.EnemyKind = paletteEnemy ? paletteEnemy.Kind : paletteEnemyKind;
                element.Label = element.EnemyLabel;
                if (paletteEnemy) element.Color = paletteEnemy.BodyColor;
            }
            if (palette == LevelElementKind.Floor) element.Position.y -= element.Size.y;
            if (palette == LevelElementKind.Light) element.Position.y += 2.4f;
            if (!CanEditElement(element)) throw new InvalidOperationException("请先显示并解锁要放置元素的工作图层。");
            if (snap) element = Snap(element);
            Replace(element);
            selectedId = element.Id;
        }

        private LevelElement Snap(LevelElement element)
        {
            if (element.Kind == LevelElementKind.Light) return element;
            Vector3 point = element.Position;
            if (element.Kind == LevelElementKind.Floor) point.y += element.Size.y;
            if (LevelLayoutValidation.TrySnap(layout.Data, point, element.Id, out Vector3 grounded))
            {
                element.Position = grounded;
                if (element.Kind == LevelElementKind.Floor) element.Position.y -= element.Size.y;
                if (element.Kind == LevelElementKind.Ramp)
                {
                    Vector3 half = element.Size * .5f;
                    Vector3 localUp = Quaternion.Inverse(element.Orientation) * Vector3.up;
                    float lowerTop = half.y * localUp.y - Mathf.Abs(half.x * localUp.x) - Mathf.Abs(half.z * localUp.z);
                    element.Position.y -= half.y + lowerTop;
                }
            }
            return element;
        }

        private void Replace(LevelElement element) => ApplyOperations(
            new LevelDraftOperation { Kind = LevelDraftOperationKind.Upsert, Element = element });

        private void Duplicate(LevelElement element)
        {
            element.Id = Guid.NewGuid().ToString("N");
            element.Label = (element.Label ?? "").Length > 76 ? element.Label.Substring(0, 76) + " 副本" : element.DisplayName + " 副本";
            element.Position += Vector3.right * (element.IsSolid ? Mathf.Max(1f, element.Size.x + .20f) : 1.2f);
            if (snap) element = Snap(element);
            Replace(element);
            selectedId = element.Id;
        }

        private void Remove(LevelElement element)
        {
            var operations = new List<LevelDraftOperation>();
            foreach (LevelElement member in Elements.Where(member => member.EncounterId == element.Id))
            {
                if (!CanEditElement(member))
                    throw new InvalidOperationException("请先显示并解锁关联元素，再移除该遭遇。");
                LevelElement detached = member;
                detached.EncounterId = null;
                operations.Add(new LevelDraftOperation { Kind = LevelDraftOperationKind.Upsert, Element = detached });
            }
            operations.Add(new LevelDraftOperation { Kind = LevelDraftOperationKind.Remove, Id = element.Id });
            ApplyOperations(operations.ToArray());
            if (selectedId == element.Id) selectedId = null;
        }

        private void ApplyOperations(params LevelDraftOperation[] operations)
        {
            if (!LevelLayoutDraft.TryApply(layout.Data, operations, out LevelLayoutData next, out string error))
                throw new InvalidOperationException(error);
            WriteData(next, "编辑关卡布局");
            status = null;
        }

        private void DrawDraft()
        {
            EditorGUILayout.LabelField("审阅 AI 关卡草稿", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool clean = baseline == JsonUtility.ToJson(layout.Data);
                using (new EditorGUI.DisabledScope(!clean || !report.CanPlay))
                    if (GUILayout.Button("采纳草稿", WorkbenchChrome.Standard)) Run(() =>
                    {
                        foreach (LevelElement existing in Elements)
                            if (!CanEditElement(existing) && !staged.Elements.Contains(existing))
                                throw new InvalidOperationException("请先显示并解锁草稿要修改的工作图层。");
                        foreach (LevelElement added in staged.Elements)
                            if (!CanEditElement(added) && !Elements.Contains(added))
                                throw new InvalidOperationException("请先显示并解锁草稿要修改的工作图层。");
                        LevelValidationReport accepted = report;
                        WriteData(staged.Copy(), "采纳 AI 关卡草稿");
                        Save();
                        staged = null;
                        baseline = null;
                        report = accepted;
                        SetStatus("草稿已采纳并保存。");
                    });
                if (GUILayout.Button("放弃草稿", WorkbenchChrome.Standard))
                {
                    staged = null;
                    baseline = null;
                    report = null;
                    SceneView.RepaintAll();
                    return;
                }
            }
            if (staged == null) return;
            if (baseline != JsonUtility.ToJson(layout.Data))
                EditorGUILayout.HelpBox("审阅期间源布局已变化，请重新生成草稿。", MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (LevelElement before in Elements)
            {
                LevelElement after = Array.Find(staged.Elements, element => element.Id == before.Id);
                if (string.IsNullOrEmpty(after.Id))
                    EditorGUILayout.LabelField("删除 " + before.DisplayName, Describe(before), EditorStyles.wordWrappedLabel);
                else if (!before.Equals(after))
                {
                    EditorGUILayout.LabelField("更新 " + before.DisplayName, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("原值  " + Describe(before), EditorStyles.wordWrappedLabel);
                    EditorGUILayout.LabelField("草稿  " + Describe(after), EditorStyles.wordWrappedLabel);
                }
            }
            foreach (LevelElement after in staged.Elements)
                if (!Elements.Any(element => element.Id == after.Id))
                    EditorGUILayout.LabelField("新增 " + after.DisplayName + "  " + Describe(after), EditorStyles.wordWrappedLabel);
            if (!layout.Data.Atmosphere.Equals(staged.Atmosphere))
            {
                EditorGUILayout.LabelField("环境参数变更", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("原值  " + Describe(layout.Data.Atmosphere), EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField("草稿  " + Describe(staged.Atmosphere), EditorStyles.wordWrappedLabel);
            }
            DrawReport();
            EditorGUILayout.EndScrollView();
        }

        private static string Describe(LevelElement e) =>
            $"{KindNames[(int)e.Kind]} {e.DisplayName} [{e.Id}]  位置 {e.Position:F2}  旋转 {e.Rotation:F1}  尺寸 {e.Size:F2}" +
            $"  颜色 #{ColorUtility.ToHtmlStringRGB(e.Color)}" +
            (string.IsNullOrEmpty(e.EncounterId) ? "" : "  遭遇 " + e.EncounterId) +
            (e.Kind == LevelElementKind.EnemySpawn ? "  " + e.EnemyLabel : "") +
            (e.Kind == LevelElementKind.Light ? $"  强度 {e.LightIntensity:F2}" : "");

        private static string Describe(LevelAtmosphere a) =>
            $"环境 #{ColorUtility.ToHtmlStringRGB(a.AmbientColor)}  底色 #{ColorUtility.ToHtmlStringRGB(a.BackgroundColor)}  " +
            $"日光 #{ColorUtility.ToHtmlStringRGB(a.SunColor)} {a.SunRotation:F1} ×{a.SunIntensity:F2}  " +
            $"雾 {(a.Fog ? "开" : "关")} #{ColorUtility.ToHtmlStringRGB(a.FogColor)} {a.FogDensity:F3}  环境音量 {a.AmbientVolume:F2}";
    }
}
