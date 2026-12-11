using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        [Serializable] private sealed class SavedEnemyDecisions
        {
            public EnemyDecision[] Entries;
            public EnemyDecision Dropped;
            public bool Truncated;
            public string Comparison;
        }

        private static bool enemyDecisionFold, decisionCompareFold;
        private static int decisionIndex = -1;
        private static float trialThreshold;
        private static string thresholdActor;
        private static string versionMessage;
        private static double nextVersionCheck;

        internal static bool HasEnemyBreakpoint(string graph, string node, EnemyBreakpointTrigger trigger) =>
            SessionState.GetString(Session + "BreakGraph", "") == graph && SessionState.GetString(Session + "BreakNode", "") == node &&
            SessionState.GetInt(Session + "BreakTrigger", 0) == (int)trigger;

        internal static void SetEnemyBreakpoint(string graph, string node, EnemyBreakpointTrigger trigger = EnemyBreakpointTrigger.NodeEntry)
        {
            SessionState.SetString(Session + "BreakGraph", graph ?? "");
            SessionState.SetString(Session + "BreakNode", node ?? "");
            SessionState.SetInt(Session + "BreakTrigger", (int)trigger);
            if (game) game.SetDecisionBreakpoint(graph, node, trigger);
        }

        private static void RestoreEnemyDebugState()
        {
            game.MonitorEnemy(SessionState.GetString(Session + "MonitoredSpawn", ""), 1);
            game.SetDecisionBreakpoint(SessionState.GetString(Session + "BreakGraph", ""), SessionState.GetString(Session + "BreakNode", ""),
                (EnemyBreakpointTrigger)SessionState.GetInt(Session + "BreakTrigger", 0));
        }

        private static void DrawTrialVersion(string settings, CombatPresentation presentation)
        {
            if (!game) return;
            EditorGUILayout.LabelField("试玩使用 r" + game.TrialDraftRevision, EditorStyles.boldLabel);
            if (WorkbenchDocumentStore.Dirty) EditorGUILayout.LabelField("有未保存的资产草稿", EditorStyles.miniLabel);
            if (EditorApplication.timeSinceStartup >= nextVersionCheck)
            {
                nextVersionCheck = EditorApplication.timeSinceStartup + 1;
                var request = ReadRequest();
                string frozen = SessionState.GetString(Session + "GraphLoadout", "");
                var original = JsonUtility.FromJson<GraphLoadout>(frozen);
                var level = original?.Level == null ? null : AssetDatabase.LoadAssetAtPath<LevelLayout>(AssetDatabase.GUIDToAssetPath(original.Level.Guid));
                bool changed = request != null && (settings != request.SettingsJson || (presentation ? EditorJsonUtility.ToJson(presentation) : "") != (request.PresentationJson ?? ""));
                if (request != null && original != null)
                {
                    string current = CaptureGraphLoadout(request, level);
                    changed |= current != frozen;
                    string currentRevision = ContentRevision(current + settings + (presentation ? EditorJsonUtility.ToJson(presentation) : ""));
                    versionMessage = changed ? $"r{currentRevision} 有待应用修改。后跳距离可单独应用，其他配置请重新装配。" : null;
                }
            }
            if (!string.IsNullOrEmpty(versionMessage)) EditorGUILayout.HelpBox(versionMessage, MessageType.Info);
        }

        private static void SaveEnemyDecisionHistory()
        {
            var history = new SavedEnemyDecisions
            {
                Entries = game.EnemyDecisions.ToArray(),
                Truncated = game.FirstDroppedDecision.HasValue,
                Dropped = game.FirstDroppedDecision.GetValueOrDefault(),
                Comparison = SessionState.GetString(Session + "ComparisonVersion", "")
            };
            SessionState.SetString(Session + "EnemyDecisions", JsonUtility.ToJson(history));
        }

        private static SavedEnemyDecisions LastEnemyDecisions() =>
            JsonUtility.FromJson<SavedEnemyDecisions>(SessionState.GetString(Session + "EnemyDecisions", ""));

        internal static string[] EnemyDecisionPath(string graph)
        {
            string focusJson = SessionState.GetString(Session + "EnemyDecisionFocus", "");
            EnemyDecision? focus = game ? game.BreakHit : string.IsNullOrEmpty(focusJson) ? null : JsonUtility.FromJson<EnemyDecision>(focusJson);
            var records = game ? game.EnemyDecisions : LastEnemyDecisions()?.Entries ?? Array.Empty<EnemyDecision>();
            var path = records.Where(e => e.Graph == graph && e.Kind == EnemyDecisionKind.Enter &&
                (focus.HasValue ? e.Spawn == focus.Value.Spawn && e.Generation == focus.Value.Generation &&
                    (e.Step < focus.Value.Step || e.Step == focus.Value.Step && e.Order <= focus.Value.Order)
                    : game && e.Spawn == game.MonitoredSpawn && e.Generation == game.MonitoredGeneration));
            return path.Reverse().Take(16).Reverse().Select(e => e.Node).ToArray();
        }

        private static void DrawEnemyDecisions()
        {
            var history = game ? null : LastEnemyDecisions();
            if (game && (game.Encounter == null || !game.MonstersEnabled) || !game && (history?.Entries?.Length ?? 0) == 0) return;
            enemyDecisionFold = EditorGUILayout.Foldout(enemyDecisionFold, "敌人决策调试", true, WorkbenchChrome.Foldout);
            if (!enemyDecisionFold) return;
            if (game) DrawEnemyMonitor();
            var records = game ? game.EnemyDecisions.ToArray() : history.Entries;
            var dropped = game ? game.FirstDroppedDecision : history.Truncated ? (EnemyDecision?)history.Dropped : null;
            if (dropped.HasValue)
                EditorGUILayout.HelpBox($"记录已截断，最后丢弃位置为步 {dropped.Value.Step} / #{dropped.Value.Order}。", MessageType.Warning);
            if (records.Length == 0) { EditorGUILayout.LabelField("选择一个敌人实例后开始记录。", EditorStyles.miniLabel); return; }
            var actors = records.GroupBy(e => (e.Spawn, e.Generation)).Select(group => group.First()).ToArray();
            int initial = game ? Array.FindIndex(actors, e => e.Spawn == game.MonitoredSpawn && e.Generation == game.MonitoredGeneration) : -1;
            int actor = WorkbenchChrome.Popup("回看对象", SessionState.GetInt(Session + "EnemyHistoryActor", initial + 1), new[] { "全部已监视实例" }.Concat(actors.Select(e => e.Actor)).ToArray());
            SessionState.SetInt(Session + "EnemyHistoryActor", actor);
            if (actor > 0 && actor <= actors.Length)
            {
                var selected = actors[actor - 1];
                records = records.Where(e => e.Spawn == selected.Spawn && e.Generation == selected.Generation).ToArray();
            }
            int position = decisionIndex < 0 ? records.Length - 1 : Mathf.Clamp(decisionIndex, 0, records.Length - 1);
            position = EditorGUILayout.IntSlider("决策事件", position + 1, 1, records.Length) - 1;
            decisionIndex = position == records.Length - 1 ? -1 : position;
            var entry = records[position];
            EditorGUILayout.LabelField($"{entry.Actor} · {entry.Seconds:0.000}s · 步 {entry.Step} / #{entry.Order} · r{entry.Revision}", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField($"{entry.NodeLabel} · {entry.Description}", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"{entry.Phase} · 生命 {entry.Health} · 位置 {entry.Position:F2}", EditorStyles.miniLabel);
            foreach (var condition in records.Where(e => e.Spawn == entry.Spawn && e.Generation == entry.Generation &&
                         e.Step == entry.Step && e.Order <= entry.Order && e.Kind == EnemyDecisionKind.Condition).Take(12))
                EditorGUILayout.LabelField(condition.Description, EditorStyles.wordWrappedMiniLabel);
            var graph = string.IsNullOrEmpty(entry.Graph) ? null : AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(AssetDatabase.GUIDToAssetPath(entry.Graph));
            var effective = WorkbenchDocumentStore.ExistingDraft(graph) ?? graph;
            if (effective && string.IsNullOrEmpty(entry.Node) == false)
            {
                if (effective.FindNode(entry.Node) == null)
                    EditorGUILayout.LabelField($"旧节点 {entry.NodeLabel} / {entry.Node}", EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(game ? "结束试玩并定位图" : "定位图与节点", WorkbenchChrome.Standard))
                    {
                        SessionState.SetString(Session + "EnemyDecisionFocus", JsonUtility.ToJson(entry));
                        EditorWindow.GetWindow<CombatWorkbench>().FocusGraphNode(graph, entry.Node);
                        if (game) Stop();
                    }
                    if (game && (entry.Kind is EnemyDecisionKind.Enter or EnemyDecisionKind.Condition or EnemyDecisionKind.Transition) &&
                        GUILayout.Button(entry.Kind == EnemyDecisionKind.Enter ? "节点进入断点" : entry.Kind == EnemyDecisionKind.Condition ? "条件变更断点" : "状态过渡断点", WorkbenchChrome.Standard))
                    {
                        var trigger = entry.Kind switch
                        {
                            EnemyDecisionKind.Condition => EnemyBreakpointTrigger.ConditionChanged,
                            EnemyDecisionKind.Transition => EnemyBreakpointTrigger.StateTransition,
                            _ => EnemyBreakpointTrigger.NodeEntry
                        };
                        SetEnemyBreakpoint(entry.Graph, entry.Node, trigger);
                    }
                }
            }
            decisionCompareFold = EditorGUILayout.Foldout(decisionCompareFold, "比较同一段手动输入", true, WorkbenchChrome.Foldout);
            if (decisionCompareFold) DrawEnemyComparison(history);
        }

        private static void DrawEnemyMonitor()
        {
            var enemies = CurrentEnemies().ToArray();
            int old = Array.FindIndex(enemies, e => e.SpawnId == game.MonitoredSpawn && e.SpawnGeneration == game.MonitoredGeneration) + 1;
            int next = WorkbenchChrome.Popup("监视实例", old, new[] { "关闭记录" }
                .Concat(enemies.Select(e => $"{e.SpawnLabel} / 第 {e.SpawnGeneration} 次生成")).ToArray());
            if (next != old)
            {
                var selected = next == 0 ? null : enemies[next - 1];
                game.MonitorEnemy(selected?.SpawnId, selected?.SpawnGeneration ?? 0);
                SessionState.SetString(Session + "MonitoredSpawn", selected?.SpawnId ?? "");
                old = next;
            }
            if (old == 0)
            {
                if (!string.IsNullOrEmpty(game.MonitoredSpawn) && GUILayout.Button("结束监视旧实例", WorkbenchChrome.Standard))
                {
                    game.MonitorEnemy(null, 0);
                    SessionState.EraseString(Session + "MonitoredSpawn");
                }
                return;
            }
            var slime = enemies[old - 1];
            EditorGUILayout.LabelField("当前有效后跳距离", $"{slime.RetreatRange:0.00} 米");
            bool replaying = game.ReplayingControls;
            using (new EditorGUI.DisabledScope(replaying))
            {
                string actor = slime.SpawnId + "/" + slime.SpawnGeneration;
                if (thresholdActor != actor)
                {
                    thresholdActor = actor;
                    trialThreshold = CurrentDraftRetreat(slime);
                }
                trialThreshold = EditorGUILayout.FloatField("本次试招后跳距离 / 米", trialThreshold, WorkbenchChrome.Number);
                if (GUILayout.Button("读取当前出生点草稿", WorkbenchChrome.Small)) trialThreshold = CurrentDraftRetreat(slime);
                using (new EditorGUI.DisabledScope(!EnemyArchetype.ValidRetreatRange(trialThreshold) || Mathf.Approximately(trialThreshold, slime.RetreatRange)))
                    if (GUILayout.Button("下一决策步应用", WorkbenchChrome.Standard)) game.QueueTrialRetreat(slime.SpawnId, trialThreshold);
            }
            if (game.RetreatApplicationPending(slime.SpawnId)) EditorGUILayout.LabelField("待生效 · 下一模拟步");
            if (game.RetreatApplicationActive(slime.SpawnId))
            {
                var last = game.ThresholdApplications.Last(e => e.Spawn == slime.SpawnId);
                EditorGUILayout.LabelField($"已生效 · 步 {last.Step} · {last.Detail}", EditorStyles.wordWrappedMiniLabel);
            }
            if (game.BreakHit is EnemyDecision hit && game.Paused)
                EditorGUILayout.HelpBox($"断点命中 · {hit.Actor} · {hit.NodeLabel} · 步 {hit.Step} · {hit.Description}", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("下一次决策", WorkbenchChrome.Standard)) game.StepToNextEnemyDecision();
                if (GUILayout.Button(replaying ? "下一输入步" : "下一模拟步", WorkbenchChrome.Standard)) game.StepEnemySimulation();
                if (!string.IsNullOrEmpty(game.BreakNode) && GUILayout.Button("清除节点断点", WorkbenchChrome.Standard)) SetEnemyBreakpoint(null, null);
            }
        }

        private static float CurrentDraftRetreat(SlimeAgent slime)
        {
            var level = game.Level ? game.Level.Source : null;
            var current = WorkbenchDocumentStore.ExistingDraft(level) ?? level;
            if (!current) return slime.RetreatRange;
            var spawn = Array.Find(current.Data.Elements, e => e.Id == slime.SpawnId);
            if (string.IsNullOrEmpty(spawn.Id)) return slime.RetreatRange;
            var archetype = WorkbenchDocumentStore.ExistingDraft(spawn.Enemy) ?? spawn.Enemy;
            return EnemyArchetype.ResolveRetreatRange(archetype?.Tuning?.AttackRange ?? slime.Tuning.AttackRange, archetype, spawn);
        }

        internal static int FirstEnemyDecisionDifference(EnemyDecision[] baseline, EnemyDecision[] current)
        {
            for (int i = 0; i < Math.Min(baseline.Length, current.Length); i++)
            {
                var a = baseline[i];
                var b = current[i];
                if (a.Spawn != b.Spawn || a.Generation != b.Generation || a.Step != b.Step || a.Node != b.Node || a.Graph != b.Graph ||
                    a.Kind != b.Kind || a.Result != b.Result || a.Operator != b.Operator || a.Detail != b.Detail ||
                    Mathf.Abs(a.Left - b.Left) > .0001f || Mathf.Abs(a.Right - b.Right) > .0001f) return i;
            }
            return baseline.Length == current.Length ? -1 : Math.Min(baseline.Length, current.Length);
        }

        private static void DrawEnemyComparison(SavedEnemyDecisions history)
        {
            var baseline = game ? game.ReplayingControls ? game.LastTake : null : ReadSavedTake();
            string version = game ? SessionState.GetString(Session + "ComparisonVersion", "") : history.Comparison;
            if (baseline?.Decisions == null || baseline.Decisions.Length == 0 || string.IsNullOrEmpty(baseline.ComparisonVersion))
            {
                EditorGUILayout.LabelField("请先监视一个实例并录制手动输入，然后用同一输入重放。", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            if (game && (game.MonitoredSpawn != baseline.MonitoredSpawn || game.MonitoredGeneration != baseline.MonitoredGeneration || game.MonitorStep != baseline.MonitorStep) ||
                baseline.ComparisonVersion != version || baseline.DecisionsTruncated || (game ? game.FirstDroppedDecision.HasValue : history.Truncated))
            {
                EditorGUILayout.HelpBox("比较不完整。初态、依赖、监视范围或缓冲区截断位置与基准不同。", MessageType.Warning);
                return;
            }
            var current = (game ? game.EnemyDecisions : history.Entries).Where(e => e.Spawn == baseline.MonitoredSpawn &&
                e.Generation == baseline.MonitoredGeneration && e.Step >= baseline.MonitorStep && e.Kind != EnemyDecisionKind.Applied).ToArray();
            int i = FirstEnemyDecisionDifference(baseline.Decisions, current);
            if (i < 0) { EditorGUILayout.LabelField("已记录的决策路径一致。", EditorStyles.miniLabel); return; }
            if (i == current.Length && game && !game.ReplayCompleted)
            {
                EditorGUILayout.LabelField("重放正在等待更多输入步。", EditorStyles.miniLabel);
                return;
            }
            string Label(EnemyDecision e) => $"步 {e.Step} · {e.NodeLabel} · {e.Description}";
            EditorGUILayout.HelpBox($"共同前序：{(i > 0 ? Label(baseline.Decisions[i - 1]) : "起点")}\n" +
                $"原试玩：{(i < baseline.Decisions.Length ? Label(baseline.Decisions[i]) : "结束")}\n" +
                $"本次：{(i < current.Length ? Label(current[i]) : "结束")}", MessageType.Info);
        }
    }
}
