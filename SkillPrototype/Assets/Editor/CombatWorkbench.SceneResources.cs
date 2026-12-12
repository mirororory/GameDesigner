using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private readonly Dictionary<int, ResourceTree> resourceTrees = new Dictionary<int, ResourceTree>();
        private bool EnemyScene => drawSceneTab == SceneTab.Current && floatPage == 1 && config == 5;

        private void OpenSceneResources()
        {
            if (!ScenePanelVisible) SelectSceneTab(sceneTab);
            OpenFloatingTool(FloatTool.Resources);
        }

        private void DrawSceneResources()
        {
            if (!ScenePanelVisible && FloatState(ViewForTab(drawSceneTab)).Closed)
            {
                GUILayout.Label("选择需要浏览的场景", EditorStyles.miniLabel);
                foreach (var view in new[] { FloatTool.Sandbox, FloatTool.Scene, FloatTool.Dish })
                    if (GUILayout.Button(PanelLabel(view), WorkbenchChrome.Secondary)) SelectSceneTab(TabForView(view));
                return;
            }
            int context = EnemyScene ? 3 : (int)drawSceneTab;
            if (!resourceTrees.TryGetValue(context, out var tree))
                resourceTrees[context] = tree = new ResourceTree(this);
            tree.DrawToolbar(GUILayoutUtility.GetRect(1f, WorkbenchChrome.BarHeight, GUILayout.ExpandWidth(true)));
            var rect = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            tree.Draw(rect);
            if (drawSceneTab == SceneTab.Sandbox && floatingBodySize.y >= 185f)
                DrawSandboxInspector();
        }

        private sealed class ResourceTree : TreeView
        {
            private const int CellStart = 100, ElementStart = 100000, JointStart = 200000, LayerStart = 300000;
            private readonly CombatWorkbench owner;
            private readonly SearchField search = new SearchField();
            private bool pointerOverTree;
            private int? lastContents;
            private int lastSelection = -1;
            private float framedHeight;

            internal ResourceTree(CombatWorkbench owner) : base(new TreeViewState())
            {
                this.owner = owner;
                rowHeight = 20f;
                baseIndent = 3f;
                search.downOrUpArrowKeyPressed += SetFocusAndEnsureSelectedItem;
            }

            protected override bool CanMultiSelect(TreeViewItem item) => false;

            internal void DrawToolbar(Rect bar)
            {
                WorkbenchChrome.Paint(bar, WorkbenchChrome.BarColor);
                WorkbenchChrome.Paint(new Rect(bar.x, bar.yMax - 1f, bar.width, 1f), WorkbenchChrome.Divider);
                float x = bar.x + 4f;
                var view = ViewForTab(owner.drawSceneTab);
                if (view == FloatTool.Sandbox)
                {
                    using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
                    var button = new Rect(x, bar.y + 1f, 33f, WorkbenchChrome.ControlHeight);
                    if (GUI.Button(button, new GUIContent("", "添加测试对象"), WorkbenchChrome.Button)) owner.SandboxAddMenu();
                    WorkbenchSceneIcons.Draw(new Rect(x + 1f, bar.y + 3f, 18f, 18f), "plus", WorkbenchChrome.Text);
                    WorkbenchChrome.PaintCaret(button);
                    x = button.xMax + 4f;
                }
                string title = owner.PanelLabel(view);
                float available = bar.xMax - x - 5f;
                float searchWidth = Mathf.Min(available - 4f, Mathf.Clamp(available * .60f, 92f, 320f));
                var field = new Rect(bar.xMax - searchWidth - 5f, bar.center.y - 8f, searchWidth, 16f);
                var caption = new Rect(x, bar.y, field.x - x - 4f, bar.height - 1f);
                if (caption.width > 82f)
                {
                    WorkbenchSceneIcons.Draw(new Rect(x, bar.y + 4f, 16f, 16f), PanelIcon(view), WorkbenchChrome.Accent);
                    caption.xMin += 21f;
                }
                GUI.Label(caption, new GUIContent(title, "关联视图 · " + title), WorkbenchChrome.Hint);
                searchString = search.OnToolbarGUI(field, searchString);
                WorkbenchSceneIcons.Draw(new Rect(field.x + 2, field.center.y - 6, 12, 12), "search", WorkbenchChrome.Hint.normal.textColor);
                if (!hasSearch && !search.HasFocus() && field.width > 100f)
                    GUI.Label(new Rect(field.x + 16f, field.y, field.width - 20f, field.height), "搜索对象", WorkbenchChrome.Hint);
            }

            protected override void BeforeRowsGUI()
            {
                base.BeforeRowsGUI();
                // TreeView paints its own background before entering the scroll view.
                WorkbenchChrome.Paint(new Rect(state.scrollPos, treeViewRect.size), WorkbenchChrome.Recess);
            }

            protected override void RowGUI(RowGUIArgs args)
            {
                var row = args.rowRect;
                if (args.selected)
                {
                    bool focused = args.focused && owner.floatFocus == FloatTool.Resources;
                    WorkbenchChrome.Paint(row, Color.Lerp(WorkbenchChrome.Recess, WorkbenchChrome.Accent, focused ? .33f : .19f));
                    if (focused) WorkbenchChrome.Paint(new Rect(row.x, row.y, 2f, row.height), WorkbenchChrome.Accent);
                }
                else if (pointerOverTree && row.Contains(Event.current.mousePosition))
                    WorkbenchChrome.Paint(row, Color.Lerp(WorkbenchChrome.Recess, WorkbenchChrome.Accent, .09f));
                base.RowGUI(args);
            }

            internal void Draw(Rect rect)
            {
                if (Event.current.type == EventType.Layout || !lastContents.HasValue)
                {
                    int contents = ContentsKey();
                    if (lastContents != contents)
                    {
                        bool first = !lastContents.HasValue;
                        Reload();
                        if (first) ExpandAll();
                        lastContents = contents;
                        lastSelection = -1;
                    }
                    int selection = SelectedId();
                    if (selection != lastSelection)
                    {
                        SetSelection(selection == 0 ? Array.Empty<int>() : new[] { selection });
                        lastSelection = selection;
                        framedHeight = 0;
                    }
                }
                var input = Event.current;
                if (input.type is EventType.MouseMove or EventType.Ignore or EventType.MouseLeaveWindow)
                {
                    bool hover = input.type == EventType.MouseMove && rect.Contains(input.mousePosition);
                    if (pointerOverTree || hover) owner.Repaint();
                    pointerOverTree = hover;
                }
                HandleResourceDrop(rect);
                OnGUI(rect);
                if (GetRows().Count == 0 && rect.height >= rowHeight)
                    GUI.Label(new Rect(rect.x + 9f, rect.y + 5f, rect.width - 18f, rowHeight),
                        hasSearch ? "没有匹配的对象" : "当前视图没有对象", WorkbenchChrome.Hint);
                // Layout supplies a placeholder rect. Frame only once the scroll view has its actual height.
                if (Event.current.type == EventType.Repaint && rect.height > 0f && framedHeight != rect.height)
                {
                    framedHeight = rect.height;
                    if (lastSelection > 0 && !hasSearch)
                    {
                        FrameItem(lastSelection);
                        owner.Repaint();
                    }
                }
            }

            private void HandleResourceDrop(Rect rect)
            {
                var input = Event.current;
                if (input.type is not (EventType.DragUpdated or EventType.DragPerform) || !rect.Contains(input.mousePosition)) return;
                if (owner.drawSceneTab == SceneTab.Dish) { owner.DropDishLayout(rect); return; }
                if (owner.drawSceneTab == SceneTab.Sandbox)
                {
                    var refs = DragAndDrop.objectReferences;
                    var model = refs.Length == 1 ? refs[0] as GameObject : null;
                    bool valid = WorkbenchAssetCatalog.IsUsable(model) && !EditorApplication.isPlayingOrWillChangePlaymode;
                    DragAndDrop.visualMode = valid ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                    if (valid && input.type == EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        owner.AddSandboxObject(WorkbenchSandbox.Shape.Model, model.name, Vector3.zero, model);
                        owner.sandboxView?.FrameSandboxAfterSync();
                    }
                    input.Use();
                    return;
                }
                if (!owner.ReadOnlyScene)
                {
                    int row = Mathf.FloorToInt((input.mousePosition.y - rect.y + state.scrollPos.y) / rowHeight);
                    var rows = GetRows();
                    int id = row >= 0 && row < rows.Count ? rows[row].id : 0;
                    VisualSocket? socket = id switch
                    {
                        0 => VisualSocket.Ground,
                        1 or JointStart => VisualSocket.Body,
                        2 or JointStart + 6 => VisualSocket.Weapon,
                        JointStart + 1 => VisualSocket.Head,
                        JointStart + 2 => VisualSocket.RightHand,
                        JointStart + 3 => VisualSocket.LeftHand,
                        >= LayerStart when owner.Visuals != null && id - LayerStart < owner.Visuals.Objects.Count =>
                            owner.Visuals.Objects[id - LayerStart].Socket,
                        _ => null
                    };
                    if (socket.HasValue) owner.HandleDrop(rect, socket, owner.seconds, false);
                }
                if (input.type != EventType.Used)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    input.Use();
                }
            }

            private int ContentsKey()
            {
                var key = new HashCode();
                key.Add(owner.floatPage);
                if (owner.drawSceneTab == SceneTab.Sandbox)
                {
                    foreach (var item in WorkbenchSandbox.instance.items)
                    {
                        key.Add(item.Visual.Id);
                        key.Add(item.Visual.Name);
                        key.Add(item.Hidden);
                        key.Add(item.Visual.Model);
                    }
                }
                else if (owner.drawSceneTab == SceneTab.Dish)
                {
                    var layout = owner.petriLayout;
                    if (layout)
                    {
                        key.Add(layout);
                        foreach (var cell in layout.Others) key.Add(cell.Kind);
                        foreach (var element in layout.Elements) key.Add(element.Kind);
                    }
                }
                else if (!owner.EnemyScene && owner.Visuals != null)
                {
                    foreach (var obj in owner.Visuals.Objects)
                    {
                        key.Add(obj.Id);
                        key.Add(obj.Name);
                        key.Add(obj.Socket);
                        key.Add(obj.Target);
                    }
                }
                return key.ToHashCode();
            }

            protected override TreeViewItem BuildRoot()
            {
                var root = new TreeViewItem(0, -1, "场景") { children = new List<TreeViewItem>() };
                TreeViewItem Add(TreeViewItem parent, int id, string label, string icon = "GameObject Icon")
                {
                    var node = new TreeViewItem(id, parent.depth + 1, label)
                        { icon = EditorGUIUtility.IconContent(icon).image as Texture2D };
                    parent.AddChild(node);
                    return node;
                }
                if (owner.drawSceneTab == SceneTab.Sandbox)
                {
                    var items = WorkbenchSandbox.instance.items;
                    var group = Add(root, -2, "测试区", "SceneAsset Icon");
                    for (int i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        string prefix = item.Hidden ? "已隐藏 · " : item.Shape == WorkbenchSandbox.Shape.Model && !item.Visual.Model ? "缺失 · " : "";
                        Add(group, i + 1, prefix + item.Visual.Name, item.Visual.Model ? "Prefab Icon" : "GameObject Icon");
                    }
                }
                else if (owner.drawSceneTab == SceneTab.Dish)
                {
                    var layout = owner.petriLayout;
                    if (layout)
                    {
                        Add(root, CellStart, "玩家出生点");
                        var cells = Add(root, -2, "菌体", "Folder Icon");
                        for (int i = 0; i < layout.Others.Count; i++)
                            Add(cells, CellStart + 1 + i, $"{i + 1} · {PetriDishLayout.KindName(layout.Others[i].Kind)}");
                        var elements = Add(root, -3, "元素", "Folder Icon");
                        for (int i = 0; i < layout.Elements.Count; i++)
                        {
                            string kind = layout.Elements[i].Kind switch { PetriElement.Crystal => "晶体", PetriElement.Bead => "珠粒", _ => "枝条" };
                            Add(elements, ElementStart + i, $"{i + 1} · {kind}");
                        }
                    }
                }
                else if (owner.EnemyScene)
                {
                    Add(root, 1, "冲撞史莱姆");
                    Add(root, 2, "吐球史莱姆");
                }
                else
                {
                    var actor = Add(root, 1, "角色");
                    Add(actor, 2, "当前装备");
                    Add(root, 3, "靶子");
                    if (owner.Visuals != null)
                    {
                        var objects = owner.Visuals.Objects;
                        for (int i = 0; i < objects.Count; i++)
                        {
                            var obj = objects[i];
                            if (obj.Target is VisualTarget.Character or VisualTarget.EquippedWeapon or VisualTarget.PracticeTarget) continue;
                            Add(obj.Socket == VisualSocket.Ground ? root : actor, LayerStart + i,
                                obj.Name + " · " + SocketLabels[(int)obj.Socket], obj.Model ? "Prefab Icon" : "GameObject Icon");
                        }
                    }
                    if (owner.floatPage == 0)
                    {
                        var rig = Add(actor, -2, "骨架", "Folder Icon");
                        for (int i = 0; i < ControlNames.Length; i++) Add(rig, JointStart + i, ControlNames[i]);
                    }
                }
                return root;
            }

            private int SelectedId()
            {
                if (owner.drawSceneTab == SceneTab.Sandbox)
                    return WorkbenchSandbox.instance.items.FindIndex(item => item.Visual.Id == owner.sandboxSelectionId) + 1;
                if (owner.drawSceneTab == SceneTab.Dish)
                    return !owner.petriLayout ? 0 : owner.petriElementIndex >= 0 ? ElementStart + owner.petriElementIndex : CellStart + owner.petriIndex;
                if (owner.EnemyScene) return WorkbenchPresentation.SelectedEnemyKind == SlimeKind.Hopper ? 1 : 2;
                var current = owner.ViewportObject;
                if (current == null) return owner.floatPage == 0 && owner.BonesInScene ? JointStart + owner.editControl : 0;
                if (current.Target == VisualTarget.Character) return 1;
                if (current.Target == VisualTarget.EquippedWeapon) return 2;
                if (current.Target == VisualTarget.PracticeTarget) return 3;
                int layer = owner.Visuals?.Objects.IndexOf(current) ?? -1;
                return layer < 0 ? 0 : LayerStart + layer;
            }

            protected override void SelectionChanged(IList<int> ids)
            {
                if (ids.Count == 0 || ids[0] <= 0) return;
                int id = ids[0];
                if (owner.drawSceneTab == SceneTab.Sandbox)
                {
                    var items = WorkbenchSandbox.instance.items;
                    if (id <= items.Count) owner.SelectSandboxObject(items[id - 1].Visual.Id);
                }
                else if (owner.drawSceneTab == SceneTab.Dish)
                {
                    owner.petriElementIndex = id >= ElementStart ? id - ElementStart : -1;
                    if (id < ElementStart) owner.petriIndex = id - CellStart;
                    owner.placingCell = false;
                    owner.petriScroll = Vector2.zero;
                }
                else if (owner.EnemyScene)
                    WorkbenchPresentation.SelectedEnemyKind = id == 1 ? SlimeKind.Hopper : SlimeKind.Spitter;
                else if (id >= LayerStart)
                {
                    var objects = owner.Visuals?.Objects;
                    if (objects != null && id - LayerStart < objects.Count) owner.SelectActionObject(objects[id - LayerStart].Id);
                }
                else if (id >= JointStart) owner.SelectActionJoint(id - JointStart);
                else if (id == 1) owner.SelectBuiltinVisual(VisualTarget.Character, "角色");
                else if (id == 2) owner.SelectBuiltinVisual(VisualTarget.EquippedWeapon, "当前装备");
                else if (id == 3) owner.SelectBuiltinVisual(VisualTarget.PracticeTarget, "靶子");
                owner.Repaint();
            }

            protected override void DoubleClickedItem(int id)
            {
                if (id <= 0) return;
                if (owner.drawSceneTab == SceneTab.Sandbox) owner.sandboxView?.FrameSandbox(owner.SandboxSelection);
                else if (owner.drawSceneTab == SceneTab.Dish) owner.OpenDishInspector();
                else if (owner.EnemyScene) owner.enemyPreview.FrameScene();
                else owner.viewport?.FrameScene(true);
                owner.Repaint();
            }
        }
    }
}
