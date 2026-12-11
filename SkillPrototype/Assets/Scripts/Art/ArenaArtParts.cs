using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.SceneManagement;
#endif

namespace BladeLab
{
    // A small mesh and material library shared by the two runtime-built characters.
    internal sealed class ArenaArtParts
    {
        private readonly List<Object> owned = new List<Object>();
        private readonly Mesh bevelBox;
        private readonly Mesh round;
        private readonly Mesh cylinder;

        public ArenaArtParts()
        {
            Vector2[] corners =
            {
                new Vector2(-0.36f, 0.5f), new Vector2(0.36f, 0.5f),
                new Vector2(0.5f, 0.36f), new Vector2(0.5f, -0.36f),
                new Vector2(0.36f, -0.5f), new Vector2(-0.36f, -0.5f),
                new Vector2(-0.5f, -0.36f), new Vector2(-0.5f, 0.36f)
            };
            bevelBox = Profile("Beveled block", corners, new[]
            {
                new Vector2(-0.5f, 0.79f), new Vector2(-0.39f, 1f),
                new Vector2(0.39f, 1f), new Vector2(0.5f, 0.79f)
            });
            var circle = new Vector2[12];
            for (int i = 0; i < circle.Length; i++)
            {
                float radians = i * 2f * Mathf.PI / circle.Length;
                circle[i] = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * 0.5f;
            }
            round = Profile("Faceted round", circle, new[]
            {
                new Vector2(-0.5f, 0.38f), new Vector2(-0.37f, 0.74f),
                new Vector2(-0.13f, 1f), new Vector2(0.20f, 0.97f),
                new Vector2(0.42f, 0.72f), new Vector2(0.5f, 0.39f)
            });
            cylinder = Profile("Beveled cylinder", circle, new[]
            {
                new Vector2(-0.5f, 0.90f), new Vector2(-0.38f, 1f),
                new Vector2(0.38f, 1f), new Vector2(0.5f, 0.90f)
            });
        }

        public static Transform Pivot(Transform parent, string name, Vector3 position)
        {
            Transform pivot = Child(parent, name).transform;
            pivot.localPosition = position;
            return pivot;
        }

        internal static GameObject Child(Transform parent, string name)
        {
#if UNITY_EDITOR
            HideFlags flags = parent.gameObject.hideFlags;
            if ((flags & HideFlags.DontSaveInEditor) != 0)
            {
                GameObject child = EditorUtility.CreateGameObjectWithHideFlags(name, flags);
                if (child.scene != parent.gameObject.scene)
                    SceneManager.MoveGameObjectToScene(child, parent.gameObject.scene);
                child.transform.SetParent(parent, false);
                return child;
            }
#endif
            var instance = new GameObject(name);
            instance.transform.SetParent(parent, false);
            return instance;
        }

        internal static void DestroyOwned(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        public Material Surface(string name, Color color, float gloss = 0.12f)
        {
            var material = new Material(Shader.Find("Standard"))
            {
                name = name,
                color = color
            };
            material.SetFloat("_Glossiness", gloss);
            owned.Add(material);
            return material;
        }

        public Material RibbonMaterial()
        {
            var material = new Material(Shader.Find("Sprites/Default")) { name = "Sword sweep" };
            owned.Add(material);
            return material;
        }

        public Material MotionTraceMaterial()
        {
            var material = new Material(Resources.Load<Shader>("MotionTrace")) { name = "Motion trace" };
            owned.Add(material);
            return material;
        }

        public MeshRenderer Block(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            return Part(parent, name, bevelBox, position, size, material);
        }

        public MeshRenderer Round(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            return Part(parent, name, round, position, size, material);
        }

        public MeshRenderer Cylinder(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            return Part(parent, name, cylinder, position, size, material);
        }

        public MeshRenderer Part(Transform parent, string name, Mesh mesh, Vector3 position, Vector3 size, Material material)
        {
            Transform item = Pivot(parent, name, position);
            item.localScale = size;
            item.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        public Mesh MakeMesh(string name)
        {
            var mesh = new Mesh { name = name };
            owned.Add(mesh);
            return mesh;
        }

        public void Release()
        {
            foreach (Object asset in owned)
                DestroyOwned(asset);
            owned.Clear();
        }

        private Mesh Profile(string name, Vector2[] rim, Vector2[] profile)
        {
            int rings = profile.Length;
            int sides = rim.Length;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 Point(int ring, int side)
            {
                Vector2 point = rim[side] * profile[ring].y;
                return new Vector3(point.x, profile[ring].x, point.y);
            }

            // A separate normal for each panel keeps the beveled facets visible.
            for (int side = 0; side < sides; side++)
            {
                int next = (side + 1) % sides;
                for (int ring = 0; ring < rings - 1; ring++)
                {
                    int start = vertices.Count;
                    vertices.Add(Point(ring, side));
                    vertices.Add(Point(ring, next));
                    vertices.Add(Point(ring + 1, side));
                    vertices.Add(Point(ring + 1, next));
                    triangles.AddRange(new[] { start, start + 1, start + 2, start + 2, start + 1, start + 3 });
                }
            }

            int bottom = vertices.Count;
            for (int side = 0; side < sides; side++)
                vertices.Add(Point(0, side));
            int top = vertices.Count;
            for (int side = 0; side < sides; side++)
                vertices.Add(Point(rings - 1, side));
            for (int side = 1; side < sides - 1; side++)
            {
                triangles.AddRange(new[] { bottom, bottom + side + 1, bottom + side });
                triangles.AddRange(new[] { top, top + side, top + side + 1 });
            }

            Mesh mesh = MakeMesh(name);
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
