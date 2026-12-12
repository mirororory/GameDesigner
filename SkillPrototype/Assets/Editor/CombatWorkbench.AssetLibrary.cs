using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private int libraryTab = 1, libraryType;
        [SerializeField] private string assetQuery = "", selectedObjectId;
        [SerializeField] private bool compatibleOnly;
        [SerializeField] private bool focusWorkspace, advancedInspector, localAxes = true, angleSnap;
        private readonly HashSet<string> lockedObjects = new HashSet<string>();
        private string hiddenObject;
        private Vector2 libraryScroll;
        [SerializeField] private Object librarySelection;
        private UnityEditor.Editor assetPreview;
        private int libraryCatalogVersion = -1, libraryOrganizationVersion = -1;
        private readonly List<Object> libraryItems = new List<Object>();
        private string lastLibraryFilter;
        private static readonly string[] SocketLabels = { "右手", "左手", "头部", "身体", "地面", "接触点", "枪口", "武器" };
        private static readonly string[] AssetTypes = { "全部", "模型", "人物", "动作", "声音", "特效", "收藏", "最近", "装备", "关卡", "状态图", "技能", "敌人原型", "状态效果" };
        private string VisualKey => lifeAction ? Postures.Keys[(int)restPose] : Sword && !string.IsNullOrEmpty(Shown.Get((SwordMove)action).VisualKey) ? Shown.Get((SwordMove)action).VisualKey : Id;
        private ActionVisuals Visuals => ShownPresentation ? ShownPresentation.FindVisuals(VisualKey) : null;
        private VisualAttachment SelectedObject => Visuals?.Objects.Find(obj => obj.Id == selectedObjectId);
        private ActionVisuals EnsureVisuals()
        {
            baseline = false;
            if (resourceAction && Sword && string.IsNullOrEmpty(draft.Data.Get((SwordMove)action).VisualKey) &&
                Array.IndexOf(WorkbenchDraft.Library.swords, resourceAction) < 0)
            {
                Undo.RecordObject(draft, "绑定动作表现");
                var settings = draft.Data.Get((SwordMove)action);
                settings.VisualKey = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(resourceAction));
                draft.Data.Set((SwordMove)action, settings);
                var originalVisuals = presentation.FindVisuals(Id);
                if (originalVisuals != null && presentation.FindVisuals(settings.VisualKey) == null)
                {
                    var copy = JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(originalVisuals));
                    copy.Key = settings.VisualKey;
                    presentation.VisualActions.Add(copy);
                }
            }
            var existing = presentation.FindVisuals(VisualKey);
            if (existing != null) return existing;
            var entry = new ActionVisuals { Key = VisualKey };
            presentation.VisualActions.Add(entry);
            return entry;
        }
        private void EditVisuals(string label)
        {
            baseline = false;
            Undo.RecordObject(presentation, label);
            StopPlayback();
        }
        private void OnProjectChange() { lastLibraryFilter = null; timelineVariants = null; Repaint(); }
        private void SelectAsset(Object asset)
        {
            if (librarySelection == asset && libraryEffect < 0) return;
            libraryEffect = -1;
            StopActionLibraryPreview();
            librarySelection = asset;
            if (asset) RememberAsset("recent", asset, true);
        }
        private static string AssetToken(Object asset) => WorkbenchAssetCatalog.Id(asset);
        internal static string[] AssetList(string list) => EditorPrefs.GetString(AssetHistoryKey(list), "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
        private static string AssetHistoryKey(string list) => "BladeLab.Workbench." + Application.dataPath + "." + list;
        internal static void UpdateAssetHistory(string list, Object asset, bool keep)
        {
            string token = AssetToken(asset);
            var values = AssetList(list).Where(s => s != token);
            if (keep) values = new[] { token }.Concat(values);
            EditorPrefs.SetString(AssetHistoryKey(list), string.Join("|", values.Take(list == "recent" ? 32 : 512)));
        }
        private void RememberAsset(string list, Object asset, bool keep)
        {
            UpdateAssetHistory(list, asset, keep);
            lastLibraryFilter = null;
        }
        private void RefreshLibrary()
        {
            RefreshAssetCategories();
            var items = WorkbenchAssetCatalog.ProjectItems;
            if (libraryCatalogVersion != WorkbenchAssetCatalog.Version || libraryOrganizationVersion != WorkbenchAssetOrganization.Version)
            {
                libraryCatalogVersion = WorkbenchAssetCatalog.Version;
                libraryOrganizationVersion = WorkbenchAssetOrganization.Version;
                lastLibraryFilter = null;
            }
            var saved = libraryType == 6 ? AssetList("favorites") : libraryType == 7 ? AssetList("recent") : Array.Empty<string>();
            string filter = libraryType + "|" + registeredAssetCategory + "|" + assetQuery + "|" + compatibleOnly + "|" +
                (presentation.Character ? presentation.Character.GetInstanceID() : 0) + "|" + string.Join("|", saved);
            if (filter == lastLibraryFilter) return;
            libraryItems.Clear();
            var search = new WorkbenchAssetSearch(assetQuery);
            var savedTokens = new HashSet<string>(saved);
            foreach (var item in items)
            {
                var asset = item.Asset;
                var note = WorkbenchAssetOrganization.Note(item.Id);
                if (!asset || note?.archived == true || asset is Texture or Sprite or Material or SceneAsset or LevelEncounterTemplate) continue;
                bool match = !string.IsNullOrEmpty(registeredAssetCategory) ? item.Category == registeredAssetCategory
                    : libraryType switch
                    {
                        1 => asset is GameObject, 2 => item.Character,
                        3 => asset is AnimationClip or SlashDefinition, 4 => asset is AudioClip, 5 => item.Effect,
                        6 or 7 => savedTokens.Contains(item.Id), EquipmentAssetType => asset is WeaponActionSet,
                        LevelAssetType => asset is LevelLayout, GraphAssetType => asset is WorkbenchGraph,
                        SkillAssetType => asset is SkillDefinition, 12 => asset is EnemyArchetype, 13 => asset is SkillStatusDefinition, _ => true
                    };
                if (match && search.Matches(item, WorkbenchAssetOrganization.Tags(item.Id), "项目", "已入库") &&
                    (!compatibleOnly || !(asset is AnimationClip animation) || presentation.Character && animation.humanMotion)) libraryItems.Add(asset);
            }
            if (libraryType == 7) libraryItems.Sort((a,b) => Array.IndexOf(saved, AssetToken(a)).CompareTo(Array.IndexOf(saved, AssetToken(b))));
            lastLibraryFilter = filter;
        }
        private void AddMenu()
        {
            var menu = new WorkbenchMenu();
            menu.AddItem(new GUIContent("导入磁盘素材…"), false, WorkbenchAssetManagerWindow.BrowseImport);
            menu.AddItem(new GUIContent("新建武器动作集…"),false,CreateWeaponSet);
            for (int i = 0; i < 5; i++)
            {
                int template = i;
                menu.AddItem(new GUIContent("新建动作/" + SwordMoves.Label((SwordMove)i)), false, () => CreateResourceAction(template));
            }
            AddArcExampleMenu(menu);
            menu.ShowAsContext();
        }
        private void DrawLibrary()
        {
            if (GUILayout.Button("＋ 添加武器、动作或素材…", WorkbenchChrome.Button, GUILayout.ExpandWidth(true))) AddMenu();
            assetQuery = EditorGUILayout.TextField(new GUIContent("", "可组合名称、路径、标签。例如 name:长剑 path:Weapons label:近战。引号可匹配连续词组。"),
                assetQuery, WorkbenchChrome.Field);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawAssetType();
                compatibleOnly = GUILayout.Toggle(compatibleOnly, "兼容", WorkbenchChrome.Toggle, GUILayout.Width(38));
                if (GUILayout.Toggle(AssetPreviewVisible, "预览", WorkbenchChrome.Toggle, GUILayout.Width(38)) != AssetPreviewVisible)
                    SetAssetPreviewVisible(!AssetPreviewVisible);
            }
            RefreshLibrary();
            using (var scroll = new EditorGUILayout.ScrollViewScope(libraryScroll))
            {
                libraryScroll = scroll.scrollPosition;
                if (string.IsNullOrEmpty(registeredAssetCategory)) DrawBuiltinEffectLibrary();
                foreach (var asset in libraryItems)
                {
                    Rect row = GUILayoutUtility.GetRect(40, 23, GUILayout.ExpandWidth(true));
                    CaptureAssetPreviewRowForCheck(row);
                    HandleDrop(row, null, seconds, false);
                    if (row.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseDrag && Event.current.button == 0)
                    {
                        DragAndDrop.PrepareStartDrag(); DragAndDrop.objectReferences = new[] { asset }; DragAndDrop.StartDrag(asset.name); Event.current.Use();
                    }
                    bool selected = asset == librarySelection;
                    if (GUI.Toggle(row, selected, new GUIContent(asset.name, AssetPreview.GetMiniThumbnail(asset), AssetDatabase.GetAssetPath(asset)), WorkbenchChrome.Row) != selected)
                    {
                        SelectAsset(asset);
                        ShowAssetPreview(library: true);
                    }
                    if (row.Contains(Event.current.mousePosition) && Event.current.type == EventType.ContextClick)
                    { SelectAsset(asset); AssetMenu(asset); Event.current.Use(); }
                }
                if (libraryItems.Count == 0 && libraryType != 0 && libraryType != 5) GUILayout.Label("拖入素材，或更改筛选条件", EditorStyles.wordWrappedMiniLabel);
            }
            HandleDrop(new Rect(Vector2.zero, floatingBodySize), null, seconds, false);
        }

        private Vector2 actionPreviewScroll;
        private bool actionPreviewAudio;

        private void StopActionLibraryPreview()
        {
            DisposeEffectPreview();
            if (assetPreview) DestroyImmediate(assetPreview);
            if (actionPreviewAudio) WorkbenchPresentation.StopAudioPreview();
            actionPreviewAudio = false;
            actionPreviewScroll = Vector2.zero;
        }

        private void DrawActionLibraryPreview()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(actionPreviewScroll);
            actionPreviewScroll = scroll.scrollPosition;
            if (!librarySelection && libraryEffect < 0)
            {
                GUILayout.Label("在动作素材中选择要预览的素材", WorkbenchChrome.Hint);
                return;
            }
            DrawLibraryEffectPreview();
            if (librarySelection && !(librarySelection is GameObject effectPrefab && IsEffectPrefab(effectPrefab)))
            {
                GUILayout.Label(librarySelection.name, EditorStyles.boldLabel);
                if (!DrawRegisteredAssetPreview(librarySelection))
                {
                    if (librarySelection is WorkbenchGraph graph)
                        WorkbenchAssetManagerWindow.DrawGraphPreview(graph, GUILayoutUtility.GetRect(60,
                            Mathf.Max(50f, floatingBodySize.y - 60f), GUILayout.ExpandWidth(true)));
                    else
                    {
                        if (!assetPreview) assetPreview = UnityEditor.Editor.CreateEditor(librarySelection);
                        if (assetPreview && assetPreview.HasPreviewGUI())
                            assetPreview.OnInteractivePreviewGUI(GUILayoutUtility.GetRect(60, 96, GUILayout.ExpandWidth(true)), WorkbenchChrome.Panel);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if ((librarySelection is MagicAsset or SkillStatusDefinition or WorkbenchGraph or SkillDefinition or SlashDefinition or LevelLayout or EnemyArchetype or WeaponActionSet or CombatPresentation) &&
                        GUILayout.Button("打开编辑", WorkbenchChrome.Secondary))
                        OpenReference(librarySelection);
                    if (GUILayout.Button("添加到…", WorkbenchChrome.Standard)) AssetMenu(librarySelection);
                    if (GUILayout.Button("收藏", WorkbenchChrome.Standard, GUILayout.Width(44))) RememberAsset("favorites", librarySelection, !AssetList("favorites").Contains(AssetToken(librarySelection)));
                }
                if (librarySelection is AudioClip sound && GUILayout.Button("试听", WorkbenchChrome.Standard))
                {
                    WorkbenchPresentation.StopAudioPreview();
                    actionPreviewAudio = WorkbenchPresentation.TryPlayPreview(sound, 0, false);
                }
            }
        }
        private void AssetMenu(Object asset)
        {
            var menu = new WorkbenchMenu();
            var drop = new WorkbenchAssetDrop(WorkbenchAssetDestination.Action, VisualSocket.RightHand, seconds, true, Id);
            menu.AddItem(new GUIContent("在项目中定位"), false, () => EditorGUIUtility.PingObject(asset));
            menu.AddItem(new GUIContent("查看使用此资产的位置"), false, () => FindUsage(asset));
            if (asset is GameObject model)
            {
                if (IsEffectPrefab(model))
                {
                    menu.AddItem(new GUIContent("添加为特效"), false, () => AddEffectPrefab(model, null, seconds));
                    menu.AddItem(new GUIContent("编辑特效 Prefab"), false, () => AssetDatabase.OpenAsset(model));
                    menu.ShowAsContext();
                    return;
                }
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(model)) as ModelImporter;
                if (importer && importer.animationType != ModelImporterAnimationType.Human)
                    menu.AddItem(new GUIContent("按人形设置导入并检查 Avatar…"), false, () =>
                    {
                        if (!EditorUtility.DisplayDialog("更改共享模型的导入设置", AssetDatabase.GetAssetPath(model), "应用人形设置", "取消")) return;
                        string path = importer.assetPath; importer.animationType = ModelImporterAnimationType.Human;
                        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; importer.SaveAndReimport();
                        SetCharacter(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                    });
                foreach (VisualSocket slot in Enum.GetValues(typeof(VisualSocket)))
                    menu.AddItem(new GUIContent("挂到/" + SocketLabels[(int)slot]), false, () => AddAsset(model, slot, seconds, false));
                menu.AddItem(new GUIContent("设为角色"), false, () => SetCharacter(model));
                if (SelectedObject != null && !lockedObjects.Contains(selectedObjectId)) menu.AddItem(new GUIContent("替换选中模型"), false, () => ReplaceModel(model));
            }
            else if (asset is LevelLayout level)
            {
                menu.AddItem(new GUIContent("选为试练关卡"), false, () => UseLibraryLevel(level));
                menu.AddItem(new GUIContent("编辑关卡"), false, () => AssetDatabase.OpenAsset(level));
            }
            else if (asset is WorkbenchGraph graph) menu.AddItem(new GUIContent("打开状态图"), false, () => ShowGraph(graph));
            else if (asset is SkillDefinition skill) menu.AddItem(new GUIContent("打开技能"), false, () => ShowSkill(skill));
            else if (asset is EnemyArchetype enemy) menu.AddItem(new GUIContent("用于关卡放置"), false, () => OpenEnemyPalette(enemy));
            else if (AllowsAssetDrop(asset, drop))
                menu.AddItem(new GUIContent("添加到当前动作"), false, () => AddRegisteredAsset(asset, drop));
            else menu.AddDisabledItem(new GUIContent("添加到当前动作"));
            menu.ShowAsContext();
        }

        private void OpenReference(Object asset)
        {
            if(asset is MagicAsset || asset is SkillStatusDefinition) OpenMagic((ScriptableObject)asset);
            else if (asset is SkillDefinition skill) ShowSkill(skill);
            else if (asset is WorkbenchGraph graph) ShowGraph(graph);
            else if (asset is SlashDefinition definition) { if (ResolvePoseDraft()) SelectResourceAction(definition); }
            else if (asset is LevelLayout layout) OpenLevel(layout);
            else if (asset is EnemyArchetype enemy) OpenEnemyPalette(enemy);
            else if (asset is WeaponActionSet weapon)
            {
                EquipWeaponSet(weapon);
                if (presentation.SwordEquipment == weapon) { config = 7; SwitchPage(1); }
            }
            else if (asset is CombatPresentation) { config = 2; SwitchPage(1); }
            else EditorGUIUtility.PingObject(asset);
        }

        internal static void OpenAssetFromManager(Object asset)
        {
            if (!WorkbenchAssetCatalog.IsUsable(asset)) return;
            if (asset is MagicAsset or SkillStatusDefinition or WorkbenchGraph or SkillDefinition or SlashDefinition or LevelLayout or EnemyArchetype or WeaponActionSet or CombatPresentation)
            {
                var window = GetWorkbench();
                window.EnsureDraft();
                window.OpenReference(asset);
            }
            else if (asset is SceneAsset or PetriDishLayout) AssetDatabase.OpenAsset(asset);
            else EditorGUIUtility.PingObject(asset);
        }

        internal static IEnumerable<WorkbenchAssetReference> AssetManagerReferences(Object target, string path, bool wholeFile)
        {
            var results = new List<WorkbenchAssetReference>();
            foreach (var window in Resources.FindObjectsOfTypeAll<CombatWorkbench>())
            {
                if (!window || !window.presentation ||
                    !WorkbenchAssetReferences.Contains(window.presentation, target, path, wholeFile)) continue;
                bool Matches(Object asset) => asset && (wholeFile ? AssetDatabase.GetAssetPath(asset) == path : asset == target);
                foreach (var sequence in window.presentation.VisualActions)
                {
                    Object used = sequence.Objects.Select(item => (Object)item.Model)
                        .Concat(sequence.Clips.SelectMany(clip => new Object[] { clip.Animation, clip.Sound })).FirstOrDefault(Matches);
                    if (!used) continue;
                    string key = sequence.Key;
                    int index = Array.IndexOf(Actions, key);
                    results.Add(new WorkbenchAssetReference { Label = "工作台动作 · " + (index >= 0 ? Labels[index] : key),
                        Exact = !wholeFile, Navigate = () => window.LocateVisualReference(key, used) });
                }
                results.Add(new WorkbenchAssetReference { Label = "当前工作台表现草稿", Exact = !wholeFile,
                    Navigate = () => window.OpenReference(WorkbenchDraft.Presentation) });
            }
            return results;
        }

        private void OpenEnemyPalette(EnemyArchetype enemy)
        {
            SwitchPage(LevelPage);
            GetLevelPanel().PickEnemyPalette(enemy);
        }

        internal void FindUsage(Object asset)
        {
            var menu = new WorkbenchMenu();
            int count = 0;
            foreach (var owner in ReferencingAssets(asset))
            {
                string ownerPath = AssetDatabase.GetAssetPath(owner);
                count++;
                menu.Add("项目位置/" + owner.name.Replace('/', '／'), false, () => OpenReference(owner), tooltip: ownerPath);
            }
            foreach (var seq in presentation.VisualActions)
            {
                if (!seq.Objects.Any(o => o.Model == asset) && !seq.Clips.Any(c => c.Animation == asset || c.Sound == asset)) continue;
                count++;
                menu.AddItem(new GUIContent("工作台表现/" + seq.Key), false, () => LocateVisualReference(seq.Key, asset));
            }
            if (References(presentation, asset))
            {
                count++;
                menu.AddItem(new GUIContent("工作台表现/共享角色、声音或装备"), false, () => OpenReference(WorkbenchDraft.Presentation));
            }
            if (count == 0) menu.AddDisabledItem(new GUIContent("未找到使用位置"));
            menu.ShowAsContext();
        }

        private static IEnumerable<Object> ReferencingAssets(Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            foreach (string ownerPath in AssetDatabase.GetAllAssetPaths())
            {
                if (!ownerPath.StartsWith("Assets/", StringComparison.Ordinal) || ownerPath == path || WorkbenchAssetCatalog.IsTransient(ownerPath)) continue;
                string extension = System.IO.Path.GetExtension(ownerPath);
                if (extension != ".asset" && extension != ".prefab" && extension != ".unity") continue;
                var owner = AssetDatabase.LoadMainAssetAtPath(ownerPath);
                if (!owner || owner == WorkbenchDraft.Presentation) continue;
                if (owner is ScriptableObject scriptable)
                {
                    if (!References(WorkbenchDocumentStore.ExistingDraft(scriptable) ?? scriptable, asset)) continue;
                }
                else if (!AssetDatabase.GetDependencies(ownerPath, false).Contains(path)) continue;
                yield return owner;
            }
        }

        private static bool References(Object owner, Object target)
        {
            using var serialized = new SerializedObject(owner);
            var property = serialized.GetIterator();
            while (property.Next(true))
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == target)
                    return true;
            return false;
        }

        private void LocateVisualReference(string key, Object asset)
        {
            var seq = presentation.FindVisuals(key);
            if (seq == null) return;
            int index = Array.IndexOf(Actions, key);
            if (index >= 0) FocusAction(Actions[index], 0f);
            else
            {
                var owner = AssetDatabase.FindAssets("t:SlashDefinition").Select(AssetDatabase.GUIDToAssetPath)
                    .Select(AssetDatabase.LoadAssetAtPath<SlashDefinition>).FirstOrDefault(definition =>
                        definition && (WorkbenchDocumentStore.ExistingDraft(definition) ?? definition).Settings.VisualKey == key);
                if (!owner || !ResolvePoseDraft()) return;
                SelectResourceAction(owner);
            }
            var obj = seq.Objects.Find(item => item.Model == asset);
            if (obj != null) { SelectActionObject(obj.Id); compactPage = 4; }
            else
            {
                var clip = seq.Clips.Find(item => item.Animation == asset || item.Sound == asset);
                if (clip != null) seconds = clip.First / 60f;
            }
            Repaint();
        }
        private void SetCharacter(GameObject model)
        {
            if (model && PrivateAvatarGuard.IsPrivate(AssetDatabase.GetAssetPath(model)))
            { status="私有资源请从角色移动面板试穿"; return; }
            if (model && !WorkbenchAssetCatalog.IsUsable(model)) { status = "请先在资产管理器中手动入库。"; return; }
            var rig = model ? model.GetComponentInChildren<Animator>(true) : null;
            if (model && (!rig || !rig.avatar || !rig.avatar.isValid || !rig.avatar.isHuman))
            { status = "角色需要有效的人形 Avatar，请在模型的 Rig 页检查映射"; return; }
            EditVisuals("切换角色"); presentation.Character = model;
            status = model ? "已使用 " + model.name + " 的人形挂点" : "已恢复程序角色";
        }
        private void ReplaceModel(GameObject model)
        {
            if (model && PrivateAvatarGuard.IsPrivate(AssetDatabase.GetAssetPath(model)))
            { status="私有资源请从角色移动面板试穿"; return; }
            if (model && !WorkbenchAssetCatalog.IsUsable(model)) { status = "请先在资产管理器中手动入库。"; return; }
            if (SelectedObject == null || lockedObjects.Contains(selectedObjectId)) return;
            EditVisuals("替换模型"); SelectedObject.Model = model;
        }
        private void AddAsset(Object asset, VisualSocket slot, float time, bool timed)
            => AddRegisteredAsset(asset, new WorkbenchAssetDrop(WorkbenchAssetDestination.Action, slot, time, timed, Id));

        private void AddBuiltInAsset(Object asset, VisualSocket slot, float time, bool timed)
        {
            if (!asset) return;
            if (!WorkbenchAssetCatalog.IsUsable(asset)) { status = "请先在资产管理器中手动入库。"; return; }
            if (asset is LevelLayout level) { UseLibraryLevel(level); return; }
            if (asset is SlashDefinition definition)
            {
                if (ResolvePoseDraft()) SelectResourceAction(definition);
                return;
            }
            if (asset is WeaponActionSet set)
            {
                EquipWeaponSet(set);
                return;
            }
            if (!(asset is GameObject || asset is AnimationClip || asset is AudioClip)) { status = "此素材类型尚不支持"; return; }
            if (asset is AnimationClip animation && (!presentation.Character || !animation.humanMotion))
            { status = "请先指定带 Avatar 的人形角色，并选择人形动画片段"; return; }
            EditVisuals("添加 " + asset.name);
            var seq = EnsureVisuals();
            int frame = ActionVisuals.Frame(time);
            if (asset is GameObject prefab)
            {
                var obj = new VisualAttachment { Model = prefab, Name = prefab.name, Socket = slot };
                if (timed) obj.Windows.Add(new FrameSpan { First = frame, End = frame + 30 });
                seq.Objects.Add(obj); SelectActionObject(obj.Id); libraryTab = 2;
            }
            else seq.Clips.Add(new VisualClip { Animation = asset as AnimationClip, Sound = asset as AudioClip, First = frame });
            status = $"已添加 {asset.name} · 第 {frame} 帧"; Repaint();
        }
        private void HandleDrop(Rect area, VisualSocket? socket, float time, bool timed, bool character = false, bool inView = false)
        {
            var e = Event.current;
            if (!area.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform)) return;
            if (DragAndDrop.GetGenericData(EffectDragKey) is int effectIndex)
            {
                if (!timed && !socket.HasValue || character) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (e.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    DragAndDrop.SetGenericData(EffectDragKey, null);
                    AddLibraryEffect(effectIndex, time, timed && !inView ? null : socket);
                }
                e.Use();
                return;
            }
            bool placing = character || socket.HasValue || timed;
            var drop = AssetDrop(socket, time, timed, character, inView);
            if (WorkbenchAssetManagerWindow.IsExternalDrop())
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                status = "请先在资产管理器中手动入库。";
                e.Use();
                Repaint();
                return;
            }
            var references = DragAndDrop.objectReferences.Where(WorkbenchAssetCatalog.IsUsable).ToArray();
            if (references.Length == 0) return;
            if (placing && references.Length > 0 && references.Any(asset => !AllowsAssetDrop(asset, drop)))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                status = character ? "角色区域需要具备有效 Avatar 的人形模型。" :
                    timed ? "时间轴支持模型、特效、声音和与角色兼容的人形动画。" : "挂点区域需要模型或特效。";
                e.Use();
                Repaint();
                return;
            }
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag(); e.Use();
                var errors = new List<string>();
                foreach (var asset in references.Distinct())
                {
                    if (placing && WorkbenchAssetRegistry.Find(asset) != null)
                    {
                        if (AllowsAssetDrop(asset, drop)) AddRegisteredAsset(asset, drop);
                        else errors.Add(asset.name + " · 不适用于此区域");
                    }
                    else if (placing && !AllowsAssetDrop(asset, drop)) errors.Add(asset.name + " · 不适用于此区域");
                    else if (character && asset is GameObject model) SetCharacter(model);
                    else if ((timed || socket.HasValue) && asset is GameObject effect && IsEffectPrefab(effect))
                        AddEffectPrefab(effect, timed && !inView ? null : socket, time);
                    else if (timed && asset is GameObject)
                    {
                        var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(asset)).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                        if (clips.Length == 1) AddAsset(clips[0], socket ?? VisualSocket.Body, time, true);
                        else if (clips.Length > 1)
                        {
                            var menu = new WorkbenchMenu();
                            foreach (var c in clips) menu.AddItem(new GUIContent($"{c.name}  {c.length:F2}s"), false, () => AddAsset(c, VisualSocket.Body, time, true));
                            menu.ShowAsContext();
                        }
                        else AddAsset(asset, socket ?? VisualSocket.Body, time, true);
                    }
                    else if (inView && viewport.DropObject != null && asset is GameObject replacement)
                    {
                        string objectId = viewport.DropObject;
                        var menu = new WorkbenchMenu();
                        menu.AddItem(new GUIContent("添加为新附件"), false, () => AddAsset(replacement, socket ?? VisualSocket.Ground, time, false));
                        if (!lockedObjects.Contains(objectId)) menu.AddItem(new GUIContent("替换此模型并保留时间轨"), false, () => { selectedObjectId = objectId; ReplaceModel(replacement); });
                        menu.ShowAsContext();
                    }
                    else if (socket.HasValue || timed)
                    {
                        AddAsset(asset, socket ?? VisualSocket.Ground, time, timed);
                        if (inView && socket == VisualSocket.Ground && SelectedObject != null && asset is GameObject)
                            SelectedObject.Position = viewport.DropPosition;
                    }
                    else { libraryTab = 1; SelectAsset(asset); }
                }
                if (errors.Count > 0) status = string.Join("；", errors);
                lastLibraryFilter = null; Repaint();
            }
            else { status = character ? "替换角色" : timed ? $"添加到第 {ActionVisuals.Frame(time)} 帧" : socket.HasValue ? "挂到" + SocketLabels[(int)socket] : "在侧栏查看资产"; e.Use(); Repaint(); }
        }
    }
}
