using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssistantWindow
    {
        [Serializable] private sealed class GraphOp
        {
            public string op, id, title, key, type, from, to, condition, input, output, action;
            public float value, x, y, radius;
            public int priority;
            public bool setValue, setKey;
        }

        [Serializable] private sealed class GraphReply
        {
            public GraphOp[] operations;
            public RuleOp[] ruleEdits;
            public ActionEdit[] actionEdits;
        }

        [Serializable] private sealed class RuleOp
        {
            public string op, id, trigger, eventId, move, mode;
            public bool disabled, captureDuringCast;
            public RuleCondition[] conditions;
            public RuleAtom[] atoms;
        }

        [Serializable] private sealed class RuleCondition
        {
            public string kind, target, key, statusPath, sourceSkillId, comparison, cause;
            public float value;
        }

        [Serializable] private sealed class RuleAtom
        {
            public string kind, target, key, statusPath, sourceSkillId, resolverId, move;
            public float value, duration, radius;
        }

        private GraphReply graphReply;
        private bool[] graphIncluded;
        private string graphRevision;
        private string[] graphComparison;
        private bool graphCanApply;

        private string GraphRevision()
        {
            var graph = owner.ActiveGraph;
            if (!graph) return "";
            var source = WorkbenchDocumentStore.Source(graph);
            var skill = GraphSkill(source);
            return Hash128.Compute(AssetRevision(source, graph) + AssetRevision(WorkbenchDocumentStore.Source(skill), skill) +
                string.Join("\n", GraphDependents(source).Select(item => AssetRevision(item, WorkbenchDocumentStore.ExistingDraft(item) ?? item))) +
                owner.AssistantIdentity).ToString();
        }

        private static string AssetRevision(ScriptableObject source, ScriptableObject draft)
        {
            if (!draft) return "";
            string path = AssetDatabase.GetAssetPath(source);
            string hash = string.IsNullOrEmpty(path) ? "" : AssetDatabase.GetAssetDependencyHash(path).ToString();
            return $"\n{path}|{draft.GetInstanceID()}|{hash}|{EditorJsonUtility.ToJson(draft)}";
        }

        private static IEnumerable<SkillDefinition> GraphDependents(WorkbenchGraph source)
        {
            if (!source || source.Kind != WorkbenchGraphKind.SkillFlow) yield break;
            foreach (string guid in WorkbenchAssetCatalog.FindActive("t:SkillDefinition").OrderBy(value => value, StringComparer.Ordinal))
            {
                var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                var draft = WorkbenchDocumentStore.ExistingDraft(skill) ?? skill;
                if (draft && WorkbenchDocumentStore.Source(draft.Flow) == source) yield return skill;
            }
        }

        private SkillDefinition GraphSkill(WorkbenchGraph source)
        {
            var selected = owner.AssistantSkill;
            if (selected) return selected;
            var candidates = GraphDependents(source).Take(2).ToArray();
            return candidates.Length == 1 ? WorkbenchDocumentStore.Edit(candidates[0]) : null;
        }

        private string GraphContext()
        {
            var graph = owner.ActiveGraph;
            if (!graph) return "";
            var source = WorkbenchDocumentStore.Source(graph);
            string path = AssetDatabase.GetAssetPath(source);
            var skill = GraphSkill(source);
            var statuses = graph.Kind == WorkbenchGraphKind.SkillFlow
                ? ReferencedStatuses(skill).Select(AssetDatabase.GetAssetPath)
                    .Concat(WorkbenchAssetCatalog.FindActive("t:SkillStatusDefinition").Select(AssetDatabase.GUIDToAssetPath)
                        .OrderBy(p => p, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).Take(32)
                    .Select(p => (path: p, status: AssetDatabase.LoadAssetAtPath<SkillStatusDefinition>(p)))
                    .Where(item => item.status).Select(item => $"{item.path} · 引用#{item.status.GetInstanceID()} · 键={item.status.Key}")
                : Enumerable.Empty<string>();
            string skillContext = skill ? $"\n关联技能草稿 {AssetDatabase.GetAssetPath(WorkbenchDocumentStore.Source(skill))}\n{JsonUtility.ToJson(skill)}" : "";
            return $"图 {path}\n选中节点 {owner.AssistantGraphNode ?? "无"}\n{JsonUtility.ToJson(graph)}{skillContext}" +
                $"\n可引用的状态资产\n{string.Join("\n", statuses)}\n{owner.AssistantContext()}\n近期实战轨迹\n" +
                string.Join("\n", owner.AssistantGraphRecords(path).Select(DescribeRecord));
        }

        private static IEnumerable<SkillStatusDefinition> ReferencedStatuses(SkillDefinition skill)
        {
            if (!skill) yield break;
            foreach (var rule in skill.Rules ?? Array.Empty<SkillRule>())
            {
                if (rule == null) continue;
                if (rule.Condition?.Status) yield return rule.Condition.Status;
                foreach (var condition in rule.Conditions ?? Array.Empty<SkillCondition>())
                    if (condition?.Status) yield return condition.Status;
                foreach (var atom in rule.Atoms ?? Array.Empty<SkillAtom>())
                    if (atom?.Status) yield return atom.Status;
            }
        }

        private static string DescribeRecord(WorkbenchTrialRecord record)
        {
            string recipient = record.HasActor ? $" · 目标生命={record.TargetHealth} · 状态={record.TargetState} · 层数={record.Statuses}" : "";
            return $"#{record.Sequence} · 实战 {record.TrialSeconds:0.###}s · {ActionVisuals.Frame(record.TimelineSeconds)}f · {record.Result} · {record.Detail} · 施放#{record.Cast} · " +
                $"节点={record.NodeId} · 目标={record.TargetId}{recipient} · 玩家生命={record.ActorHealth} · 耐力={record.Stamina:0.##} · 草稿={record.DraftRevision}";
        }

        private string GraphSchema() =>
            "只输出 JSON {operations:[],ruleEdits:[],actionEdits:[]}，总计 1–64 项。未修改的数组填空。" +
            "operations 的 op 可为 add/set/remove/entry/connect/disconnect/dataConnect/dataDisconnect/project。" +
            "节点字段 id,title,key,type,value,x,y,action（招式枚举名）；set 仅在 setKey/setValue=true 时允许清空键或把数值设为零。" +
            "执行线字段 from,to,condition,priority,value。数据线字段 from,to,input,output，同类型端口仅 targets 或 value。" +
            "project 用 id 指定节点，type 指定 SkillNumberOutput，key 指定状态键，radius 为目标半径（米）。" +
            $"节点 type 可取 {EnumList<WorkbenchGraphNodeKind>()}。连线 condition 可取 {EnumList<WorkbenchGraphCondition>()}。" +
            $"数值输出可取 {EnumList<SkillNumberOutput>()}。招式可取 {EnumList<SwordMove>()}。" +
            "仅关联技能可修改规则。ruleEdits 的 op 为 upsert/remove，id 为稳定规则 ID。upsert 完整替换规则，" +
            "字段 trigger,eventId,move,mode,disabled,captureDuringCast,conditions,atoms。move 为空则不限招式，mode 为 All 或 Any。" +
            "conditions 字段 kind,target,key,value,statusPath,sourceSkillId,comparison,cause。atoms 字段 kind,target,key,value,duration,radius,statusPath,sourceSkillId,resolverId,move。" +
            "所有枚举使用名称。target 是 HitTarget 或 Caster。statusPath 只可使用上下文列出的路径。SkillAction/SkillCondition 的 key 引用规则 ID。" +
            $"触发 {EnumList<SkillTrigger>()}。条件 {EnumList<SkillConditionKind>()}。比较 {EnumList<SkillComparison>()}。" +
            $"结算原因 {EnumList<SkillDamageCause>()}。动作原子 {EnumList<SkillAtomKind>()}。actionEdits 每项采用动作编辑字段。" +
            ActionFields;

        private static string EnumList<T>() where T : struct, Enum => string.Join(",", Enum.GetNames(typeof(T)));

        private static T ParseEnum<T>(string value, T fallback = default) where T : struct, Enum
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            if (!Enum.TryParse(value, out T result) || !Enum.IsDefined(typeof(T), result)) throw new ArgumentException($"未知 {typeof(T).Name} 值「{value}」。");
            return result;
        }

        private void StageGraph(string json)
        {
            RequireCurrentGraph();
            var reply = JsonUtility.FromJson<GraphReply>(json);
            int count = (reply?.operations?.Length ?? 0) + (reply?.ruleEdits?.Length ?? 0) + (reply?.actionEdits?.Length ?? 0);
            if (count < 1 || count > 64) throw new ArgumentException("每组最多 64 项图、规则或动作修改。");
            graphReply = reply;
            graphIncluded = Enumerable.Repeat(true, count).ToArray();
            CompareGraphProposal();
        }

        private void RequireCurrentGraph()
        {
            if (!owner.ActiveGraph || graphRevision != GraphRevision())
                throw new ArgumentException("图、关联技能、动作或项目资产已变化，请重新生成。");
        }

        private static void ChangeGraph(WorkbenchGraph graph, GraphOp op)
        {
            if (op == null) throw new ArgumentException("图修改不能为空。");
            if (!float.IsFinite(op.value) || !float.IsFinite(op.x) || !float.IsFinite(op.y) || !float.IsFinite(op.radius))
                throw new ArgumentException("图修改必须使用有限数值。");
            switch (op.op)
            {
                case "add":
                    if (string.IsNullOrWhiteSpace(op.id) || graph.FindNode(op.id) != null || string.IsNullOrWhiteSpace(op.type))
                        throw new ArgumentException("新节点需要唯一 ID 和具体类型。");
                    var kind = ParseEnum<WorkbenchGraphNodeKind>(op.type);
                    if (!graph.AllowsNode(kind)) throw new ArgumentException("当前图不支持该节点类型。");
                    graph.Nodes.Add(new WorkbenchGraphNode
                    {
                        Id = op.id, Title = op.title, Key = op.key, Kind = kind, Value = op.value,
                        Position = new Vector2(op.x, op.y), Action = ParseEnum<SwordMove>(op.action)
                    });
                    break;
                case "set":
                    var node = graph.FindNode(op.id) ?? throw new ArgumentException("节点不存在 " + op.id);
                    if (!string.IsNullOrEmpty(op.title)) node.Title = op.title;
                    if (op.setKey || !string.IsNullOrEmpty(op.key)) node.Key = op.key;
                    if (op.setValue || op.value != 0f) node.Value = op.value;
                    if (!string.IsNullOrEmpty(op.action)) node.Action = ParseEnum<SwordMove>(op.action);
                    break;
                case "remove":
                    var removed = graph.FindNode(op.id) ?? throw new ArgumentException("节点不存在 " + op.id);
                    graph.Nodes.Remove(removed);
                    graph.Edges.RemoveAll(e => e != null && (e.From == op.id || e.To == op.id));
                    graph.DataLinks?.RemoveAll(e => e != null && (e.From == op.id || e.To == op.id));
                    graph.Projections?.RemoveAll(p => p != null && p.NodeId == op.id);
                    break;
                case "entry":
                    graph.EntryNode = op.id;
                    break;
                case "connect":
                case "disconnect":
                    var condition = ParseEnum(op.condition, WorkbenchGraphCondition.Always);
                    if (op.op == "connect")
                        graph.Edges.Add(new WorkbenchGraphEdge { From = op.from, To = op.to, Condition = condition, Priority = op.priority, Threshold = op.value });
                    else if (graph.Edges.RemoveAll(e => e != null && e.From == op.from && e.To == op.to && e.Condition == condition) == 0)
                        throw new ArgumentException("原执行线不存在。");
                    break;
                case "dataConnect":
                case "dataDisconnect":
                    if (graph.Kind != WorkbenchGraphKind.SkillFlow || op.input != op.output || op.input != "targets" && op.input != "value")
                        throw new ArgumentException("数据线只可连接技能流程中相同类型的端口。");
                    graph.DataLinks ??= new List<SkillDataLink>();
                    if (op.op == "dataConnect")
                        graph.DataLinks.Add(new SkillDataLink { From = op.from, To = op.to, Input = op.input, Output = op.output });
                    else if (graph.DataLinks.RemoveAll(e => e != null && e.From == op.from && e.To == op.to && e.Input == op.input && e.Output == op.output) == 0)
                        throw new ArgumentException("原数据线不存在。");
                    break;
                case "project":
                    if (graph.Kind != WorkbenchGraphKind.SkillFlow || graph.FindNode(op.id) == null || op.radius < 0f)
                        throw new ArgumentException("数值输出需要已有技能流程节点和非负半径。");
                    graph.Projections ??= new List<SkillDataProjection>();
                    graph.Projections.RemoveAll(p => p != null && p.NodeId == op.id);
                    graph.Projections.Add(new SkillDataProjection
                    {
                        NodeId = op.id, BuffKey = op.key, TargetRadius = op.radius, Number = ParseEnum<SkillNumberOutput>(op.type)
                    });
                    break;
                default:
                    throw new ArgumentException("未知图操作 " + op.op);
            }
        }

        private static SkillStatusDefinition ReadStatus(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.Split('/').Contains(".."))
                throw new ArgumentException("状态引用必须指向项目 Assets 内的资产。");
            var asset = AssetDatabase.LoadAssetAtPath<SkillStatusDefinition>(path);
            if (!asset || string.IsNullOrWhiteSpace(asset.Key)) throw new ArgumentException("找不到带有效键的状态资产 " + path);
            return asset;
        }

        private static SkillCondition BuildCondition(RuleCondition data)
        {
            if (data == null || string.IsNullOrEmpty(data.kind) || !float.IsFinite(data.value))
                throw new ArgumentException("规则条件需要类型和有限数值。");
            return new SkillCondition
            {
                Kind = ParseEnum<SkillConditionKind>(data.kind), Target = ParseEnum<SkillAtomTarget>(data.target),
                Key = data.key, Value = data.value, Status = ReadStatus(data.statusPath), StatusSourceSkillId = data.sourceSkillId,
                Comparison = ParseEnum<SkillComparison>(data.comparison), Cause = ParseEnum<SkillDamageCause>(data.cause)
            };
        }

        private static SkillAtom BuildAtom(RuleAtom data)
        {
            if (data == null || string.IsNullOrEmpty(data.kind) || !float.IsFinite(data.value) ||
                !float.IsFinite(data.duration) || !float.IsFinite(data.radius) || data.duration < 0f || data.radius < 0f)
                throw new ArgumentException("技能原子需要类型、有限数值、非负时长和半径。");
            var kind = ParseEnum<SkillAtomKind>(data.kind);
            if (kind == SkillAtomKind.Registered && !SkillAtomRegistry.Contains(data.resolverId))
                throw new ArgumentException("未注册技能原子 " + data.resolverId);
            return new SkillAtom
            {
                Kind = kind, Target = ParseEnum<SkillAtomTarget>(data.target), Key = data.key, Status = ReadStatus(data.statusPath),
                StatusSourceSkillId = data.sourceSkillId, ResolverId = data.resolverId, Value = data.value,
                Duration = data.duration, Radius = data.radius, Move = ParseEnum<SwordMove>(data.move)
            };
        }

        private static string ChangeRule(SkillDefinition skill, RuleOp op)
        {
            if (!skill || op == null || string.IsNullOrWhiteSpace(op.id)) throw new ArgumentException("规则修改需要关联技能和规则 ID。");
            var rules = (skill.Rules ?? Array.Empty<SkillRule>()).ToList();
            int index = rules.FindIndex(rule => rule != null && rule.Id == op.id);
            string before = index < 0 ? "无" : DescribeRule(rules[index]);
            if (op.op == "remove" && index >= 0) rules.RemoveAt(index);
            else if (op.op == "upsert" && !string.IsNullOrEmpty(op.trigger))
            {
                if ((op.conditions?.Length ?? 0) > 16 || (op.atoms?.Length ?? 0) > 16)
                    throw new ArgumentException("一条规则至多包含 16 个条件和 16 个原子。");
                var rule = new SkillRule
                {
                    Id = op.id, Enabled = !op.disabled, Trigger = ParseEnum<SkillTrigger>(op.trigger), EventId = op.eventId,
                    CaptureDuringCast = op.captureDuringCast, MatchMove = !string.IsNullOrEmpty(op.move),
                    Move = ParseEnum<SwordMove>(op.move), ConditionMode = ParseEnum<SkillConditionMode>(op.mode),
                    Conditions = (op.conditions ?? Array.Empty<RuleCondition>()).Select(BuildCondition).ToArray(),
                    Atoms = (op.atoms ?? Array.Empty<RuleAtom>()).Select(BuildAtom).ToArray()
                };
                if (index < 0) rules.Add(rule);
                else rules[index] = rule;
            }
            else throw new ArgumentException("规则操作无效或未找到原规则 " + op.id);
            skill.Rules = rules.ToArray();
            return $"规则 {op.id}\n原稿 {before}\n草稿 {(op.op == "remove" ? "无" : DescribeRule(rules[index < 0 ? rules.Count - 1 : index]))}";
        }

        private static string DescribeRule(SkillRule rule)
        {
            var conditions = rule.Conditions != null && rule.Conditions.Length > 0 ? rule.Conditions : new[] { rule.Condition };
            string checks = string.Join(" / ", conditions.Where(c => c != null).Select(c =>
                $"{c.Target}.{c.Kind} {c.Status?.Key ?? c.Key} {c.StatusSourceSkillId} {c.Comparison} {c.Value:0.##} {c.Cause}"));
            string atoms = string.Join(" / ", (rule.Atoms ?? Array.Empty<SkillAtom>()).Where(a => a != null).Select(a =>
                $"{a.Target}.{a.Kind} {a.Status?.Key ?? a.Key} {a.StatusSourceSkillId} {a.ResolverId} {a.Value:0.##} · {a.Duration:0.##}s · {a.Radius:0.##}m · {a.Move}"));
            return $"{(rule.Enabled ? "启用" : "停用")} · {rule.Trigger} {rule.EventId} {(rule.MatchMove ? rule.Move.ToString() : "")} " +
                $"{(rule.CaptureDuringCast ? "施放中接收输入" : "")} · {rule.ConditionMode} {checks} · {atoms}";
        }

        private static string DescribeGraphOp(WorkbenchGraph graph, GraphOp op)
        {
            if (op == null) return "空图操作";
            if (op.op == "entry") return "入口 " + graph.EntryNode;
            if (op.op == "connect" || op.op == "disconnect")
            {
                var edge = graph.Edges.FirstOrDefault(e => e != null && e.From == op.from && e.To == op.to &&
                    e.Condition == ParseEnum(op.condition, WorkbenchGraphCondition.Always));
                return edge == null ? "无" : $"{edge.From} → {edge.To} · {edge.Condition} · {edge.Threshold:0.##}";
            }
            if (op.op == "dataConnect" || op.op == "dataDisconnect")
                return graph.DataLinks?.Any(e => e != null && e.From == op.from && e.To == op.to && e.Input == op.input && e.Output == op.output) == true
                    ? $"{op.from}.{op.output} → {op.to}.{op.input}" : "无";
            if (op.op == "project")
            {
                var projection = graph.Projections?.Find(p => p != null && p.NodeId == op.id);
                return projection == null ? "无" : $"{op.id} · {projection.Number} · {projection.BuffKey} · {projection.TargetRadius:0.##}m";
            }
            var node = graph.FindNode(op.id);
            return node == null ? "无" : $"{node.Id} · {node.Kind} · {node.Title} · {node.Key} · {node.Action} · {node.Value:0.##}";
        }

        private void CompareGraphProposal()
        {
            graphCanApply = false;
            graphComparison = null;
            try { ReviewGraphProposal(false); graphCanApply = graphIncluded.Any(include => include); notice = null; }
            catch (Exception error) { notice = error.Message; }
        }

        private void DrawGraphProposal()
        {
            if (graphReply == null) return;
            bool changed = false;
            int index = 0;
            foreach (var op in graphReply.operations ?? Array.Empty<GraphOp>())
                DrawGraphToggle(op == null ? "空图操作" : $"{op.op} · {op.id} {op.from} → {op.to}", index++, ref changed);
            foreach (var op in graphReply.ruleEdits ?? Array.Empty<RuleOp>())
                DrawGraphToggle(op == null ? "空规则操作" : $"{op.op} · {op.id}", index++, ref changed);
            foreach (var edit in graphReply.actionEdits ?? Array.Empty<ActionEdit>())
                DrawGraphToggle(edit == null ? "空动作操作" : $"{edit.kind} · {edit.frame}f → {edit.end}f", index++, ref changed);
            if (changed) CompareGraphProposal();
            foreach (string line in graphComparison ?? Array.Empty<string>())
                GUILayout.Label(line, EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(!graphCanApply))
            {
                if (!GUILayout.Button("采纳已验证的修改", WorkbenchChrome.Standard)) return;
                try
                {
                    ReviewGraphProposal(true);
                    graphReply = null;
                    notice = "已采纳到工作台草稿，可一次撤销。";
                }
                catch (Exception error) { notice = error.Message; }
            }
        }

        private void DrawGraphToggle(string text, int index, ref bool changed)
        {
            bool selected = EditorGUILayout.ToggleLeft(text, graphIncluded[index]);
            changed |= selected != graphIncluded[index];
            graphIncluded[index] = selected;
        }

        private void ReviewGraphProposal(bool adopt)
        {
            RequireCurrentGraph();
            var target = WorkbenchDocumentStore.Edit(owner.ActiveGraph);
            var skill = GraphSkill(WorkbenchDocumentStore.Source(target));
            var previewGraph = Instantiate(target);
            var previewSkill = skill ? Instantiate(skill) : null;
            var comparisons = new List<string>();
            bool graphChanged = false, skillChanged = false;
            try
            {
                using var actions = new CombatWorkbench.AssistantDraft(owner);
                int index = 0;
                foreach (var op in graphReply.operations ?? Array.Empty<GraphOp>())
                {
                    if (!graphIncluded[index++]) continue;
                    string before = DescribeGraphOp(previewGraph, op);
                    ChangeGraph(previewGraph, op);
                    comparisons.Add($"图 · {op.op}\n原稿 {before}\n草稿 {DescribeGraphOp(previewGraph, op)}");
                    graphChanged = true;
                }
                foreach (var op in graphReply.ruleEdits ?? Array.Empty<RuleOp>())
                {
                    if (!graphIncluded[index++]) continue;
                    comparisons.Add(ChangeRule(previewSkill, op));
                    skillChanged = true;
                }
                foreach (var edit in graphReply.actionEdits ?? Array.Empty<ActionEdit>())
                    if (graphIncluded[index++]) actions.Edit(edit);
                comparisons.AddRange(actions.Changes.Select(change => "动作 · " + change));
                ValidateGraphProposal(target, skill, previewGraph, previewSkill);
                if (adopt) CommitGraphProposal(target, skill, previewGraph, previewSkill, graphChanged, skillChanged, actions);
            }
            finally
            {
                graphComparison = comparisons.ToArray();
                DestroyImmediate(previewGraph);
                if (previewSkill) DestroyImmediate(previewSkill);
            }
        }

        private static void ValidateGraphProposal(WorkbenchGraph target, SkillDefinition skill, WorkbenchGraph graph, SkillDefinition preview)
        {
            if (!graph.Validate(out var error)) throw new ArgumentException(error);
            var source = WorkbenchDocumentStore.Source(target);
            if (preview)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var rule in preview.Rules ?? Array.Empty<SkillRule>())
                    if (rule != null && (string.IsNullOrWhiteSpace(rule.Id) || !ids.Add(rule.Id)))
                        throw new ArgumentException("技能规则需要唯一 ID。");
                preview.Flow = graph;
                if (!preview.Validate(out error)) throw new ArgumentException($"{preview.name} · {error}");
            }
            foreach (var dependent in GraphDependents(source))
            {
                if (WorkbenchDocumentStore.Source(skill) == dependent) continue;
                var check = Instantiate(WorkbenchDocumentStore.ExistingDraft(dependent) ?? dependent);
                try
                {
                    check.Flow = graph;
                    if (!check.Validate(out error)) throw new ArgumentException($"{dependent.name} · {error}");
                }
                finally { DestroyImmediate(check); }
            }
        }

        private void CommitGraphProposal(WorkbenchGraph target, SkillDefinition skill, WorkbenchGraph graph,
            SkillDefinition preview, bool graphChanged, bool skillChanged, CombatWorkbench.AssistantDraft actions)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("采纳图、技能规则与动作草稿");
            try
            {
                if (graphChanged)
                {
                    Undo.RegisterCompleteObjectUndo(target, "修改图草稿");
                    target.Nodes = graph.Nodes;
                    target.Edges = graph.Edges;
                    target.EntryNode = graph.EntryNode;
                    target.DataLinks = graph.DataLinks;
                    target.Projections = graph.Projections;
                }
                if (skillChanged)
                {
                    Undo.RegisterCompleteObjectUndo(skill, "修改技能规则草稿");
                    skill.Rules = preview.Rules;
                }
                if (actions.Changes.Count > 0) actions.Commit(group);
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            WorkbenchDocumentStore.Notify();
            owner.Repaint();
        }
    }
}
