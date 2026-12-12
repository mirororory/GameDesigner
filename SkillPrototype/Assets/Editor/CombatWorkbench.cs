using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench : EditorWindow
    {
        internal static readonly string[] Actions = { "Horizontal", "Vertical", "Thrust", "Wave", "Spin", "Roll",
            "Pistol", "MachineGun", "Walk", "Run", "Jump", "DoubleJump", "ChargeJump", "Dash", "Life" };
        private static readonly string[] Labels = { "横斩", "竖劈", "快刺", "剑气", "旋风斩", "翻滚", "手枪", "机枪",
            "行走", "疾跑", "跳跃", "二段跳", "蓄力跳", "瞬移", "生活动作" };
        private static readonly string[] Configs = { "角色移动", "武器与发射物", "命中反馈", "声音事件", "特效与挂点", "敌人行为", "输入映射", "装备与动作集" };
        [SerializeField] private int page, action, config;
        [SerializeField] private Vector2 target = new Vector2(0f, 1.8f);
        [SerializeField] private float seconds, charge;
        [SerializeField] private int gait, mode, side = 1, ammo = 6;
        [SerializeField] private bool aim, baseline, sounds;
        [SerializeField] private string search = "";
        private WorkbenchDraft draft;
        private WorkbenchDraft referenceView;
        private CombatPresentation presentation;
        private CombatPresentation equipmentPreviewPresentation;
        private PracticeSettingsData original;
        private string baseData, basePresentation, status;
        private WorkbenchViewport viewport;
        private Vector2 listScroll;
        private Vector2 guiOrigin;
        private bool playing;
        private float speed = 1f;
        private double lastTick;
        private GunPreviewOptions Options => new GunPreviewOptions
        {
            Aim = aim,
            Gait = (GunPreviewGait)gait,
            Side = side,
            Mode = (GunPreviewMode)mode,
            StartAmmo = ammo
        };
        private PracticeSettingsData Shown => baseline ? referenceView.Data : draft.Data;
        private CombatPresentation ShownPresentation => baseline ? WorkbenchDraft.Presentation : presentation;
        private string Id => Actions[action];
        private bool Sword => action <= 4;
        private bool Gun => action == 6 || action == 7;
        private string StateKey => "BladeLab.Workbench." + Application.dataPath;
        [Serializable]
        private sealed class RecordCursor
        {
            public int Action;
            public float Time, Charge;
            public GunPreviewOptions Gun;
        }

        [MenuItem("Blade Lab/战斗工作台", false, 1)]
        public static void Open()
        {
            bool firstOpen = !HasOpenInstances<CombatWorkbench>();
            var window = GetWorkbench();
            if (firstOpen && (window.ReadFloatLayout().Groups?.Count ?? 0) == 0)
            {
                window.showSceneResources = true;
                var browser = window.FloatState(FloatTool.Assets);
                browser.Closed = browser.Collapsed = false;
                window.SwitchPage(SandboxPage, remember: false);
            }
            else if (!firstOpen && !window.ScenePanelVisible) window.SelectSceneTab(window.sceneTab);
        }

        private static CombatWorkbench GetWorkbench()
        {
            var window = GetWindow<CombatWorkbench>("战斗工作台");
            window.minSize = new Vector2(520f, 480f);
            window.Show();
            return window;
        }

        [UnityEditor.Callbacks.OnOpenAsset]
        private static bool OpenAuthoredAsset(int instanceId, int line)
        {
            var asset = EditorUtility.InstanceIDToObject(instanceId);
            if (asset && WorkbenchAssetCatalog.IsTransient(AssetDatabase.GetAssetPath(asset))) return true;
            if (asset is MagicAsset || asset is SkillStatusDefinition)
            {
                GetWorkbench().OpenMagic((ScriptableObject)asset);
                return true;
            }
            if (asset is PetriDishLayout dish)
            {
                var dishWindow = GetWorkbench();
                dishWindow.SelectDish(dish);
                dishWindow.SwitchPage(PetriPage);
                return true;
            }
            if (asset is SkillDefinition skill)
            {
                var skillWindow = GetWorkbench();
                skillWindow.ShowSkill(skill);
                skillWindow.Focus();
                return true;
            }
            if (!(asset is SlashDefinition) && !(asset is CombatPresentation) && !(asset is CombatLibrary)) return false;
            var lib = WorkbenchDraft.Library;
            if (!lib) return false;
            int move = asset is SlashDefinition s ? Array.IndexOf(lib.swords, s) : -1;
            if (asset is SlashDefinition definition)
            {
                var editor = GetWorkbench();
                editor.EnsureDraft();
                if (move >= 0) editor.FocusAction(Actions[move], 0f);
                else if (editor.resourceAction == definition) editor.SwitchPage(0);
                else if (editor.ResolvePoseDraft()) editor.SelectResourceAction(definition);
                editor.Repaint();
                return true;
            }
            if (asset != lib && asset != WorkbenchDraft.Presentation) return false;
            var window = GetWorkbench();
            window.SwitchPage(1);
            window.config = asset == lib ? 0 : 2;
            window.Repaint();
            return true;
        }

        private void OnEnable()
        {
            if (page == PetriPage)
            {
                page = 0;
                SelectSceneTab(SceneTab.Dish);
            }
            minSize = new Vector2(520f, 480f);
            wantsMouseMove = true;
            wantsMouseEnterLeaveWindow = true;
            LoadUiScale();
            WorkbenchDocumentStore.Changed += Repaint;
            WorkbenchDocumentStore.Changed += DisposeMagicPreview;
            Undo.undoRedoPerformed += Repaint;
            EditorApplication.update += Tick;
            EditorApplication.update += TickIssues;
            WorkbenchDocumentStore.Changed += InvalidateIssueList;
            EditorApplication.projectChanged += InvalidateIssueList;
            EditorApplication.playModeStateChanged += OnPlayState;
        }

        private void OnPlayState(PlayModeStateChange state)
        {
            // Unity can repaint the window during the transition and recreate a preview that
            // is subsequently destroyed with the play world. Release it again once editing resumes.
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                DisposeSandbox();
                viewport?.Dispose();
                viewport = null;
                EnsureDraft();
                Repaint();
            }
            string record = state == PlayModeStateChange.EnteredEditMode ? SessionState.GetString(StateKey + ".record", "") : "";
            if (record.Length > 0)
            {
                SessionState.EraseString(StateKey + ".record");
                var cursor = JsonUtility.FromJson<RecordCursor>(record);
                if (cursor.Action >= 0 && cursor.Action < Actions.Length)
                {
                    if (cursor.Action != action) FocusAction(Actions[cursor.Action], cursor.Time);
                    else SwitchPage(0);
                    if (cursor.Action == action)
                    {
                        charge = cursor.Charge;
                        UseOptions(cursor.Gun);
                        seconds = Mathf.Clamp(cursor.Time, 0f, Duration());
                    }
                }
                Repaint();
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                int returnPage = SessionState.GetInt(StateKey + ".trialReturnPage", -1);
                if (returnPage >= 0)
                {
                    SessionState.EraseInt(StateKey + ".trialReturnPage");
                    if (record.Length == 0) SwitchPage(returnPage);
                    Focus();
                }
                RestoreGraphFocus();
            }
            if (state != PlayModeStateChange.ExitingEditMode && state != PlayModeStateChange.ExitingPlayMode) return;
            StopPlayback();
            Remember();
            DisposeSandbox();
            viewport?.Dispose();
            viewport = null;
        }

        private void OnDisable()
        {
            WorkbenchMenu.Dismiss(this);
            DisposeHostedPanels();
            DisposeSandbox();
            if (assetManager) DestroyImmediate(assetManager);
            enemyPreview.Dispose();
            WorkbenchDocumentStore.Changed -= Repaint;
            WorkbenchDocumentStore.Changed -= DisposeMagicPreview;
            DisposeMagicPreview();
            DisposeEffectPreview();
            if (assetPreview) DestroyImmediate(assetPreview);
            Undo.undoRedoPerformed -= Repaint;
            EditorApplication.update -= Tick;
            EditorApplication.update -= TickIssues;
            WorkbenchDocumentStore.Changed -= InvalidateIssueList;
            EditorApplication.projectChanged -= InvalidateIssueList;
            CancelRepair();
            EditorApplication.playModeStateChanged -= OnPlayState;
            Remember();
            try { StoreRecovery(); } catch (System.IO.IOException error) { Debug.LogWarning(error.Message); }
            viewport?.Dispose();
            viewport = null;
            WorkbenchPresentation.StopAudioPreview();
            DisposeActionDrafts();
            if (draft) DestroyImmediate(draft);
            if (referenceView) DestroyImmediate(referenceView);
            if (presentation) DestroyImmediate(presentation);
            if (equipmentPreviewPresentation) DestroyImmediate(equipmentPreviewPresentation);
        }

        private void EnsureDraft()
        {
            if (draft && referenceView && presentation)
            {
                draft.hideFlags &= ~HideFlags.NotEditable;
                presentation.hideFlags &= ~HideFlags.NotEditable;
                return;
            }
            if (draft) DestroyImmediate(draft);
            if (referenceView) DestroyImmediate(referenceView);
            if (presentation) DestroyImmediate(presentation);
            draft = CreateActionDraft();
            original = WorkbenchDraft.Load();
            referenceView = CreateInstance<WorkbenchDraft>();
            referenceView.hideFlags = HideFlags.HideAndDontSave;
            referenceView.Data = original;
            string disk = JsonUtility.ToJson(original);
            baseData = SessionState.GetString(StateKey + ".source", disk);
            if (!PracticeSettingsData.TryRead(SessionState.GetString(StateKey + ".draft", ""), out draft.Data))
                draft.Data = JsonUtility.FromJson<PracticeSettingsData>(disk);
            presentation = WorkbenchDraft.Presentation ? Instantiate(WorkbenchDraft.Presentation) : CreateInstance<CombatPresentation>();
            basePresentation = SessionState.GetString(StateKey + ".presentationSource", PresentationFingerprint());
            string cached = SessionState.GetString(StateKey + ".presentation", "");
            if (cached.Length != 0) EditorJsonUtility.FromJsonOverwrite(cached, presentation);
            presentation.hideFlags = HideFlags.HideAndDontSave & ~HideFlags.NotEditable;
            RestoreActionDraftWorkspace();
            UpdateResourceReference();
            LoadSequenceWorkspace();
            RestoreTimelineSelection();
        }

        private static string PresentationFingerprint() => WorkbenchDraft.Presentation
            ? EditorJsonUtility.ToJson(WorkbenchDraft.Presentation) : "";

        private void Remember()
        {
            if (!draft || !presentation) return;
            SaveSequenceWorkspace();
            RememberTimelineSelection();
            if (resourceAction && coreDraft && coreDraft != draft)
                resourceBase = CopySettings(coreDraft.Data.Get((SwordMove)action));
            SyncResourceDrafts(false);
            WorkbenchDocumentStore.Persist();
            SessionState.SetString(StateKey + ".draft", JsonUtility.ToJson(draft.Data));
            SessionState.SetString(StateKey + ".source", baseData);
            SessionState.SetString(StateKey + ".presentation", EditorJsonUtility.ToJson(presentation));
            SessionState.SetString(StateKey + ".presentationSource", basePresentation);
        }

        private void OnGUI()
        {
            UpdateWorkspaceScale(FloatingDragActive);
            bool graphRepaint = Event.current.type == EventType.Repaint;
            if (graphRepaint) graphEditor?.BeginCanvasFrame();
            try
            {
                using var menuScope = new WorkbenchMenu.Scope(this, layoutScale);
                using var scale = ScaleWorkspace();
                using var fields = WorkbenchChrome.PaintEditorFields();
                DrawFloatingWorkspace();
            }
            finally
            {
                if (graphRepaint) graphEditor?.EndCanvasFrame();
            }
        }

        [SerializeField] private int compactPage;
        private float ActionColumnWidth => floatingBodySize.x > 0f ? floatingBodySize.x : WorkspaceWidth;

        private void DrawScenePreview(Rect rect)
        {
            if (drawSceneTab == SceneTab.Sandbox)
            {
                DrawSandbox(rect);
                return;
            }
            var tools = MeasureSceneTools(rect);
            if (floatPage == 1 && config == 5)
            {
                HandleSceneToolKeys(enemy: true);
                enemyPreview.Draw(rect, presentation, tools.Bounds);
                DrawSceneTools(rect, tools, enemy: true);
                return;
            }
            viewport ??= new WorkbenchViewport();
            viewport.InputLocalClip = rect;
            viewport.SceneToolsClip = tools.Bounds;
            viewport.SetPresentation(PreviewPresentation());
            viewport.VisualKey = VisualKey;
            ConfigureLifeView();
            viewport.Contact=ActiveContact;
            viewport.ContactOwner=presentation;
            viewport.Surfaces=Visuals?.Contacts?.Count>0 ? ContactSurfaces() : null;
            viewport.HiddenObject = hiddenObject;
            viewport.SoloEffect = soloEffect != null && Visuals?.Objects.Exists(layer => layer.Id == soloEffect) == true ? soloEffect : null;
            viewport.ExitSolo = () => { soloEffect = null; Repaint(); };
            viewport.LocalAxes = localAxes; viewport.SnapAngle = angleSnap;
            viewport.ActiveAttachment = ViewportObject;
            viewport.ScaleObject = scaleObject;
            viewport.PreviewObjectPicked = targetType =>
                SelectBuiltinVisual(targetType, targetType == VisualTarget.Character ? "角色" : targetType == VisualTarget.PracticeTarget ? "靶子" : "当前装备");
            viewport.PickPivot = floatPage == 0 && pickAttachmentPivot;
            viewport.ObjectPicked = id => { SelectActionObject(id); pickAttachmentPivot = false; libraryTab = 2; Repaint(); };
            viewport.PivotPicked = value =>
            {
                var obj = SelectedObject;
                if (obj == null || lockedObjects.Contains(obj.Id)) return;
                EditVisuals("指定旋转轴心");
                obj.Position += Quaternion.Euler(obj.Euler) * Vector3.Scale(value - obj.Pivot, obj.Scale);
                obj.Pivot = value; pickAttachmentPivot = false;
            };
            viewport.EditAttachment = ReadOnlyScene || sceneSelectionOnly || ViewportObject == null ||
                lockedObjects.Contains(ViewportObject.Id) ? null : EditViewportObject;
            ConfigureTrajectoryViewport();
            ConfigureJointInspection();
            ConfigureCollisionViewport();
            viewport.SetPoseEditing(poseDirty && Mathf.Abs(seconds - poseDraftTime) < .0001f ? (RigAdjustment?)poseDraft : null,
                !ReadOnlyScene && BonesInScene ? ChangePoseDraft : null, editControl, rotateControl,
                floatPage == 0 ? SelectActionJoint : null);
            HandleSceneToolKeys(enemy: false);
            viewport.Draw(rect, Id, Shown, ViewportSeconds, charge, Options, ref target,
                floatPage == 0 && !baseline ? (Action<float>)SetRange : null, showToolbar: false);
            DrawSceneTools(rect, tools, enemy: false);
            if (!ReadOnlyScene && !tools.Bounds.Contains(Event.current.mousePosition))
                HandleDrop(rect, viewport.DropSocket, seconds, false, inView: true);
            if (Event.current.type == EventType.MouseMove)
            {
                bool overPreview = rect.Contains(Event.current.mousePosition);
                if (overPreview || pointerWasOverPreview) Repaint();
                pointerWasOverPreview = overPreview;
            }
        }

        private void DrawFloatingSceneTools()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                GUILayout.Label(resourceAction ? resourceAction.name : Labels[action], EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                int version = WorkbenchChrome.Segments(baseline ? 0 : 1, new[] { "项目", "草稿" }, WorkbenchChrome.Toggle);
                if (baseline != (version == 0)) StopPlayback();
                baseline = version == 0;
                if (GUILayout.Button("试这一招", WorkbenchChrome.Secondary)) StartTrial();
            }
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                bool characterSelected = ViewportObject?.Target == VisualTarget.Character;
                if (GUILayout.Toggle(characterSelected, "角色", WorkbenchChrome.Button) != characterSelected)
                {
                    if (characterSelected) SelectActionObject(null);
                    else SelectBuiltinVisual(VisualTarget.Character, "角色");
                }
                bool joints = GUILayout.Toggle(BonesInScene, "骨骼", WorkbenchChrome.Button);
                if (joints != BonesInScene)
                {
                    if (joints) SelectActionJoint(editControl);
                    else editControls = false;
                }
                DrawViewportTransformToolbar();
            }
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar)) DrawActionAuthoringCommands();
            DrawCollisionToolbar();
            if (viewport != null)
            {
                bool groundMotion = Id == "Walk" || Id == "Run";
                int rows = (floatingBodySize.x >= 605f ? 1 : 2) + (JointInspectionActive ? 1 : 0) + (Gun || groundMotion ? 1 : 0);
                var tools = GUILayoutUtility.GetRect(90f, rows * WorkbenchChrome.BarHeight + 4f, GUILayout.ExpandWidth(true));
                viewport.DrawViewportToolbar(tools, Gun, groundMotion);
            }
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                gait = WorkbenchChrome.Popup(gait, new[] { "站立", "侧走", "侧跑", "后退" }, GUILayout.MinWidth(55));
                if (gait == 1 || gait == 2)
                    side = WorkbenchChrome.Popup(side < 0 ? 0 : 1, new[] { "向左", "向右" }, GUILayout.Width(55)) == 0 ? -1 : 1;
                if (Gun)
                {
                    mode = WorkbenchChrome.Popup(mode, new[] { "单发", "连续六发", "换弹" });
                    aim = GUILayout.Toggle(aim, "瞄准", WorkbenchChrome.Toggle, GUILayout.Width(52));
                    GUILayout.Label("弹量", GUILayout.Width(32));
                    ammo = Mathf.Clamp(EditorGUILayout.IntField(ammo, WorkbenchChrome.Number, GUILayout.Width(34)), 0,
                        Shown.GetGun((GunKind)(action - 5)).MagazineSize);
                }
                if (Sword && action != 4)
                {
                    GUILayout.Label("蓄力", GUILayout.Width(32));
                    charge = WorkbenchChrome.Slider(charge, 0f, 1f);
                    GUILayout.Label(charge.ToString("P0"), GUILayout.Width(36));
                }
            }
            if (EditorGUI.EndChangeCheck() && playing) StopPlayback();
        }

        private void DrawActionAuthoringCommands()
        {
            if (GUILayout.Button("记录姿势", WorkbenchChrome.Secondary)) RecordPose();
            if (Sword && GUILayout.Button("编辑碰撞", WorkbenchChrome.Button))
            {
                collisionExpanded = true;
                jointInspection = true;
                collisionAttack = collisionProjectile = true;
                focusWorkspace = false;
                OpenFloatingTool(FloatTool.Parameters, keepOpen: false);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Toggle(focusWorkspace, focusWorkspace ? "退出专注" : "专注", WorkbenchChrome.Button) != focusWorkspace)
            {
                focusWorkspace = !focusWorkspace;
                GUIUtility.ExitGUI();
            }
        }

        private void DrawActionBrowser()
        {
            search = WorkbenchChrome.Search(search, "搜索动作", "workbench-action-search");
            using var scroll = new EditorGUILayout.ScrollViewScope(listScroll);
            listScroll = scroll.scrollPosition;
            bool found = false;
            for (int i = 0; i < Actions.Length; i++)
            {
                if (!string.IsNullOrEmpty(search) && (Labels[i] + Actions[i]).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                DrawActionListRow(i);
                found = true;
            }
            if (!found) GUILayout.Label("没有匹配的动作", EditorStyles.centeredGreyMiniLabel);
            DrawResourceActions();
        }

        private void DrawActionListRow(int index)
        {
            var label = new GUIContent(Labels[index], "双击打开动作和时间轴");
            var style = WorkbenchChrome.Row;
            var rect = GUILayoutUtility.GetRect(label, style, GUILayout.ExpandWidth(true));
            var evt = Event.current;
            if (evt.type == EventType.MouseDown && evt.button == 0 && evt.clickCount == 2 && rect.Contains(evt.mousePosition))
            {
                if (action != index || resourceAction) FocusAction(Actions[index], 0f);
                OpenFloatingTool(FloatTool.Timeline, keepOpen: false);
                evt.Use();
            }
            else if (GUI.Toggle(rect, action == index && !resourceAction, label, style) && (action != index || resourceAction))
                FocusAction(Actions[index], 0f);
        }

        private CombatPresentation PreviewPresentation() => PresentationWithEquipment(CollisionWeapon);

        private CombatPresentation ActionTrialPresentation() => PresentationWithEquipment(CollisionWeaponSource);

        private CombatPresentation PresentationWithEquipment(WeaponActionSet equipment)
        {
            var shown = ShownPresentation;
            if (equipment == shown.SwordEquipment) return shown;
            if (!equipmentPreviewPresentation) equipmentPreviewPresentation = CreateInstance<CombatPresentation>();
            EditorUtility.CopySerialized(shown, equipmentPreviewPresentation);
            equipmentPreviewPresentation.hideFlags = HideFlags.HideAndDontSave;
            equipmentPreviewPresentation.SwordEquipment = equipment;
            return equipmentPreviewPresentation;
        }

        private void FocusAction(string id, float time)
        {
            int found = Array.IndexOf(Actions, id);
            if (found < 0) return;
            if (!ResolvePoseDraft()) return;
            RecordNavigation();
            SaveSequenceWorkspace();
            if (!LeaveResourceAction()) return;
            action = found;
            if (viewport != null) viewport.PreviewHit = -1;
            selectedObjectId = null;
            gameplaySelection = null;
            selectedItems.Clear();
            rememberedTimelineMark = null;
            LoadSequenceWorkspace();
            SwitchPage(0, remember: false);
            StopPlayback();
            hasSelected = false;
            seconds = Mathf.Max(0f, time);
            floatScrolls.Remove(FloatTool.Parameters);
            if (Event.current != null) GUI.FocusControl(null);
            Repaint();
        }

        private void UseOptions(GunPreviewOptions o)
        {
            gait = (int)o.Gait; mode = (int)o.Mode; aim = o.Aim;
            side = o.Side; ammo = o.StartAmmo;
        }

        private void FocusTrialRecord(string id, float time)
        {
            int found = Array.IndexOf(Actions, id);
            if (found < 0) return;
            var cursor = new RecordCursor
            {
                Action = found, Time = time, Charge = WorkbenchTrials.FocusedCharge ?? charge,
                Gun = WorkbenchTrials.FocusedGunOptions ?? Options
            };
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.SetString(StateKey + ".record", JsonUtility.ToJson(cursor));
                return;
            }
            if (found != action) FocusAction(id, time);
            else SwitchPage(0);
            if (found != action) return;
            StopPlayback();
            charge = cursor.Charge;
            UseOptions(cursor.Gun);
            seconds = Mathf.Clamp(time, 0f, Duration());
            Repaint();
        }

        private void StartTrial()
        {
            if (lifeAction) {StartCourseTrial(8);return;}
            if (!ResolvePoseDraft()) return;
            BeginWorkbenchTrial(0);
            WorkbenchTrials.Start(Id, JsonUtility.ToJson(Shown), ActionTrialPresentation(), target, charge, Options);
        }

        internal void StartLevelTrial() => StartCourseTrial(0);

        internal void StartCourseTrial(int entry)
        {
            if (!ResolvePoseDraft()) return;
            var layout=WorkbenchTrials.SelectedLevel;
            if (entry==8 && (!layout || layout.Data?.Course?.Enabled!=true))
                layout=AssetDatabase.LoadAssetAtPath<LevelLayout>(PublishedLevels.DefaultPath);
            if (!WorkbenchTrials.StartLevel(layout, Id, JsonUtility.ToJson(draft.Data),
                presentation, target, charge, Options, begin: BeginLevelTrial, courseEntry: entry))
                SwitchPage(2);
        }

        private void BeginLevelTrial() => BeginWorkbenchTrial(page == 2 ? 0 : page);

        private void BeginWorkbenchTrial(int returnPage)
        {
            StopPlayback();
            Remember();
            SessionState.SetInt(StateKey + ".trialReturnPage", returnPage);
            SwitchPage(2);
        }

        private void DrawConfig()
        {
            using var content = new EditorGUILayout.VerticalScope(GUILayout.MaxWidth(520f));
            int next = WorkbenchChrome.Popup(config, Configs);
            if (next != config) SelectConfig(next);
            baseline = false;
            using var labels = new ConfigLabelWidthScope(Mathf.Clamp(floatingBodySize.x * .40f, 100f, 174f));
            if (config == 0) DrawMovementInspector();
            else if (config == 1) DrawWeapons();
            else if (config == 7) DrawEquipment();
            else if (config == 6) WorkbenchTrials.DrawInput(presentation, FocusAction);
            else WorkbenchPresentation.Draw(presentation, config - 2);
        }

        private readonly struct ConfigLabelWidthScope : IDisposable
        {
            private readonly float previous;
            public ConfigLabelWidthScope(float width)
            {
                previous = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = width;
            }
            public void Dispose() => EditorGUIUtility.labelWidth = previous;
        }

        private void SelectConfig(int next)
        {
            RecordNavigation();
            config = next;
            floatScrolls.Remove(FloatTool.Parameters);
            GUI.FocusControl(null);
        }

        private void SetRange(float value)
        {
            Undo.RecordObject(draft, "拖动范围");
            if (Sword)
            {
                var move = (SwordMove)action;
                var s = draft.Data.Get(move);
                if (move == SwordMove.Wave) s.WaveRange = value;
                else s.Radius = value;
                draft.Data.Set(move, s);
            }
            else if (Gun)
            {
                GunKind kind = (GunKind)(action - 5);
                var gun = draft.Data.GetGun(kind); gun.Range = value; draft.Data.SetGun(kind, gun);
            }
            else if (Id == "Roll") draft.Data.Motion.Roll.Distance = Mathf.Clamp(value, .25f, 5f);
            else if (Id == "Dash") draft.Data.DashRange = Mathf.Clamp(value, 1f, 6f);
        }

        private bool Save()
        {
            if (!ResolvePoseDraft()) return false;
            if (baseData != JsonUtility.ToJson(WorkbenchDraft.Load()) || basePresentation != PresentationFingerprint())
            {
                if (!EditorUtility.DisplayDialog("项目资产已更改", "磁盘版本在打开草稿后发生了变化。要用这份草稿覆盖项目版本吗？", "保存草稿", "取消")) return false;
            }
            try
            {
                baseData = WorkbenchDraft.Save(CoreSettings(), presentation, preserve: sword => WorkbenchDocumentStore.IsDirty(sword));
                if (presentation.SwordEquipment) AssetDatabase.SaveAssetIfDirty(presentation.SwordEquipment);
                basePresentation = PresentationFingerprint();
                cleanVisualJson = null;
                status = "已保存到项目";
                return true;
            }
            catch (Exception error) { status = error.Message; Debug.LogException(error); return false; }
        }

        private void RefreshSavedSources()
        {
            original = WorkbenchDraft.Load();
            baseData = JsonUtility.ToJson(original);
            coreDraft.Data = CopyData(original);
            if (presentation.SwordEquipment)
                foreach (SwordMove move in Enum.GetValues(typeof(SwordMove)))
                {
                    var item = presentation.SwordEquipment.For(move);
                    if (item) coreDraft.Data.Set(move, CopySettings(item.Settings));
                }
            if (resourceAction)
            {
                resourceBase = CopySettings(coreDraft.Data.Get((SwordMove)action));
                draft.Data = CopyData(coreDraft.Data);
                draft.Data.Set((SwordMove)action, CopySettings(resourceAction.Settings));
            }
            UpdateResourceReference();
            Remember();
        }

        private void Reload()
        {
            Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { draft, presentation }, "重读项目");
            original = WorkbenchDraft.Load();
            referenceView.Data = original;
            baseData = JsonUtility.ToJson(original);
            draft.Data = JsonUtility.FromJson<PracticeSettingsData>(baseData);
            if (resourceAction)
            {
                resourceBase = original.Get((SwordMove)action);
                draft.Data.Set((SwordMove)action, resourceAction.Settings);
                if (coreDraft && coreDraft != draft) coreDraft.Data = CopyData(original);
                WorkbenchDocumentStore.ReloadSource(resourceAction);
            }
            UpdateResourceReference();
            basePresentation = PresentationFingerprint();
            if (WorkbenchDraft.Presentation) EditorUtility.CopySerialized(WorkbenchDraft.Presentation, presentation);
            cleanVisualJson = null;
            presentation.hideFlags = HideFlags.HideAndDontSave & ~HideFlags.NotEditable;
            baseline = false; status = "已重读项目，可撤销";
            Remember();
        }

        private void ImportLocal()
        {
            string authored = JsonUtility.ToJson(original);
            var editor = PracticeGame.ReadLocalTuning(WorkbenchDraft.Seed, authored);
            var player = WorkbenchLocalImport.ReadPlayer(authored);
            if (editor == null && player == null) { status = "编辑器与 Windows 试玩版均无已保存的手感"; return; }
            var menu = new WorkbenchMenu();
            void Add(string source, PracticeSettingsData candidate)
            {
                if (candidate == null) return;
                menu.AddItem(new GUIContent(source), false, () =>
                {
                    string differences = WorkbenchLocalImport.Differences(draft.Data, candidate);
                    if (!EditorUtility.DisplayDialog("导入" + source, differences, "导入草稿", "取消")) return;
                    Undo.RecordObject(draft, "导入本机手感");
                    draft.Data = candidate;
                    baseline = false;
                    status = "本机手感已导入草稿，可切换「项目 / 草稿」对照";
                    Repaint();
                });
            }
            Add("Unity 编辑器手感", editor);
            Add("Windows 试玩版手感", player);
            menu.ShowAsContext();
        }

        private void TogglePlayback()
        {
            if (playing)
            {
                StopPlayback();
                return;
            }
            if (sceneTab != SceneTab.Current) SwitchPage(page);
            playing = true;
            RestartTimelineAudio();
        }

        private void StopPlayback()
        {
            playing = false;
            WorkbenchPresentation.StopAudioPreview();
        }

        private double nextEnemyPreviewFrame;
        private void Tick()
        {
            if (page == 1 && config == 5 && floatFrames.Exists(f => f.Tool == FloatTool.Scene && !f.Collapsed) && EditorApplication.timeSinceStartup >= nextEnemyPreviewFrame)
            {
                nextEnemyPreviewFrame = EditorApplication.timeSinceStartup + 1d / 30d;
                Repaint();
            }
            if ((page != 0 && (page != GraphPage || !ShowGraphTimeline)) || !playing || !draft) return;
            double now = EditorApplication.timeSinceStartup;
            float previous = seconds;
            float next = seconds + (float)(now - lastTick) * speed;
            lastTick = now;
            PlaybackBounds(out float start, out float end);
            seconds = start + Mathf.Repeat(next - start, end - start);
            if (followTimelinePlayback && GUIUtility.hotControl == 0) RevealTimelineTime(seconds);
            if (sounds && Visuals != null)
                foreach (var clip in Visuals.Clips)
                {
                    float time = clip.First / 60f;
                    if (clip.Sound && time >= start && time < end &&
                        (time >= previous && time < next || next >= end && time < seconds))
                        WorkbenchPresentation.PlayPreview(clip.Sound, 0, false);
                }
            Repaint();
        }
    }
}
