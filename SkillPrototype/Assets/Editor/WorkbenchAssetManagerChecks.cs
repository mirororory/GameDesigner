using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BladeLab.Editor
{
    public static class WorkbenchAssetManagerChecks
    {
        public static void RunGraphics()
        {
            RunBrowserPreview();
            CombatWorkbench.VerifyAssetEditing();
        }

        public static void RunBrowserPreview() => WorkbenchAssetManagerWindow.VerifySurface();
        public static void RunFilterPopup() => WorkbenchAssetManagerWindow.VerifyFilterPopup();

        public static void RunRegression()
        {
            Run();
            CombatWorkbench.VerifyAssetExtensions();
            WorkbenchContentWorkflowChecks.Run();
        }

        public static void Run()
        {
            string id = Guid.NewGuid().ToString("N");
            string external = Path.Combine(Path.GetTempPath(), "BladeLabAssetManager-" + id);
            string root = "Assets/TempAssetManagerCheck-" + id;
            var local = WorkbenchLocalAssetStore.instance;
            var settings = WorkbenchProjectAssetStore.instance;
            var priorMoves = local.lastMoves.ToArray();
            string ownerPath = root + "/Layout.asset";
            string graphPath = root + "/Clips.asset";
            string importedGuid = null;
            try
            {
                Directory.CreateDirectory(external);
                WorkbenchAssetOrganization.EnsureFolder(root);
                string file = Path.Combine(external, "Test tone.wav");
                WriteWave(file);
                string original = WorkbenchExternalAssets.Fingerprint(file);
                var disk = WorkbenchExternalAssets.LooseFile(file);
                Check(disk.External && disk.Type == "声音" && WorkbenchExternalAssets.ImportStatus(disk) == "尚未入库", "Staged file classification and initial status");
                Check(!AssetDatabase.LoadMainAssetAtPath(root + "/Test tone.wav"), "Reading the external file does not import it");
                var audio = WorkbenchExternalAssets.Import(disk, root, false, out bool reused) as AudioClip;
                Check(audio && !reused, "Manual import produced a Unity AudioClip");
                importedGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(audio));
                Check(WorkbenchExternalAssets.Import(disk, root, false, out reused) == audio && reused, "Content duplicate resolves the same Unity asset");
                Check(WorkbenchExternalAssets.Fingerprint(file) == original && WorkbenchExternalAssets.ImportStatus(disk) == "已入库", "Source stays unchanged and the import is linked");
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(4));
                Check(WorkbenchExternalAssets.ImportStatus(WorkbenchExternalAssets.LooseFile(file)) == "源已变更", "Updated source is indicated independently of its imported snapshot");

                var graph = ScriptableObject.CreateInstance<WorkbenchGraph>();
                var a = new AnimationClip { name = "Animation Alpha" };
                var b = new AnimationClip { name = "Animation Beta" };
                AssetDatabase.CreateAsset(graph, graphPath);
                AssetDatabase.AddObjectToAsset(a, graph);
                AssetDatabase.AddObjectToAsset(b, graph);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(graphPath);
                var clips = WorkbenchAssetCatalog.ProjectItems.Where(item => item.Path == graphPath && item.Asset is AnimationClip).ToArray();
                Check(clips.Length == 2 && clips.Select(item => item.Id).Distinct().Count() == 2, "Sub-assets have independent identities");
                const string practiceScene = "Assets/Scenes/Practice.unity";
                var scenes = WorkbenchAssetCatalog.ProjectItems.Where(item => item.Path == practiceScene).ToArray();
                Check(scenes.Length == 1 && scenes[0].Asset is SceneAsset, "Scenes are indexed once without loading scene objects");
                WorkbenchAssetOrganization.EditNotes(new[] { clips[0] }, note => { note.tags = new[] { "近战", "Test Tag" }; note.archived = true; });
                var search = new WorkbenchAssetSearch("name:\"Animation Alpha\" path:Clips tag:\"test tag\" type:动作");
                Check(WorkbenchAssetOrganization.Note(clips[0].Id).archived && search.Matches(clips[0], WorkbenchAssetOrganization.Tags(clips[0].Id)),
                    "Archive preserves object identity and tags support compound search");
                Check(!search.Matches(clips[1], WorkbenchAssetOrganization.Tags(clips[1].Id)), "Catalog query distinguishes sibling clips");

                string oldPath = AssetDatabase.GetAssetPath(audio);
                var owner = ScriptableObject.CreateInstance<LevelLayout>();
                owner.AmbientClip = audio;
                AssetDatabase.CreateAsset(owner, ownerPath);
                AssetDatabase.SaveAssets();
                CheckReferencesReady();
                Check(WorkbenchAssetReferences.Incoming(oldPath, audio).Any(reference => reference.Path == ownerPath && reference.Exact), "Find exact serialized level reference");
                Check(!string.IsNullOrEmpty(WorkbenchAssetOrganization.RecycleBlock(oldPath)), "Live project reference blocks recycle");
                string movedPath = root + "/Renamed.wav";
                var rename = WorkbenchAssetOrganization.PlanMove(oldPath, movedPath);
                WorkbenchAssetOrganization.Execute(new[] { rename }, false);
                Check(AssetDatabase.GUIDToAssetPath(importedGuid) == movedPath && AssetDatabase.GetAssetPath(owner.AmbientClip) == movedPath,
                    "Moving a referenced file preserves its GUID and serialized reference");
                WorkbenchAssetOrganization.Restore(rename, oldPath, false);
                Check(AssetDatabase.GUIDToAssetPath(importedGuid) == oldPath, "Previously moved file can be restored");

                owner.AmbientClip = null;
                EditorUtility.SetDirty(owner);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(ownerPath);
                CheckReferencesReady();
                var draft = WorkbenchDocumentStore.Edit(owner);
                draft.AmbientClip = audio;
                Check(WorkbenchAssetReferences.Incoming(oldPath, audio).Any(reference => reference.Label.Contains("工作台草稿")), "Unsaved level reference appears in impact results");
                Check(!string.IsNullOrEmpty(WorkbenchAssetOrganization.RecycleBlock(oldPath)), "Draft reference blocks recycle");
                draft.AmbientClip = null;
                if (WorkbenchAssetOrganization.DirtyScene()) throw new InvalidOperationException("Fixture requires a saved editor scene.");
                var recycle = WorkbenchAssetOrganization.PlanMove(oldPath, WorkbenchAssetOrganization.RecycleTarget(oldPath), true);
                WorkbenchAssetOrganization.Execute(new[] { recycle }, true);
                Check(WorkbenchAssetOrganization.Trash.Any(move => move.guid == importedGuid) &&
                    !WorkbenchAssetCatalog.ProjectItems.Any(item => item.Path == recycle.target) && !WorkbenchAssetCatalog.IsUsable(audio),
                    "Recycle preserves GUID and excludes the object from catalog and authoring targets");
                File.Copy(file, oldPath);
                AssetDatabase.ImportAsset(oldPath);
                bool blocked = false;
                try { WorkbenchAssetOrganization.Restore(recycle, oldPath, true); }
                catch (IOException) { blocked = true; }
                Check(blocked, "Restore refuses to overwrite an occupied path");
                string alternate = root + "/Recovered.wav";
                WorkbenchAssetOrganization.Restore(recycle, alternate, true);
                Check(AssetDatabase.GUIDToAssetPath(importedGuid) == alternate && !WorkbenchAssetOrganization.Trash.Any(move => move.guid == importedGuid),
                    "Restore to a different location keeps the original identity");
                CheckExternalLibraries(external);

                var data = Enumerable.Range(0, 5000).Select(index => new WorkbenchAssetItem
                    { Name = "Asset " + index, Path = "Folder/" + index, Type = index % 2 == 0 ? "动作" : "模型" }).ToArray();
                var query = new WorkbenchAssetSearch("type:动作 path:Folder tag:近战");
                var tags = new[] { "近战" };
                var timer = Stopwatch.StartNew();
                int matching = data.Count(item => query.Matches(item, tags));
                timer.Stop();
                Check(matching == 2500, "Five-thousand-entry in-memory search returned the expected count");
                Debug.Log($"WORKBENCH ASSET MANAGER VERIFIED | 5000 indexed query entries: {timer.Elapsed.TotalMilliseconds:F1} ms");
            }
            finally
            {
                if (!string.IsNullOrEmpty(importedGuid))
                {
                    string current = AssetDatabase.GUIDToAssetPath(importedGuid);
                    if (WorkbenchAssetCatalog.InFolder(current, WorkbenchAssetCatalog.TrashRoot)) AssetDatabase.DeleteAsset(current);
                    settings.trash.RemoveAll(move => move.guid == importedGuid);
                    local.imports.RemoveAll(link => link.guid == importedGuid);
                }
                string graphGuid = AssetDatabase.AssetPathToGUID(graphPath);
                if (!string.IsNullOrEmpty(graphGuid)) settings.notes.RemoveAll(note => note.id.Contains(graphGuid));
                local.lastMoves.Clear();
                local.lastMoves.AddRange(priorMoves);
                local.Persist();
                settings.Persist();
                if (AssetDatabase.IsValidFolder(root)) AssetDatabase.DeleteAsset(root);
                string expected = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "BladeLabAssetManager-" + id);
                if (Path.GetFullPath(external) == expected && File.Exists(Path.Combine(external, "Test tone.wav")))
                    File.Delete(Path.Combine(external, "Test tone.wav"));
                if (Directory.Exists(expected)) Directory.Delete(expected);
            }
        }

        private static void CheckExternalLibraries(string fixture)
        {
            string first = Path.Combine(fixture, "First"), second = Path.Combine(fixture, "Second"), offline = Path.Combine(fixture, "Offline");
            string name = "Model.obj";
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            File.WriteAllText(Path.Combine(first, name), "o First\n");
            File.WriteAllText(Path.Combine(second, name), "o Second\n");
            var local = WorkbenchLocalAssetStore.instance;
            try
            {
                WorkbenchExternalAssets.Start();
                WorkbenchExternalAssets.AddLibrary(first);
                WorkbenchExternalAssets.AddLibrary(second);
                string firstId = local.libraries.Single(item => item.root == first).id;
                string secondId = local.libraries.Single(item => item.root == second).id;
                WaitFor(() => WorkbenchExternalAssets.Items.Count(item => item.Library == firstId || item.Library == secondId) == 2);
                var old = WorkbenchExternalAssets.Items.Single(item => item.Library == firstId);
                Check(old.Id != WorkbenchExternalAssets.Items.Single(item => item.Library == secondId).Id,
                    "Same name in two connected external libraries has independent identity");
                WorkbenchAssetOrganization.EditNotes(new[] { old }, note => { note.tags = new[] { "待处理" }; note.hidden = true; });
                Directory.Move(first, offline);
                WorkbenchExternalAssets.Refresh(firstId);
                WaitFor(() => WorkbenchExternalAssets.LibraryStatus(firstId) == "离线");
                Check(WorkbenchExternalAssets.Items.Any(item => item.Id == old.Id) && old.FilePath == null,
                    "Offline library retains its index and marks the file unavailable");
                Directory.Move(offline, first);
                string renamed = Path.Combine(first, "Changed.obj");
                File.Move(Path.Combine(first, name), renamed);
                WorkbenchExternalAssets.Refresh(firstId);
                WaitFor(() => WorkbenchExternalAssets.Items.Any(item => item.Library == firstId && item.Name == "Changed.obj"));
                var replacement = WorkbenchExternalAssets.Items.Single(item => item.Library == firstId);
                Check(WorkbenchExternalAssets.Relink(old.Id, replacement) && WorkbenchAssetOrganization.Note(replacement.Id).hidden &&
                    WorkbenchAssetOrganization.Tags(replacement.Id).Contains("待处理"), "Relinking retains external organization metadata");
                Check(File.ReadAllText(renamed) == "o First\n", "Organizing an external file does not modify its contents");
            }
            finally
            {
                WorkbenchExternalAssets.Stop();
                string[] ids = local.libraries.Where(item => item.root == first || item.root == second).Select(item => item.id).ToArray();
                local.notes.RemoveAll(note => ids.Any(id => note.id.StartsWith("external:" + id + ":", StringComparison.Ordinal)));
                local.libraries.RemoveAll(library => ids.Contains(library.id));
                local.Persist();
                foreach (string folder in new[] { first, second, offline })
                {
                    foreach (string file in new[] { Path.Combine(folder, name), Path.Combine(folder, "Changed.obj") })
                        if (File.Exists(file)) File.Delete(file);
                    if (Directory.Exists(folder)) Directory.Delete(folder);
                }
            }
        }

        private static void WaitFor(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            while (!condition() && timer.Elapsed.TotalSeconds < 8)
            {
                WorkbenchExternalAssets.Update();
                Thread.Sleep(5);
            }
            Check(condition(), "External scan completed");
        }

        private static void CheckReferencesReady()
        {
            WorkbenchAssetReferences.Request();
            for (int i = 0; i < 400 && !WorkbenchAssetReferences.Ready; i++) WorkbenchAssetReferences.Tick();
            Check(WorkbenchAssetReferences.Ready, "Reference scan has completed");
        }

        private static void WriteWave(string path)
        {
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(new[] { 'R', 'I', 'F', 'F' }); writer.Write(52);
            writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(22050); writer.Write(44100); writer.Write((short)2); writer.Write((short)16);
            writer.Write(new[] { 'd', 'a', 't', 'a' }); writer.Write(16); writer.Write(new byte[16]);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
