using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssistantWindow : EditorWindow
    {
        private CombatWorkbench owner;
        private string prompt = "", notice, endpoint, model, token = "", requestIdentity, levelRevision, recordContext;
        private int tab, previewFrame;
        private bool settings, showContext, compare, structured;
        private Vector2 scroll;
        private WorkbenchViewport preview, originalView;
        private CombatWorkbench.AssistantDraft staged, original;
        private ActionEdit[] edits;
        private bool[] included;
        private string[] descriptions;
        private Task<string> pending;
        private Task<string[]> discovering;
        private string[] availableModels=Array.Empty<string>();
        private CancellationTokenSource cancel;
        private LevelLayout layout;
        private LevelLayoutData proposedLayout;
        private string[] levelChanges;
        private const string EndpointPref = "BladeLab.Assistant.Endpoint", ModelPref = "BladeLab.Assistant.Model";
        private static readonly string[] Tabs = { "动作与特效", "资产检索", "试招诊断", "关卡草稿", "图与规则" };

        internal void Attach(CombatWorkbench source) => owner = source;
        private void OnEnable()
        {
            endpoint = EditorPrefs.GetString(EndpointPref, "http://127.0.0.1:1234/v1/chat/completions");
            model = EditorPrefs.GetString(ModelPref, ""); settings = string.IsNullOrWhiteSpace(model); structured=EditorPrefs.GetBool(EndpointPref+".structured",true);
            EditorApplication.update += Poll;
        }
        private void OnDisable()
        {
            EditorApplication.update -= Poll; CancelPending(); ClearProposal(); token = "";
        }
        private void CancelPending()
        {
            cancel?.Cancel(); cancel?.Dispose(); cancel = null; pending = null; discovering=null;
        }
        private void ClearProposal()
        {
            preview?.Dispose(); preview = null; originalView?.Dispose(); originalView = null;
            staged?.Dispose(); staged = null; original?.Dispose(); original = null;
            graphReply = null; graphComparison = null; graphIncluded = null; graphCanApply = false;
            edits = null; descriptions = null; proposedLayout = null; levelChanges = null;
        }
        private void OnGUI()
        {
            using var menuScope = new WorkbenchMenu.Scope(this);
            using var fields = WorkbenchChrome.PaintEditorFields();
            WorkbenchChrome.Paint(new Rect(0, 0, position.width, position.height), WorkbenchChrome.Surface);
            DrawPanel();
        }

        internal void DrawPanel()
        {
            if (!owner)
            {
                if (GUILayout.Button("从战斗工作台打开", WorkbenchChrome.Standard)) { CombatWorkbench.Open(); GetWindow<CombatWorkbench>().OpenAssistant(); }
                return;
            }
            using (var area = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = area.scrollPosition;
                GUILayout.Label(owner.AssistantAction + "  ·  " + owner.AssistantFrame + "f", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(pending != null))
                {
                    int next = WorkbenchChrome.Segments(tab, Tabs, WorkbenchChrome.Tab);
                    if (next != tab) { ClearProposal(); notice = prompt = ""; tab = next; }
                }
                if (tab == 4 && !owner.ActiveGraph) { EditorGUILayout.HelpBox("先在工作台打开一张图。",MessageType.Info); return; }
                if (tab == 2) DrawRecords();
                if (tab == 3)
                {
                    using (new EditorGUI.DisabledScope(pending != null))
                    {
                        var picked = (LevelLayout)EditorGUILayout.ObjectField("关卡资产",layout,typeof(LevelLayout),false);
                        if (layout != picked) { ClearProposal(); layout = picked; }
                    }
                    if (!layout)
                    {
                        if (GUILayout.Button("打开关卡编辑器", WorkbenchChrome.Standard)) LevelEditorWindow.Open();
                        EditorGUILayout.HelpBox("选择要比较的关卡资产，可生成布局操作并在关卡窗口预览。",MessageType.Info);
                        return;
                    }
                }
                settings = EditorGUILayout.Foldout(settings,"模型连接",true, WorkbenchChrome.Foldout);
                if (settings)
                {
                    EditorGUI.BeginChangeCheck();
                    endpoint = EditorGUILayout.TextField("Chat Completions 地址",endpoint, WorkbenchChrome.Field);
                    model = EditorGUILayout.TextField("模型名",model, WorkbenchChrome.Field);
                    token = EditorGUILayout.PasswordField("密钥（仅本次）",token);
                    structured=EditorGUILayout.Toggle("请求 JSON Schema 输出",structured);
                    if (EditorGUI.EndChangeCheck()) { EditorPrefs.SetString(EndpointPref,endpoint); EditorPrefs.SetString(ModelPref,model); EditorPrefs.SetBool(EndpointPref+".structured",structured); availableModels=Array.Empty<string>(); }
                    using(new EditorGUI.DisabledScope(discovering!=null || pending!=null))
                        if(GUILayout.Button("从服务读取可用模型", WorkbenchChrome.Standard))
                        {
                            cancel=new CancellationTokenSource();
                            discovering=WorkbenchAssistantModel.Models(endpoint,token,cancel.Token);
                        }
                    if(availableModels.Length>0)
                    {
                        string[] choices=new[]{"选择模型…"}.Concat(availableModels).ToArray();
                        int current=Array.IndexOf(availableModels,model)+1;
                        int next=WorkbenchChrome.Popup(current, choices);
                        if(next>0 && next!=current) {model=availableModels[next-1]; EditorPrefs.SetString(ModelPref,model);}
                    }
                }
                GUILayout.Label(tab == 0 ? "描述要修改的动作" : tab == 1 ? "描述要找的素材" : tab == 2 ? "向模型询问试招记录" : tab == 4 ? "描述节点、数据线、技能规则或对应帧的修改" : "描述关卡修改",EditorStyles.boldLabel);
                prompt = EditorGUILayout.TextArea(prompt, WorkbenchChrome.TextArea,GUILayout.MinHeight(46));
                showContext = EditorGUILayout.Foldout(showContext,"查看发送给模型的内容",true, WorkbenchChrome.Foldout);
                if (showContext) EditorGUILayout.SelectableLabel(Context() + "\n" + prompt,EditorStyles.wordWrappedMiniLabel,GUILayout.MinHeight(65));
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(pending != null || discovering != null || string.IsNullOrWhiteSpace(prompt) || string.IsNullOrWhiteSpace(model)))
                        if (GUILayout.Button("发送给模型生成草稿", WorkbenchChrome.Standard)) StartRequest();
                    if (pending != null && GUILayout.Button("取消", WorkbenchChrome.Standard,GUILayout.Width(50))) { CancelPending(); notice="已取消"; }
                }
                using (new EditorGUILayout.HorizontalScope()) 
                {
                    if (GUILayout.Button("复制提示词", WorkbenchChrome.Standard)) EditorGUIUtility.systemCopyBuffer=Schema()+"\n"+Context()+"\n编辑要求："+prompt;
                    if (GUILayout.Button("从剪贴板导入建议", WorkbenchChrome.Standard))
                    {
                        try
                        {
                            CancelPending(); ClearProposal();
                            if(tab==4) graphRevision=GraphRevision();
                            if(tab==3) levelRevision=JsonUtility.ToJson(layout.Data);
                            AcceptReply(EditorGUIUtility.systemCopyBuffer);
                        }
                        catch(Exception e) { notice=e.Message; }
                    }
                }
                if (tab == 0) using (new EditorGUI.DisabledScope(pending != null)) DrawRecipes();
                if (tab == 1) DrawAssetResults();
                if (pending != null) GUILayout.Label("等待模型返回…", EditorStyles.miniLabel);
                if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice,MessageType.Info);
                if (tab == 4) DrawGraphProposal();
                if (tab == 0 && edits != null) DrawEdits();
                if (tab == 3 && proposedLayout != null)
                {
                    foreach (string line in levelChanges) GUILayout.Label(line,EditorStyles.wordWrappedLabel);
                    if (GUILayout.Button("在关卡编辑器比较与采纳", WorkbenchChrome.Standard))
                    {
                        if (JsonUtility.ToJson(layout.Data) == levelRevision) LevelEditorWindow.PreviewDraft(layout,proposedLayout);
                        else notice = "关卡已修改，请重新生成草稿";
                    }
                }
            }
        }
        private void DrawRecipes()
        {
            GUILayout.Label("离线工具",EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("估计握点与剑尖", WorkbenchChrome.Standard)) Stage(new[] { new ActionEdit {kind="markers"} });
                if (GUILayout.Button("木屑与命中火花", WorkbenchChrome.Standard))
                {
                    int frame = owner.AssistantFrame;
                    Stage(new[] { new ActionEdit {kind="effect",index=8,frame=frame,end=frame+18},
                        new ActionEdit {kind="effect",index=7,frame=frame+2,end=frame+12} });
                }
            }
        }
        private string Context()
        {
            if (tab == 4) return GraphContext();
            if (tab == 3) return layout ? JsonUtility.ToJson(layout.Data) : "";
            if (tab == 2) return string.Join("\n", owner.AssistantRecords().Select((r,i) => $"记录 {i} · {DescribeRecord(r)} · 图={r.GraphGuid}" +
                (r.HasMeleeGeometry ? $" · 距离={Vector3.Distance(r.AttackOrigin,r.TargetPosition):F2}m · 判定长度={r.AttackReach:F2}m" : "")));
            if (tab == 1) return "从项目资产中查找。输出关键词和类别，由工作台本地执行检索。";
            return owner.AssistantContext();
        }
        private const string EditSchema = "每项 kind 与字段如下，60fps，时长都是绝对帧数。"
            + "windup/recovery: frame 新时长; rotate: frame,index 关节,point{x,y,z}局部欧拉度; sound: frame,index 音效, onHit 表示相对动作接触帧; tip: frame,point{x,y,z}角色局部剑尖米坐标; progress: frame,percent 路径进度0~100; edge: frame,point 逐点刃向欧拉度; roll: frame,point.z 沿切线的刃面滚转度; leftFoot: 锁左脚; markers: 估计当前武器握点;"
            + "effect: index,frame,end,onHit。end 不含。onHit=true 仅在区间内实际接触时触发。未知要求用空 operations。关节按下列零基索引：";
        private static string ActionFields => EditSchema + string.Join("、",CombatWorkbench.ControlNames) + "。特效零基索引：" +
            string.Join("、",CombatWorkbench.AssistantEffects) + "。音效零基索引：" + string.Join("、",Enum.GetNames(typeof(CombatCue)));
        internal static string ActionSchema => "你是 Unity 动作编辑助手。只输出 JSON {operations:[...]}，1–32 项。" + ActionFields;
        private string Schema()
        {
            if (tab == 4) return GraphSchema();
            if (tab == 0) return ActionSchema;
            if (tab == 2) return "分析实际记录，返回单一 JSON {record:整数,explanation:中文说明}。record 使用列表中的索引。说明仅以该记录为证，信息不足时明确指出。";
            if (tab == 1) return "只输出 JSON {keyword:string,type:int}。关键词用于在本地匹配资源名、路径或标签。类型 " +
                string.Join("、", SearchTypes.Select((name, index) => $"{index} {name}")) + "。不知道名称时关键词可为空。";
            return "游戏关卡编辑。只输出 JSON {operations:[{Kind:0,Element:{Id,Label,Kind,Position:{x,y,z},Rotation:{x,y,z},Size:{x,y,z},Color:{r,g,b,a},EncounterId,EnemyKind}}]}。"
                + "Kind 0 Upsert/1 Remove（另填 Id）/2 SetAtmosphere（另填 Atmosphere）。Element.Kind 的编号依次是 "
                + string.Join(",",Enum.GetNames(typeof(LevelElementKind))) + "。用稳定唯一的 Id；保留未要求改变的元素。单位米。至多64项。";
        }
        private void StartRequest()
        {
            if (!WorkbenchAssistantModel.ValidEndpoint(endpoint,out _)) { notice = "服务地址无效"; return; }
            string context=Context();
            if (prompt.Length > 4000 || context.Length > 60000) { notice = "描述或选区过大，请缩小范围"; return; }
            ClearProposal(); notice=null; requestIdentity=owner.AssistantIdentity;
            if (tab==4) graphRevision=GraphRevision();
            if (tab==3) levelRevision=context;
            if (tab==2) recordContext=context;
            cancel = new CancellationTokenSource();
            pending = WorkbenchAssistantModel.Generate(endpoint,model,token,Schema(),context+"\n编辑要求："+prompt,cancel.Token,structured && tab!=4 ? tab : -1);
        }
        private void Poll()
        {
            if(discovering!=null && discovering.IsCompleted)
            {
                var list=discovering; discovering=null; cancel?.Dispose(); cancel=null;
                try { availableModels=list.GetAwaiter().GetResult(); notice=availableModels.Length==0?"服务未列出模型":$"发现 {availableModels.Length} 个模型"; }
                catch(Exception e) { notice=e.GetBaseException().Message; }
                RepaintPanel();
            }
            if (pending == null || !pending.IsCompleted) return;
            var task = pending; pending = null; cancel?.Dispose(); cancel=null;
            try
            {
                string json=task.GetAwaiter().GetResult();
                if (!owner || tab==0 && requestIdentity!=owner.AssistantIdentity || tab==2 && recordContext!=Context()) throw new ArgumentException("选区已变化，请重新生成");
                AcceptReply(json);
            }
            catch (Exception e) { notice = e.GetBaseException().Message; }
            RepaintPanel();
        }
        private void RepaintPanel()
        {
            if (owner) owner.Repaint();
            else Repaint();
        }
        private void AcceptReply(string json)
        {
                if(string.IsNullOrWhiteSpace(json) || json.Length>120000) throw new ArgumentException("草稿为空或过大");
                if (tab==4) StageGraph(json);
                else if (tab==0) Stage(JsonUtility.FromJson<ActionEditList>(json)?.operations);
                else if (tab==1) Search(JsonUtility.FromJson<SearchTerms>(json));
                else if (tab==2)
                {
                    var reply=JsonUtility.FromJson<DiagnosticReply>(json);
                    var records=owner.AssistantRecords();
                    if(reply==null || reply.record<0 || reply.record>=records.Length || string.IsNullOrWhiteSpace(reply.explanation)) throw new ArgumentException("回答缺少有效试招记录");
                    selectedRecord=records[reply.record]; owner.FocusAssistantRecord(selectedRecord.Value);
                    notice="模型解读 · "+ reply.explanation + "\\n实战记录 · " + selectedRecord.Value.Detail;
                }
                else
                {
                    if (!layout || levelRevision!=JsonUtility.ToJson(layout.Data)) throw new ArgumentException("关卡已变化，请重新生成");
                    var operations=JsonUtility.FromJson<LayoutEdits>(json)?.operations;
                    if (operations==null || operations.Length==0 || operations.Length>64) throw new ArgumentException("关卡建议需包含 1–64 项操作");
                    if (!LevelLayoutDraft.TryApply(layout.Data,operations,out proposedLayout,out var error)) throw new ArgumentException(error);
                    levelChanges=operations.Select(o=>o.Kind+" · "+(o.Kind == LevelDraftOperationKind.Upsert ? o.Element.DisplayName : o.Id)).ToArray();
                }
        }
        [Serializable] private sealed class DiagnosticReply { public int record; public string explanation; }
        [Serializable] private sealed class LayoutEdits { public LevelDraftOperation[] operations; }

        private void Stage(ActionEdit[] operations)
        {
            ClearProposal(); notice = null;
            try
            {
                if (operations==null || operations.Length==0 || operations.Length>32) throw new ArgumentException("没有可执行的编辑建议（每次 1–32 项）");
                edits=operations; included=edits.Select(_=>true).ToArray(); previewFrame=owner.AssistantFrame;
                original=new CombatWorkbench.AssistantDraft(owner);
                Rebuild();
                if (staged!=null) descriptions=staged.Changes.ToArray();
                else { string failure=notice; ClearProposal(); notice=failure; }
            }
            catch(Exception e) { ClearProposal(); notice=e.Message; }
        }
        private void Rebuild()
        {
            preview?.Dispose(); preview=null; staged?.Dispose(); staged=null;
            var next=new CombatWorkbench.AssistantDraft(owner);
            try
            {
                if (original.Identity!=next.Identity) throw new ArgumentException("源数据发生变化，请重新生成");
                for(int i=0;i<edits.Length;i++) if(included[i]) next.Edit(edits[i]);
                staged=next; notice=null;
            }
            catch(Exception e) { next.Dispose(); notice=e.Message; }
        }
        private void DrawEdits()
        {
            if(descriptions==null) return;
            GUILayout.Label("待采纳的修改",EditorStyles.boldLabel);
            for(int i=0;i<descriptions.Length;i++)
            {
                bool next=EditorGUILayout.ToggleLeft(descriptions[i],included[i]);
                if(next!=included[i]) { included[i]=next; Rebuild(); }
            }
            if(staged==null) return;
            compare=EditorGUILayout.ToggleLeft("并排比较原动作与草稿",compare);
            if(compare)
            {
                previewFrame=EditorGUILayout.IntSlider("预览帧",previewFrame,0,Mathf.Max(60,edits.Max(e=>Mathf.Max(e.frame,e.end))+24));
                using(new EditorGUILayout.HorizontalScope())
                {
                    DrawTake(ref originalView,original,"当前动作");
                    DrawTake(ref preview,staged,"所选草稿");
                }
            }
            using(new EditorGUI.DisabledScope(staged.Changes.Count==0))
                if(GUILayout.Button("采纳勾选项", WorkbenchChrome.Standard))
                    try { staged.Commit(); ClearProposal(); notice="已应用，可在工作台撤销"; }
                    catch(Exception e) { notice=e.Message; }
        }
        private void DrawTake(ref WorkbenchViewport view,CombatWorkbench.AssistantDraft take,string label)
        {
            using(new EditorGUILayout.VerticalScope())
            {
                GUILayout.Label(label,EditorStyles.centeredGreyMiniLabel);
                var rect=GUILayoutUtility.GetRect(100,205,GUILayout.ExpandWidth(true));
                view??=new WorkbenchViewport(); view.SetPresentation(take.Presentation); view.VisualKey=take.Key;
                view.ShowAssistantMarkers=edits.Any(e=>e.kind=="markers");
                if(Enum.TryParse(take.Action,out SwordMove move))
                    view.SetTrajectoryEditing(take.Data.Get(move).Score?.WeaponTrajectory,0,0,null,null,null,null,null,null);
                view.Draw(rect,take.Action,take.Data,previewFrame/60f,take.Charge,take.Options,ref take.Target);
            }
        }
    }
}
