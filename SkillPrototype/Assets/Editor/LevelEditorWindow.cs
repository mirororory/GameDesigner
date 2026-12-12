using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow : EditorWindow
    {
        [SerializeField] private LevelLayout layoutSource;
        private LevelLayout layout => WorkbenchDocumentStore.Edit(layoutSource);
        [SerializeField] private string selectedId;
        [SerializeField] private LevelElementKind palette;
        [SerializeField] private bool snap = true;
        [SerializeField] private bool preview = true;
        [SerializeField] private Vector2 scroll;
        private LevelLayoutData staged;
        private string baseline;
        private bool placing;
        private LevelValidationReport report;
        private string status;
        private MessageType statusType;
        private CombatWorkbench owner;

        [MenuItem("Blade Lab/关卡与环境编辑器", false, 50)]
        public static void Open() => CombatWorkbench.OpenLevel();

        [UnityEditor.Callbacks.OnOpenAsset]
        private static bool OpenLayoutAsset(int instanceId, int line)
        {
            if (!(EditorUtility.InstanceIDToObject(instanceId) is LevelLayout asset)) return false;
            CombatWorkbench.OpenLevel(asset);
            return true;
        }

        public static void PreviewDraft(LevelLayout target, LevelLayoutData draft)
        {
            if (!target || !AssetDatabase.Contains(target)) throw new ArgumentException("请先保存目标关卡布局。", nameof(target));
            string[] errors = LevelLayoutDraft.Validate(draft);
            if (errors.Length != 0) throw new ArgumentException(string.Join("\n", errors), nameof(draft));
            var window = CombatWorkbench.OpenLevel(target);
            window.SelectLayout(target);
            window.staged = draft.Copy();
            window.baseline = JsonUtility.ToJson(target.Data);
            window.report = LevelLayoutValidation.Check(draft);
            window.RepaintPanel();
            SceneView.RepaintAll();
        }

        private void OnEnable()
        {
            minSize = new Vector2(370f, 425f);
            SceneView.duringSceneGui += DrawScene;
            Undo.undoRedoPerformed += OnUndo;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScene;
            Undo.undoRedoPerformed -= OnUndo;
            SceneView.RepaintAll();
        }

        private void OnUndo()
        {
            report = staged == null ? null : LevelLayoutValidation.Check(staged);
            RepaintPanel();
            SceneView.RepaintAll();
        }

        internal void Attach(CombatWorkbench host)
        {
            owner = host;
            if (!layout) SelectLayout(WorkbenchTrials.SelectedLevel);
        }

        internal void OpenLayout(LevelLayout asset)
        {
            if (staged != null || !asset) return;
            if (asset != layoutSource) SelectLayout(asset);
            Frame();
        }

        internal void ClearLayout() => SelectLayout(null);

        internal void Deactivate()
        {
            placing = false;
            SceneView.RepaintAll();
        }

        private void RepaintPanel()
        {
            if (owner) owner.Repaint();
            else Repaint();
        }

        private void OnGUI()
        {
            using var menuScope = new WorkbenchMenu.Scope(this);
            WorkbenchChrome.Paint(new Rect(0, 0, position.width, position.height), WorkbenchChrome.Surface);
            DrawPanel();
        }

        internal void DrawPanel()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                var running = FindFirstObjectByType<PracticeLevel>();
                if (running)
                {
                    EditorGUILayout.LabelField(running.Source ? running.Source.name : running.gameObject.scene.name, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(running.Completed ? "已完成关卡" : "实战进行中");
                    if (running.TryGetComponent(out PracticeGame game)) DrawVisibilityPreview(game);
                    if (!string.IsNullOrEmpty(running.ActiveCheckpoint))
                        EditorGUILayout.LabelField("已记录检查点", running.ActiveCheckpoint);
                }
                if (GUILayout.Button("退出实战", WorkbenchChrome.Standard)) EditorApplication.ExitPlaymode();
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(staged != null))
                {
                    var next = (LevelLayout)EditorGUILayout.ObjectField(layoutSource, typeof(LevelLayout), false);
                    if (next != layoutSource) SelectLayout(next);
                    if (GUILayout.Button("添加关卡", WorkbenchChrome.Standard, GUILayout.Width(80f))) AddLevelMenu();
                }
                if (layoutSource && GUILayout.Button("定位", WorkbenchChrome.Standard, GUILayout.Width(60f))) EditorGUIUtility.PingObject(layoutSource);
            }
            DrawLevelList();
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, statusType);
            if (!layout) return;
            if (staged != null)
            {
                DrawDraft();
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("保存布局", WorkbenchChrome.Standard)) Run(() => { Save(); SetStatus("布局已保存。"); });
                if (GUILayout.Button("检查", WorkbenchChrome.Standard)) Run(() => { report = LevelLayoutValidation.Check(layout.Data); status = null; });
                if (GUILayout.Button("实战试玩", WorkbenchChrome.Standard))
                    Run(() => { if (owner) owner.StartLevelTrial(); else LevelSceneAuthoring.Play(LevelSceneAuthoring.Generate(layoutSource, layout)); });
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("生成场景", WorkbenchChrome.Standard)) Run(() => EditorGUIUtility.PingObject(Generate()));
                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelSceneAuthoring.ScenePath(layoutSource));
                using (new EditorGUI.DisabledScope(!scene))
                    if (GUILayout.Button("打开场景", WorkbenchChrome.Standard)) Run(() => OpenScene(scene));
                if (GUILayout.Button("构建 Windows", WorkbenchChrome.Standard)) Run(Build);
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawCourse();
            DrawTools();
            DrawElements();
            DrawAtmosphere();
            DrawReport();
            EditorGUILayout.EndScrollView();
        }

        private void SelectLayout(LevelLayout value)
        {
            solo = false; focusZone = -1;
            layoutSource = value;
            WorkbenchTrials.SelectedLevel = value;
            selectedId = null;
            staged = null;
            baseline = null;
            report = null;
            placing = false;
            status = null;
            SceneView.RepaintAll();
        }

        private void Create(string template)
        {
            string path = EditorUtility.SaveFilePanelInProject("新建关卡布局", template, "asset", "选择保存目录", "Assets/Settings/Levels");
            if (string.IsNullOrEmpty(path)) return;
            Run(() =>
            {
                if (AssetDatabase.LoadMainAssetAtPath(path)) throw new InvalidOperationException("该路径已有资产，请选择新名称。");
                var asset = CreateInstance<LevelLayout>();
                asset.Data = template == "综合测试场" ? CreateCourseLayout() : StarterLayout();
                if (template == "空白关卡") asset.Data.Elements = asset.Data.Elements.Take(2).ToArray();
                levelGuids = null;
                AssetDatabase.CreateAsset(asset, path);
                SelectLayout(asset);
                Save();
                Frame();
            });
        }

        private void Save()
        {
            if (!WorkbenchDocumentStore.SaveDocument(layoutSource, out string error))
                throw new InvalidOperationException(error);
        }

        private SceneAsset Generate()
        {
            report = LevelLayoutValidation.Check(layout.Data);
            if (!report.CanPlay) throw new InvalidOperationException(string.Join("\n", report.Errors));
            Save();
            SceneAsset scene = LevelSceneAuthoring.Generate(layoutSource);
            SetStatus("场景已生成 · " + LevelSceneAuthoring.ScenePath(layoutSource));
            return scene;
        }

        private static void OpenScene(SceneAsset scene)
        {
            string path = AssetDatabase.GetAssetPath(scene);
            var opened = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            if (!opened.isLoaded) opened = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(opened);
        }

        private void Build()
        {
            string path = EditorUtility.SaveFilePanel("构建关卡播放器", "", layout.name, "exe");
            if (string.IsNullOrEmpty(path)) return;
            LevelSceneAuthoring.Build(Generate(), path);
            SetStatus("关卡播放器已构建 · " + path);
        }

        private void Run(Action work)
        {
            try { work(); }
            catch (Exception error) { SetStatus(error.Message, MessageType.Error); }
        }

        private void SetStatus(string message, MessageType type = MessageType.Info)
        {
            status = message;
            statusType = type;
        }

        private void WriteData(LevelLayoutData value, string undoLabel)
        {
            Undo.RecordObject(layout, undoLabel);
            layout.Data = value;
            EditorUtility.SetDirty(layout);
            WorkbenchDocumentStore.Notify();
            report = null;
            SceneView.RepaintAll();
        }

        private void DrawTools()
        {
            EditorGUILayout.Space(7f);
            using (new EditorGUILayout.HorizontalScope())
            {
                palette = (LevelElementKind)WorkbenchChrome.Popup((int)palette, KindNames);
                if (GUILayout.Button("添加", WorkbenchChrome.Standard)) Run(() => Add(DefaultPlacement()));
                if (GUILayout.Toggle(placing, "场景拾取", WorkbenchChrome.Standard) != placing)
                {
                    placing = !placing;
                    preview = true;
                    if (placing) SceneView.lastActiveSceneView?.Focus();
                    SceneView.RepaintAll();
                }
            }
            if (palette == LevelElementKind.EnemySpawn)
            {
                paletteEnemy = (EnemyArchetype)EditorGUILayout.ObjectField("放置敌人原型", paletteEnemy, typeof(EnemyArchetype), false);
                if (!paletteEnemy)
                    paletteEnemyKind = (SlimeKind)WorkbenchChrome.EnumPopup("默认敌人", paletteEnemyKind);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                snap = EditorGUILayout.ToggleLeft("贴地吸附", snap, GUILayout.Width(95f));
                bool show = EditorGUILayout.ToggleLeft("场景预览", preview, GUILayout.Width(95f));
                if (show != preview) { preview = show; SceneView.RepaintAll(); }
                if (GUILayout.Button("定位布局", WorkbenchChrome.Standard)) Frame();
            }
        }

        private LevelElement[] Elements => layout.Data?.Elements ?? Array.Empty<LevelElement>();
        private int SelectedIndex => Array.FindIndex(Elements, element => element.Id == selectedId);

        private void DrawElements()
        {
            LevelElement[] elements = Elements;
            DrawLayerAndEncounterList();
            DrawEncounterTemplateTools();
            int index = SelectedIndex;
            if (index < 0) return;
            LevelElement e = elements[index];
            using var locked = new EditorGUI.DisabledScope(!CanEditElement(e));
            EditorGUI.BeginChangeCheck();
            e.WorkLayer = (LevelWorkLayer)WorkbenchChrome.Popup("工作图层", (int)e.WorkLayer, LayerNames());
            if (e.TemplateSource && GUILayout.Button("定位来源模板 · " + e.TemplateSource.name, WorkbenchChrome.Small))
                EditorGUIUtility.PingObject(e.TemplateSource);
            e.Label = EditorGUILayout.TextField("名称", e.Label ?? "", WorkbenchChrome.Field);
            e.Position = EditorGUILayout.Vector3Field("位置", e.Position);
            e.Rotation = EditorGUILayout.Vector3Field("旋转", e.Rotation);
            if (e.IsSolid || e.IsVolume) e.Size = EditorGUILayout.Vector3Field("尺寸", e.Size);
            if (e.IsSolid)
            {
                DrawBlocking(ref e);
                DrawVisibility(ref e);
            }
            if (e.Kind == LevelElementKind.PlayerSpawn) DrawPlayerCollision(ref e);
            if (e.IsSolid || e.Kind == LevelElementKind.Light) e.Color = EditorGUILayout.ColorField("颜色", e.Color);
            if (e.Kind == LevelElementKind.Light)
            {
                e.LightIntensity = EditorGUILayout.Slider("强度", e.LightIntensity, 0f, 8f);
                e.Size.x = EditorGUILayout.Slider("范围 / 米", e.Size.x, .1f, 30f);
            }
            if (e.Kind == LevelElementKind.EnemySpawn)
                DrawEnemySpawn(ref e);
            if (e.Kind == LevelElementKind.EnemySpawn || e.Kind == LevelElementKind.Trigger || e.Kind == LevelElementKind.Exit)
                e.EncounterId = EncounterField(e);
            if(e.Kind==LevelElementKind.Trigger)
            {
                var assigned=(SkillDefinition)EditorGUILayout.ObjectField("进入时施法",e.MagicSkill,typeof(SkillDefinition),false);
                if(assigned && !e.MagicSkill && assigned.Spell)
                {
                    var spell=WorkbenchDocumentStore.Edit(assigned.Spell);
                    var preview=new SpellCastRuntime(spell,spell.MaxMana);
                    e.MagicHold=preview.Stats.Recipe.Input==SpellInputMode.瞬发?0:Mathf.Max(1.5f,preview.Stats.Interval);
                }
                e.MagicSkill=assigned;
                if(e.MagicSkill)
                {
                    e.MagicHold=Mathf.Max(0,EditorGUILayout.FloatField("机关引导秒数",e.MagicHold));
                    if(!e.MagicSkill.Spell)EditorGUILayout.HelpBox("请选择绑定法术的技能。",MessageType.Warning);
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                if (snap && e.Position != elements[index].Position) e = Snap(e);
                Run(() => Replace(e));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("贴地", WorkbenchChrome.Standard)) Run(() => Replace(Snap(e)));
                if (GUILayout.Button("转 90°", WorkbenchChrome.Standard)) Run(() =>
                {
                    e.Rotation.y = Mathf.Repeat(e.Rotation.y + 90f, 360f);
                    Replace(e);
                });
                using (new EditorGUI.DisabledScope(e.Kind == LevelElementKind.PlayerSpawn))
                    if (GUILayout.Button("复制", WorkbenchChrome.Standard)) Run(() => Duplicate(e));
                if (GUILayout.Button("删除", WorkbenchChrome.Standard)) Run(() => Remove(e));
            }
        }

        private string EncounterField(LevelElement e)
        {
            LevelElement[] choices = Elements.Where(element => element.Kind == LevelElementKind.Encounter).ToArray();
            string defaultLabel = e.Kind == LevelElementKind.EnemySpawn ? "入场激活" :
                e.Kind == LevelElementKind.Exit ? "全部遭遇与入场敌人" : "只发出触发提示";
            string[] labels = new[] { defaultLabel }.Concat(choices.Select(item => item.DisplayName)).ToArray();
            int selected = Array.FindIndex(choices, item => item.Id == e.EncounterId) + 1;
            selected = WorkbenchChrome.Popup("遭遇", selected, labels);
            return selected == 0 ? null : choices[selected - 1].Id;
        }

        private void DrawAtmosphere()
        {
            EditorGUILayout.Space(9f);
            EditorGUILayout.LabelField("环境光、雾与声音", EditorStyles.boldLabel);
            LevelAtmosphere a = layout.Data?.Atmosphere ?? LevelAtmosphere.Default;
            EditorGUI.BeginChangeCheck();
            DrawVisibilitySettings(ref a);
            a.AmbientColor = EditorGUILayout.ColorField("环境光", a.AmbientColor);
            a.BackgroundColor = EditorGUILayout.ColorField("相机底色", a.BackgroundColor);
            a.SunColor = EditorGUILayout.ColorField("日光", a.SunColor);
            a.SunRotation = EditorGUILayout.Vector3Field("日光方向", a.SunRotation);
            a.SunIntensity = EditorGUILayout.Slider("日光强度", a.SunIntensity, 0f, 8f);
            a.Fog = EditorGUILayout.Toggle("启用雾", a.Fog);
            if (a.Fog)
            {
                a.FogColor = EditorGUILayout.ColorField("雾色", a.FogColor);
                a.FogDensity = EditorGUILayout.Slider("雾密度", a.FogDensity, 0f, .2f);
            }
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("关卡声音", EditorStyles.miniBoldLabel);
            a.AmbientVolume = EditorGUILayout.Slider("环境音量", a.AmbientVolume, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
                Run(() => ApplyOperations(new LevelDraftOperation { Kind = LevelDraftOperationKind.SetAtmosphere, Atmosphere = a }));
            DrawAtmosphereClip("循环环境音", layout.AmbientClip, clip => layout.AmbientClip = clip);
            float musicVolume = EditorGUILayout.Slider("音乐音量", layout.MusicVolume, 0f, 1f);
            if (musicVolume != layout.MusicVolume)
            {
                Undo.RecordObject(layout, "更改关卡音乐音量");
                layout.MusicVolume = musicVolume;
                EditorUtility.SetDirty(layout);
                WorkbenchDocumentStore.Notify();
            }
            DrawAtmosphereClip("循环配乐", layout.MusicClip, clip => layout.MusicClip = clip);
            EditorGUILayout.LabelField("未选片段时使用内置声轨。将对应音量设为 0 即可静音。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawAtmosphereClip(string label, AudioClip current, Action<AudioClip> assign)
        {
            var clip = (AudioClip)EditorGUILayout.ObjectField(label, current, typeof(AudioClip), false);
            WorkbenchAssetManagerWindow.RejectExternalDrop(GUILayoutUtility.GetLastRect(), () => SetStatus("请先在资产管理器中手动入库。"));
            if (clip && !WorkbenchAssetCatalog.IsUsable(clip))
            {
                SetStatus("请先在资产管理器中手动入库。");
                return;
            }
            if (clip == current) return;
            Undo.RecordObject(layout, "更改" + label);
            assign(clip);
            EditorUtility.SetDirty(layout);
            WorkbenchDocumentStore.Notify();
        }

        private void DrawReport()
        {
            if (report == null) return;
            EditorGUILayout.Space(9f);
            EditorGUILayout.LabelField($"可走采样点 {report.ReachableSamples} · 错误 {report.Errors.Count} · 提示 {report.Warnings.Count}", EditorStyles.boldLabel);
            foreach (string issue in report.Errors) EditorGUILayout.HelpBox(issue, MessageType.Error);
            foreach (string issue in report.Warnings) EditorGUILayout.HelpBox(issue, MessageType.Warning);
        }
    }
}
