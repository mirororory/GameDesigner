using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private enum FloatTool { Scene, Shell, Footer, Recovery, Actions, Objects, Assets, Parameters, Timeline, View, Graph, Level, Trial, Assistant, Petri, Issues, None, AssetPreview }
        [Flags] private enum ResizeEdges { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
        private const float FloatMargin = 9f, FloatHeader = 26f;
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
            public List<FloatPlacement> Placements = new List<FloatPlacement>();
            public List<FloatTool> LayerOrder = new List<FloatTool>();
        }

        private struct FloatFrame
        {
            public FloatTool Tool;
            public Rect Rect;
            public bool Collapsed;
        }

        private readonly List<FloatFrame> floatFrames = new List<FloatFrame>();
        private readonly Dictionary<FloatTool, Vector2> floatScrolls = new Dictionary<FloatTool, Vector2>();
        private FloatLayout floatLayout;
        private FloatTool floatFocus = FloatTool.Scene, floatPressedTool, floatDragTool;
        private bool floatPressed, floatDragging, floatOpenOnCompact;
        private ResizeEdges floatResizeEdges;
        private int floatDragControl;
        private bool floatDragCollapsed;
        private Rect floatDragStart, floatDragRect, floatBounds, floatWorkspaceBounds;
        private Vector2 floatPointerStart, floatingBodySize;
        private int floatPage;
        private bool floatRecoveryVisible;
        private WorkbenchAssetManagerWindow assetManager;
        [SerializeField] private int assetPanelTab;
        private string FloatingLayoutKey => StateKey + ".floating";
        private bool FloatingDragActive => floatDragging || floatBarDragging;
        private float FullWorkspaceHeight => position.height / layoutScale;

        private FloatLayout ReadFloatLayout()
        {
            floatLayout ??= JsonUtility.FromJson<FloatLayout>(EditorPrefs.GetString(FloatingLayoutKey, "{}")) ?? new FloatLayout();
            floatLayout.Placements ??= new List<FloatPlacement>();
            floatLayout.LayerOrder ??= new List<FloatTool>();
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
                    Closed = tool == FloatTool.Objects || tool == FloatTool.View || tool == FloatTool.Actions || tool == FloatTool.AssetPreview ||
                        tool == FloatTool.Graph && page != GraphPage && !graphBesideAction
                };
                placements.Add(state);
            }
            return state;
        }

        private static string FloatTitle(FloatTool tool) => tool switch
        {
            FloatTool.Scene => "3D 场景",
            FloatTool.Actions => "动作",
            FloatTool.Objects => "场景对象",
            FloatTool.Assets => "资产管理",
            FloatTool.AssetPreview => "资产预览",
            FloatTool.Parameters => "参数",
            FloatTool.Timeline => "动作时间轴",
            FloatTool.View => "预览控制",
            FloatTool.Graph => "节点图",
            FloatTool.Level => "关卡",
            FloatTool.Trial => "试验场",
            FloatTool.Assistant => "AI 助手",
            FloatTool.Petri => "培养皿",
            FloatTool.Issues => "问题",
            _ => ""
        };

        private void SaveFloatLayout()
        {
            if (floatLayout != null)
                EditorPrefs.SetString(FloatingLayoutKey, JsonUtility.ToJson(floatLayout));
        }

        private void RestoreFloatLayout()
        {
            floatLayout = new FloatLayout();
            floatScrolls.Clear();
            floatOpenOnCompact = false;
            focusWorkspace = false;
            floatFocus = FloatTool.Scene;
            SaveFloatLayout();
            Repaint();
        }

        private void OpenFloatingTool(FloatTool tool, bool keepOpen = true)
        {
            var state = FloatState(tool);
            if (!state.Positioned && tool != FloatTool.Assets && tool != FloatTool.Timeline)
                state.CenterOnOpen = true;
            state.Closed = state.Collapsed = false;
            if (keepOpen) state.OpenAcrossModes = true;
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
            window.assetPanelTab = 0;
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
            assetPanelTab = 1;
            OpenFloatingTool(FloatTool.Assets);
        }

        private bool BringForward(FloatTool tool)
        {
            floatFocus = tool;
            if (tool == FloatTool.None || tool == FloatTool.Shell || tool == FloatTool.Footer || tool == FloatTool.Recovery) return false;
            var order = floatOrder;
            if (order.Count > 0 && order[order.Count - 1] == tool) return false;
            order.Remove(tool);
            order.Add(tool);
            return true;
        }

        private void DrawFloatingToolsMenu()
        {
            var menu = new GenericMenu();
            AddFloatingToolsMenu(menu, string.Empty);
            menu.ShowAsContext();
        }

        private void AddFloatingToolsMenu(GenericMenu menu, string path)
        {
            foreach (var tool in new[] { FloatTool.Scene, FloatTool.Actions, FloatTool.Objects, FloatTool.Assets, FloatTool.AssetPreview, FloatTool.Parameters,
                         FloatTool.Timeline, FloatTool.View, FloatTool.Graph, FloatTool.Level, FloatTool.Trial, FloatTool.Assistant, FloatTool.Petri, FloatTool.Issues })
            {
                var entry = tool;
                menu.AddItem(new GUIContent(path + FloatTitle(entry)), floatFrames.Exists(frame => frame.Tool == entry && !frame.Collapsed), () =>
                {
                    switch (entry)
                    {
                        case FloatTool.AssetPreview: SetAssetPreviewVisible(true); return;
                        case FloatTool.Level: SwitchPage(LevelPage); break;
                        case FloatTool.Trial: SwitchPage(2); break;
                        case FloatTool.Assistant: SwitchPage(AssistantPage); break;
                        case FloatTool.Petri: SwitchPage(PetriPage); break;
                    }
                    OpenFloatingTool(entry);
                });
            }
            menu.AddSeparator(path);
            menu.AddItem(new GUIContent(path + "恢复默认布局"), false, RestoreFloatLayout);
        }

        private FloatTool PrimaryFloatingTool(int mode) => mode switch
        {
            1 => FloatTool.Parameters,
            GraphPage => FloatTool.Graph,
            LevelPage => FloatTool.Level,
            AssistantPage => FloatTool.Assistant,
            PetriPage => FloatTool.Petri,
            2 => FloatTool.Trial,
            _ => FloatTool.Timeline
        };

        private bool FloatingToolAvailable(FloatTool tool, FloatTool primary)
        {
            if (tool == FloatTool.Issues) return issuesOpen;
            var placement = FloatState(tool);
            if (placement.Closed) return false;
            if (placement.OpenAcrossModes) return true;
            if (tool == primary || tool == FloatTool.Scene || tool == FloatTool.View) return true;
            return tool switch
            {
                FloatTool.Assets => page == 0 || page == 1,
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
            floatPage = page;
            ReadRecovery();
            floatRecoveryVisible = recovery != null;
            floatWorkspaceBounds = new Rect(FloatMargin, FloatMargin, Mathf.Max(1f, WorkspaceWidth - FloatMargin * 2f),
                Mathf.Max(1f, FullWorkspaceHeight - FloatMargin - 32f));
            BuildFloatingBars();
            floatBounds = floatWorkspaceBounds;
            floatBounds.yMin = Mathf.Min(FloatBarReserve, floatWorkspaceBounds.yMax - 1f);
            var primary = PrimaryFloatingTool(page);
            bool compact = floatBounds.width < 850f || floatBounds.height < 465f;
            var single = CompactFloatingTool(primary);

            floatFrames.Clear();
            bool focusScene = focusWorkspace && page == 0;
            foreach (var tool in new[] { FloatTool.Scene, FloatTool.Assets, FloatTool.AssetPreview, FloatTool.Parameters, FloatTool.Actions, FloatTool.Objects,
                         FloatTool.Timeline, FloatTool.View, FloatTool.Graph, FloatTool.Level, FloatTool.Trial, FloatTool.Assistant, FloatTool.Petri, FloatTool.Issues })
            {
                if (!FloatingToolAvailable(tool, primary) || focusScene && tool != FloatTool.Scene ||
                    compact && tool != FloatTool.Scene && tool != FloatTool.AssetPreview && tool != single && !FloatState(tool).Positioned) continue;
                var state = FloatState(tool);
                floatFrames.Add(new FloatFrame { Tool = tool, Rect = FloatingRect(state, compact, primary, single), Collapsed = state.Collapsed });
            }
            floatFrames.Sort((left, right) =>
            {
                int order = floatOrder.IndexOf(left.Tool).CompareTo(floatOrder.IndexOf(right.Tool));
                return order == 0 ? left.Tool.CompareTo(right.Tool) : order;
            });
            if (!floatFrames.Exists(frame => frame.Tool == floatFocus && !frame.Collapsed) &&
                floatFocus != FloatTool.Shell && floatFocus != FloatTool.Footer && floatFocus != FloatTool.Recovery)
                floatFocus = ScenePanelVisible ? FloatTool.Scene : FloatTool.None;
            if (!ScenePanelVisible) hoveredSceneTool = null;
            if (previewWasVisible && !AssetPreviewInFrame) SuspendAssetPreviewContent();
        }

        private bool ScenePanelVisible => floatFrames.Exists(frame => frame.Tool == FloatTool.Scene && !frame.Collapsed);

        private FloatTool CompactFloatingTool(FloatTool primary)
        {
            if (floatOpenOnCompact)
                for (int index = floatOrder.Count - 1; index >= 0; index--)
                {
                    var tool = floatOrder[index];
                    if (tool != FloatTool.Scene && tool != FloatTool.AssetPreview && FloatingToolAvailable(tool, primary)) return tool;
                }
            return primary;
        }

        private bool UsesDefaultPlacement(FloatTool tool, FloatTool primary)
        {
            var placement = FloatState(tool);
            return FloatingToolAvailable(tool, primary) && !placement.Positioned && !placement.CenterOnOpen;
        }

        private float CompactToolHeight => Mathf.Min(252f, floatBounds.height * .46f);
        private float CompactTimelineHeight => Mathf.Clamp(floatBounds.height * .56f, 125f, 315f);
        private float DefaultTimelineHeight => Mathf.Clamp(floatBounds.height * .43f, 238f, 370f);

        private Rect DefaultSceneRect(bool compact, FloatTool primary, FloatTool single, float sidebar)
        {
            var rect = floatBounds;
            if (focusWorkspace && page == 0) return rect;
            if (compact)
            {
                if (UsesDefaultPlacement(single, primary))
                    rect.yMax -= (FloatState(single).Collapsed ? FloatHeader :
                        single == FloatTool.Timeline ? CompactTimelineHeight : Mathf.Max(125f, CompactToolHeight)) + FloatMargin;
                return FitDefaultSceneSize(rect, compact);
            }
            if (UsesDefaultPlacement(FloatTool.Assets, primary)) rect.xMin += sidebar + FloatMargin;
            var rightTool = primary == FloatTool.Timeline ? FloatTool.Parameters : primary;
            if (UsesDefaultPlacement(rightTool, primary) && rect.width - FloatMargin > 270f)
            {
                float width = rightTool switch
                {
                    FloatTool.Parameters => sidebar,
                    FloatTool.Level or FloatTool.Graph or FloatTool.Petri => floatBounds.width * .54f,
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
            if (floatDragging && floatDragTool == state.Tool)
                return FitFloatingRect(floatDragRect, floatWorkspaceBounds, state.Collapsed);
            if (state.Positioned)
            {
                // Placements saved before free dragging used the reserved layout area as their origin.
                var anchor = state.UsesWorkspaceBounds ? floatWorkspaceBounds : area;
                float x = state.Right ? anchor.xMax - state.Offset.x - state.Size.x : anchor.x + state.Offset.x;
                float y = state.Bottom ? anchor.yMax - state.Offset.y - state.Size.y : anchor.y + state.Offset.y;
                return FitFloatingRect(new Rect(new Vector2(x, y), state.Size), floatWorkspaceBounds, state.Collapsed);
            }

            float sidebar = Mathf.Clamp(area.width * .23f, 272f, 382f);
            if (state.Tool == FloatTool.Scene)
                return FitOpenedFloatingRect(DefaultSceneRect(compact, primary, single, sidebar), state);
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
                FloatTool.Graph or FloatTool.Level or FloatTool.Petri => new Rect(area.xMax - area.width * .54f, area.y, area.width * .54f, Mathf.Min(area.height * .77f, 740f)),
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
        private Rect FloatTitleGrip(FloatFrame frame)
        {
            var rect = frame.Rect;
            float reservedButtons = frame.Tool == FloatTool.Scene && focusWorkspace ? 124f : 51f;
            return new Rect(rect.x + FloatResizeBand, rect.y + FloatTopResizeBand,
                rect.width - FloatResizeBand - reservedButtons, FloatHeader - FloatTopResizeBand);
        }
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

        private void HandleFloatingGesture(Event input, FloatTool hover)
        {
            int control = GUIUtility.GetControlID(0x381771, FocusType.Passive);
            if (input.type == EventType.MouseDown && input.button == 0)
            {
                int index = floatFrames.FindIndex(frame => frame.Tool == hover);
                if (index < 0) return;
                var frame = floatFrames[index];
                var resize = GetResizeEdges(frame, input.mousePosition);
                if (resize != ResizeEdges.None || FloatTitleGrip(frame).Contains(input.mousePosition))
                {
                    BringForward(hover);
                    floatDragStart = floatDragRect = frame.Rect;
                    floatPointerStart = input.mousePosition;
                    floatDragTool = hover;
                    floatDragging = true;
                    floatResizeEdges = resize;
                    floatDragCollapsed = frame.Collapsed;
                    GUIUtility.hotControl = floatDragControl = control;
                    input.Use();
                }
            }
            else if (floatDragging && input.type == EventType.MouseDrag)
            {
                if (GUIUtility.hotControl != 0 && GUIUtility.hotControl != floatDragControl) return;
                GUIUtility.hotControl = floatDragControl = control;
                MoveOrResizeFloatingPanel(input.mousePosition);
                input.Use();
                Repaint();
            }
            else if (floatDragging && (input.type == EventType.MouseUp && input.button == 0 || input.type == EventType.Ignore))
            {
                if (input.type == EventType.MouseUp && (GUIUtility.hotControl == 0 || GUIUtility.hotControl == floatDragControl))
                    MoveOrResizeFloatingPanel(input.mousePosition);
                if (floatDragRect != floatDragStart)
                {
                    bool restoredScene = IsFullSceneTitleDrag && floatDragRect.size != floatDragStart.size;
                    var state = FloatState(floatDragTool);
                    state.Right = floatDragRect.center.x > floatWorkspaceBounds.center.x;
                    state.Bottom = !state.Collapsed && floatDragRect.center.y > floatWorkspaceBounds.center.y;
                    state.Offset = new Vector2(state.Right ? floatWorkspaceBounds.xMax - floatDragRect.xMax : floatDragRect.x - floatWorkspaceBounds.x,
                        state.Bottom ? floatWorkspaceBounds.yMax - floatDragRect.yMax : floatDragRect.y - floatWorkspaceBounds.y);
                    if (!state.Collapsed) state.Size = floatDragRect.size;
                    else if (!state.Positioned) state.Size = new Vector2(floatDragRect.width, Mathf.Min(340f, floatWorkspaceBounds.height));
                    state.Positioned = true;
                    state.UsesWorkspaceBounds = true;
                    if (restoredScene) focusWorkspace = false;
                }
                floatDragging = false;
                if (GUIUtility.hotControl == floatDragControl) GUIUtility.hotControl = 0;
                floatDragControl = 0;
                SaveFloatLayout();
                if (input.type == EventType.MouseUp) input.Use();
                Repaint();
            }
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
                if (floatDragTool != FloatTool.Scene || floatResizeEdges != ResizeEdges.None) return false;
                var bounds = FloatState(FloatTool.Scene).UsesWorkspaceBounds ? floatWorkspaceBounds : floatBounds;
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
            if (input.type == EventType.MouseDown)
            {
                if (assetManager) assetManager.CloseAssetFilters();
                floatPressed = true;
                floatPressedTool = hover;
                if (floatFocus != hover) GUI.FocusControl(null);
                floatFocus = hover;
                Repaint();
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
            var header = FloatHeaderRect(rect);
            WorkbenchChrome.PaintFloatingSurface(rect, floatFocus == tool);
            WorkbenchChrome.Paint(new Rect(header.x + 6f, header.yMax - 1f, header.width - 12f, 1f), WorkbenchChrome.Divider);
            WorkbenchChrome.Paint(new Rect(header.x + 4f, header.y + 6f, 2f, header.height - 12f),
                floatFocus == tool ? WorkbenchChrome.Accent : WorkbenchChrome.Recess);
            string title = tool == FloatTool.Parameters && floatPage == 1 ? Configs[config] : FloatTitle(tool);
            Rect titleGrip = FloatTitleGrip(frame);
            if (tool == FloatTool.Scene)
                for (int row = -1; row <= 1; row++)
                {
                    float y = header.center.y + row * 4f - 1f;
                    WorkbenchChrome.Paint(new Rect(header.x + 10f, y, 2f, 2f), WorkbenchChrome.Accent);
                    WorkbenchChrome.Paint(new Rect(header.x + 14f, y, 2f, 2f), WorkbenchChrome.Accent);
                }
            float titleInset = tool == FloatTool.Scene ? 22f : 10f;
            GUI.Label(new Rect(header.x + titleInset, header.y + 2f, titleGrip.xMax - header.x - titleInset, header.height - 4f),
                new GUIContent(title, "拖动标题移动面板"), EditorStyles.miniBoldLabel);
            if (tool == FloatTool.Scene && focusWorkspace &&
                GUI.Button(new Rect(header.xMax - 120f, header.y + 3f, 69f, 20f), "退出专注", WorkbenchChrome.Small))
            {
                focusWorkspace = false;
                Repaint();
            }
            bool collapse = GUI.Button(new Rect(header.xMax - 48f, header.y + 3f, 21f, 20f),
                new GUIContent(frame.Collapsed ? "+" : "−", frame.Collapsed ? "展开" : "折叠"), WorkbenchChrome.Small);
            bool close = GUI.Button(new Rect(header.xMax - 24f, header.y + 3f, 21f, 20f),
                new GUIContent("×", "关闭"), WorkbenchChrome.Small);
            if (close && tool == FloatTool.AssetPreview)
                SetAssetPreviewVisible(false);
            else if (collapse || close)
            {
                if (collapse) FloatState(tool).Collapsed = !frame.Collapsed;
                if (close && tool == FloatTool.Issues) SetIssuesVisible(false);
                else if (close) FloatState(tool).Closed = true;
                if (collapse && !frame.Collapsed && tool == FloatTool.AssetPreview)
                    SuspendAssetPreviewContent();
                SaveFloatLayout();
                Repaint();
            }
            EditorGUIUtility.AddCursorRect(titleGrip, MouseCursor.MoveArrow);
            if (frame.Collapsed) return;
            var body = FloatBodyRect(rect);
            if (tool == FloatTool.Scene)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    var screenMin = GUIUtility.GUIToScreenPoint(body.min);
                    sceneFrameForCheck = new Rect(screenMin, GUIUtility.GUIToScreenPoint(body.max) - screenMin);
                }
                GUI.BeginGroup(body);
                try { DrawScenePreview(new Rect(Vector2.zero, body.size)); }
                finally { GUI.EndGroup(); }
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
            if (tool == FloatTool.Assets)
            {
                int tab = WorkbenchChrome.Segments(assetPanelTab, new[] { "资产管理", "动作素材" }, WorkbenchChrome.Tab);
                assetPanelTab = tab;
                if (assetPanelTab == 0) GetAssetManager().DrawPanel(floatingBodySize);
                else DrawLibrary();
                return;
            }
            if (tool == FloatTool.AssetPreview) { DrawAssetPreviewContent(); return; }
            if (tool == FloatTool.Petri) { DrawPetriPage(); return; }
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
            GUILayout.Label(string.IsNullOrEmpty(status) ? (baseline ? "正在对照项目版本" : "正在编辑草稿") : status, WorkbenchChrome.Hint);
            GUILayout.FlexibleSpace();
            if (floatPage == 0) GUILayout.Label("60 帧/秒", WorkbenchChrome.Hint);
        }
    }
}
