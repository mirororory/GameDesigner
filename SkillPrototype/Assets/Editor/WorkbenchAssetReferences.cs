using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed class WorkbenchAssetReference
    {
        internal string Label, Path;
        internal bool Exact;
        internal Action Navigate;
    }

    [InitializeOnLoad]
    internal static class WorkbenchAssetReferences
    {
        private static readonly Dictionary<string, string[]> forward = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> pending = new Queue<string>();
        private static bool started, invalidated;
        internal static bool Ready => started && !invalidated && pending.Count == 0;
        internal static event Action Changed;

        static WorkbenchAssetReferences()
        {
            WorkbenchAssetCatalog.ProjectChanged += () => { if (started) invalidated = true; };
            EditorApplication.update += Tick;
        }

        internal static void Request()
        {
            if (started) return;
            started = true;
            invalidated = true;
        }

        internal static void Invalidate() { if (started) invalidated = true; }

        internal static void Tick()
        {
            if (!started || Ready || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (invalidated)
            {
                invalidated = false;
                pending.Clear();
                forward.Clear();
                foreach (string path in AssetDatabase.GetAllAssetPaths())
                    if (path.StartsWith("Assets/", StringComparison.Ordinal) && !WorkbenchAssetCatalog.IsTransient(path) &&
                        !AssetDatabase.IsValidFolder(path)) pending.Enqueue(path);
            }
            double stop = EditorApplication.timeSinceStartup + .004;
            while (pending.Count > 0 && EditorApplication.timeSinceStartup <= stop)
            {
                string path = pending.Dequeue();
                forward[path] = AssetDatabase.GetDependencies(path, false);
            }
            if (Ready) Changed?.Invoke();
        }

        internal static IReadOnlyList<WorkbenchAssetReference> Incoming(string path, Object target, bool wholeFile = false)
        {
            var references = new List<WorkbenchAssetReference>();
            foreach (var relation in forward)
            {
                if (relation.Key == path || !relation.Value.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                bool exact = target && AssetDatabase.LoadMainAssetAtPath(relation.Key) is ScriptableObject owner && Contains(owner, target, path, false);
                references.Add(Reference(relation.Key, exact));
            }

            foreach (ScriptableObject source in WorkbenchDocumentStore.DirtySources())
            {
                string ownerPath = AssetDatabase.GetAssetPath(source);
                if (ownerPath == path || !Contains(WorkbenchDocumentStore.ExistingDraft(source), target, path, wholeFile)) continue;
                var reference = Reference(ownerPath, !wholeFile);
                reference.Label += "（工作台草稿）";
                references.Add(reference);
            }
            if (wholeFile)
            {
                foreach (Object owner in Resources.FindObjectsOfTypeAll<Object>())
                {
                    if (!owner || !EditorUtility.IsPersistent(owner) || !EditorUtility.IsDirty(owner)) continue;
                    string ownerPath = AssetDatabase.GetAssetPath(owner);
                    if (string.IsNullOrEmpty(ownerPath) || ownerPath == path || WorkbenchAssetCatalog.IsTransient(ownerPath) ||
                        references.Any(item => item.Path == ownerPath) || !Contains(owner, target, path, true)) continue;
                    var reference = Reference(ownerPath, false);
                    reference.Label += "（未保存）";
                    references.Add(reference);
                }
            }
            references.AddRange(CombatWorkbench.AssetManagerReferences(target, path, wholeFile));
            return references.OrderBy(reference => reference.Label, StringComparer.Ordinal).ToArray();
        }

        internal static IReadOnlyList<WorkbenchAssetReference> Outgoing(string path)
        {
            return forward.TryGetValue(path, out var paths)
                ? paths.Where(dependency => dependency != path).OrderBy(dependency => dependency).Select(dependency => Reference(dependency, false)).ToArray()
                : Array.Empty<WorkbenchAssetReference>();
        }

        private static WorkbenchAssetReference Reference(string path, bool exact) => new WorkbenchAssetReference
        {
            Label = path, Path = path, Exact = exact,
            Navigate = () => CombatWorkbench.OpenAssetFromManager(AssetDatabase.LoadMainAssetAtPath(path))
        };

        internal static bool Contains(Object owner, Object target, string path, bool wholeFile)
        {
            if (!owner) return false;
            using var serialized = new SerializedObject(owner);
            var property = serialized.GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                Object value = property.objectReferenceValue;
                if (value && (wholeFile ? AssetDatabase.GetAssetPath(value) == path : value == target)) return true;
            }
            return false;
        }
    }
}
