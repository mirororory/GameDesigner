using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    [Serializable]
    internal sealed class EnemyVariantJob
    {
        public string DisplayName, Layout, SpawnId;
        public List<EnemyVariantCopy> Copies = new List<EnemyVariantCopy>();
        public List<EnemyVariantReference> References = new List<EnemyVariantReference>();
    }

    [Serializable]
    internal sealed class EnemyVariantCopy
    {
        public string Original, Path, CreatedGuid;
    }

    [Serializable]
    internal sealed class EnemyVariantReference
    {
        public string Owner, Property, Original, Replacement;
    }

    [FilePath("Library/BladeLab/EnemyVariantTransaction.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class EnemyVariantTransaction : ScriptableSingleton<EnemyVariantTransaction>
    {
        [SerializeReference] private EnemyVariantJob active;
        internal EnemyVariantJob Active => active;

        internal static string Id(Object asset) => asset ? GlobalObjectId.GetGlobalObjectIdSlow(asset).ToString() : "";

        internal static Object Resolve(string id) => !string.IsNullOrEmpty(id) && GlobalObjectId.TryParse(id, out var globalId)
            ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalId) : null;

        internal static bool PathIsOccupied(string path) => File.Exists(path) || Directory.Exists(path) ||
            !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));

        internal static void ValidatePlan(EnemyVariantJob job)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EnemyVariantCopy copy in job.Copies)
            {
                string folder = Path.GetDirectoryName(copy.Path)?.Replace('\\', '/');
                string name = Path.GetFileName(copy.Path);
                if (!copy.Path.StartsWith("Assets/", StringComparison.Ordinal) || copy.Path.Contains('\\') ||
                    copy.Path.Split('/').Any(segment => segment == "." || segment == "..") ||
                    !AssetDatabase.IsValidFolder(folder) || string.IsNullOrWhiteSpace(name) ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    PathIsOccupied(copy.Path))
                    throw new InvalidOperationException("请使用 Assets 中有效且没有重名的路径：" + copy.Path);
                if (!paths.Add(copy.Path))
                    throw new InvalidOperationException("多个副本目标重名：" + copy.Path);
                if (!Resolve(copy.Original))
                    throw new InvalidOperationException("找不到待复制的源资产：" + copy.Path);
            }
            if (!job.Copies[0].Path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("原型路径须以 .asset 结尾。");
            foreach (EnemyVariantReference link in job.References)
                if (!string.IsNullOrEmpty(link.Replacement) && !Resolve(link.Replacement))
                    throw new InvalidOperationException("替换资产已断开：" + link.Property);
            CheckBinding(job, null);
        }

        internal void Begin(EnemyVariantJob job)
        {
            if (active != null) throw new InvalidOperationException("请先完成或清理上一次变体创建。");
            ValidatePlan(job);
            active = job;
            Save(true);
        }

        internal EnemyArchetype Complete(Action<EnemyArchetype> bind = null)
        {
            EnemyVariantJob job = active;
            var copies = new Dictionary<string, Object>(StringComparer.Ordinal);
            for (int i = 0; i < job.Copies.Count; i++)
            {
                EnemyVariantCopy copy = job.Copies[i];
                if (!string.IsNullOrEmpty(copy.CreatedGuid))
                {
                    string path = AssetDatabase.GUIDToAssetPath(copy.CreatedGuid);
                    Object existing = AssetDatabase.LoadMainAssetAtPath(path);
                    if (!existing) throw new InvalidOperationException("本次创建的副本已经丢失：" + copy.Path);
                    copies.Add(copy.Original, existing);
                    continue;
                }
                Object original = Resolve(copy.Original);
                if (!original) throw new InvalidOperationException("待复制的源资产已丢失：" + copy.Path);
                if (PathIsOccupied(copy.Path)) throw new InvalidOperationException("目标路径已被占用：" + copy.Path);
                if (i == 0)
                {
                    var draft = WorkbenchDocumentStore.Edit((EnemyArchetype)original);
                    var variant = Instantiate(draft);
                    variant.hideFlags = HideFlags.None;
                    variant.name = Path.GetFileNameWithoutExtension(copy.Path);
                    variant.DisplayName = job.DisplayName;
                    AssetDatabase.CreateAsset(variant, copy.Path);
                }
                else if (original is AnimationClip clip && !AssetDatabase.IsMainAsset(clip))
                {
                    var variant = Instantiate(clip);
                    variant.name = clip.name;
                    AssetDatabase.CreateAsset(variant, copy.Path);
                }
                else if (original is ScriptableObject source && WorkbenchDocumentStore.IsDirty(source) &&
                    (source is WeaponActionSet || source is SlashDefinition || source is WorkbenchGraph))
                {
                    var variant = Instantiate(WorkbenchDocumentStore.Edit(source));
                    variant.hideFlags = HideFlags.None;
                    variant.name = Path.GetFileNameWithoutExtension(copy.Path);
                    AssetDatabase.CreateAsset(variant, copy.Path);
                }
                else if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(original), copy.Path))
                    throw new IOException("无法复制资产：" + copy.Path);

                copy.CreatedGuid = AssetDatabase.AssetPathToGUID(copy.Path);
                Save(true);
                Object created = AssetDatabase.LoadMainAssetAtPath(copy.Path);
                if (!created || string.IsNullOrEmpty(copy.CreatedGuid))
                    throw new IOException("Unity 无法导入副本：" + copy.Path);
                copies.Add(copy.Original, created);
            }
            foreach (var links in job.References.GroupBy(reference => reference.Owner))
            {
                var data = new SerializedObject(copies[links.Key]);
                foreach (EnemyVariantReference link in links)
                {
                    Object replacement = string.IsNullOrEmpty(link.Replacement) ? copies[link.Original] : Resolve(link.Replacement);
                    SerializedProperty property = data.FindProperty(link.Property);
                    if (!replacement || property == null || (property.objectReferenceValue != replacement &&
                        Id(property.objectReferenceValue) != link.Original))
                        throw new InvalidOperationException("重连失败，来源已变更或替换资产丢失：" + link.Property);
                    property.objectReferenceValue = replacement;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data.targetObject);
                AssetDatabase.SaveAssetIfDirty(data.targetObject);
            }
            var enemy = (EnemyArchetype)copies[job.Copies[0].Original];
            if (!enemy.Validate(out string failure)) throw new InvalidOperationException(failure);
            CheckBinding(job, enemy);
            if (string.IsNullOrEmpty(job.SpawnId)) bind?.Invoke(enemy);
            EditorGUIUtility.PingObject(enemy);
            active = null;
            Save(true);
            return enemy;
        }

        private static void CheckBinding(EnemyVariantJob job, EnemyArchetype replacement)
        {
            if (string.IsNullOrEmpty(job.SpawnId)) return;
            var source = Resolve(job.Layout) as LevelLayout;
            LevelLayout layout = WorkbenchDocumentStore.Edit(source);
            LevelElement[] elements = layout ? layout.Data?.Elements : null;
            int index = elements == null ? -1 : Array.FindIndex(elements, e => e.Id == job.SpawnId);
            if (index < 0 || elements[index].Kind != LevelElementKind.EnemySpawn)
                throw new InvalidOperationException("原出生点已被删除，变体尚未绑定。");
            LevelElement spawn = elements[index];
            if (replacement && spawn.Enemy == replacement) return;
            if (Id(spawn.Enemy) != job.Copies[0].Original)
                throw new InvalidOperationException("出生点已改绑，变体尚未绑定。");
            if (!replacement) return;
            var next = layout.Data.Copy();
            spawn.Enemy = replacement;
            spawn.EnemyKind = replacement.Kind;
            next.Elements[index] = spawn;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(layout, "绑定敌人变体");
            layout.Data = next;
            EditorUtility.SetDirty(layout);
            WorkbenchDocumentStore.Persist();
            WorkbenchDocumentStore.Notify();
            SceneView.RepaintAll();
        }

        internal string Clean()
        {
            var created = new HashSet<string>(active.Copies
                .Where(copy => !string.IsNullOrEmpty(copy.CreatedGuid))
                .Select(copy => AssetDatabase.GUIDToAssetPath(copy.CreatedGuid)).Where(path => !string.IsNullOrEmpty(path)),
                StringComparer.Ordinal);
            var retained = new HashSet<string>(StringComparer.Ordinal);
            if (created.Count > 0)
            {
                foreach (string path in AssetDatabase.GetAllAssetPaths())
                {
                    if (created.Contains(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                        AssetDatabase.IsValidFolder(path)) continue;
                    foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                        if (created.Contains(dependency)) retained.Add(dependency);
                }
                var unsaved = WorkbenchDocumentStore.DirtySources().Select(asset => (Object)WorkbenchDocumentStore.Edit(asset));
                var scene = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (Object obj in EditorUtility.CollectDependencies(unsaved.Concat(scene).ToArray()))
                {
                    string path = AssetDatabase.GetAssetPath(obj);
                    if (created.Contains(path)) retained.Add(path);
                }
                bool deleted;
                do
                {
                    deleted = false;
                    var referenced = new HashSet<string>(created.SelectMany(path => AssetDatabase.GetDependencies(path, false)
                        .Where(dependency => dependency != path)), StringComparer.Ordinal);
                    foreach (string path in created.Except(retained).Where(path => !referenced.Contains(path)).ToArray())
                    {
                        if (AssetDatabase.DeleteAsset(path))
                        {
                            created.Remove(path);
                            deleted = true;
                        }
                        else retained.Add(path);
                    }
                } while (deleted);
                retained.UnionWith(created);
            }
            active = null;
            Save(true);
            return retained.Count > 0 ? "下列副本因存在外部引用或删除失败而保留：" + string.Join("、", retained) : null;
        }
    }
}
