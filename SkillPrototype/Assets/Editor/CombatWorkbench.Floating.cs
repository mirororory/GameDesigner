using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum FloatTool { Scene, Shell, Footer, Recovery, Actions, Objects, Assets, Parameters, Timeline, View, Graph, Level, Trial, Assistant, LegacyDish, Issues, None, AssetPreview, DishInspector, Sandbox, Dish, Resources, Library, Magic }
        [Flags] private enum ResizeEdges { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
        private const float FloatMargin = 9f, FloatHeader = 32f;
        private const float FloatResizeBand = 8f, FloatTopResizeBand = 4f, FloatResizeGripSize = 24f;

        [Serializable]
        private sealed class FloatPlacement
        {
            public FloatTool Tool;
            public bool Closed, Collapsed, Positioned, Right, Bottom, OpenAcrossModes, CenterOnOpen, UsesWorkspaceBounds;
            public Vector2 Offset, Size;
        }

        [Serializable]
        private sealed class FloatLayout
        {
            public List<FloatingGroup> Groups = new List<FloatingGroup>();
            public SceneTab LastScene;
            public List<FloatPlacement> Placements = new List<FloatPlacement>();
            public List<FloatTool> LayerOrder = new List<FloatTool>();
        }

        private struct FloatFrame
        {
            public FloatTool Tool;
            public FloatingGroup Group;
            public Rect Rect;
            public bool Collapsed;
        }

        private readonly List<FloatFrame> floatFrames = new List<FloatFrame>();
        private readonly Dictionary<FloatTool, Vector2> floatScrolls = new Dictionary<FloatTool, Vector2>();
        private FloatLayout floatLayout;
        private FloatTool floatFocus = FloatTool.Scene, floatPressedTool, floatDragTool;
        private bool floatPressed, floatDragging, floatOpenOnCompact, wasOverHeader;
        private ResizeEdges floatResizeEdges;
        private int floatDragControl;
        private bool floatDragCollapsed;
        private Rect floatDragStart, floatDragRect, floatBounds, floatWorkspaceBounds;
        private Vector2 floatPointerStart, floatingBodySize;
        private int floatPage;
        private SceneTab drawSceneTab;
        [SerializeField] private bool showSceneResources;
        private bool floatRecoveryVisible;
        private WorkbenchAssetManagerWindow assetManager;
        [SerializeField] private int assetPanelTab;
        private string FloatingLayoutKey => StateKey + ".floating";
        private bool FloatingDragActive => floatDragging || floatBarDragging;
        private float FullWorkspaceHeight => position.height / layoutScale;

        private FloatLayout ReadFloatLayout()
        {
            if (floatLayout != null) return floatLayout;
            floatLayout = JsonUtility.FromJson<FloatLayout>(EditorPrefs.GetString(FloatingLayoutKey, "{}")) ?? new FloatLayout();
            floatLayout.Placements ??= new List<FloatPlacement>();
            floatLayout.LayerOrder ??= new List<FloatTool>();
            // The previous floating dish contained both the canvas and inspector.
            floatLayout.Placements.RemoveAll(item => item.Tool == FloatTool.LegacyDish);
            floatLayout.LayerOrder.Remove(FloatTool.LegacyDish);
            return floatLayout;
        }

        private List<FloatTool> floatOrder => ReadFloatLayout().LayerOrder;

        private FloatPlacement FloatState(FloatTool tool)
        {
            var placements = ReadFloatLayout().Placements;
            var state = placements.Find(item => item.Tool == tool);
            if (state == null)
            {
                state = new FloatPlacement
                {
                    Tool = tool,
                    Closed = tool == FloatTool.Magic || tool == FloatTool.Objects || tool == FloatTool.View || tool == FloatTool.Actions || tool == FloatTool.AssetPreview ||
                        tool == FloatTool.Graph && page != GraphPage && !graphBesideAction
                };
                placements.Add(state);
            }
            return state;
        }

        private static string FloatTitle(FloatTool tool) => tool switch
        {
            FloatTool.Scene => "当前场景",
            FloatTool.Sandbox => "测试区",
            FloatTool.Dish => "培养皿",
            FloatTool.Resources => "场景资源",
            FloatTool.Library => "动作素材",
            FloatTool.Recovery => "草稿恢复",
            FloatTool.Actions => "动作",
            FloatTool.Objects => "场景对象",
            FloatTool.Assets => "资产管理",
            FloatTool.AssetPreview => "资产预览",
            FloatTool.Parameters => "参数",
            FloatTool.DishInspector => "培养皿参数",
            FloatTool.Timeline => "动作时间轴",
            FloatTool.View => "预览控制",
            FloatTool.Graph => "节点图",
            FloatTool.Magic => "魔法阵",
            FloatTool.Level => "关卡",
            FloatTool.Trial => "试验场",
            FloatTool.Assistant => "AI 助手",
            FloatTool.Issues => "问题",
            _ => ""
        };

        private void SaveFloatLayout()
        {
            if (floatLayout != null) floatLayout.LastScene = sceneTab;
            if (floatLayout != null)
                EditorPrefs.SetString(FloatingLayoutKey, JsonUtility.ToJson(floatLayout));
        }

        private void RestoreFloatLayout()
        {
            floatLayout = new FloatLayout();
            showSceneResources = sceneTab != SceneTab.Current;
            assetPanelTab = 0;
            maximizedGroup = null;
            floatScrolls.Clear();
            floatOpenOnCompact = false;
            focusWorkspace = false;
            floatFocus = FloatTool.Scene;
            SaveFloatLayout();
            Repaint();
        }

        private void OpenFloatingTool(FloatTool tool, bool keepOpen = true)
        {
            var group = GroupOf(tool);
            var state = FloatState(group.Anchor);
            if (!state.Positioned && group.Anchor != FloatTool.Assets && group.Anchor != FloatTool.Timeline &&
                group.Anchor != FloatTool.DishInspector && group.Anchor != FloatTool.Recovery)
                state.CenterOnOpen = true;
            FloatState(tool).Closed = state.Collapsed = false;
            if (keepOpen) FloatState(tool).OpenAcrossModes = true;
            ActivatePanel(group, tool);
            focusWorkspace = false;
            if (tool != FloatTool.Scene) floatOpenOnCompact = true;
            BringForward(tool);
            if (tool == FloatTool.Issues && !issuesOpen) SetIssuesVisible(true);
            SaveFloatLayout();
            Repaint();
        }

        internal static WorkbenchAssetManagerWindow OpenAssetManagerPanel()
        {
            var window = GetWorkbench();
            window.OpenFloatingTool(FloatTool.Assets);
            window.Focus();
            return window.GetAssetManager();
        }

        private WorkbenchAssetManagerWindow GetAssetManager()
        {
            if (assetManager) return assetManager;
            assetManager = CreateInstance<WorkbenchAssetManagerWindow>();
            assetManager.hideFlags = HideFlags.HideAndDontSave;
            assetManager.Attach(this);
            return assetManager;
        }

        private void OpenActionAssets()
        {
            OpenFloatingTool(FloatTool.Library);
        }

        private bool BringForward(FloatTool tool)
        {
            floatFocus = tool;
            if (tool == FloatTool.None || tool == FloatTool.Shell || tool == FloatTool.Footer) return false;
            tool = GroupOf(tool).Anchor;
            var order = floatOrder;
            if (order.Count > 0 && order[order.Count - 1] == tool) return false;
            order.Remove(tool);
            order.Add(tool);
            return true;
        }

        private void AddFloatingToolsMenu(WorkbenchMenu menu, string path)
        {
            foreach (var entry in PanelTools)
            {
                if (entry == FloatTool.Recovery && !floatRecoveryVisible) continue;
                if (entry is FloatTool.Assets or FloatTool.Parameters or FloatTool.Graph or FloatTool.Issues) menu.AddSeparator(path);
                bool visible = floatFrames.Exists(frame => frame.Tool == entry && !frame.Collapsed);
                menu.AddItem(new GUIContent(path + FloatTitle(entry)), visible, () =>
                {
                    if (IsView(entry))
                    {
                        if (sceneTab == TabForView(entry)) SelectSceneTab(sceneTab);
                        else SwitchPage(PageForView(entry));
                        return;
                    }
                    switch (entry)
                    {
                        case FloatTool.Resources: OpenSceneResources(); return;
                        case FloatTool.DishInspector: OpenDishInspector(); return;
                        case FloatTool.AssetPreview: SetAssetPreviewVisible(true); return;
                        case FloatTool.Level: SwitchPage(LevelPage); break;
                        case FloatTool.Trial: SwitchPage(2); break;
                        case FloatTool.Assistant: SwitchPage(AssistantPage); break;
                    }
                    OpenFloatingTool(entry);
                });
            }
        }

        private FloatTool PrimaryFloatingTool(int mode) => mode switch
        {
            1 => FloatTool.Parameters,
            GraphPage => FloatTool.Graph,
            LevelPage => FloatTool.Level,
            AssistantPage => FloatTool.Assistant,
            2 => FloatTool.Trial,
            _ => FloatTool.Timeline
        };

        private bool FloatingToolAvailable(FloatTool tool, FloatTool primary)
        {
            var placement = FloatState(tool);
            if (placement.Closed) return false;
            if (tool == FloatTool.Issues) return issuesOpen;
            if (tool == FloatTool.Recovery) return floatRecoveryVisible;
            if (IsView(tool) || IsBrowser(tool)) return true;
            if (tool == FloatTool.DishInspector)
                return placement.OpenAcrossModes || sceneTab == SceneTab.Dish || ViewIsDisplayed(FloatTool.Dish);
            if (placement.OpenAcrossModes) return true;
            if (sceneTab != SceneTab.Current && !ViewIsDisplayed(FloatTool.Scene)) return false;
            if (tool == primary || tool == FloatTool.View) return true;
            return tool switch
            {
                FloatTool.Parameters => page == 0 || page == 1,
                FloatTool.Actions or FloatTool.Objects => page == 0 || floatOpenOnCompact && floatFocus == tool,
                FloatTool.Graph => page == 0 && graphBesideAction || floatOpenOnCompact && floatFocus == tool,
                FloatTool.Timeline => page == 0 || page == GraphPage && ShowGraphTimeline || floatOpenOnCompact && floatFocus == tool,
                _ => false
            };
        }

        private void BuildFloatingFrame()
        {
            bool previewWasVisible = AssetPreviewInFrame;
            EnsureGroups();
            ResolveSceneContext();
            floatPage = page;
            drawSceneTab = sceneTab;
            if (drawSceneTab == SceneTab.Dish || ViewIsDisplayed(FloatTool.Dish) || FloatState(FloatTool.DishInspector).OpenAcrossModes)
            {
                if (!petriLayout) SelectDish(AssetDatabase.LoadAssetAtPath<PetriDishLayout>(ExampleDish));
                if (petriLayout) petriIndex = Mathf.Clamp(petriIndex, 0, petriLayout.Others.Count);
                if (petriLayout && petriElementIndex >= petriLayout.Elements.Count) petriElementIndex = -1;
            }
            ReadRecovery();
            floatRecoveryVisible = recovery != null;
            floatWorkspaceBounds = new Rect(FloatMargin, FloatMargin, Mathf.Max(1f, WorkspaceWidth - FloatMargin * 2f),
                Mathf.Max(1f, FullWorkspaceHeight - FloatMargin - 32f));
            BuildFloatingBars();
            floatBounds = floatWorkspaceBounds;
            floatBounds.yMin = Mathf.Min(FloatBarReserve, floatWorkspaceBounds.yMax - 1f);
            var primary = sceneTab switch
            {
                SceneTab.Dish => FloatTool.DishInspector,
                SceneTab.Sandbox => FloatTool.Assets,
                _ => PrimaryFloatingTool(page)
            };
            bool compact = floatBounds.width < 850f || floatBounds.height < 465f;
            var single = CompactFloatingTool(primary);

            floatFrames.Clear();
            BuildGroupFrames(primary, single, compact);
            floatFrames.Sort((left, right) =>
            {
                int order = floatOrder.IndexOf(left.Group.Anchor).CompareTo(floatOrder.IndexOf(right.Group.Anchor));
                return order == 0 ? left.Tool.CompareTo(right.Tool) : order;
            });
            if (!floatFrames.Exists(frame => frame.Tool == floatFocus && !frame.Collapsed) &&
                floatFocus != FloatTool.Shell && floatFocus != FloatTool.Footer && floatFocus != FloatTool.Recovery)
                floatFocus = ScenePanelVisible ? ViewForTab(sceneTab) : FloatTool.None;
            if (!ViewIsDisplayed(FloatTool.Scene)) hoveredSceneTool = null;
            if (!ViewIsDisplayed(FloatTool.Sandbox)) sandboxHover = null;
            if (previewWasVisible && !AssetPreviewInFrame) SuspendAssetPreviewContent();
        }

        private bool ScenePanelVisible => floatFrames.Exists(frame => IsView(frame.Tool) && !frame.Collapsed);

        private FloatTool CompactFloatingTool(FloatTool primary)
        {
            if (floatOpenOnCompact)
                for (int index = floatOrder.Count - 1; index >= 0; index--)
                {
                    var tool = floatOrder[index];
                    if (!IsView(tool) && tool != FloatTool.AssetPreview && tool != FloatTool.Recovery &&
                        FloatingToolAvailable(GroupOf(tool).Active, primary)) return tool;
                }
            return primary;
        }

        private bool UsesDefaultPlacement(FloatTool tool, FloatTool primary)
        {
            var placement = FloatState(tool);
            var group = GroupOf(tool);
            return group.Anchor == tool && group.Tabs.Exists(t => FloatingToolAvailable(t, primary)) &&
                !placement.Positioned && !placement.CenterOnOpen;
        }

        private float CompactToolHeight => Mathf.Min(252f, floatBounds.height * .46f);
        private float CompactTimelineHeight => Mathf.Clamp(floatBounds.height * .56f, 125f, 315f);
        private float DefaultTimelineHeight => Mathf.Clamp(floatBounds.height * .43f, 238f, 370f);

        private Rect DefaultSceneRect(bool compact, FloatTool primary, FloatTool single, float sidebar)
        {
            var rect = floatBounds;
            if (focusWorkspace && page == 0) return rect;
            if (compact && primary == FloatTool.Assets && single == primary && UsesDefaultPlacement(primary, primary) && rect.width >= sidebar + 310f)
            {
                rect.xMin += sidebar + FloatMargin;
                return FitDefaultSceneSize(rect, false);
            }
            if (compact && primary == FloatTool.DishInspector && single == primary &&
                UsesDefaultPlacement(primary, primary) && rect.width >= sidebar + 310f)
            {
                rect.xMax -= sidebar + FloatMargin;
                return FitDefaultSceneSize(rect, false);
            }
            if (compact)
            {
                if (UsesDefaultPlacement(single, primary))
                    rect.yMax -= (FloatState(single).Collapsed ? FloatHeader :
                        single == FloatTool.Timeline ? CompactTimelineHeight : Mathf.Max(125f, CompactToolHeight)) + FloatMargin;
                return FitDefaultSceneSize(rect, compact);
            }
            if (UsesDefaultPlacement(FloatTool.Assets, primary)) rect.xMin += sidebar + FloatMargin;
            var rightTool = primary == FloatTool.Timeline ? FloatTool.Parameters : primary;
            if (rightTool != FloatTool.Assets && UsesDefaultPlacement(rightTool, primary) && rect.width - FloatMargin > 270f)
            {
                float width = rightTool switch
                {
                    FloatTool.Parameters or FloatTool.DishInspector => sidebar,
                    FloatTool.Level or FloatTool.Graph => floatBounds.width * .54f,
                    _ => floatBounds.width * .43f
                };
                rect.xMax -= Mathf.Min(width + FloatMargin, rect.width - 270f);
            }
            if (UsesDefaultPlacement(FloatTool.Timeline, primary))
                rect.yMax -= (FloatState(FloatTool.Timeline).Collapsed ? FloatHeader : DefaultTimelineHeight) + FloatMargin;
            return FitDefaultSceneSize(rect, compact);
        }

        private static Rect FitDefaultSceneSize(Rect area, bool compact)
        {
            float width = Mathf.Min(area.width, compact ? Mathf.Min(area.width * .79f, 660f) : 860f);
            float height = Mathf.Min(area.height, Mathf.Min(520f, width * .60f + FloatHeader + 6f));
            var size = new Vector2(width, height);
            return new Rect(area.center - size * .5f, size);
        }

        private Rect FloatingRect(FloatPlacement state, bool compact, FloatTool primary, FloatTool single)
        {
            var area = floatBounds;
            if (floatDragging && floatResizeEdges != ResizeEdges.None && floatDragTool == state.Tool)
                return FitFloatingRect(floatDragRect, floatWorkspaceBounds, state.Collapsed);
            if (state.Tool == FloatTool.Recovery && (!state.Positioned || state.Size == Vector2.zero))
            {
                var bar = floatRecoveryRect;
                if (state.Collapsed) bar.height = FloatHeader;
                return bar;
            }
            if (state.Positioned)
            {
                // Placements saved before free dragging used the reserved layout area as their origin.
                var anchor = state.UsesWorkspaceBounds ? floatWorkspaceBounds : area;
                float x = state.Right ? anchor.xMax - state.Offset.x - state.Size.x : anchor.x + state.Offset.x;
                float y = state.Bottom ? anchor.yMax - state.Offset.y - state.Size.y : anchor.y + state.Offset.y;
                return FitFloatingRect(new Rect(new Vector2(x, y), state.Size), floatWorkspaceBounds, state.Collapsed);
            }

            float sidebar = Mathf.Clamp(area.width * .23f, 272f, 382f);
            if (IsView(state.Tool))
                return FitOpenedFloatingRect(DefaultSceneRect(compact, primary, single, sidebar), state);
            if (state.Tool == FloatTool.DishInspector)
                return DefaultDishInspectorRect(sidebar, state.Collapsed);
            if (IsBrowser(state.Tool) &&
                (!compact || primary == FloatTool.Assets && area.width >= sidebar + 310f))
            {
                var scene = floatFrames.Find(frame => frame.Tool == ViewForTab(sceneTab)).Rect;
                if (scene.width == 0f) scene = area;
                float minHeight = sceneTab == SceneTab.Sandbox ? 360f : 230f;
                var resources = new Rect(area.x, scene.y, sidebar, Mathf.Clamp(scene.height, minHeight, 520f));
                return FitFloatingRect(resources, area, state.Collapsed);
            }
            if (state.Tool == FloatTool.AssetPreview)
                return DefaultAssetPreviewRect(state, compact);
            if (state.Tool == FloatTool.Timeline)
            {
                float width = compact ? area.width : Mathf.Min(area.width, Mathf.Clamp(area.width * .84f, 780f, 1360f));
                float timelineHeight = compact ? CompactTimelineHeight : DefaultTimelineHeight;
                var timeline = FitFloatingRect(new Rect(area.center.x - width * .5f, area.y, width, timelineHeight), area, state.Collapsed);
                timeline.y = area.yMax - timeline.height;
                return timeline;
            }
            float height = Mathf.Min(area.height * .68f, 550f);
            Rect rect = state.Tool switch
            {
                FloatTool.Assets => new Rect(area.x, area.yMax - height, sidebar, height),
                FloatTool.Actions or FloatTool.Objects => new Rect(area.x, area.y, sidebar, height),
                FloatTool.Parameters => new Rect(area.xMax - sidebar, area.y, sidebar, height),
                FloatTool.View => new Rect(area.center.x - 158f, area.y, 316f, 240f),
                FloatTool.Magic => new Rect(area.x+8,area.y+8,area.width-16,area.height-16),
                FloatTool.Graph or FloatTool.Level => new Rect(area.xMax - area.width * .54f, area.y, area.width * .54f, Mathf.Min(area.height * .77f, 740f)),
                FloatTool.Issues => new Rect(area.xMax - 505f, area.yMax - 245f, 505f, 245f),
                _ => new Rect(area.xMax - area.width * .43f, area.y, area.width * .43f, height)
            };
            if (!compact && UsesDefaultPlacement(FloatTool.Timeline, primary) &&
                !state.CenterOnOpen && (state.Tool == FloatTool.Assets || state.Tool == FloatTool.Parameters))
            {
                float bottom = area.yMax - (FloatState(FloatTool.Timeline).Collapsed ? FloatHeader : DefaultTimelineHeight) - FloatMargin;
                rect.y = area.y;
                rect.height = Mathf.Min(rect.height, bottom - rect.y);
            }
            if (compact)
            {
                if (state.Tool == FloatTool.Assets)
                    rect = new Rect(area.x, area.y, Mathf.Min(390f, area.width * .81f), area.height * .76f);
                else if (state.Tool != FloatTool.View)
                {
                    rect.width = Mathf.Min(Mathf.Max(278f, area.width * .67f), 524f);
                    rect.x = area.xMax - rect.width;
                    rect.height = Mathf.Min(height, area.height * .72f);
                }
                if (state.Tool == single && UsesDefaultPlacement(FloatTool.Scene, primary) && !FloatState(FloatTool.Scene).Collapsed)
                {
                    rect.height = state.Collapsed ? FloatHeader : Mathf.Max(125f, CompactToolHeight);
                    rect.y = area.yMax - rect.height;
                }
            }
            return FitOpenedFloatingRect(rect, state);
        }

        private Rect FitOpenedFloatingRect(Rect rect, FloatPlacement state)
        {
            rect = FitFloatingRect(rect, floatBounds, state.Collapsed);
            if (state.CenterOnOpen) rect.center = floatBounds.center;
            return rect;
        }

        private static Rect FitFloatingRect(Rect rect, Rect area, bool collapsed)
        {
            rect.width = Mathf.Min(Mathf.Max(270f, rect.width), area.width);
            rect.height = collapsed ? Mathf.Min(FloatHeader, area.height) : Mathf.Min(Mathf.Max(125f, rect.height), area.height);
            rect.x = Mathf.Clamp(rect.x, area.x, area.xMax - rect.width);
            rect.y = Mathf.Clamp(rect.y, area.y, area.yMax - rect.height);
            return rect;
        }

        private void SetIssuesVisible(bool visible)
        {
            issuesOpen = visible;
            if (issuesOpen && issueScope != 3) QueueIssues();
            if (!issuesOpen) CancelRepair();
        }

        private static Rect FloatHeaderRect(Rect rect) => new Rect(rect.x, rect.y, rect.width, FloatHeader);

        private Rect FloatTitleGrip(FloatFrame frame) =>
            new Rect(frame.Rect.x + FloatResizeBand, frame.Rect.y + FloatTopResizeBand, 16f, FloatHeader - FloatTopResizeBand);

        private static Rect FloatBodyRect(Rect rect) => new Rect(rect.x + 3f, rect.y + FloatHeader + 3f,
            rect.width - 6f, rect.height - FloatHeader - 6f);
        private static Rect FloatResizeRect(Rect rect) => new Rect(rect.xMax - FloatResizeGripSize, rect.yMax - FloatResizeGripSize,
            FloatResizeGripSize, FloatResizeGripSize);

        private static ResizeEdges GetResizeEdges(FloatFrame frame, Vector2 pointer)
        {
            if (frame.Collapsed) return ResizeEdges.None;
            var rect = frame.Rect;
            if (FloatResizeRect(rect).Contains(pointer)) return ResizeEdges.Right | ResizeEdges.Bottom;
            ResizeEdges edges = pointer.x - rect.x < FloatResizeBand ? ResizeEdges.Left :
                rect.xMax - pointer.x < FloatResizeBand ? ResizeEdges.Right : ResizeEdges.None;
            if (pointer.y - rect.y < FloatTopResizeBand) edges |= ResizeEdges.Top;
            else if (rect.yMax - pointer.y < FloatResizeBand) edges |= ResizeEdges.Bottom;
            return edges;
        }

        private static Rect ResizeFloatingRect(Rect start, Rect bounds, Vector2 delta, ResizeEdges edges)
        {
            var rect = start;
            float width = Mathf.Min(270f, bounds.width), height = Mathf.Min(125f, bounds.height);
            if ((edges & ResizeEdges.Left) != 0) rect.xMin = Mathf.Clamp(start.xMin + delta.x, bounds.xMin, start.xMax - width);
            if ((edges & ResizeEdges.Right) != 0) rect.xMax = Mathf.Clamp(start.xMax + delta.x, start.xMin + width, bounds.xMax);
            if ((edges & ResizeEdges.Top) != 0) rect.yMin = Mathf.Clamp(start.yMin + delta.y, bounds.yMin, start.yMax - height);
            if ((edges & ResizeEdges.Bottom) != 0) rect.yMax = Mathf.Clamp(start.yMax + delta.y, start.yMin + height, bounds.yMax);
            return rect;
        }

        private Rect FloatFooterRect => new Rect(FloatMargin, FullWorkspaceHeight - 25f, Mathf.Max(1, WorkspaceWidth - FloatMargin * 2), 23f);

        private FloatTool HitFloatingTool(Vector2 pointer)
        {
            FloatTool? bar = HitFloatingBar(pointer);
            if (bar.HasValue) return bar.Value;
            if (FloatFooterRect.Contains(pointer)) return FloatTool.Footer;
            for (int i = floatFrames.Count - 1; i >= 0; i--)
                if (floatFrames[i].Rect.Contains(pointer)) return floatFrames[i].Tool;
            return FloatTool.None;
        }

        private void MoveOrResizeFloatingPanel(Vector2 pointer)
        {
            var delta = pointer - floatPointerStart;
            var next = floatDragStart;
            if (floatResizeEdges != ResizeEdges.None)
                next = ResizeFloatingRect(next, floatWorkspaceBounds, delta, floatResizeEdges);
            else if (IsFullSceneTitleDrag && delta.sqrMagnitude > 4f)
            {
                // A saved full-size scene has no space to move. Restore it under the title grip on drag.
                var restored = FitDefaultSceneSize(floatWorkspaceBounds, floatWorkspaceBounds.width < 850f);
                float gripRatio = Mathf.Clamp01((floatPointerStart.x - next.x) / next.width);
                var grip = new Vector2(restored.width * gripRatio, floatPointerStart.y - next.y);
                next = new Rect(pointer - grip, restored.size);
            }
            else next.position += delta;
            floatDragRect = FitFloatingRect(next, floatWorkspaceBounds, floatDragCollapsed);
        }

        private bool IsFullSceneTitleDrag
        {
            get
            {
                if (!IsView(floatDragTool) || floatResizeEdges != ResizeEdges.None) return false;
                var bounds = FloatState(floatDragTool).UsesWorkspaceBounds ? floatWorkspaceBounds : floatBounds;
                return floatDragStart.width >= bounds.width - 32f && floatDragStart.height >= bounds.height - 32f;
            }
        }

        private static bool floatInputSuppressed;

        private static void RouteFloatInput(Event input, bool route, Action draw)
        {
            // After a control consumes the event, GUILayout stops reading its cached groups.
            // Every following panel must stay in that same pass, including the covered panels.
            if (route || input.type == EventType.Used) { draw(); return; }
            var muted = new Event(input) { type = EventType.Ignore, mousePosition = new Vector2(-10000f, -10000f) };
            bool wasSuppressed = floatInputSuppressed;
            floatInputSuppressed = true;
            Event.current = muted;
            try { draw(); }
            finally
            {
                Event.current = input;
                floatInputSuppressed = wasSuppressed;
            }
        }

        private void DrawFloatingWorkspace()
        {
            EnsureDraft();
            guiOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
            var input = Event.current;
            // IMGUI controls may consume the release while drawing the panel contents.
            bool finishPointerPress = input.type == EventType.MouseUp || input.type == EventType.Ignore;
            if (input.type == EventType.Layout || floatBounds.width == 0) BuildFloatingFrame();
            var hover = HitFloatingTool(input.mousePosition);
            if (input.type == EventType.MouseMove)
            {
                bool overHeader = floatFrames.Exists(frame => FloatHeaderRect(frame.Rect).Contains(input.mousePosition));
                if (overHeader || wasOverHeader) Repaint();
                wasOverHeader = overHeader;
            }
            if (input.type == EventType.MouseDown)
            {
                if (assetManager) assetManager.CloseAssetFilters();
                floatPressed = true;
                floatPressedTool = hover;
                if (floatFocus != hover) GUI.FocusControl(null);
                floatFocus = hover;
                if (IsView(hover) && !FloatHeaderRect(floatFrames.Find(f => f.Tool == hover).Rect).Contains(input.mousePosition)) TrackScene(hover);
                Repaint();
            }
            if ((input.type == EventType.DragPerform || input.type == EventType.ScrollWheel) && IsView(hover))
            {
                TrackScene(hover);
                if (input.type == EventType.DragPerform) floatPressed = false;
            }
            bool pointer = input.isMouse || input.type == EventType.ScrollWheel || input.type == EventType.ContextClick
                || input.type == EventType.DragUpdated || input.type == EventType.DragPerform || input.type == EventType.MouseLeaveWindow;
            bool key = input.isKey || input.type == EventType.ExecuteCommand || input.type == EventType.ValidateCommand;
            var owner = key ? floatFocus : floatPressed && (input.type == EventType.MouseDrag || input.type == EventType.MouseUp) ? floatPressedTool : hover;
            bool exclusive = pointer || key;
            HandleFloatingBarGesture(input, hover);
            HandleFloatingGesture(input, hover);
            bool RoutesTo(FloatTool tool) => !exclusive || owner == tool;

            WorkbenchChrome.Paint(new Rect(0f, 0f, WorkspaceWidth, FullWorkspaceHeight), WorkbenchChrome.Recess);
            foreach (var frame in floatFrames)
                RouteFloatInput(input, RoutesTo(frame.Tool), () => DrawFloatingPanel(frame));
            DrawFloatingBars(input, RoutesTo);
            DrawTabDragPreview();
            RouteFloatInput(input, RoutesTo(FloatTool.Footer), () => DrawFloatingArea(FloatFooterRect, DrawFloatingFooter));
            FinishAssetPreviewRowCaptureForCheck();
            if (finishPointerPress)
            {
                bool raised = floatPressed && floatFocus == floatPressedTool && BringForward(floatPressedTool);
                if (CompleteAssetPreviewPress() || raised) SaveFloatLayout();
                floatPressed = false;
                Repaint();
            }
        }

        private static void DrawFloatingArea(Rect rect, Action content)
        {
            GUILayout.BeginArea(rect);
            try { content(); }
            finally { GUILayout.EndArea(); }
        }

        private void DrawFloatingPanel(FloatFrame frame)
        {
            var rect = frame.Rect;
            var tool = frame.Tool;
            if (tool == FloatTool.AssetPreview && Event.current.type == EventType.Repaint)
                assetPreviewScreenBounds = WorkbenchChrome.ScreenBounds(rect);
            WorkbenchChrome.PaintFloatingSurface(rect, floatFocus == tool);
            DrawTabHeader(frame);
            if (frame.Collapsed) return;
            var body = FloatBodyRect(rect);
            if (tool == FloatTool.Dish)
                DrawFloatingArea(body, () => DrawPetriPage(body.size));
            else if (IsView(tool))
            {
                if (Event.current.type == EventType.Repaint)
                {
                    var screenMin = GUIUtility.GUIToScreenPoint(body.min);
                    sceneFrameForCheck = new Rect(screenMin, GUIUtility.GUIToScreenPoint(body.max) - screenMin);
                }
                GUI.BeginGroup(body);
                var previous = drawSceneTab;
                drawSceneTab = TabForView(tool);
                try { DrawScenePreview(new Rect(Vector2.zero, body.size)); }
                finally { drawSceneTab = previous; GUI.EndGroup(); }
            }
            else
            {
                floatingBodySize = body.size;
                try { DrawFloatingArea(body, () => DrawFloatingContent(tool)); }
                finally { floatingBodySize = Vector2.zero; }
            }
            var grip = FloatResizeRect(rect);
            for (int row = 0; row < 3; row++)
                WorkbenchChrome.Paint(new Rect(grip.xMax - 16f + row * 4f, grip.yMax - 5f - row * 4f, 12f - row * 4f, 2f),
                    WorkbenchChrome.Accent);
            EditorGUIUtility.AddCursorRect(new Rect(rect.x, rect.y, FloatResizeBand, rect.height), MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(rect.xMax - FloatResizeBand, rect.y, FloatResizeBand, rect.height), MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(rect.x, rect.y, rect.width, FloatTopResizeBand), MouseCursor.ResizeVertical);
            EditorGUIUtility.AddCursorRect(new Rect(rect.x, rect.yMax - FloatResizeBand, rect.width, FloatResizeBand), MouseCursor.ResizeVertical);
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeUpLeft);
            GUI.Label(grip, new GUIContent(string.Empty, "拖动边缘或角落调整面板尺寸"));
        }

        private void DrawFloatingContent(FloatTool tool)
        {
            if (tool == FloatTool.Assets) { GetAssetManager().DrawPanel(floatingBodySize); return; }
            if (tool == FloatTool.Resources) { DrawSceneResources(); return; }
            if (tool == FloatTool.Library) { DrawLibrary(); return; }
            if (tool == FloatTool.Recovery) { DrawRecovery(); return; }
            if (tool == FloatTool.AssetPreview) { DrawAssetPreviewContent(); return; }
            if (tool == FloatTool.DishInspector) { DrawPetriInspectorPanel(); return; }
            if (tool == FloatTool.Magic) { DrawMagicPanel(); return; }
            if (tool == FloatTool.Graph) { DrawGraphPage(); return; }
            if (tool == FloatTool.Level) { GetLevelPanel().DrawPanel(); return; }

            floatScrolls.TryGetValue(tool, out var saved);
            using var scroll = new EditorGUILayout.ScrollViewScope(saved);
            floatScrolls[tool] = scroll.scrollPosition;
            switch (tool)
            {
                case FloatTool.Actions: DrawActionBrowser(); break;
                case FloatTool.Objects: DrawObjects(); break;
                case FloatTool.Parameters:
                    if (floatPage == 1) DrawConfig();
                    else DrawCurrentActionInspector(advanced: true);
                    break;
                case FloatTool.View: DrawFloatingSceneTools(); break;
                case FloatTool.Timeline:
                    drawingGraphTimeline = floatPage == GraphPage;
                    try { DrawTimeline(); }
                    finally { drawingGraphTimeline = false; }
                    break;
                case FloatTool.Assistant: GetAssistantPanel().DrawPanel(); break;
                case FloatTool.Trial:
                    WorkbenchTrials.Draw(Id, JsonUtility.ToJson(Shown), ActionTrialPresentation(), target, charge, Options,
                        FocusTrialRecord, ResolvePoseDraft, BeginLevelTrial);
                    break;
                case FloatTool.Issues: DrawIssues(); break;
            }
        }

        private void DrawFloatingFooter()
        {
            using var footer = new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar);
            if (GUILayout.Toggle(issuesOpen, "问题", WorkbenchChrome.Toggle, GUILayout.Width(46)) != issuesOpen)
            {
                if (issuesOpen) SetIssuesVisible(false);
                else OpenFloatingTool(FloatTool.Issues);
            }
            GUILayout.Label(string.IsNullOrEmpty(status) ? (baseline ? "正在对照项目版本" : "正在编辑草稿") : status, WorkbenchChrome.BarLabel);
            GUILayout.FlexibleSpace();
            if (floatPage == 0) GUILayout.Label("60 帧/秒", WorkbenchChrome.BarLabel);
        }
    }
}
