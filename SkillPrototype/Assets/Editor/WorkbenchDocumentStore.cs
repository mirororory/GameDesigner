using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    // Asset references in edit copies always point back to persistent source assets.
    [InitializeOnLoad]
    internal static class WorkbenchDocumentStore
    {
        [Serializable] internal sealed class Snapshot
        {
            public string guid, baseline, content;
        }
        [Serializable] private sealed class Saved { public Snapshot[] entries; }
        private sealed class Document
        {
            internal ScriptableObject source, draft;
            internal string guid, baseline;
            internal bool Dirty => baseline != EditorJsonUtility.ToJson(draft);
        }

        private const string Cache = "BladeLab.GraphDocuments.1";
        private static readonly Dictionary<string, Document> documents = new Dictionary<string, Document>();
        internal static event Action Changed;
        static WorkbenchDocumentStore()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Persist;
            EditorApplication.quitting += Persist;
            EditorApplication.playModeStateChanged += state => { if (state == PlayModeStateChange.ExitingEditMode) Persist(); };
            Undo.undoRedoPerformed += Notify;
            string json = SessionState.GetString(Cache, "");
            if (json.Length == 0 && File.Exists(CachePath))
            {
                try { json=File.ReadAllText(CachePath); }
                catch (IOException e) { Debug.LogWarning(e.Message); }
            }
            if (json.Length == 0) return;
            foreach (var item in JsonUtility.FromJson<Saved>(json).entries ?? Array.Empty<Snapshot>())
            {
                var source = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(item.guid));
                if (!source) continue;
                var doc = Add(source, item.guid);
                EditorJsonUtility.FromJsonOverwrite(item.content, doc.draft);
                doc.baseline = item.baseline;
            }
        }

        private static Document Add(ScriptableObject source, string guid)
        {
            var draft = UnityEngine.Object.Instantiate(source);
            draft.name = source.name;
            draft.hideFlags = HideFlags.HideAndDontSave;
            var doc = new Document { source = source, draft = draft, guid = guid, baseline = EditorJsonUtility.ToJson(draft) };
            documents.Add(guid, doc);
            return doc;
        }
        internal static T Edit<T>(T asset) where T : ScriptableObject
        {
            if (!asset || !EditorUtility.IsPersistent(asset)) return asset;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            if (!documents.TryGetValue(guid, out var doc)) doc = Add(asset, guid);
            return (T)doc.draft;
        }
        internal static T Source<T>(T draft) where T : ScriptableObject =>
            documents.Values.FirstOrDefault(d => d.draft == draft)?.source as T ?? draft;
        internal static T ExistingDraft<T>(T source) where T : ScriptableObject =>
            source && documents.TryGetValue(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), out var doc)
                ? doc.draft as T : null;
        internal static bool Dirty => documents.Values.Any(d => d.Dirty);
        internal static bool IsDirty(ScriptableObject source) => source &&
            documents.TryGetValue(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), out var document) && document.Dirty;
        internal static ScriptableObject[] DirtySources() => documents.Values.Where(d => d.Dirty).Select(d => d.source).ToArray();
        internal static void RefreshCleanSource(ScriptableObject source)
        {
            if (!source || !documents.TryGetValue(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), out var document) || document.Dirty) return;
            ReloadSource(source);
        }
        internal static void ReloadSource(ScriptableObject source)
        {
            if (!source || !documents.TryGetValue(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), out var document)) return;
            var flags = document.draft.hideFlags;
            EditorUtility.CopySerialized(source, document.draft);
            document.draft.hideFlags = flags;
            document.baseline = EditorJsonUtility.ToJson(document.draft);
        }
        internal static void Notify() { Changed?.Invoke(); }
        internal static void Discard(ScriptableObject source)
        {
            var draft = ExistingDraft(source);
            if (!draft) return;
            Undo.ClearUndo(draft);
            ReloadSource(source);
            Persist();
            Notify();
        }
        private static string Disk(Document doc)
        {
            var clone = UnityEngine.Object.Instantiate(doc.source);
            clone.name = doc.source.name;
            clone.hideFlags = HideFlags.HideAndDontSave;
            try { return EditorJsonUtility.ToJson(clone); }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }
        internal static bool ValidateAll(out string error)
        {
            if(!MagicDocuments.ValidateDrafts(out error))return false;
            foreach (var doc in documents.Values.Where(d => d.Dirty))
            {
                if (!doc.source || doc.baseline != Disk(doc)) { error = "项目版本已改变，请先比较或重新载入：" + doc.draft.name; return false; }
                if (doc.draft is WorkbenchGraph graph && !graph.Validate(out error)) return false;
                if (doc.draft is LevelLayout level)
                {
                    var errors = LevelLayoutDraft.Validate(level.Data);
                    if (errors.Length > 0) { error = string.Join("\n", errors); return false; }
                }
            }
            var modified = documents.Values.Where(d=>d.Dirty).Select(d=>d.source).ToArray();
            if(modified.Any(d=>d is WorkbenchGraph || d is SkillDefinition))
            {
                foreach(string guid in WorkbenchAssetCatalog.FindActive("t:SkillDefinition"))
                {
                    var source=AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if(!source) continue;
                    var skill=documents.TryGetValue(guid,out var sd) ? (SkillDefinition)sd.draft : source;
                    if(!modified.Contains(source) && !modified.Contains(skill.Flow)) continue;
                    var check=UnityEngine.Object.Instantiate(skill);
                    try
                    {
                        string flowGuid=skill.Flow ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(skill.Flow)) : null;
                        if(!string.IsNullOrEmpty(flowGuid) && documents.TryGetValue(flowGuid,out var flow)) check.Flow=(WorkbenchGraph)flow.draft;
                        if(!check.Validate(out error)) {error=source.name+"："+error;return false;}
                    }
                    finally { UnityEngine.Object.DestroyImmediate(check); }
                }
            }
            error = null;
            return true;
        }
        internal static bool SaveAll(out string error)
        {
            if (!ValidateAll(out error)) return false;
            return SaveDocuments(documents.Values.Where(d => d.Dirty).ToArray(), out error);
        }
        internal static bool SaveDocument(ScriptableObject source, out string error)
        {
            error = null;
            if (!IsDirty(source)) return true;
            if(source is MagicAsset or SkillStatusDefinition && !MagicDocuments.ValidateDrafts(out error))return false;
            var doc = documents[AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source))];
            if (doc.baseline != Disk(doc)) { error = "项目版本已改变，请先比较或重新载入：" + doc.draft.name; return false; }
            if (doc.draft is LevelLayout level)
            {
                var errors = LevelLayoutDraft.Validate(level.Data);
                if (errors.Length > 0) { error = string.Join("\n", errors); return false; }
            }
            return SaveDocuments(new[] { doc }, out error);
        }
        private static bool SaveDocuments(Document[] changes, out string error)
        {
            error = null;
            var originals = changes.Select(d => EditorJsonUtility.ToJson(d.source)).ToArray();
            try
            {
                foreach (var doc in changes)
                {
                    Undo.RecordObject(doc.source, "保存制作草稿");
                    var flags = doc.source.hideFlags;
                    try { EditorUtility.CopySerialized(doc.draft, doc.source); }
                    finally { doc.source.hideFlags = flags; }
                    EditorUtility.SetDirty(doc.source);
                }
                foreach (var doc in changes) AssetDatabase.SaveAssetIfDirty(doc.source);
            }
            catch (Exception e)
            {
                for (int i = 0; i < changes.Length; i++)
                {
                    EditorJsonUtility.FromJsonOverwrite(originals[i], changes[i].source);
                    EditorUtility.SetDirty(changes[i].source);
                    AssetDatabase.SaveAssetIfDirty(changes[i].source);
                }
                error = e.Message;
                return false;
            }
            foreach (var doc in changes) doc.baseline = EditorJsonUtility.ToJson(doc.draft);
            Persist(); Notify();
            return true;
        }
        internal static Snapshot[] Snapshots() => documents.Values.Where(d => d.Dirty)
            .Select(d => new Snapshot { guid = d.guid, baseline = d.baseline, content = EditorJsonUtility.ToJson(d.draft) }).ToArray();
        private const string CachePath = "Library/BladeLabWorkbenchDrafts.json";
        internal static void Persist()
        {
            string json=JsonUtility.ToJson(new Saved { entries=Snapshots() });
            SessionState.SetString(Cache,json);
            try
            {
                File.WriteAllText(CachePath+".tmp",json);
                if(File.Exists(CachePath)) File.Replace(CachePath+".tmp",CachePath,null);
                else File.Move(CachePath+".tmp",CachePath);
            }
            catch(IOException e){ Debug.LogWarning("工作台草稿缓存："+e.Message); }
        }
    }
}
