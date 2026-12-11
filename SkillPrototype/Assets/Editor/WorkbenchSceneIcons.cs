using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchSceneIcons
    {
        private const string SheetGuid = "d1fedce288dc457f94051add09ea2da3";
        private const float IconSize = 24f;
        private static Dictionary<string, Vector2[][]> paths;
        private static Vector3[] vertices = new Vector3[32];

        static WorkbenchSceneIcons() => EditorApplication.projectChanged += () => paths = null;

        // The editor-only SVG sheet contains stroked polylines and circles in 24-unit viewports.
        private static Dictionary<string, Vector2[][]> ReadSheet()
        {
            var sheet = new Dictionary<string, Vector2[][]>();
            var file = AssetDatabase.GUIDToAssetPath(SheetGuid);
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return sheet;
            var root = XDocument.Load(file).Root;
            foreach (var icon in root.Elements())
                sheet.Add((string)icon.Attribute("id"), icon.Elements().Select(ReadStroke).ToArray());
            return sheet;
        }

        private static Vector2[] ReadStroke(XElement element)
        {
            if (element.Name.LocalName == "circle")
            {
                var center = new Vector2((float)element.Attribute("cx"), (float)element.Attribute("cy"));
                float radius = (float)element.Attribute("r");
                var ring = new Vector2[25];
                for (int i = 0; i < ring.Length; i++)
                {
                    float angle = 2f * Mathf.PI * i / (ring.Length - 1);
                    ring[i] = center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
                return ring;
            }
            string[] pairs = ((string)element.Attribute("points")).Split(' ');
            var points = new Vector2[pairs.Length];
            for (int i = 0; i < pairs.Length; i++)
            {
                var xy = pairs[i].Split(',');
                points[i] = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
            }
            return points;
        }

        internal static void Draw(Rect rect, string id, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            paths ??= ReadSheet();
            if (!paths.TryGetValue(id, out var strokes)) return;
            float scale = Mathf.Min(rect.width, rect.height) / IconSize;
            Vector2 origin = rect.center - Vector2.one * (IconSize * .5f * scale);
            Handles.BeginGUI();
            try
            {
                using var ink = new Handles.DrawingScope(color);
                foreach (var stroke in strokes)
                {
                    if (vertices.Length < stroke.Length) vertices = new Vector3[stroke.Length];
                    for (int i = 0; i < stroke.Length; i++) vertices[i] = origin + stroke[i] * scale;
                    Handles.DrawAAPolyLine(1.8f * scale, stroke.Length, vertices);
                }
            }
            finally { Handles.EndGUI(); }
        }
    }
}
