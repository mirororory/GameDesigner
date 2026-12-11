using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        [Serializable]
        private sealed class SavedContacts
        {
            public CombatContactRecord[] Current, Baseline;
            public string LevelGuid;
            public bool Truncated, BaselineTruncated, Comparable;
        }

        private static bool showContacts, markContact;
        private static int contactIndex, outcomeFilter;
        private static string contactFilter = "";
        private static CombatContactRecord? selectedContact;
        private static SavedContacts savedContacts;

        private static void SaveCollisionTrace()
        {
            var take = game.ReplayingControls ? game.LastTake : null;
            savedContacts = new SavedContacts
            {
                Current = game.CollisionTrace.ToArray(),
                Baseline = take?.Contacts,
                LevelGuid = game.Level ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(game.Level.Source)) : null,
                Truncated = game.CollisionTraceTruncated,
                BaselineTruncated = take?.ContactsTruncated == true,
                Comparable = game.ReplayCompleted && take?.Contacts != null
            };
            SessionState.SetString(Session + "CollisionResults", JsonUtility.ToJson(savedContacts));
            ReleaseContactMarker();
        }

        private static void DrawCollisionTrace(Action<string, float> focus)
        {
            showContacts = EditorGUILayout.Foldout(showContacts, "碰撞与命中记录", true, WorkbenchChrome.Foldout);
            if (!showContacts) return;
            savedContacts ??= ReadSavedContacts();
            IReadOnlyList<CombatContactRecord> current = game ? game.CollisionTrace : savedContacts.Current;
            var take = game && game.ReplayingControls ? game.LastTake : null;
            var baseline = game ? take?.Contacts : savedContacts.Baseline;
            bool ready = game ? game.ReplayCompleted : savedContacts.Comparable;
            bool truncated = game ? game.CollisionTraceTruncated : savedContacts.Truncated;
            bool priorTruncated = game ? take?.ContactsTruncated == true : savedContacts.BaselineTruncated;
            if (baseline != null && ready) DrawContactDifference(baseline, current, priorTruncated || truncated);
            if (truncated) EditorGUILayout.HelpBox("碰撞记录已达到容量上限，后续事件未保存。", MessageType.Warning);
            if (current == null || current.Count == 0)
            {
                EditorGUILayout.LabelField("本次没有记录到已配置碰撞的接触事件。", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            contactFilter = EditorGUILayout.TextField("对象、形状或阻挡物", contactFilter, WorkbenchChrome.Field);
            outcomeFilter = WorkbenchChrome.Popup("结果", outcomeFilter, new[] { "全部", "命中", "遮挡", "免疫", "重复", "过滤", "未命中", "移动受阻", "重叠" });
            var filtered = current.Where(c => (outcomeFilter == 0 || (int)c.Outcome + 1 == outcomeFilter) &&
                (string.IsNullOrWhiteSpace(contactFilter) ||
                    string.Join(" ", c.Source, c.Target, c.AttackLabel, c.HurtLabel, c.Attack, c.Hurt, c.Blocker)
                        .IndexOf(contactFilter, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            if (filtered.Length == 0)
            {
                EditorGUILayout.LabelField("没有符合筛选条件的接触。", EditorStyles.miniLabel);
                ReleaseContactMarker();
                return;
            }
            contactIndex = Mathf.Clamp(contactIndex, 0, filtered.Length - 1);
            if (filtered.Length > 1)
                contactIndex = EditorGUILayout.IntSlider("接触事件", contactIndex + 1, 1, filtered.Length) - 1;
            var item = filtered[contactIndex];
            EditorGUILayout.LabelField(ContactLabel(item), EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"接触位置 {item.Point:F3}　版本 {item.Revision}", EditorStyles.wordWrappedMiniLabel);
            if (item.HasMovement)
                EditorGUILayout.LabelField($"计划位移 {item.PlannedMovement:F3} m　实际位移 {item.ActualMovement:F3} m",
                    EditorStyles.wordWrappedMiniLabel);
            if (game && item.Outcome != CombatContactOutcome.Miss)
            {
                bool nextMarker = EditorGUILayout.Toggle("在 Unity 场景视图标记接触点", markContact);
                if (nextMarker != markContact)
                {
                    markContact = nextMarker;
                    SceneView.duringSceneGui -= DrawContactMarker;
                    if (markContact) SceneView.duringSceneGui += DrawContactMarker;
                    SceneView.RepaintAll();
                }
                if (markContact && (!selectedContact.HasValue || !SameContact(selectedContact.Value, item)))
                {
                    selectedContact = item;
                    SceneView.RepaintAll();
                }
            }
            else ReleaseContactMarker();
            if (focus != null && !string.IsNullOrEmpty(item.Action) &&
                GUILayout.Button(game ? "结束试玩并定位动作帧" : "定位动作帧", WorkbenchChrome.Standard))
            {
                FocusRecord(new WorkbenchTrialRecord { Action = item.Action, TimelineSeconds = item.Timeline, Charge = -1f }, focus);
            }
            var level = game && game.Level ? game.Level.Source : AssetDatabase.LoadAssetAtPath<LevelLayout>(
                AssetDatabase.GUIDToAssetPath(savedContacts.LevelGuid ?? ""));
            string elementId = item.Blocker ?? item.Target ?? item.Source;
            if (level && !game && !string.IsNullOrEmpty(elementId) &&
                WorkbenchDocumentStore.Edit(level).Data.Elements.Any(element => element.Id == elementId) &&
                GUILayout.Button("定位关卡对象", WorkbenchChrome.Standard))
                CombatWorkbench.OpenLevel(level).FocusIssue(elementId);
        }

        private static SavedContacts ReadSavedContacts()
        {
            string json = SessionState.GetString(Session + "CollisionResults", "");
            return string.IsNullOrEmpty(json) ? new SavedContacts() : JsonUtility.FromJson<SavedContacts>(json);
        }

        private static void DrawContactDifference(IReadOnlyList<CombatContactRecord> baseline,
            IReadOnlyList<CombatContactRecord> current, bool truncated)
        {
            int count = Math.Min(baseline.Count, current.Count);
            int index = 0;
            while (index < count && SameContact(baseline[index], current[index])) index++;
            if (index == count && (baseline.Count == current.Count || truncated))
            {
                EditorGUILayout.LabelField(truncated ? "已保存的接触前缀一致。" : "此段输入的接触结果一致。", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            string first = index < baseline.Count ? ContactLabel(baseline[index]) : "无后续接触";
            string second = index < current.Count ? ContactLabel(current[index]) : "无后续接触";
            EditorGUILayout.HelpBox($"同一段输入的首个接触差异（事件 {index + 1}）\n基准 {first}\n当前 {second}", MessageType.Info);
        }

        internal static bool SameContact(CombatContactRecord a, CombatContactRecord b) =>
            a.Action == b.Action && a.Cast == b.Cast && a.Source == b.Source && a.Target == b.Target &&
            a.Attack == b.Attack && a.Hurt == b.Hurt && a.Blocker == b.Blocker && a.Outcome == b.Outcome &&
            a.HpBefore == b.HpBefore && a.HpAfter == b.HpAfter && Mathf.Abs(a.Timeline - b.Timeline) < .0001f &&
            Mathf.Abs(a.Time - b.Time) < .0001f && (a.Point - b.Point).sqrMagnitude < .000001f &&
            a.HasMovement == b.HasMovement && (a.ActualMovement - b.ActualMovement).sqrMagnitude < .000001f;

        private static string ContactLabel(CombatContactRecord item)
        {
            string result = item.Outcome switch
            {
                CombatContactOutcome.Hit => "命中",
                CombatContactOutcome.Occluded => "被遮挡",
                CombatContactOutcome.Immune => "免疫",
                CombatContactOutcome.Duplicate => "本命中组已经结算",
                CombatContactOutcome.Filtered => "被规则过滤",
                CombatContactOutcome.Miss => "未命中",
                CombatContactOutcome.MovementBlocked => "移动受阻",
                _ => "重叠"
            };
            string life = item.HpBefore >= 0 ? $" · HP {item.HpBefore} → {item.HpAfter}" : "";
            string blocker = string.IsNullOrEmpty(item.Blocker) ? "" : $" · 阻挡 {item.Blocker}";
            return $"{item.Time:F3}s · {item.Action} {ActionVisuals.Frame(item.Timeline)}f · {item.Source}/{item.AttackLabel ?? item.Attack} → {item.Target}/{item.HurtLabel ?? item.Hurt} · {result}{blocker}{life}";
        }

        private static void DrawContactMarker(SceneView _)
        {
            if (!game || !selectedContact.HasValue || Event.current.type != EventType.Repaint) return;
            var item = selectedContact.Value;
            using (new Handles.DrawingScope(item.Outcome == CombatContactOutcome.Hit ? Color.green : Color.yellow))
            {
                Handles.SphereHandleCap(0, item.Point, Quaternion.identity, HandleUtility.GetHandleSize(item.Point) * .08f, EventType.Repaint);
                Handles.Label(item.Point, ContactLabel(item));
            }
            if (!item.HasMovement) return;
            DrawVector(new Color(1f, .68f, .25f), item.PlannedMovement);
            DrawVector(new Color(.32f, .82f, 1f), item.ActualMovement);

            void DrawVector(Color color, Vector3 displacement)
            {
                using (new Handles.DrawingScope(color))
                    Handles.DrawAAPolyLine(4f, item.MovementOrigin, item.MovementOrigin + displacement);
            }
        }

        private static void ReleaseContactMarker()
        {
            if (!markContact) return;
            markContact = false;
            selectedContact = null;
            SceneView.duringSceneGui -= DrawContactMarker;
            SceneView.RepaintAll();
        }
    }
}
