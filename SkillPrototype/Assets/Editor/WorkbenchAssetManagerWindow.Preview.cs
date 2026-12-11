using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssetManagerWindow
    {
        private readonly Dictionary<string, Texture2D> imageThumbnails = new Dictionary<string, Texture2D>();
        private readonly Queue<WorkbenchAssetItem> thumbnailQueue = new Queue<WorkbenchAssetItem>();
        private readonly HashSet<string> queuedThumbnails = new HashSet<string>();
        private UnityEditor.Editor previewEditor;
        private CombatWorkbench.EffectLibraryPreview effectPreview;
        private Object previewAsset;
        private Texture2D previewImage;
        private string previewKey, temporaryPath, previewMessage, noteId, noteSource, noteLicense, noteApproval;
        private bool ownsAudio, referenceFoldout;
        private int previewTicket;
        private string referenceItem;
        private IReadOnlyList<WorkbenchAssetReference> incoming, outgoing;

        [InitializeOnLoadMethod]
        private static void CleanAbandonedPreviews()
        {
            EditorApplication.delayCall += () =>
            {
                var open = Resources.FindObjectsOfTypeAll<WorkbenchAssetManagerWindow>();
                if (open.All(window => string.IsNullOrEmpty(window.temporaryPath)) && AssetDatabase.IsValidFolder(WorkbenchAssetCatalog.PreviewRoot))
                    AssetDatabase.DeleteAsset(WorkbenchAssetCatalog.PreviewRoot);
            };
        }

        private Texture Thumbnail(WorkbenchAssetItem item)
        {
            if (!item.External)
            {
                if (!item.Asset) return null;
                if (!grid) return AssetPreview.GetMiniThumbnail(item.Asset);
                var texture = AssetPreview.GetAssetPreview(item.Asset);
                if (!texture && AssetPreview.IsLoadingAssetPreview(item.Asset.GetInstanceID())) Repaint();
                return texture ? texture : AssetPreview.GetMiniThumbnail(item.Asset);
            }
            string key = PreviewKey(item);
            if (grid && CanDecodeImage(item))
            {
                if (imageThumbnails.TryGetValue(key, out var thumbnail) && thumbnail) return thumbnail;
                if (!imageThumbnails.ContainsKey(key) && queuedThumbnails.Count < 24 && queuedThumbnails.Add(key))
                {
                    thumbnailQueue.Enqueue(item);
                    if (thumbnailQueue.Count == 1) EditorApplication.delayCall += ReadThumbnail;
                }
            }
            string icon = item.Type == "声音" ? "AudioClip Icon" : item.Type == "模型" ? "Prefab Icon" : "Texture Icon";
            return EditorGUIUtility.IconContent(icon).image;
        }

        private void ReadThumbnail()
        {
            if (!this || thumbnailQueue.Count == 0) return;
            var item = thumbnailQueue.Dequeue();
            string key = PreviewKey(item);
            queuedThumbnails.Remove(key);
            if (imageThumbnails.Count >= 48)
            {
                string oldest = imageThumbnails.Keys.First();
                if (imageThumbnails[oldest]) DestroyImmediate(imageThumbnails[oldest]);
                imageThumbnails.Remove(oldest);
            }
            imageThumbnails[key] = ReadImage(item, true);
            if (thumbnailQueue.Count > 0) EditorApplication.delayCall += ReadThumbnail;
            Repaint();
        }

        private void ReleaseThumbnails()
        {
            EditorApplication.delayCall -= ReadThumbnail;
            foreach (var texture in imageThumbnails.Values) if (texture) DestroyImmediate(texture);
            imageThumbnails.Clear();
            thumbnailQueue.Clear();
            queuedThumbnails.Clear();
        }

        private static string PreviewKey(WorkbenchAssetItem item) => item.Id + ":" + item.Modified + ":" + item.Size;

        private static bool CanDecodeImage(WorkbenchAssetItem item)
        {
            string extension = Path.GetExtension(item.Path).ToLowerInvariant();
            return extension == ".png" || extension == ".jpg" || extension == ".jpeg";
        }

        private static Texture2D ReadImage(WorkbenchAssetItem item, bool thumbnail)
        {
            var path = item.FilePath;
            if (path == null || item.Size > (thumbnail ? 4L : 24L) * 1024 * 1024) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path), true)) throw new IOException("无法解码图像。");
                if (!thumbnail) return texture;
                RenderTexture old = RenderTexture.active;
                float scale = Mathf.Min(1, 96f / Mathf.Max(texture.width, texture.height));
                int width = Mathf.Max(1, Mathf.RoundToInt(texture.width * scale)), height = Mathf.Max(1, Mathf.RoundToInt(texture.height * scale));
                var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Texture2D result = null;
                try
                {
                    Graphics.Blit(texture, target);
                    RenderTexture.active = target;
                    result = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    result.Apply(false, true);
                    return result;
                }
                catch { if (result) DestroyImmediate(result); throw; }
                finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(target); DestroyImmediate(texture); }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is UnityException)
            {
                if (texture) DestroyImmediate(texture);
                return null;
            }
        }

        private void DrawDetails(Rect area)
        {
            GUILayout.BeginArea(area, WorkbenchChrome.Panel);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 67;
            try
            {
                using (var scroll = new EditorGUILayout.ScrollViewScope(detailScroll))
                {
                    detailScroll = scroll.scrollPosition;
                    if (scope == Recycle || primary == null || !available.TryGetValue(primary, out var item))
                        GUILayout.Label("选择资产以预览和查看详情。", EditorStyles.wordWrappedMiniLabel);
                    else DrawDetails(item);
                }
            }
            finally { EditorGUIUtility.labelWidth = oldLabelWidth; GUILayout.EndArea(); }
        }

        private void DrawDetails(WorkbenchAssetItem item)
        {
            GUILayout.Label(item.Name, EditorStyles.boldLabel);
            GUILayout.Label(item.Type + " · " + Source(item), EditorStyles.miniLabel);
            GUILayout.Label(item.Path, EditorStyles.wordWrappedMiniLabel);
            DrawPreview(item);
            if (item.External)
            {
                bool online = item.FilePath != null;
                GUILayout.Label($"{EditorUtility.FormatBytes(item.Size)} · {State(item)}", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!online))
                    if (GUILayout.Button("手动入库…", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true))) Stage(new[] { item });
                if (!online) EditorGUILayout.HelpBox("源文件无法访问。", MessageType.Warning);
                foreach (var link in WorkbenchExternalAssets.Links.Where(link => link.source == item.Id).Reverse())
                {
                    string imported = WorkbenchAssetOrganization.ActivePath(link.guid);
                    if (imported != null && GUILayout.Button(new GUIContent("定位入库副本 · " + Path.GetFileName(imported), imported), WorkbenchChrome.Small))
                        EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(imported));
                }
            }
            else
            {
                DrawSummary(item.Asset);
                if (GUILayout.Button("打开 / 在项目中定位", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true))) OpenItem(item);
                string guid = AssetDatabase.AssetPathToGUID(item.Path);
                var links = WorkbenchExternalAssets.Links.Where(link => link.guid == guid).Select(link => link.source).Distinct();
                foreach (string source in links)
                {
                    if (!available.TryGetValue(source, out var external)) { GUILayout.Label("已记录本机外部来源", EditorStyles.miniLabel); continue; }
                    if (GUILayout.Button(new GUIContent("定位外部来源 · " + external.Name, external.Path), WorkbenchChrome.Small))
                    { Navigate(external.Library); query = ""; type = ""; state = 0; Pick(external, false, false); }
                }
                DrawReferences(item);
            }
            DrawNotes(item);
        }

        private void DrawPreview(WorkbenchAssetItem item)
        {
            string key = PreviewKey(item);
            if (previewKey != key)
            {
                ReleasePreview();
                previewKey = key;
                if (item.External)
                {
                    int ticket = previewTicket;
                    previewMessage = "正在准备预览…";
                    EditorApplication.delayCall += () => { if (this && ticket == previewTicket) OpenExternalPreview(item); };
                }
                else LoadEditorPreview(item.Asset);
            }
            if (previewImage)
            {
                Rect area = GUILayoutUtility.GetRect(50, 160, GUILayout.ExpandWidth(true));
                EditorGUI.DrawPreviewTexture(area, previewImage, null, ScaleMode.ScaleToFit);
                return;
            }
            var registration = WorkbenchAssetRegistry.Find(previewAsset);
            if (registration?.Preview != null)
            {
                Rect area = GUILayoutUtility.GetRect(60, 140, GUILayout.ExpandWidth(true));
                try { registration.Preview(previewAsset, area); }
                catch (Exception error) { status = "预览扩展 · " + error.Message; }
            }
            else if (effectPreview != null)
            {
                effectPreview.Draw(GUILayoutUtility.GetRect(60, 165, GUILayout.ExpandWidth(true)),
                    Mathf.Max(.1f, CombatWorkbench.EffectPrefabDuration((GameObject)previewAsset)));
                if (effectPreview.Playing) Repaint();
            }
            else if (previewAsset is AudioClip audio)
            {
                GUILayout.Label($"{audio.length:F2} 秒 · {audio.frequency} Hz · {audio.channels} 声道", EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("试听", WorkbenchChrome.Standard))
                    {
                        WorkbenchPresentation.StopAudioPreview();
                        ownsAudio = WorkbenchPresentation.TryPlayPreview(audio, 0, false);
                        if (!ownsAudio) status = "当前 Unity 编辑器无法试听此音频。";
                    }
                    if (GUILayout.Button("停止", WorkbenchChrome.Standard)) StopPreviewAudio();
                }
            }
            else if (previewEditor && previewEditor.HasPreviewGUI())
            {
                previewEditor.OnInteractivePreviewGUI(GUILayoutUtility.GetRect(60, 165, GUILayout.ExpandWidth(true)), WorkbenchChrome.Panel);
                if (previewEditor.RequiresConstantRepaint()) Repaint();
            }
            else if (previewAsset is Material material)
            {
                var texture = AssetPreview.GetAssetPreview(material);
                if (texture) EditorGUI.DrawPreviewTexture(GUILayoutUtility.GetRect(60, 132, GUILayout.ExpandWidth(true)), texture, null, ScaleMode.ScaleToFit);
                else if (AssetPreview.IsLoadingAssetPreview(material.GetInstanceID())) Repaint();
            }
            if (!string.IsNullOrEmpty(previewMessage)) GUILayout.Label(previewMessage, EditorStyles.wordWrappedMiniLabel);
        }

        private void LoadEditorPreview(Object asset)
        {
            previewAsset = asset;
            if (asset is GameObject prefab && WorkbenchAssetCatalog.IsEffect(prefab))
                effectPreview = new CombatWorkbench.EffectLibraryPreview(asset.name, prefab, BuiltinWorkbenchEffect.None, false);
            else if (asset is GameObject or AnimationClip or Texture or Sprite or Material) previewEditor = UnityEditor.Editor.CreateEditor(asset);
        }

        private void OpenExternalPreview(WorkbenchAssetItem item)
        {
            try
            {
                string source = item.FilePath;
                if (source == null) throw new IOException("源文件无法访问。");
                if (CanDecodeImage(item))
                {
                    previewImage = ReadImage(item, false);
                    previewMessage = previewImage ? null : "图像太大或无法解码，入库后可在 Unity 中查看。";
                }
                else if (item.Type == "材质" || item.Size > 128L * 1024 * 1024)
                    previewMessage = "可查看文件信息，入库后使用 Unity 预览。";
                else
                {
                    WorkbenchAssetOrganization.EnsureFolder(WorkbenchAssetCatalog.PreviewRoot);
                    temporaryPath = AssetDatabase.GenerateUniqueAssetPath(WorkbenchAssetCatalog.PreviewRoot + "/" + item.Name);
                    File.Copy(source, temporaryPath);
                    AssetDatabase.ImportAsset(temporaryPath, ImportAssetOptions.ForceSynchronousImport);
                    var asset = AssetDatabase.LoadMainAssetAtPath(temporaryPath);
                    if (!asset) throw new IOException("Unity 无法生成该格式的预览。");
                    LoadEditorPreview(asset);
                    previewMessage = null;
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is UnityException)
            { previewMessage = error.Message; }
            Repaint();
        }

        private void ReleasePreview()
        {
            previewTicket++;
            StopPreviewAudio();
            effectPreview?.Dispose();
            effectPreview = null;
            if (previewEditor) DestroyImmediate(previewEditor);
            if (previewImage) DestroyImmediate(previewImage);
            previewEditor = null; previewImage = null; previewAsset = null;
            if (!string.IsNullOrEmpty(temporaryPath))
            {
                string path = temporaryPath;
                temporaryPath = null;
                EditorApplication.delayCall += () => DeleteTemporaryPreview(path);
            }
            previewMessage = null; previewKey = null;
        }

        private void ReleasePreviewOnClose()
        {
            string path = temporaryPath;
            temporaryPath = null;
            ReleasePreview();
            if (path != null) DeleteTemporaryPreview(path);
        }

        private static void DeleteTemporaryPreview(string path)
        {
            try
            {
                if (!AssetDatabase.DeleteAsset(path) && File.Exists(path)) { File.Delete(path); AssetDatabase.Refresh(); }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is UnityException)
            { Debug.LogWarning("Blade Lab 预览缓存清理：" + error.Message); }
        }

        private void StopPreviewAudio()
        {
            if (!ownsAudio) return;
            WorkbenchPresentation.StopAudioPreview();
            ownsAudio = false;
        }

        private static void DrawSummary(Object asset)
        {
            string summary = asset switch
            {
                AnimationClip clip => $"{clip.length:F2} 秒 · {clip.frameRate:g} FPS · " + (clip.humanMotion ? "Humanoid，可用于带有效 Avatar 的人形角色" : "非 Humanoid，工作台人物动作槽不接受"),
                GameObject model when model.GetComponentInChildren<Animator>(true) is Animator animator =>
                    animator.avatar && animator.avatar.isHuman && animator.avatar.isValid ? "有效的人形 Avatar" : "暂无有效的人形 Avatar",
                LevelLayout layout => $"关卡元素 {layout.Data?.Elements?.Length ?? 0} · 图层 {layout.Data?.LayerNames?.Length ?? 0}",
                WorkbenchGraph graph => $"{graph.Kind} · 节点 {graph.Nodes?.Count ?? 0} · 连线 {graph.Edges?.Count ?? 0}",
                SkillDefinition skill => $"技能规则 {skill.Rules?.Length ?? 0} · 流程 {(skill.Flow ? skill.Flow.name : "未配置")}",
                EnemyArchetype enemy => $"{enemy.Label} · {enemy.Kind} · 后跳阈值 {enemy.EffectiveRetreatRange:g} 米",
                SkillStatusDefinition stateAsset => $"{stateAsset.Key} · {stateAsset.MaxStacks} 层 · {stateAsset.Duration:g} 秒",
                Texture texture => $"{texture.width} × {texture.height}",
                _ => null
            };
            if (summary != null) GUILayout.Label(summary, EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawNotes(WorkbenchAssetItem item)
        {
            var note = WorkbenchAssetOrganization.Note(item.Id);
            if (noteId != item.Id)
            {
                noteId = item.Id; noteSource = note?.source ?? ""; noteLicense = note?.license ?? ""; noteApproval = note?.approval ?? "";
            }
            GUILayout.Label("来源与许可", EditorStyles.boldLabel);
            noteSource = EditorGUILayout.TextField("来源", noteSource, WorkbenchChrome.Field);
            noteLicense = EditorGUILayout.TextField("许可", noteLicense, WorkbenchChrome.Field);
            noteApproval = EditorGUILayout.TextField("审查状态", noteApproval, WorkbenchChrome.Field);
            using (new EditorGUI.DisabledScope(noteSource == (note?.source ?? "") && noteLicense == (note?.license ?? "") && noteApproval == (note?.approval ?? "")))
                if (GUILayout.Button("保存记录", WorkbenchChrome.Secondary, GUILayout.ExpandWidth(true))) Run(() =>
                {
                    if (!item.External && IsLocalSource(noteSource)) throw new IOException("项目来源请填写可共享的说明或 URL。");
                    WorkbenchAssetOrganization.EditNotes(new[] { item }, value =>
                    { value.source = noteSource.Trim(); value.license = noteLicense.Trim(); value.approval = noteApproval.Trim(); });
                });
            var tags = item.Labels.Concat(note?.tags ?? Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (tags.Length > 0) GUILayout.Label("标签  " + string.Join("、", tags), EditorStyles.wordWrappedMiniLabel);
        }

        private static bool IsLocalSource(string source) => !string.IsNullOrWhiteSpace(source) &&
            (Path.IsPathRooted(source.Trim()) || source.Trim().StartsWith("file:", StringComparison.OrdinalIgnoreCase));

        private void DrawReferences(WorkbenchAssetItem item)
        {
            referenceFoldout = EditorGUILayout.Foldout(referenceFoldout, "依赖与使用位置", true, WorkbenchChrome.Foldout);
            if (!referenceFoldout) return;
            WorkbenchAssetReferences.Request();
            if (!WorkbenchAssetReferences.Ready)
            {
                GUILayout.Label("扫描项目引用…", EditorStyles.miniLabel);
                return;
            }
            if (referenceItem != item.Id)
            {
                referenceItem = item.Id;
                outgoing = WorkbenchAssetReferences.Outgoing(item.Path);
                incoming = WorkbenchAssetReferences.Incoming(item.Path, item.Asset);
            }
            DrawReferenceList("被谁使用", incoming);
            DrawReferenceList("依赖了什么", outgoing);
            GUILayout.Label("文件级匹配可能指向同一文件的其他子资源。", EditorStyles.wordWrappedMiniLabel);
        }

        private static void DrawReferenceList(string title, IReadOnlyList<WorkbenchAssetReference> references)
        {
            GUILayout.Label($"{title} · {references.Count}", EditorStyles.boldLabel);
            foreach (var reference in references)
                if (GUILayout.Button(new GUIContent((reference.Exact ? "对象 · " : "文件 · ") + Path.GetFileName(reference.Label), reference.Label), WorkbenchChrome.Small))
                    reference.Navigate?.Invoke();
        }
    }
}
