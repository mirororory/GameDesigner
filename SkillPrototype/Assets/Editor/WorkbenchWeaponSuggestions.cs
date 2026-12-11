using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchWeaponSuggestions
    {
        internal static WeaponMarkers Estimate(GameObject model)
        {
            var samples = new List<Vector3>();
            var root = model.transform.worldToLocalMatrix;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                AddMesh(filter.sharedMesh, root * filter.transform.localToWorldMatrix, samples);
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                AddMesh(skin.sharedMesh, root * skin.transform.localToWorldMatrix, samples);
            if (samples.Count == 0) throw new ArgumentException("模型缺少可分析的网格");
            var center = Vector3.zero;
            foreach (var p in samples) center += p;
            center /= samples.Count;
            var axis = Vector3.right;
            float max = 0f;
            foreach (var p in samples)
                if ((p-center).sqrMagnitude > max) { axis = p-center; max = axis.sqrMagnitude; }
            if (max < .000001f) throw new ArgumentException("模型几何过小，无法推断握点");
            // Power iteration on the mesh covariance yields its long axis even for rotated imports.
            for (int i = 0; i < 16; i++)
            {
                Vector3 next = Vector3.zero;
                foreach (var p in samples) { var d = p-center; next += d * Vector3.Dot(d,axis); }
                axis = next.normalized;
            }
            float min = float.PositiveInfinity, end = float.NegativeInfinity;
            foreach (var p in samples)
            {
                float t = Vector3.Dot(p-center,axis); min = Mathf.Min(min,t); end = Mathf.Max(end,t);
            }
            Vector3 hilt = center + axis*min, tip = center + axis*end;
            if (hilt.sqrMagnitude > tip.sqrMagnitude) (hilt,tip) = (tip,hilt);
            var forward = (tip-hilt).normalized;
            var up = Vector3.ProjectOnPlane(Vector3.up,forward);
            if (up.sqrMagnitude < .01f) up = Vector3.ProjectOnPlane(Vector3.forward,forward);
            return new WeaponMarkers { Enabled=true, Tip=tip, PrimaryGrip=Vector3.Lerp(hilt,tip,.16f),
                SupportGrip=Vector3.Lerp(hilt,tip,.06f), Guard=Vector3.Lerp(hilt,tip,.25f),
                EdgeDirection=Vector3.Cross(up,forward).normalized, UpDirection=up.normalized };
        }
        private static void AddMesh(Mesh mesh, Matrix4x4 local, List<Vector3> points)
        {
            if (!mesh) return;
            // Bounds also work on imported meshes with read/write disabled.
            var b = mesh.bounds;
            for (int i=0;i<8;i++)
            {
                var p = new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);
                points.Add(local.MultiplyPoint3x4(p));
            }
        }
    }
}
