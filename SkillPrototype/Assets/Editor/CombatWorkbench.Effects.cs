using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const string EffectDragKey = "BladeLab.Workbench.BuiltinEffect";
        private static readonly float[] DefaultEffectLengths = { .35f, .50f, .32f, .32f, .36f, .10f, .32f, .20f, .42f, .24f, .60f };
        private int libraryEffect = -1;
        private string timelineEffectFocus, soloEffect;
        private EffectLibraryPreview effectPreview;

        private void DrawEffectSolo(VisualAttachment layer)
        {
            bool solo = soloEffect == layer.Id;
            if (GUILayout.Toggle(solo, solo ? "退出单独预览" : "单独预览", WorkbenchChrome.Small) != solo)
            {
                soloEffect = solo ? null : layer.Id;
                Repaint();
            }
        }

        private void DrawEffectInspector(VisualAttachment layer)
        {
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle("特效层启用", layer.EffectEnabled);
            string title = EditorGUILayout.TextField("名称", layer.Name, WorkbenchChrome.Field);
            WorkbenchEffectTrigger trigger = (WorkbenchEffectTrigger)WorkbenchChrome.Popup("触发", (int)layer.EffectTrigger, new[] { "固定帧", "真实命中" });
            var playback = (WorkbenchEffectPlayback)WorkbenchChrome.Popup("播放方式", (int)layer.EffectPlayback, new[] { "拉伸到区间", "裁切 / 单次", "循环", "保持末帧" });
            float duration = EditorGUILayout.DelayedFloatField("源时长 (秒)", layer.EffectDuration, WorkbenchChrome.Number);
            var socket = (VisualSocket)WorkbenchChrome.Popup("挂点", (int)layer.Socket, SocketLabels);
            Vector3 position = EditorGUILayout.Vector3Field("位置偏移", layer.Position);
            Vector3 euler = EditorGUILayout.Vector3Field("旋转角度", layer.Euler);
            Vector3 scale = EditorGUILayout.Vector3Field("缩放", layer.Scale);
            GameObject prefab = layer.Model;
            if (layer.BuiltinEffect == BuiltinWorkbenchEffect.None)
                prefab = (GameObject)EditorGUILayout.ObjectField("特效 Prefab", prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                if (prefab && !WorkbenchAssetCatalog.IsUsable(prefab)) { status = "请先在资产管理器中手动入库。"; return; }
                if (prefab && !IsEffectPrefab(prefab)) { status = "请选择含粒子或特效取样脚本的 Prefab"; return; }
                EditVisuals("编辑特效层");
                if (trigger != layer.EffectTrigger && socket == layer.Socket)
                    socket = trigger == WorkbenchEffectTrigger.Contact ? VisualSocket.Contact
                        : socket == VisualSocket.Contact ? VisualSocket.Ground : socket;
                layer.Name = title;
                layer.EffectEnabled = enabled;
                layer.EffectTrigger = trigger;
                layer.EffectPlayback = playback;
                layer.EffectDuration = Mathf.Max(1f / 60f, duration);
                layer.Socket = socket;
                layer.Model = prefab;
                layer.Position = position;
                layer.Euler = euler;
                layer.Scale = scale;
            }
            if (layer.EffectTrigger == WorkbenchEffectTrigger.Contact && viewport != null)
            {
                GUILayout.Label("区间内命中后开始播放。", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button(viewport.PreviewHit < 0 ? "模拟在当前帧接触" : "取消模拟接触", WorkbenchChrome.Small))
                    viewport.PreviewHit = viewport.PreviewHit < 0 ? seconds : -1f;
            }
            if ((int)layer.BuiltinEffect >= (int)BuiltinWorkbenchEffect.BladeTrail &&
                (int)layer.BuiltinEffect <= (int)BuiltinWorkbenchEffect.WoodChips)
                GUILayout.Label("启用时，此动作的原有同类特效由特效轨接管。", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("拖动片段或边缘时可吸附到接触帧和相邻片段。按住 Shift 临时关闭。", EditorStyles.wordWrappedMiniLabel);
        }

        private int SnapEffectEdge(int proposed, int firstAllowed, int lastAllowed, float pixelsPerFrame, int movedWidth = 0)
        {
            var snap = new TrackRangeSnap(proposed, movedWidth, firstAllowed, lastAllowed, pixelsPerFrame);
            if (viewport?.EffectPreviewContact.Valid == true)
                snap.Consider(ActionVisuals.Frame(viewport.EffectPreviewContact.Time), "接触帧");
            foreach (var mark in marks)
                if (mark.Enabled && (mark.Edit == MarkEdit.Contact || mark.Row == 2 &&
                    (JointInspectionActive && !mark.Label.StartsWith("模拟", StringComparison.Ordinal) ||
                        Sword && (mark.Edit == MarkEdit.Windup || Id == "Spin"))))
                    snap.Consider(ActionVisuals.Frame(mark.Time), mark.Label);
            if (Visuals != null)
                foreach (var sibling in Visuals.Objects)
                    if (sibling.Target == VisualTarget.Effect && sibling.EffectEnabled)
                        foreach (var span in sibling.Windows)
                        {
                            if (span == draggingSpan || span.End <= span.First) continue;
                            snap.Consider(span.First, sibling.Name + "出现帧");
                            snap.Consider(span.End, sibling.Name + "消失帧");
                        }
            SetTrackSnapStatus(snap.Label);
            return Mathf.RoundToInt(snap.Position);
        }

        private void FocusTimelineEffect(List<VisualAttachment> layers, int rows, float height, float ruler, float rowHeight)
        {
            if (Event.current.type != EventType.Repaint || timelineEffectFocus == null) return;
            int row = layers?.FindIndex(layer => layer.Id == timelineEffectFocus) ?? -1;
            if (row >= 0) verticalScroll.y = Mathf.Max(0, (rows + row + 1) * rowHeight + ruler - height + 1);
            timelineEffectFocus = null;
            Repaint();
        }

        private void DrawTimelineEffectLanes(List<VisualAttachment> layers, Rect area, Rect content, int rows, float ruler, float rowHeight, float length)
        {
            if (layers == null) return;
            foreach (var layer in layers)
            {
                float y = area.y + ruler + rows++ * rowHeight - verticalScroll.y;
                if (y < area.y + ruler || y + rowHeight > content.yMax) continue;
                bool selected = selectedObjectId == layer.Id;
                var tint = TrackColors[6];
                WorkbenchChrome.Paint(new Rect(area.x, y, content.x - area.x - 1f, rowHeight - 1f),
                    selected ? Color.Lerp(WorkbenchChrome.Surface, tint, .14f) : WorkbenchChrome.Surface);
                WorkbenchChrome.Paint(new Rect(content.x, y, content.width, rowHeight - 1f),
                    Color.Lerp(WorkbenchChrome.Recess, tint, selected ? .12f : .05f));
                if (selected) WorkbenchChrome.Paint(new Rect(area.x, y + 3f, 2f, rowHeight - 6f), tint);
                using (new EditorGUI.DisabledScope(baseline || lockedObjects.Contains(layer.Id)))
                {
                    if (DrawTimelineEyeButton(new Rect(area.x + 5, y + 4, 19, 18), layer.EffectEnabled,
                        layer.EffectEnabled ? "停用特效层" : "启用特效层"))
                    {
                        EditVisuals("启停特效层");
                        layer.EffectEnabled = !layer.EffectEnabled;
                    }
                }
                if (GUI.Toggle(new Rect(area.x + 26, y + 3, content.x - area.x - 29, 20), selected,
                    new GUIContent(layer.Name, layer.EffectTrigger == WorkbenchEffectTrigger.Contact ? "真实命中" : "固定帧"), WorkbenchChrome.Small))
                    SelectActionObject(layer.Id);
                DrawObjectTrack(layer, new Rect(content.x, y + 2, content.width, rowHeight - 4), length);
            }
        }

        internal static VisualAttachment MakeBuiltinEffect(int index, int first, int end, bool onHit)
        {
            if (index < 0 || index >= EffectNames.Length) throw new ArgumentOutOfRangeException(nameof(index));
            int start = Mathf.Max(0, first);
            return new VisualAttachment
            {
                Name = EffectNames[index],
                Target = VisualTarget.Effect,
                BuiltinEffect = (BuiltinWorkbenchEffect)(index + 1),
                Socket = onHit ? VisualSocket.Contact : index == 5 || index == 6 ? VisualSocket.Muzzle : VisualSocket.Ground,
                EffectTrigger = onHit ? WorkbenchEffectTrigger.Contact : WorkbenchEffectTrigger.Timeline,
                EffectDuration = DefaultEffectLengths[index],
                Windows = { new FrameSpan { First = start, End = Mathf.Max(start + 1, end) } }
            };
        }

        internal VisualAttachment AddBuiltinEffect(int index, int first, int end, bool onHit) =>
            AddEffectLayer(MakeBuiltinEffect(index, first, end, onHit));

        private VisualAttachment AddEffectLayer(VisualAttachment layer)
        {
            EditVisuals("添加特效 · " + layer.Name);
            EnsureVisuals().Objects.Add(layer);
            selectedObjectId = layer.Id;
            if (layer.Windows.Count > 0)
            {
                seconds = layer.Windows[0].First / 60f;
                timelineEffectFocus = layer.Id;
            }
            status = "已添加特效 · " + layer.Name;
            Repaint();
            return layer;
        }

        private void AddLibraryEffect(int index, float time, VisualSocket? socket = null)
        {
            int first = ActionVisuals.Frame(time);
            var layer = MakeBuiltinEffect(index, first, first + Mathf.CeilToInt(DefaultEffectLengths[index] * 60), false);
            if (socket.HasValue) layer.Socket = socket.Value;
            AddEffectLayer(layer);
        }

        private static bool IsEffectPrefab(GameObject prefab) => WorkbenchAssetCatalog.IsEffect(prefab);

        private void AddEffectPrefab(GameObject prefab, VisualSocket? socket, float time)
        {
            int first = ActionVisuals.Frame(time);
            float duration = EffectPrefabDuration(prefab);
            AddEffectLayer(new VisualAttachment
            {
                Name = prefab.name, Target = VisualTarget.Effect, Model = prefab, Socket = socket ?? VisualSocket.Ground,
                EffectDuration = duration,
                Windows = { new FrameSpan { First = first, End = first + Mathf.CeilToInt(duration * 60) } }
            });
        }

        internal static float EffectPrefabDuration(GameObject prefab)
        {
            float duration = .5f;
            foreach (var particle in prefab.GetComponentsInChildren<ParticleSystem>(true))
                duration = Mathf.Max(duration, particle.main.duration);
            return duration;
        }

        private void DrawBuiltinEffectLibrary()
        {
            if (libraryType != 0 && libraryType != 5) return;
            for (int i = 0; i < EffectNames.Length; i++)
            {
                if (EffectNames[i].IndexOf(assetQuery, StringComparison.OrdinalIgnoreCase) < 0 &&
                    EffectFields[i].IndexOf(assetQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Rect row = GUILayoutUtility.GetRect(40, 23, GUILayout.ExpandWidth(true));
                CaptureAssetPreviewRowForCheck(row);
                var e = Event.current;
                if (row.Contains(e.mousePosition) && e.type == EventType.MouseDrag && e.button == 0)
                {
                    BeginBuiltinEffectDrag(i);
                    DragAndDrop.StartDrag(EffectNames[i]);
                    e.Use();
                }
                bool selected = libraryEffect == i;
                if (GUI.Toggle(row, selected, new GUIContent(EffectNames[i], "内置特效，拖入时间轴"), WorkbenchChrome.Small) != selected)
                {
                    if (!selected)
                    {
                        SelectAsset(null);
                        libraryEffect = i;
                    }
                    ShowAssetPreview(library: true);
                }
            }
        }

        private static void BeginBuiltinEffectDrag(int index)
        {
            DragAndDrop.PrepareStartDrag();
            DragAndDrop.SetGenericData(EffectDragKey, index);
        }

        private void DrawLibraryEffectPreview()
        {
            var prefab = libraryEffect < 0 ? librarySelection as GameObject : null;
            if (libraryEffect < 0 && !IsEffectPrefab(prefab)) return;
            string title = libraryEffect >= 0 ? EffectNames[libraryEffect] : prefab.name;
            var effect = (BuiltinWorkbenchEffect)(libraryEffect + 1);
            float duration = libraryEffect >= 0 ? DefaultEffectLengths[libraryEffect] : EffectPrefabDuration(prefab);
            if (effectPreview == null) effectPreview = new EffectLibraryPreview(title, prefab, effect);
            GUILayout.Label(title, EditorStyles.boldLabel);
            effectPreview.Draw(GUILayoutUtility.GetRect(60, 124, GUILayout.ExpandWidth(true)), duration);
            if (effectPreview.Playing) Repaint();
            if (GUILayout.Button("添加到当前帧", WorkbenchChrome.Small))
            {
                if (prefab) AddEffectPrefab(prefab, null, seconds); else AddLibraryEffect(libraryEffect, seconds);
            }
            if (libraryEffect >= 0 && GUILayout.Button("另存为特效 Prefab…", WorkbenchChrome.Small))
            {
                string path = EditorUtility.SaveFilePanelInProject("保存可组合的特效", title, "prefab", "选择特效 Prefab 保存位置");
                if (!string.IsNullOrEmpty(path))
                {
                    var source = new GameObject(title);
                    try
                    {
                        source.AddComponent<WorkbenchBuiltinEffect>().Effect = effect;
                        SelectAsset(PrefabUtility.SaveAsPrefabAsset(source, path));
                        lastLibraryFilter = null;
                    }
                    finally { DestroyImmediate(source); }
                }
            }
        }

        private void DisposeEffectPreview()
        {
            effectPreview?.Dispose();
            effectPreview = null;
        }

        internal sealed class EffectLibraryPreview : IDisposable
        {
            private readonly PreviewRenderUtility renderer;
            private readonly WorkbenchEffectInstance instance;
            private readonly BuiltinWorkbenchEffect effect;
            private float position;
            private double lastTick;
            internal bool Playing { get; private set; }

            internal EffectLibraryPreview(string name, GameObject prefab, BuiltinWorkbenchEffect effect, bool autoplay = true)
            {
                Playing = autoplay;
                this.effect = effect;
                renderer = new PreviewRenderUtility();
                instance = new WorkbenchEffectInstance(null, name, prefab, effect);
                renderer.AddSingleGO(instance.Root);
                renderer.camera.clearFlags = CameraClearFlags.Color;
                renderer.camera.backgroundColor = new Color(.09f, .12f, .15f);
                renderer.camera.fieldOfView = 32f;
                renderer.camera.nearClipPlane = .02f;
                renderer.lights[0].intensity = 1.4f;
                renderer.lights[0].transform.rotation = Quaternion.Euler(35, -35, 0);
                renderer.lights[1].intensity = .85f;
                lastTick = EditorApplication.timeSinceStartup;
            }

            internal void Draw(Rect rect, float duration)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Playing = GUILayout.Toggle(Playing, Playing ? "暂停" : "播放", WorkbenchChrome.Small, GUILayout.Width(42));
                    float next = WorkbenchChrome.Slider(position, 0, .9999f);
                    if (!Mathf.Approximately(next, position)) { position = next; Playing = false; }
                }
                if (Event.current.type != EventType.Repaint || rect.width < 20 || rect.height < 20) return;
                double now = EditorApplication.timeSinceStartup;
                if (Playing) position = Mathf.Repeat(position + (float)(now - lastTick) / (duration * 2f), 1f);
                lastTick = now;
                instance.Sample(new WorkbenchEffectSample(position * duration, duration, position * duration, 913u, false, false));
                bool small = effect == BuiltinWorkbenchEffect.Muzzle || effect == BuiltinWorkbenchEffect.GunImpact ||
                    effect == BuiltinWorkbenchEffect.GooSplash;
                bool travel = effect == BuiltinWorkbenchEffect.Tracer || effect == BuiltinWorkbenchEffect.WaveFlight ||
                    effect == BuiltinWorkbenchEffect.EnemyWarning;
                Vector3 center = effect == BuiltinWorkbenchEffect.BladeTrail || effect == BuiltinWorkbenchEffect.WoodChips
                    ? Vector3.up : travel ? Vector3.forward * 1.3f : Vector3.up * .25f;
                renderer.camera.transform.position = center + new Vector3(3.4f, 2.65f, -4f) * (small ? .37f : 1f);
                renderer.camera.transform.LookAt(center);
                renderer.BeginPreview(rect, GUIStyle.none);
                Texture image;
                try { renderer.Render(false, false); }
                finally { image = renderer.EndPreview(); }
                if (image) GUI.DrawTexture(rect, image, ScaleMode.StretchToFill, false);
            }

            public void Dispose() => renderer.Cleanup();
        }
    }
}
