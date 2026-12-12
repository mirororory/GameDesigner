using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        private Transform sandboxRoot, sandboxSelection;
        private ArenaArtParts sandboxParts;
        private Material[] sandboxMaterials;
        private readonly Dictionary<string, Transform> sandboxModels = new Dictionary<string, Transform>();
        private Vector3 sandboxCenter = Vector3.up * .6f;
        private float sandboxSize = 2.35f;
        private bool frameAfterSync;

        private void ReleaseSandboxModels()
        {
            sandboxParts?.Release();
            sandboxParts = null;
            sandboxMaterials = null;
            sandboxRoot = sandboxSelection = null;
            sandboxModels.Clear();
        }

        private void EnsureSandbox()
        {
            if (sandboxRoot && renderer.camera) return;
            Dispose();
            CreatePreviewRenderer();
            sandboxRoot = CreatePreviewFloor().transform;
            sandboxParts = new ArenaArtParts();
            sandboxMaterials = new[]
            {
                sandboxParts.Surface("瓷白", new Color(.74f, .83f, .89f)),
                sandboxParts.Surface("珊瑚", new Color(1f, .36f, .17f), .5f),
                sandboxParts.Surface("青碧", new Color(.12f, .74f, .7f), .4f)
            };
            showTarget = false;
        }

        private Transform CreateSandboxModel(WorkbenchSandbox.Item item)
        {
            var visual = item.Visual;
            if (item.Shape == WorkbenchSandbox.Shape.Model)
            {
                if (!visual.Model) return null;
                var model = Object.Instantiate(visual.Model, sandboxRoot, false);
                model.hideFlags = HideFlags.HideAndDontSave;
                return model.transform;
            }
            var material = sandboxMaterials[(int)item.Shape];
            var surface = item.Shape switch
            {
                WorkbenchSandbox.Shape.Ball => sandboxParts.Round(sandboxRoot, visual.Name, Vector3.zero, Vector3.one, material),
                WorkbenchSandbox.Shape.Cylinder => sandboxParts.Cylinder(sandboxRoot, visual.Name, Vector3.zero, Vector3.one, material),
                _ => sandboxParts.Block(sandboxRoot, visual.Name, Vector3.zero, Vector3.one, material)
            };
            return surface.transform;
        }

        private void SyncSandboxModels(WorkbenchSandbox data)
        {
            foreach (var item in data.items)
            {
                var visual = item.Visual;
                if (!sandboxModels.TryGetValue(visual.Id, out var model) || !model)
                    sandboxModels[visual.Id] = model = CreateSandboxModel(item);
                if (!model) continue;
                model.gameObject.SetActive(!item.Hidden);
                model.SetLocalPositionAndRotation(visual.Position, Quaternion.Euler(visual.Euler));
                model.localScale = visual.Scale;
            }
            // Check after adding new IDs so a same-count replacement also retires its old preview.
            if (sandboxModels.Count == data.items.Count) return;
            foreach (var id in new List<string>(sandboxModels.Keys))
            {
                if (data.items.Exists(item => item.Visual.Id == id)) continue;
                if (sandboxModels[id]) Object.DestroyImmediate(sandboxModels[id].gameObject);
                sandboxModels.Remove(id);
            }
        }

        internal void FrameSandboxAfterSync() => frameAfterSync = true;

        internal void FrameSandbox(WorkbenchSandbox.Item item)
        {
            cameraPan = Vector3.zero;
            zoom = 1f;
            sandboxCenter = Vector3.up * .6f;
            sandboxSize = 2.35f;
            Bounds bounds = default;
            bool found = false;
            foreach (var pair in sandboxModels)
            {
                if (!pair.Value || !pair.Value.gameObject.activeSelf || item != null && item.Visual.Id != pair.Key) continue;
                foreach (var surface in pair.Value.GetComponentsInChildren<Renderer>())
                {
                    if (!surface.enabled) continue;
                    if (found) bounds.Encapsulate(surface.bounds);
                    else bounds = surface.bounds;
                    found = true;
                }
            }
            if (!found) return;
            sandboxCenter = bounds.center;
            sandboxSize = Mathf.Max(.25f, bounds.extents.magnitude * 1.1f);
        }

        internal void DrawSandboxScene(Rect view, WorkbenchSandbox.Item selected, bool rotation, bool editable,
            Action<string> select, Action<GameObject, Vector3> add)
        {
            if (view.width < 40f || view.height < 72f) return;
            var data = WorkbenchSandbox.instance;
            var input = Event.current;
            InputLocalClip = view;
            navigationPanel = ViewNavigationPanel(view);
            if (input.type == EventType.Repaint)
            {
                EnsureSandbox();
                SyncSandboxModels(data);
                if (frameAfterSync)
                {
                    FrameSandbox(null);
                    frameAfterSync = false;
                }
            }
            int control = GUIUtility.GetControlID(FocusType.Passive, view);
            if (!sandboxRoot) return;
            ActiveAttachment = editable && selected != null && !selected.Hidden ? selected.Visual : null;
            sandboxSelection = ActiveAttachment != null && sandboxModels.TryGetValue(ActiveAttachment.Id, out var model) ? model : null;
            EditAttachment = data.RecordChange;
            rotatePose = rotation;
            if (input.type == EventType.Repaint)
            {
                var camera = renderer.camera;
                camera.aspect = view.width / view.height;
                camera.orthographicSize = sandboxSize * zoom / Mathf.Min(1f, camera.aspect);
                camera.transform.SetPositionAndRotation(sandboxCenter + cameraPan + orbit * Vector3.back * 35f, orbit);
                Render(view);
            }
            if (sandboxSelection) DrawPoseHandle(view, control);
            if (PointerVisible && view.Contains(input.mousePosition))
            {
                if (input.type == EventType.MouseDown && input.button == 0)
                {
                    var ray = ScreenRay(view, input.mousePosition);
                    float nearest = float.PositiveInfinity;
                    string picked = null;
                    foreach (var pair in sandboxModels)
                    {
                        if (!pair.Value || !pair.Value.gameObject.activeSelf) continue;
                        foreach (var surface in pair.Value.GetComponentsInChildren<Renderer>())
                        {
                            if (!surface.enabled || !surface.bounds.IntersectRay(ray, out float distance) || distance >= nearest) continue;
                            nearest = distance;
                            picked = pair.Key;
                        }
                    }
                    select(picked);
                    if (input.clickCount == 2) FrameSandbox(data.items.Find(item => item.Visual.Id == picked));
                    input.Use();
                }
                if (input.type is EventType.DragUpdated or EventType.DragPerform)
                {
                    var prefab = DragAndDrop.objectReferences.Length == 1 ? DragAndDrop.objectReferences[0] as GameObject : null;
                    Ray ray = ScreenRay(view, input.mousePosition);
                    bool onFloor = Ground.Raycast(ray, out float distance);
                    bool valid = onFloor && WorkbenchAssetCatalog.IsUsable(prefab) && !EditorApplication.isPlayingOrWillChangePlaymode;
                    DragAndDrop.visualMode = valid ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                    if (valid && input.type == EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        add(prefab, ray.GetPoint(distance));
                    }
                    input.Use();
                }
            }
            Vector2 unusedTarget = default;
            DrawHandles(view, control, ref unusedTarget, Vector3.zero, false, null);
            DrawViewNavigation();
        }
    }
}
