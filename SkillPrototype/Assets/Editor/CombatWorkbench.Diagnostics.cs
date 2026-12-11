using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool issuesOpen;
        private int issueScope = 1;
        private readonly List<WorkbenchIssue> issues = new List<WorkbenchIssue>();
        private readonly Queue<ScriptableObject> issueQueue = new Queue<ScriptableObject>();
        private readonly Dictionary<ScriptableObject, string> checkedVersions = new Dictionary<ScriptableObject, string>();
        private readonly Dictionary<ScriptableObject,string> issuePaths = new Dictionary<ScriptableObject,string>();
        private double nextIssueCheck;
        private bool projectIssuesChanged;
        private void InvalidateIssueList() { projectIssuesChanged=true; }
        private string issueNotice, issueContext;
        private Vector2 issueScroll;
        private WorkbenchIssue repair;
        private GameObject replacement;
        private string linkTarget;
        private string[] validatedLinkTargets;
        private CancellationTokenSource issueCancel;
        private Task<string> issueSuggestion;
        private string[] issueCandidates;
        private float IssuesHeight => issuesOpen ? Mathf.Min(205f, position.height/layoutScale * .35f) : 0f;
        private const string ProjectScope = "项目";

        private ScriptableObject IssueRoot()
        {
            if (issueScope == 2) return WorkbenchTrials.SelectedLevel;
            if (issueScope == 0)
            {
                if (page == LevelPage && levelPanel && levelPanel.SelectedIssueEnemy) return levelPanel.SelectedIssueEnemy;
                if (page == LevelPage && levelPanel && !string.IsNullOrEmpty(levelPanel.CurrentElementId)) return WorkbenchTrials.SelectedLevel;
                if (page == GraphPage && !string.IsNullOrEmpty(GraphEditor.SelectedNodeId)) return graphSource;
                if (page == 0 && SelectedObject!=null) return resourceAction ? (ScriptableObject)resourceAction : WorkbenchDraft.Presentation;
                return librarySelection as ScriptableObject ?? Selection.activeObject as ScriptableObject;
            }
            if (page == LevelPage) return WorkbenchTrials.SelectedLevel;
            if (page == GraphPage) return graphSource;
            if (page == 1 && config == 7) return presentation.SwordEquipment;
            if (page == 0) return resourceAction ? (ScriptableObject)resourceAction : WorkbenchDraft.Presentation;
            return WorkbenchTrials.Selected<SkillDefinition>("Skill");
        }

        private void QueueIssues()
        {
            issues.Clear(); checkedVersions.Clear(); issueQueue.Clear(); issuePaths.Clear(); issueNotice = null;
            CancelRepair();
            IEnumerable<ScriptableObject> sources = issueScope == 3
                ? WorkbenchIssues.Types.SelectMany(t => AssetDatabase.FindAssets("t:"+t.Name,new[]{"Assets"})).Distinct()
                  .Select(id=>AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(id))).Where(s=>s)
                : WorkbenchIssues.Closure(IssueRoot());
            foreach (var source in sources) issueQueue.Enqueue(source);
            if (issueScope != 3)
                foreach (var source in issueQueue)
                {
                    if(!issuePaths.TryGetValue(source,out var path)) issuePaths[source]=path=source.name;
                    foreach(var dependency in WorkbenchIssues.Dependencies(source))
                        if(!issuePaths.ContainsKey(dependency)) issuePaths[dependency]=path+" › "+dependency.name;
                }
            issueContext = issueScope == 3 ? ProjectScope : AssetDatabase.GetAssetPath(IssueRoot());
        }

        private void TickIssues()
        {
            if (!issuesOpen) return;
            if (issueScope < 3 && issueContext != AssetDatabase.GetAssetPath(IssueRoot())) QueueIssues();
            if (issueQueue.Count > 0)
            {
                var asset = issueQueue.Dequeue();
                if (asset)
                {
                    issues.RemoveAll(i => i.Source == asset);
                    issues.AddRange(WorkbenchIssues.Check(asset, IssueView(asset)));
                    checkedVersions[asset] = IssueVersion(asset);
                }
                Repaint();
            }
            else if (EditorApplication.timeSinceStartup >= nextIssueCheck)
            {
                nextIssueCheck = EditorApplication.timeSinceStartup + 1;
                if (issueScope < 3 && !new HashSet<ScriptableObject>(WorkbenchIssues.Closure(IssueRoot())).SetEquals(checkedVersions.Keys))
                    QueueIssues();
                else if (issueScope < 3 || projectIssuesChanged)
                {
                    projectIssuesChanged = false;
                    // Recheck only affected assets and their already scanned owners.
                    var dirty = new HashSet<ScriptableObject>(checkedVersions.Where(p => p.Key && IssueVersion(p.Key)!=p.Value).Select(p=>p.Key));
                    if (dirty.Count > 0)
                        foreach (var asset in checkedVersions.Keys.Where(a=>a && WorkbenchIssues.Closure(a).Any(dirty.Contains))) issueQueue.Enqueue(asset);
                }
            }
            if (issueSuggestion != null && issueSuggestion.IsCompleted)
            {
                try
                {
                    var id = issueSuggestion.GetAwaiter().GetResult().Trim().Trim('"');
                    if (repair == null || WorkbenchIssues.Revision(repair.Source)!=repair.Revision)
                        throw new InvalidOperationException("建议已过期，请重新选择问题。");
                    if (!issueCandidates.Contains(id)) throw new InvalidOperationException("模型没有选择可用的候选项。");
                    if (repair.Source is WeaponActionSet) replacement = AssetDatabase.LoadAssetAtPath<GameObject>(id);
                    else linkTarget = id;
                    issueNotice = "AI 建议已就绪，请检查下方字段差异。";
                }
                catch (Exception ex) { issueNotice = ex.Message; }
                issueSuggestion = null; Repaint();
            }
        }

        private void CancelRepair()
        {
            issueCancel?.Cancel(); issueCancel?.Dispose(); issueCancel=null;
            issueSuggestion=null; repair=null; replacement=null; linkTarget=null; validatedLinkTargets=null;
        }

        private ScriptableObject IssueView(ScriptableObject source) =>
            source is CombatPresentation && source == WorkbenchDraft.Presentation && presentation ? presentation : null;

        private string IssueVersion(ScriptableObject source) => IssueView(source) is ScriptableObject edited
            ? Hash128.Compute(EditorJsonUtility.ToJson(edited)).ToString() : WorkbenchIssues.Revision(source);

        private void LocateFrameIssue(WorkbenchIssue issue)
        {
            if(issue.Source is SlashDefinition slash) SelectResourceAction(slash);
            else
            {
                var index=Array.IndexOf(Actions,issue.Action);
                if(index<0 && presentation.SwordEquipment && presentation.SwordEquipment.Actions!=null)
                {
                    var binding=presentation.SwordEquipment.Actions.FirstOrDefault(b=>b!=null && b.Action && b.Action.Settings.VisualKey==issue.Action);
                    if(binding!=null) SelectResourceAction(binding.Action);
                }
                else if(index>=0) FocusAction(Actions[index],issue.Frame/60f);
            }
            if(VisualKey!=issue.Action) { issueNotice="此轨道未绑定当前动作，请检查动作资产引用。";return; }
            SelectActionObject(issue.Item); seconds=issue.Frame/60f; compactPage=0; StopPlayback();
        }

        private void DrawIssues()
        {
            using var panel = new EditorGUILayout.VerticalScope(WorkbenchChrome.Panel,GUILayout.Height(IssuesHeight));
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                int scope = WorkbenchChrome.Popup(issueScope, new[]{"当前选区","当前文档","当前关卡",ProjectScope}, GUILayout.Width(84));
                if (scope != issueScope)
                {
                    issueScope=scope;
                    if (scope<3) QueueIssues();
                    else { issues.Clear(); checkedVersions.Clear(); issueQueue.Clear(); issuePaths.Clear(); CancelRepair(); issueNotice="点击扫描检查项目。"; }
                }
                if (GUILayout.Button("扫描",WorkbenchChrome.Compact)) QueueIssues();
                if (issueQueue.Count>0 && GUILayout.Button("取消",WorkbenchChrome.Compact))
                { issueQueue.Clear(); issueNotice="已取消，显示已检查部分。"; }
                GUILayout.Label($"已查 {checkedVersions.Count} · 待查 {issueQueue.Count} · 问题 {issues.Count}",EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(issueScroll);
            issueScroll=scroll.scrollPosition;
            if (!string.IsNullOrEmpty(issueNotice)) EditorGUILayout.LabelField(issueNotice,EditorStyles.wordWrappedMiniLabel);
            if (issueScope<3 && !IssueRoot()) EditorGUILayout.LabelField("请选择文档或切换检查范围。");
            foreach (var item in issues.Where(IsIssueVisible))
            {
                using var row = new EditorGUILayout.HorizontalScope();
                string path = issuePaths.TryGetValue(item.Source,out var value) ? value : item.Source.name;
                GUILayout.Label(new GUIContent((item.Warning?"提示":"错误")+" · "+path+" › "+(item.Item??item.Field)+"  "+item.Message,
                    item.Rule+" · "+AssetDatabase.GetAssetPath(item.Source)),EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("定位", WorkbenchChrome.Standard,GUILayout.Width(44)))
                {
                    if (item.Rule=="timeline.window") LocateFrameIssue(item);
                    else if (item.Source is WorkbenchGraph graph) FocusGraphNode(graph,item.Item);
                    else if (item.Source is LevelLayout layout) OpenLevel(layout).FocusIssue(item.Item);
                    else if (item.Source is WeaponActionSet) EditorGUIUtility.PingObject(item.Source);
                    else OpenReference(item.Source);
                    CancelRepair(); repair=item;
                }
            }
            if (repair != null && repair.Source && repair.Source is not WeaponActionSet) DrawLinkRepair();
            if (repair?.Source is WeaponActionSet && (repair.Field=="ArrowPrefab" || repair.Field=="Model"))
            {
                var equipped=(WeaponActionSet)WorkbenchIssues.Effective(repair.Source);
                var current=repair.Field=="ArrowPrefab" ? equipped.ArrowPrefab : equipped.Model;
                EditorGUILayout.LabelField("当前值",current ? current.name : "未绑定");
                replacement=(GameObject)EditorGUILayout.ObjectField(repair.Source.name+" › "+repair.Field,replacement,typeof(GameObject),false);
                var knownOwners=checkedVersions.Keys.Where(a=>a && WorkbenchIssues.Dependencies(a).Contains(repair.Source)).Select(a=>a.name);
                var uses=string.Join("、",knownOwners);
                if (!string.IsNullOrEmpty(uses))
                    EditorGUILayout.LabelField("本次扫描发现的使用位置",uses,EditorStyles.wordWrappedMiniLabel);
                using var actions=new EditorGUILayout.HorizontalScope();
                using (new EditorGUI.DisabledScope(issueSuggestion!=null))
                    if (GUILayout.Button("AI 建议替换项", WorkbenchChrome.Standard))
                    {
                        issueCandidates=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath)
                            .OrderByDescending(s=>s.Contains("箭") || s.IndexOf("arrow",StringComparison.OrdinalIgnoreCase)>=0).Take(80).ToArray();
                        issueCancel?.Dispose(); issueCancel=new CancellationTokenSource();
                        issueSuggestion=GetAssistantPanel().SuggestIssue(repair.Message,issueCandidates,issueCancel.Token);
                    }
                using (new EditorGUI.DisabledScope(!replacement || EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("应用到草稿", WorkbenchChrome.Standard))
                    {
                        if (!AssetDatabase.Contains(replacement) || WorkbenchIssues.Revision(repair.Source)!=repair.Revision)
                            issueNotice="请选择项目资产，或重新定位已发生变化的字段。";
                        else
                        {
                            var weapon=WorkbenchDocumentStore.Edit((WeaponActionSet)repair.Source);
                            Undo.RecordObject(weapon,"修复装备引用");
                            if (repair.Field=="ArrowPrefab") weapon.ArrowPrefab=replacement; else weapon.Model=replacement;
                            WorkbenchDocumentStore.Notify(); QueueIssues(); GUIUtility.ExitGUI();
                        }
                    }
            }
        }

        private bool IsIssueVisible(WorkbenchIssue item)
        {
            if (!item.Source) return false;
            if (issueScope != 0) return true;
            if (page == LevelPage && levelPanel && item.Source is LevelLayout && !string.IsNullOrEmpty(levelPanel.CurrentElementId))
                return string.IsNullOrEmpty(item.Item) || item.Item == levelPanel.CurrentElementId;
            if (page == GraphPage && item.Source == graphSource && !string.IsNullOrEmpty(GraphEditor.SelectedNodeId))
                return string.IsNullOrEmpty(item.Item) || item.Item == GraphEditor.SelectedNodeId;
            return page != 0 || item.Rule != "timeline.window" || SelectedObject == null || item.Item == SelectedObject.Id;
        }

        private void DrawLinkRepair()
        {
            string[] targets;
            Action<string> write;
            string old;
            var source = WorkbenchIssues.Effective(repair.Source);
            if (source is LevelLayout level && repair.Item != null)
            {
                int index = Array.FindIndex(level.Data.Elements,e=>e.Id==repair.Item);
                if (index<0) return;
                var element=level.Data.Elements[index];
                targets=level.Data.Elements.Where(e=>e.Kind==LevelElementKind.Encounter).Select(e=>e.Id).Distinct().ToArray();
                old=element.EncounterId;
                if (string.IsNullOrEmpty(old) || targets.Contains(old)) return;
                write=id=>
                {
                    var draftLevel=WorkbenchDocumentStore.Edit((LevelLayout)repair.Source);
                    Undo.RecordObject(draftLevel,"修复遭遇区域");
                    draftLevel.Data.Elements[index].EncounterId=id;
                };
            }
            else if (source is WorkbenchGraph graph && graph.Edges != null)
            {
                int index=graph.Edges.FindIndex(e=>e!=null && e.From==repair.Item && graph.FindNode(e.From)!=null && graph.FindNode(e.To)==null);
                if(index<0) return;
                var edge=graph.Edges[index];
                old=edge.To;
                if (validatedLinkTargets == null)
                {
                    var copy=Instantiate(graph);
                    try
                    {
                        validatedLinkTargets=copy.Nodes.Where(n=>n!=null).Select(n=>n.Id).Where(id=>
                        { copy.Edges[index].To=id; return copy.Validate(out _); }).ToArray();
                    }
                    finally { DestroyImmediate(copy); }
                }
                targets=validatedLinkTargets;
                write=id=>
                {
                    var draftGraph=WorkbenchDocumentStore.Edit((WorkbenchGraph)repair.Source);
                    Undo.RecordObject(draftGraph,"修复节点连线");
                    draftGraph.Edges[index].To=id;
                };
            }
            else return;
            if(targets.Length==0) return;
            using var row=new EditorGUILayout.HorizontalScope();
            EditorGUILayout.LabelField("当前："+old,GUILayout.MaxWidth(130));
            var chosen=WorkbenchChrome.Popup(Array.IndexOf(targets,linkTarget), targets);
            if(chosen>=0) linkTarget=targets[chosen];
            using(new EditorGUI.DisabledScope(issueSuggestion!=null))
                if(GUILayout.Button("AI 建议", WorkbenchChrome.Standard))
                {
                    issueCandidates=targets;
                    issueCancel?.Dispose();issueCancel=new CancellationTokenSource();
                    issueSuggestion=GetAssistantPanel().SuggestIssue(repair.Message,targets,issueCancel.Token);
                }
            using(new EditorGUI.DisabledScope(!targets.Contains(linkTarget) || EditorApplication.isPlayingOrWillChangePlaymode))
                if(GUILayout.Button("应用到草稿", WorkbenchChrome.Standard))
                {
                    if(WorkbenchIssues.Revision(repair.Source)!=repair.Revision) {issueNotice="文档已变化，请重新定位。";return;}
                    write(linkTarget); WorkbenchDocumentStore.Notify(); QueueIssues(); GUIUtility.ExitGUI();
                }
        }
    }

    public sealed partial class LevelEditorWindow
    {
        internal string CurrentElementId => selectedId;
        internal string CurrentElementLabel => layoutSource && SelectedIndex >= 0 ? Elements[SelectedIndex].DisplayName : null;
        internal EnemyArchetype SelectedIssueEnemy => layoutSource && SelectedIndex>=0 ? Elements[SelectedIndex].Enemy : null;
        internal void FocusIssue(string id) { selectedId=id; RepaintPanel(); SceneView.RepaintAll(); }
    }

    internal sealed partial class WorkbenchAssistantWindow
    {
        internal Task<string> SuggestIssue(string reason,string[] candidates,CancellationToken cancellation) =>
            WorkbenchAssistantModel.Generate(endpoint,model,token,"从用户给出的候选项中选择一个与问题匹配的值，返回该项的完整纯文本。",
                reason+"\n"+string.Join("\n",candidates),cancellation);
    }
}

