using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool jointInspection;
        [SerializeField] private bool previewReceiptEffects;
        private int inspectionCast = -1;
        private int inspectionReceipt = -1;
        private int clipInterval;
        [SerializeField] private string[] ignoredClipPairs = Array.Empty<string>();
        private WorkbenchTrialRecord[] inspectionHits = Array.Empty<WorkbenchTrialRecord>();
        private bool JointInspectionActive => jointInspection && page == 0 && !drawingGraphTimeline;
        private int LastTimelineFrame => Mathf.Max(1, Mathf.CeilToInt(Duration() * 60f - .0001f));

        private float TimelineSeek(float time)
        {
            if (JointInspectionActive)
                return Mathf.Clamp(Mathf.RoundToInt(time * 60f), 0, LastTimelineFrame) / 60f;
            return Mathf.Clamp(time, 0f, Duration());
        }

        private float ViewportSeconds => JointInspectionActive ? ActionVisuals.Frame(seconds) / 60f : seconds;

        private void StepTimelineFrame(int step)
        {
            StopPlayback();
            seconds = TimelineSeek((ActionVisuals.Frame(seconds) + step) / 60f);
            RevealTimelineTime(seconds);
        }

        private void SetInspectionRange(int first, int end)
        {
            first = Mathf.Clamp(first, 0, LastTimelineFrame - 1);
            end = Mathf.Clamp(end, first + 1, LastTimelineFrame);
            loopFrom = first / 60f;
            loopUntil = end / 60f;
        }

        private void SelectInspectionRange(float a, float b)
        {
            int first = Mathf.RoundToInt(Mathf.Min(a, b) * 60f);
            int end = Mathf.RoundToInt(Mathf.Max(a, b) * 60f);
            SetInspectionRange(first, end);
        }

        private void PlaybackBounds(out float start, out float end)
        {
            end = JointInspectionActive ? LastTimelineFrame / 60f : Mathf.Max(.01f, Duration());
            start = 0f;
            if (!loopSelection || loopUntil <= loopFrom || loopFrom >= end) return;
            start = Mathf.Max(0f, loopFrom);
            end = Mathf.Min(end, loopUntil);
        }

        private void ConfigureJointInspection()
        {
            viewport.JointInspection = JointInspectionActive;
            viewport.ReceiptEffectContacts = JointInspectionActive && previewReceiptEffects
                ? inspectionHits : null;
        }

        private void DrawJointInspectionRange()
        {
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                int first = ActionVisuals.Frame(loopFrom);
                int end = loopUntil > loopFrom ? ActionVisuals.Frame(loopUntil) : LastTimelineFrame;
                GUILayout.Label(new GUIContent("循环帧", "首帧包含在循环内，终点是首次不播放的帧"), WorkbenchChrome.BarLabel, GUILayout.Width(48f));
                EditorGUI.BeginChangeCheck();
                int nextFirst = EditorGUILayout.DelayedIntField(first, WorkbenchChrome.FrameNumber, GUILayout.Width(58f));
                GUILayout.Label("到", WorkbenchChrome.BarLabel, GUILayout.Width(14f));
                int nextEnd = EditorGUILayout.DelayedIntField(end, WorkbenchChrome.FrameNumber, GUILayout.Width(58f));
                if (EditorGUI.EndChangeCheck())
                {
                    SetInspectionRange(nextFirst, nextEnd);
                    RestartTimelineAudio();
                }
            }
        }

        private void DrawJointInspectionTracks(float length, float left)
        {
            var hits = WorkbenchTrials.ReadRecords().Where(r => r.SettledHit && r.Action == Id).ToArray();
            var casts = hits.Select(r => r.Cast).Distinct().ToArray();
            int selected = Array.IndexOf(casts, inspectionCast);
            if (selected < 0) selected = casts.Length - 1;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (casts.Length > 0)
                {
                    selected = WorkbenchChrome.Popup(selected, casts.Select(c => $"试招施放 #{c}").ToArray(), GUILayout.Width(110));
                    inspectionCast = casts[selected];
                    previewReceiptEffects = GUILayout.Toggle(previewReceiptEffects, "按回执采样特效", WorkbenchChrome.Small);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(hits[0].DraftRevision ?? "旧试招", EditorStyles.miniLabel);
                }
                else
                    GUILayout.Label("最近试招没有此动作的结算回执", EditorStyles.miniLabel);
            }
            inspectionHits = hits.Where(r => r.Cast == inspectionCast).ToArray();
            var receiptTrack = GUILayoutUtility.GetRect(100f, 18f, GUILayout.ExpandWidth(true));
            var content = new Rect(receiptTrack.x + left, receiptTrack.y, Mathf.Max(1f, receiptTrack.width - left - 8f), receiptTrack.height);
            EditorGUI.DrawRect(receiptTrack, new Color(.17f, .19f, .20f));
            GUI.Label(new Rect(receiptTrack.x + 4, receiptTrack.y, left - 8, receiptTrack.height), "试招已结算命中", EditorStyles.miniLabel);
            GUI.BeginClip(content);
            try
            {
                float PlayheadX(float t) => (t - viewStart) / length * content.width;
                EditorGUI.DrawRect(new Rect(PlayheadX(ViewportSeconds), 0, 1, content.height), Color.white);
                foreach (var receipt in inspectionHits)
                {
                    int frame = ActionVisuals.Frame(receipt.TimelineSeconds);
                    float x = PlayheadX(frame / 60f);
                    if (x < 0f || x > content.width) continue;
                    string label = $"事件 #{receipt.Sequence} · {receipt.TargetId} · {frame}f · 模拟 {receipt.TrialSeconds:F3}s";
                    var marker = new Rect(x - 4f, 0f, 8f, content.height);
                    EditorGUI.DrawRect(new Rect(x - 1f, 1f, 2f, content.height - 2f),
                        receipt.Sequence == inspectionReceipt ? Color.white : new Color(.54f, .82f, .64f));
                    if (GUI.Button(marker, new GUIContent("", label), GUIStyle.none))
                    {
                        inspectionReceipt = receipt.Sequence;
                        StopPlayback();
                        seconds = TimelineSeek(frame / 60f);
                        status = label;
                    }
                }
            }
            finally { GUI.EndClip(); }
            var current = inspectionHits.Where(r => ActionVisuals.Frame(r.TimelineSeconds) == ActionVisuals.Frame(seconds));
            string events = string.Join(" · ", current.Select(r => $"#{r.Sequence} {r.TargetId} ({r.TrialSeconds:F3}s)"));
            GUILayout.Label(new GUIContent(events, events), EditorStyles.miniLabel);
            if (SelectedObject is VisualAttachment effect && effect.Target == VisualTarget.Effect)
                DrawJointEffectStatus(effect);
            DrawClippingScan();
        }

        private void DrawClippingScan()
        {
            if (viewport == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("扫描区间穿模", WorkbenchChrome.Small, GUILayout.Width(112)))
                {
                    StopPlayback();
                    clipInterval = 0;
                    Scan();
                }
                GUILayout.Label(viewport.ClippingReport ?? "检查武器代理与身体或已选关卡的重叠。", EditorStyles.miniLabel);
            }
            var rows = viewport.ClippingResults;
            if (ignoredClipPairs.Length > 0 && GUILayout.Button("恢复检查已忽略的组合", WorkbenchChrome.Small))
            {
                ignoredClipPairs = Array.Empty<string>();
                Scan();
            }
            if (rows.Length == 0) return;
            clipInterval = Mathf.Clamp(clipInterval, 0, rows.Length - 1);
            var picked = rows[clipInterval];
            using (new EditorGUILayout.HorizontalScope())
            {
                if (rows.Length > 1) clipInterval = EditorGUILayout.IntSlider(clipInterval + 1, 1, rows.Length) - 1;
                if (GUILayout.Button($"{picked.Source} / {picked.Target} · [{picked.First}, {picked.End})f · {picked.Depth * 100f:0.#} cm",
                    WorkbenchChrome.Small))
                {
                    StopPlayback();
                    seconds = TimelineSeek(picked.PeakFrame / 60f);
                }
                if (GUILayout.Button("忽略组合", WorkbenchChrome.Small, GUILayout.Width(70)))
                {
                    ignoredClipPairs = ignoredClipPairs.Append(picked.Key).ToArray();
                    Scan();
                }
            }

            void Scan()
            {
                viewport.ScanClipping(ActionVisuals.Frame(loopFrom),
                    loopUntil > loopFrom ? ActionVisuals.Frame(loopUntil) : LastTimelineFrame,
                    WorkbenchTrials.SelectedLevel, ignoredClipPairs);
                Repaint();
            }
        }

        private void DrawJointEffectStatus(VisualAttachment layer)
        {
            int frame = ActionVisuals.Frame(seconds);
            FrameSpan span = layer.Windows.FirstOrDefault(w => w.Contains(frame)) ??
                layer.Windows.OrderBy(w => Mathf.Abs(w.First - frame)).FirstOrDefault();
            string text = "无有效区间";
            if (span != null)
            {
                var contact = viewport?.EffectPreviewContact ?? default;
                int first = span.First;
                int end = span.End;
                bool contactTriggered = layer.EffectTrigger == WorkbenchEffectTrigger.Contact;
                bool hasContact = contact.Valid && span.Contains(ActionVisuals.Frame(contact.Time));
                if (contactTriggered && hasContact) first = ActionVisuals.Frame(contact.Time);
                if (layer.EffectPlayback == WorkbenchEffectPlayback.Once)
                {
                    float startedAt = contactTriggered && hasContact ? contact.Time : first / 60f;
                    end = Mathf.Min(end, Mathf.CeilToInt((startedAt + layer.EffectDuration) * 60f - .0001f));
                }
                text = contactTriggered && !hasContact ? $"允许触发 [{span.First}, {span.End})f · 等待接触"
                    : $"首次可见 {first}f · 首次不可见 {end}f";
                if (WorkbenchEffectTiming.Sample(layer, ViewportSeconds, contact, out var sample))
                    text += $" · 采样年龄 {sample.Time:F3}s";
                else text += " · 此帧不可见";
                var logical = marks.Where(m => m.Row == 2 && m.Enabled && !m.Id.EndsWith(".end", StringComparison.Ordinal) &&
                    !m.Label.StartsWith("模拟", StringComparison.Ordinal))
                    .OrderBy(m => Mathf.Abs(ActionVisuals.Frame(m.Time) - span.First)).Select(m => (int?)ActionVisuals.Frame(m.Time)).FirstOrDefault();
                if (logical.HasValue)
                    text += $" · 片段起点相对判定 {span.First - logical.Value:+0;-0;0}f";
            }
            string support = JointEffectSupport(layer);
            if (support.StartsWith("部分支持", StringComparison.Ordinal)) text += " · 部分支持";
            GUILayout.Label(new GUIContent(layer.Name + " · " + text, support), EditorStyles.miniLabel);
        }

        private static string JointEffectSupport(VisualAttachment layer)
        {
            if (layer.BuiltinEffect != BuiltinWorkbenchEffect.None) return "内置特效 · 可绝对时间采样";
            if (!layer.Model) return "缺少特效 Prefab";
            bool external = layer.Model.GetComponentsInChildren<MonoBehaviour>(true)
                .Any(script => !script || !(script is IWorkbenchEffectSampler));
            var particles = layer.Model.GetComponentsInChildren<ParticleSystem>(true);
            bool sceneDependent = particles.Any(particle => particle.collision.enabled || particle.trigger.enabled);
            if (external || sceneDependent) return "部分支持 · 仅采样已声明的脚本和粒子；外部脚本及场景物理可能与试玩不同";
            if (particles.Any(WorkbenchEffectInstance.UsesHistory)) return "世界空间粒子 · 从特效起点重置并顺推";
            return "可按绝对时间采样";
        }

        public static void VerifyJointInspection()
        {
            var window = CreateInstance<CombatWorkbench>();
            try
            {
                window.position = new Rect(40, 40, 1160, 840);
                window.ShowUtility();
                window.EnsureDraft();
                window.Reload();
                window.recoveryChecked = true;
                window.page = window.action = 0;
                window.uiScale = 1f;
                window.VisualResetForCheck();
                window.jointInspection = window.loopSelection = true;
                window.SelectInspectionRange(16 / 60f, 8 / 60f);
                window.PlaybackBounds(out float from, out float end);
                Check(ActionVisuals.Frame(from) == 8 && ActionVisuals.Frame(end) == 16, "Reverse box selection uses a half-open frame range");
                window.seconds = 8.8f / 60f;
                window.StepTimelineFrame(1);
                Check(ActionVisuals.Frame(window.seconds) == 9, "Frame step starts from the displayed frame");

                var layer = window.AddBuiltinEffect(7, 8, 16, false);
                window.selectedObjectId = layer.Id;
                window.seconds = from;
                window.PaintForCheck();
                var sampled = window.viewport.InspectEffect(layer.Id);
                Check(sampled && sampled.gameObject.activeSelf, "Spark appears on the first visible frame");
                window.seconds = end;
                window.PaintForCheck();
                Check(!sampled.gameObject.activeSelf, "Spark disappears on the exclusive end frame");
                window.seconds = 7 / 60f;
                window.PaintForCheck();
                Check(!sampled.gameObject.activeSelf, "Seeking backwards before the start hides the spark");
                window.viewport.VerifyJointReceiptSampling();
                Debug.Log("WORKBENCH_JOINT_INSPECTION_OK");
            }
            finally
            {
                window.recoveryChecked = false;
                window.Close();
            }
        }
    }
}
