using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        internal bool PickPivot;
        internal Action<Vector3> PivotPicked;
        internal Action<string> ObjectPicked;
        internal Action<VisualTarget> PreviewObjectPicked;
        internal string DropObject;
        internal Vector3 DropPosition;
        private bool showDropGhost;
        private GameObject draggedModel;
        private MeshFilter[] draggedMeshes = Array.Empty<MeshFilter>();

        private VisualAttachment PickObject(Ray ray)
        {
            VisualAttachment result = null;
            float nearest = float.MaxValue;
            if (fighter.VisualSequence == null) return null;
            foreach (var obj in fighter.VisualSequence.Objects)
            {
                if (obj.Target != VisualTarget.Model && obj.Target != VisualTarget.Effect) continue;
                var model = TransformFor(obj);
                if (!model || !model.gameObject.activeInHierarchy) continue;
                foreach (var surface in model.GetComponentsInChildren<Renderer>())
                    if (surface.bounds.IntersectRay(ray, out float distance) && distance < nearest)
                    { nearest = distance; result = obj; }
            }
            return result;
        }

        private bool PickSurface(Transform target, Ray ray, out Vector3 point)
        {
            point = default;
            float nearest = float.MaxValue;
            var probe = new GameObject("握点取样") { hideFlags = HideFlags.HideAndDontSave };
            probe.transform.SetParent(fighter.transform, false);
            var collider = probe.AddComponent<MeshCollider>();
            void Probe(Transform part, Mesh mesh)
            {
                if (!mesh) return;
                probe.transform.SetParent(part, false);
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                if (collider.Raycast(ray, out var hit, nearest)) nearest = hit.distance;
            }
            try
            {
                foreach (var mesh in target.GetComponentsInChildren<MeshFilter>()) Probe(mesh.transform, mesh.sharedMesh);
                foreach (var skin in target.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked = new Mesh();
                    try { skin.BakeMesh(baked); Probe(skin.transform, baked); }
                    finally { collider.sharedMesh = null; UnityEngine.Object.DestroyImmediate(baked); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
            if (nearest == float.MaxValue) return false;
            point = target.InverseTransformPoint(ray.GetPoint(nearest));
            return true;
        }

        private void PickInView(Rect view)
        {
            var e = Event.current;
            bool inside = view.Contains(e.mousePosition) && PointerVisible;
            if (e.type == EventType.DragExited || e.type == EventType.DragPerform || !inside) showDropGhost = false;
            if (!inside) return;
            var ray = ScreenRay(view, e.mousePosition);
            if (e.type == EventType.DragUpdated || e.type == EventType.DragPerform)
            {
                DropObject = PickObject(ray)?.Id;
                if (Ground.Raycast(ray, out var distance)) DropPosition = ray.GetPoint(distance);
                var next = DragAndDrop.objectReferences.Length == 1 ? DragAndDrop.objectReferences[0] as GameObject : null;
                if (next != draggedModel)
                { draggedModel = next; draggedMeshes = next ? next.GetComponentsInChildren<MeshFilter>(true) : Array.Empty<MeshFilter>(); }
                showDropGhost = e.type == EventType.DragUpdated && next;
            }
            if (PickPivot && ActiveAttachment != null && e.type == EventType.MouseDown && e.button == 0)
            {
                var target = fighter.AttachmentTransform(ActiveAttachment.Id);
                if (target && PickSurface(target,ray,out var pivot)) PivotPicked?.Invoke(pivot);
                e.Use(); return;
            }
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                var obj = PickObject(ray);
                if (obj != null && ObjectPicked != null)
                {
                    ObjectPicked(obj.Id); e.Use();
                    return;
                }
                if (PreviewObjectPicked == null) return;
                if (showTarget && HitsRenderer(dummyViews, ray))
                {
                    PreviewObjectPicked(VisualTarget.PracticeTarget); e.Use(); return;
                }
                if (!showActor) return;
                var weapon = fighter.WorkbenchVisualTransform(VisualTarget.EquippedWeapon);
                if (weapon && HitsRenderer(weapon.GetComponentsInChildren<Renderer>(), ray))
                {
                    PreviewObjectPicked(VisualTarget.EquippedWeapon); e.Use();
                }
                else if (HitsRenderer(fighter.WorkbenchBodyRenderers ?? fighterViews, ray, bodyOnly: true))
                {
                    PreviewObjectPicked(VisualTarget.Character); e.Use();
                }
            }
        }

        private void PickCharacterJoint(Rect view)
        {
            var e = Event.current;
            if (!showActor || poseSelected == null || drag != Drag.None || e.type != EventType.MouseDown
                || e.button != 0 || e.clickCount != 2 || !PointerVisible || !view.Contains(e.mousePosition)) return;

            var ray = ScreenRay(view, e.mousePosition);
            if (!HitsRenderer(fighter.WorkbenchBodyRenderers ?? fighterViews, ray, bodyOnly: true)) return;

            int selected = Mathf.Max(0, poseControl);
            float nearest = 18f;
            for (int i = 0; i < CombatWorkbench.ControlNames.Length; i++)
            {
                float distance = Vector2.Distance(e.mousePosition, Project(view, fighter.ControlPosition(i)));
                if (distance >= nearest) continue;
                selected = i;
                nearest = distance;
            }
            poseSelected(selected);
            GUI.changed = true;
            e.Use();
        }

        private bool HitsRenderer(Renderer[] surfaces, Ray ray, bool bodyOnly = false)
        {
            foreach (var surface in surfaces)
                if (surface && surface.enabled && surface.gameObject.activeInHierarchy && !surface.forceRenderingOff
                    && !(surface is LineRenderer) && (!bodyOnly || (fighter.HasCharacter || IsBody(surface)) && !fighter.IsEquipmentRenderer(surface))
                    && surface.bounds.IntersectRay(ray)) return true;
            return false;
        }

        private void DrawDropGhost()
        {
            if (!showDropGhost || !draggedModel) return;
            var socket = fighter.SocketTransform(DropSocket);
            var matrix = DropSocket == VisualSocket.Ground ? Matrix4x4.Translate(DropPosition) : socket.localToWorldMatrix;
            foreach (var part in draggedMeshes)
            {
                if (!part || !part.sharedMesh) continue;
                var placement = matrix * draggedModel.transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                for (int i = 0; i < part.sharedMesh.subMeshCount; i++) renderer.DrawMesh(part.sharedMesh,placement,guideMaterial,i,ghostTint);
            }
        }
    }
}
