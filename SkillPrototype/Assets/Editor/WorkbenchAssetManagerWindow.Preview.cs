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
        private bool ownsAudio, referenceFoldout, detailMetadata;
        private Vector2 previewScroll;
        private Rect detailToggleForCheck, detailViewportForCheck, detailFirstRowForCheck;
        private bool detailFirstRowVisibleForCheck;
        internal bool DetailsExpandedForCheck => detailMetadata;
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

        private Texture Thumbnail(WorkbenchAssetItem item, bool drawGrid)
        {
            if (!item.External)
            {
                if (!item.Asset) return null;
                if (!drawGrid) return AssetPreview.GetMiniThumbnail(item.Asset);
                var texture = AssetPreview.GetAssetPreview(item.Asset);
                if (!texture && AssetPreview.IsLoadingAssetPreview(item.Asset.GetInstanceID())) Repaint();
                return texture ? texture : AssetPreview.GetMiniThumbnail(item.Asset);
            }
            string key = PreviewKey(item);
            if (drawGrid && CanDecodeImage(item))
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

        internal void DrawAssetPreviewPanel(Vector2 size)
        {
            Rebuild();
            if (staged != null)
            {
                GUILayout.Label("完成或取消入库审核后继续预览。", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            if (scope == Recycle || primary == null || !available.TryGetValue(primary, out var item))
            {
                GUILayout.Label("从资产管理选择一个素材。", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 67;
            try
            {
                DrawPreviewHeader(item);
                bool showDetails = detailMetadata;
                var toggle = EditorGUILayout.GetControlRect(false, WorkbenchChrome.ControlHeight);
                if (standaloneVerification && Event.current.type == EventType.Repaint) detailToggleForCheck = toggle;
                if (host) host.CaptureAssetPreviewRowForCheck(toggle, details: true);
                var label = new GUIContent(showDetails ? "▾  资产详情" : "▸  资产详情", "显示或收起资产详情");
                detailMetadata = GUI.Toggle(toggle, showDetails, label, WorkbenchChrome.Row);
                if (detailMetadata != showDetails)
                {
                    detailScroll = Vector2.zero;
                    Repaint();
                }
                if (!showDetails)
                {
                    using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll, GUILayout.ExpandHeight(true));
                    previewScroll = scroll.scrollPosition;
                    DrawPreview(item, Mathf.Max(46f, size.y - 61f));
                    return;
                }

                if (size.y >= 300f) DrawPreview(item, Mathf.Min(106f, (size.y - 100f) * .38f));
                using (var scroll = new EditorGUILayout.ScrollViewScope(detailScroll, GUILayout.ExpandHeight(true)))
                {
                    detailScroll = scroll.scrollPosition;
                    DrawAssetMetadata(item);
                }
                if (standaloneVerification && Event.current.type == EventType.Repaint)
                {
                    detailViewportForCheck = GUILayoutUtility.GetLastRect();
                    var viewport = WorkbenchChrome.ScreenBounds(detailViewportForCheck);
                    detailFirstRowVisibleForCheck = viewport.yMin <= detailFirstRowForCheck.yMin + .25f &&
                        viewport.yMax >= detailFirstRowForCheck.yMax - .25f;
                }
            }
            finally { EditorGUIUtility.labelWidth = oldLabelWidth; }
        }

        private void DrawPreviewHeader(WorkbenchAssetItem item)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(item.Name, item.Path), EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
                if (item.External)
                {
                    using (new EditorGUI.DisabledScope(item.FilePath == null))
                        if (GUILayout.Button("手动入库…", WorkbenchChrome.Small))
                        {
                            if (host) CombatWorkbench.OpenAssetManagerPanel();
                            Stage(new[] { item });
                        }
                }
                else
                {
                    string open = item.Asset is WorkbenchGraph ? "编辑节点图" : item.Asset is SceneAsset ? "打开场景" :
                        item.Asset is SkillDefinition or SlashDefinition or LevelLayout or EnemyArchetype or WeaponActionSet or CombatPresentation or PetriDishLayout
                            ? "打开编辑" : "定位";
                    if (GUILayout.Button(open, WorkbenchChrome.Small)) CombatWorkbench.OpenAssetFromManager(item.Asset);
                }
            }
        }

        private void DrawAssetMetadata(WorkbenchAssetItem item)
        {
            GUILayout.Label(item.Type + " · " + Source(item), EditorStyles.miniLabel);
            if (standaloneVerification && Event.current.type == EventType.Repaint)
                detailFirstRowForCheck = WorkbenchChrome.ScreenBounds(GUILayoutUtility.GetLastRect());
            GUILayout.Label(item.Path, EditorStyles.wordWrappedMiniLabel);
            if (standaloneVerification && Event.current.type == EventType.Repaint)
                detailFirstRowForCheck.yMax = WorkbenchChrome.ScreenBounds(GUILayoutUtility.GetLastRect()).yMax;
            if (item.External)
            {
                GUILayout.Label($"{EditorUtility.FormatBytes(item.Size)} · {State(item)}", EditorStyles.miniLabel);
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
                string guid = AssetDatabase.AssetPathToGUID(item.Path);
                var links = WorkbenchExternalAssets.Links.Where(link => link.guid == guid).Select(link => link.source).Distinct();
                foreach (string source in links)
                {
                    if (!available.TryGetValue(source, out var external)) { GUILayout.Label("已记录本机外部来源", EditorStyles.miniLabel); continue; }
                    if (GUILayout.Button(new GUIContent("定位外部来源 · " + external.Name, external.Path), WorkbenchChrome.Small))
                    {
                        if (host) CombatWorkbench.OpenAssetManagerPanel();
                        Navigate(external.Library);
                        query = "";
                        type = "";
                        state = 0;
                        Pick(external, false, false);
                    }
                }
                DrawReferences(item);
            }
            DrawNotes(item);
        }

        public static void VerifyAssetDetailsPanel()
        {
            var window = CreateInstance<WorkbenchAssetManagerWindow>();
            try
            {
                window.standaloneVerification = window.standalonePreview = true;
                window.ShowUtility();
                window.position = new Rect(35f, 35f, 285f, 160f);
                window.Navigate(Project);
                window.query = "name:BehaviorTree";
                window.Rebuild();
                var item = window.results.FirstOrDefault(candidate => candidate.Asset is WorkbenchGraph);
                if (item == null) throw new InvalidOperationException("The asset details check needs the BehaviorTree fixture.");
                window.Pick(item, false, false);
                Paint();
                ClickDetails();
                if (!window.detailMetadata || !window.detailFirstRowVisibleForCheck || window.detailViewportForCheck.height < 50f)
                    throw new InvalidOperationException("Opening details must show the asset type and path inside the short asset preview.");

                Rect detailsToggle = window.detailToggleForCheck;
                window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = window.detailViewportForCheck.center,
                    delta = new Vector2(0f, 4f) });
                Paint();
                if (window.detailScroll.y <= 0f || window.detailToggleForCheck != detailsToggle)
                    throw new InvalidOperationException("The metadata pane must scroll while its disclosure row stays visible.");
                ClickDetails();
                if (window.detailMetadata || window.previewAsset != item.Asset)
                    throw new InvalidOperationException("Collapsing metadata must restore the selected graph preview.");

                window.position = new Rect(35f, 35f, 355f, 370f);
                Paint();
                ClickDetails();
                if (!window.detailFirstRowVisibleForCheck || window.detailViewportForCheck.y <= window.detailToggleForCheck.yMax + 50f)
                    throw new InvalidOperationException("A taller panel must show the graph preview and the first metadata row together.");
                Debug.Log("WORKBENCH ASSET DETAILS VERIFIED · actual clicks, visible metadata in a short pane, independent scrolling and combined preview in a taller pane");
            }
            finally { if (window) window.Close(); }

            void Paint()
            {
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
            }

            void ClickDetails()
            {
                var toggle = window.detailToggleForCheck;
                var pointer = new Vector2(toggle.xMax - 12f, toggle.center.y);
                window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = pointer, button = 0 });
                window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = pointer, button = 0 });
                Paint();
                Paint();
            }
        }

        private void EnsurePreview(WorkbenchAssetItem item)
        {
            string key = PreviewKey(item);
            if (previewKey != key)
            {
                ReleasePreview();
                previewKey = key;
                previewScroll = Vector2.zero;
                if (item.External)
                {
                    int ticket = previewTicket;
                    previewMessage = "正在准备预览…";
                    EditorApplication.delayCall += () => { if (this && ticket == previewTicket) OpenExternalPreview(item); };
                }
                else LoadEditorPreview(item.Asset);
            }
        }

        private void DrawPreview(WorkbenchAssetItem item, float height)
        {
            EnsurePreview(item);
            if (previewImage)
            {
                Rect area = GUILayoutUtility.GetRect(50, height, GUILayout.ExpandWidth(true));
                EditorGUI.DrawPreviewTexture(area, previewImage, null, ScaleMode.ScaleToFit);
                return;
            }
            var registration = WorkbenchAssetRegistry.Find(previewAsset);
            if (registration?.Preview != null)
            {
                Rect area = GUILayoutUtility.GetRect(60, height, GUILayout.ExpandWidth(true));
                try { registration.Preview(previewAsset, area); }
                catch (Exception error) { status = "预览扩展 · " + error.Message; }
            }
            else if (effectPreview != null)
            {
                effectPreview.Draw(GUILayoutUtility.GetRect(60, height, GUILayout.ExpandWidth(true)),
                    Mathf.Max(.1f, CombatWorkbench.EffectPrefabDuration((GameObject)previewAsset)));
                if (effectPreview.Playing) Repaint();
            }
            else if (previewAsset is WorkbenchGraph graph)
                DrawGraphPreview(graph, GUILayoutUtility.GetRect(60, height, GUILayout.ExpandWidth(true)));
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
                previewEditor.OnInteractivePreviewGUI(GUILayoutUtility.GetRect(60, height, GUILayout.ExpandWidth(true)), WorkbenchChrome.Panel);
                if (previewEditor.RequiresConstantRepaint()) Repaint();
            }
            else if (previewAsset)
            {
                var texture = AssetPreview.GetAssetPreview(previewAsset);
                if (texture) EditorGUI.DrawPreviewTexture(GUILayoutUtility.GetRect(60, height, GUILayout.ExpandWidth(true)), texture, null, ScaleMode.ScaleToFit);
                else if (AssetPreview.IsLoadingAssetPreview(previewAsset.GetInstanceID())) Repaint();
                else DrawSummary(previewAsset);
            }
            if (!string.IsNullOrEmpty(previewMessage)) GUILayout.Label(previewMessage, EditorStyles.wordWrappedMiniLabel);
        }

        internal static void DrawGraphPreview(WorkbenchGraph graph, Rect area)
        {
            if (Event.current.type != EventType.Repaint) return;
            WorkbenchChrome.Paint(area, WorkbenchChrome.Recess);
            var nodes = GraphPreviewNodes(graph, area);
            if (nodes.Count == 0)
            {
                GUI.Label(new Rect(area.x + 8f, area.y + 6f, area.width - 16f, 18f), "图中还没有节点", WorkbenchChrome.Hint);
                return;
            }

            if (graph.Edges != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                using var wireScope = new Handles.DrawingScope(Color.white);
                var wire = WorkbenchChrome.Accent;
                foreach (var edge in graph.Edges)
                {
                    if (edge == null || string.IsNullOrEmpty(edge.From) || string.IsNullOrEmpty(edge.To) ||
                        !nodes.TryGetValue(edge.From, out var source) || !nodes.TryGetValue(edge.To, out var destination)) continue;
                    if (edge.From == edge.To)
                    {
                        Vector2 top = new Vector2(source.center.x, source.yMin);
                        Vector2 right = new Vector2(source.xMax, source.center.y);
                        Handles.DrawBezier(top, right, top + Vector2.up * -7f, right + Vector2.right * 7f,
                            wire, Texture2D.whiteTexture, 1.7f);
                        continue;
                    }
                    var delta = destination.center - source.center;
                    if (delta.sqrMagnitude < .1f) continue;
                    Vector2 from = GraphBorderPoint(source, delta), to = GraphBorderPoint(destination, -delta);
                    Vector2 tangent = (to - from) * .44f;
                    Handles.DrawBezier(from, to, from + new Vector2(tangent.x, 0f), to - new Vector2(tangent.x, 0f),
                        wire, Texture2D.whiteTexture, 1.7f);
                }
            }
            foreach (var node in graph.Nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.Id) || !nodes.TryGetValue(node.Id, out var bounds)) continue;
                var edge = node.Id == graph.EntryNode ? WorkbenchChrome.Accent : WorkbenchChrome.Divider;
                WorkbenchChrome.Paint(bounds, edge);
                WorkbenchChrome.Paint(new Rect(bounds.x + 1f, bounds.y + 1f, bounds.width - 2f, bounds.height - 2f), WorkbenchChrome.Surface);
                string title = string.IsNullOrWhiteSpace(node.Title) ? node.Id : node.Title;
                GUI.Label(new Rect(bounds.x + 4f, bounds.y + (bounds.height - 15f) * .5f, bounds.width - 8f, 15f),
                    new GUIContent(title, title), EditorStyles.miniLabel);
            }
        }

        private static Vector2 GraphBorderPoint(Rect node, Vector2 direction)
        {
            float scale = Mathf.Min(node.width * .5f / Mathf.Max(.001f, Mathf.Abs(direction.x)),
                node.height * .5f / Mathf.Max(.001f, Mathf.Abs(direction.y)));
            return node.center + direction * scale;
        }

        private static Dictionary<string, Rect> GraphPreviewNodes(WorkbenchGraph graph, Rect area)
        {
            var result = new Dictionary<string, Rect>();
            if (graph.Nodes == null || area.width < 48f || area.height < 28f) return result;
            var nodes = graph.Nodes.Where(node => node != null && !string.IsNullOrEmpty(node.Id) &&
                !float.IsNaN(node.Position.x) && !float.IsInfinity(node.Position.x) &&
                !float.IsNaN(node.Position.y) && !float.IsInfinity(node.Position.y)).ToArray();
            if (nodes.Length == 0) return result;
            float minX = nodes.Min(node => node.Position.x), maxX = nodes.Max(node => node.Position.x);
            float minY = nodes.Min(node => node.Position.y), maxY = nodes.Max(node => node.Position.y);
            bool unplaced = nodes.Length > 1 && minX == maxX && minY == maxY;
            int columns = unplaced ? Mathf.CeilToInt(Mathf.Sqrt(nodes.Length)) : nodes.Select(node => node.Position.x).Distinct().Count();
            int rows = unplaced ? Mathf.CeilToInt((float)nodes.Length / columns) : nodes.Select(node => node.Position.y).Distinct().Count();
            float width = Mathf.Clamp((area.width - 18f) / Mathf.Min(columns, 6) - 9f, 24f, 88f);
            float height = Mathf.Clamp((area.height - 7f) / Mathf.Min(rows, 8) - 1f, 13f, 20f);
            for (int index = 0; index < nodes.Length; index++)
            {
                var node = nodes[index];
                float x = columns == 1 ? .5f : unplaced ? (float)(index % columns) / (columns - 1) : Mathf.InverseLerp(minX, maxX, node.Position.x);
                float y = rows == 1 ? .5f : unplaced ? (float)(index / columns) / (rows - 1) : Mathf.InverseLerp(minY, maxY, node.Position.y);
                result[node.Id] = new Rect(Mathf.Lerp(area.x + 8f, area.xMax - width - 8f, x),
                    Mathf.Lerp(area.y + 4f, area.yMax - height - 4f, y), width, height);
            }
            return result;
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
