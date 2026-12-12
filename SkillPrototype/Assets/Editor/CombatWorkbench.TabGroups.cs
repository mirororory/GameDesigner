using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        // FloatTool values are persisted. The anchor owns the group's geometry and z-order;
        // closed tabs retain their slot so reopening them never creates another instance.
        [Serializable]
        private sealed class FloatingGroup
        {
            public FloatTool Anchor, Active;
            public List<FloatTool> Tabs = new List<FloatTool>();
            [NonSerialized] public List<FloatTool> Visible = new List<FloatTool>();
            [NonSerialized] public int First, LastCount;
            [NonSerialized] public FloatTool LastShown = FloatTool.None;
        }

        private static readonly FloatTool[] PanelTools = {
            FloatTool.Scene, FloatTool.Sandbox, FloatTool.Dish, FloatTool.Assets, FloatTool.Resources, FloatTool.Library,
            FloatTool.AssetPreview, FloatTool.Parameters, FloatTool.DishInspector, FloatTool.Actions, FloatTool.Objects,
            FloatTool.Timeline, FloatTool.View, FloatTool.Graph, FloatTool.Level, FloatTool.Trial, FloatTool.Assistant,
            FloatTool.Magic, FloatTool.Issues, FloatTool.Recovery
        };

        private FloatLayout initializedGroups;
        private FloatingGroup maximizedGroup;
        private readonly Dictionary<FloatTool, FloatingGroup> panelGroups = new Dictionary<FloatTool, FloatingGroup>();
        private static bool IsView(FloatTool t) => t is FloatTool.Scene or FloatTool.Sandbox or FloatTool.Dish;
        private static bool IsBrowser(FloatTool t) => t is FloatTool.Assets or FloatTool.Library or FloatTool.Resources;
        private static SceneTab TabForView(FloatTool t) => t == FloatTool.Dish ? SceneTab.Dish : t == FloatTool.Sandbox ? SceneTab.Sandbox : SceneTab.Current;
        private static FloatTool ViewForTab(SceneTab t) => t == SceneTab.Dish ? FloatTool.Dish : t == SceneTab.Sandbox ? FloatTool.Sandbox : FloatTool.Scene;
        private int PageForView(FloatTool t) => t == FloatTool.Dish ? PetriPage : t == FloatTool.Sandbox ? SandboxPage : page;

        private void EnsureGroups()
        {
            var layout = ReadFloatLayout();
            if (initializedGroups == layout) return;
            initializedGroups = layout;
            panelGroups.Clear();
            maximizedGroup = null;
            layout.Groups ??= new List<FloatingGroup>();
            if (layout.Groups.Count == 0)
            {
                layout.Groups.Add(new FloatingGroup { Anchor = FloatTool.Scene, Active = ViewForTab(sceneTab),
                    Tabs = new List<FloatTool> { FloatTool.Sandbox, FloatTool.Scene, FloatTool.Dish } });
                layout.Groups.Add(new FloatingGroup { Anchor = FloatTool.Assets,
                    Active = showSceneResources ? FloatTool.Resources : assetPanelTab == 1 ? FloatTool.Library : FloatTool.Assets,
                    Tabs = new List<FloatTool> { FloatTool.Assets, FloatTool.Resources, FloatTool.Library } });
                foreach (var group in layout.Groups)
                    foreach (var member in group.Tabs)
                        FloatState(member).Closed = FloatState(group.Anchor).Closed;
            }
            else sceneTab = layout.LastScene;
            layout.Groups.RemoveAll(g => g?.Tabs == null);
            foreach (var group in layout.Groups)
            {
                group.Visible ??= new List<FloatTool>();
                group.Tabs.RemoveAll(t => Array.IndexOf(PanelTools, t) < 0 || !panelGroups.TryAdd(t, group));
                if (group.Tabs.Count == 0) continue;
                if (!group.Tabs.Contains(group.Anchor)) group.Anchor = group.Tabs[0];
                if (!group.Tabs.Contains(group.Active)) group.Active = group.Anchor;
            }
            layout.Groups.RemoveAll(g => g.Tabs.Count == 0);
            foreach (var tool in PanelTools)
                if (!panelGroups.ContainsKey(tool))
                    NewGroup(tool);
            layout.LayerOrder.RemoveAll(t => !panelGroups.TryGetValue(t, out var group) || group.Anchor != t);
        }

        private FloatingGroup NewGroup(FloatTool tool)
        {
            var group = new FloatingGroup { Anchor = tool, Active = tool };
            group.Tabs.Add(tool);
            floatLayout.Groups.Add(group);
            panelGroups[tool] = group;
            return group;
        }

        private FloatingGroup GroupOf(FloatTool tool)
        {
            EnsureGroups();
            return panelGroups[tool];
        }

        private bool ViewIsDisplayed(FloatTool tool)
        {
            var group = GroupOf(tool);
            return group.Active == tool && !FloatState(tool).Closed && !FloatState(group.Anchor).Collapsed;
        }

        private void TrackScene(FloatTool tool)
        {
            var next = TabForView(tool);
            if (sceneTab == next) return;
            sceneTab = next;
            pointerWasOverPreview = false;
            Repaint();
        }

        private void ResolveSceneContext()
        {
            if (ViewIsDisplayed(ViewForTab(sceneTab))) return;
            for (int i = floatOrder.Count - 1; i >= 0; i--)
                if (panelGroups.TryGetValue(floatOrder[i], out var group) && IsView(group.Active) && ViewIsDisplayed(group.Active))
                { TrackScene(group.Active); return; }
            foreach (var tool in PanelTools)
                if (IsView(tool) && ViewIsDisplayed(tool)) { TrackScene(tool); return; }
        }

        private void ActivatePanel(FloatingGroup group, FloatTool tool)
        {
            if (maximizedGroup != group) maximizedGroup = null;
            if (group.Active != tool && Event.current != null) GUI.FocusControl(null);
            if (group.Active == FloatTool.Scene && tool != FloatTool.Scene) StopPlayback();
            group.Active = tool;
            group.LastShown = FloatTool.None;
            if (IsView(tool)) TrackScene(tool);
            if (IsBrowser(tool)) showSceneResources = tool == FloatTool.Resources;
        }

        private void SelectPanel(FloatingGroup group, FloatTool tool)
        {
            ActivatePanel(group, tool);
            FloatState(group.Anchor).Collapsed = false;
            BringForward(tool);
            SaveFloatLayout();
            Repaint();
        }

        private void ClosePanel(FloatingGroup group, FloatTool tool)
        {
            FloatState(tool).Closed = true;
            if (tool == FloatTool.AssetPreview) SuspendAssetPreviewContent();
            if (tool == FloatTool.Issues) SetIssuesVisible(false);
            if (group.Active == tool)
            {
                int index = group.Tabs.IndexOf(tool);
                for (int i = 1; i < group.Tabs.Count; i++)
                {
                    var next = group.Tabs[(index + i) % group.Tabs.Count];
                    if (FloatState(next).Closed || !group.Visible.Contains(next)) continue;
                    ActivatePanel(group, next);
                    floatFocus = next;
                    break;
                }
                if (group.Active == tool && maximizedGroup == group) maximizedGroup = null;
            }
            SaveFloatLayout();
            Repaint();
        }

        private void BuildGroupFrames(FloatTool primary, FloatTool single, bool compact)
        {
            if (maximizedGroup != null && !maximizedGroup.Tabs.Exists(t => FloatingToolAvailable(t, primary))) maximizedGroup = null;
            foreach (var group in floatLayout.Groups)
            {
                group.Visible.Clear();
                foreach (var tab in group.Tabs)
                    if (FloatingToolAvailable(tab, primary)) group.Visible.Add(tab);
                if (group.Visible.Count == 0) continue;
                var tool = group.Visible.Contains(group.Active) ? group.Active : group.Visible[0];
                var state = FloatState(group.Anchor);
                bool focus = focusWorkspace && page == 0;
                if (maximizedGroup != null && group != maximizedGroup || focus && tool != ViewForTab(sceneTab)) continue;
                if (compact && !focus && maximizedGroup == null && !state.Positioned && !IsView(tool) &&
                    tool != FloatTool.AssetPreview && tool != FloatTool.Recovery && group != GroupOf(single)) continue;
                var rect = maximizedGroup == group || focus ? floatBounds : FloatingRect(state, compact, primary, single);
                if (tool == FloatTool.Recovery) floatRecoveryRect = rect;
                floatFrames.Add(new FloatFrame { Tool = tool, Group = group, Rect = rect, Collapsed = state.Collapsed && maximizedGroup != group && !focus });
            }
        }

        private void StoreGroupRect(FloatingGroup group, Rect rect, bool collapsed)
        {
            var state = FloatState(group.Anchor);
            state.Right = rect.center.x > floatWorkspaceBounds.center.x;
            state.Bottom = !collapsed && rect.center.y > floatWorkspaceBounds.center.y;
            state.Offset = new Vector2(state.Right ? floatWorkspaceBounds.xMax - rect.xMax : rect.x - floatWorkspaceBounds.x,
                state.Bottom ? floatWorkspaceBounds.yMax - rect.yMax : rect.y - floatWorkspaceBounds.y);
            float height = state.Size.y > FloatHeader ? state.Size.y : 340f;
            state.Size = new Vector2(rect.width, collapsed ? height : rect.height);
            state.Positioned = state.UsesWorkspaceBounds = true;
            state.Collapsed = collapsed;
        }

        private void MoveTabs(FloatFrame from, FloatTool tab, FloatFrame to, int index, Rect detached)
        {
            var source = from.Group;
            var target = to.Group;
            bool whole = tab == FloatTool.None || source.Tabs.Count == 1;
            if (target == null && whole)
            {
                StoreGroupRect(source, detached, from.Collapsed);
                BringForward(from.Tool);
                return;
            }
            if (source == target && whole) return;
            var moved = whole ? new List<FloatTool>(source.Tabs) : new List<FloatTool> { tab };
            var active = whole ? from.Tool : tab;
            if (source == target)
            {
                int old = source.Tabs.IndexOf(tab);
                if (old < index) index--;
                source.Tabs.RemoveAt(old);
                source.Tabs.Insert(index, tab);
            }
            else
            {
                foreach (var tool in moved)
                {
                    source.Tabs.Remove(tool);
                    FloatState(tool).OpenAcrossModes = true;
                }
                if (source.Tabs.Count == 0)
                {
                    floatLayout.Groups.Remove(source);
                    floatOrder.Remove(source.Anchor);
                }
                else
                {
                    if (!source.Tabs.Contains(source.Active))
                        source.Active = source.Tabs.Find(t => source.Visible.Contains(t));
                    if (!source.Tabs.Contains(source.Active)) source.Active = source.Tabs[0];
                    if (!source.Tabs.Contains(source.Anchor))
                    {
                        int layer = floatOrder.IndexOf(source.Anchor);
                        source.Anchor = source.Tabs[0];
                        if (layer >= 0) floatOrder[layer] = source.Anchor;
                    }
                    StoreGroupRect(source, from.Rect, from.Collapsed);
                }
                if (target == null)
                {
                    target = NewGroup(tab);
                    StoreGroupRect(target, detached, false);
                }
                else
                {
                    target.Tabs.InsertRange(index, moved);
                    foreach (var tool in moved) panelGroups[tool] = target;
                    foreach (var tool in target.Visible) FloatState(tool).OpenAcrossModes = true;
                    StoreGroupRect(target, to.Rect, to.Collapsed);
                }
            }
            target.LastShown = FloatTool.None;
            SelectPanel(target, active);
        }
    }
}
