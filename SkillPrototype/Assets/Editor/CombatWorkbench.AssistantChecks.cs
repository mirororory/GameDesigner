using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssistantWindow
    {
        internal static void VerifyPanel(CombatWorkbench owner)
        {
            var panel=CreateInstance<WorkbenchAssistantWindow>();
            try
            {
                panel.owner=owner; panel.position=new Rect(0,0,900,790); panel.ShowUtility();
                panel.Stage(new[] {new ActionEdit {kind="rotate",index=2,frame=18,point=new Vector3(0,25,0)},new ActionEdit {kind="recovery",frame=19}});
                panel.compare=true; panel.previewFrame=18;
                panel.SendEvent(new Event {type=EventType.Layout}); panel.SendEvent(new Event {type=EventType.Repaint});
                if(panel.staged==null || panel.preview==null || panel.originalView==null) throw new InvalidOperationException("对照视口未创建");
                panel.included[0]=false; panel.Rebuild();
                if(panel.staged.Changes.Count!=1) throw new InvalidOperationException("勾选的草稿项未独立应用");
                panel.tab=1; panel.Search(new SearchTerms {keyword="Slash",type=3});
                if(panel.results.Length==0) throw new InvalidOperationException("本地素材索引未返回现有动作");
            }
            finally {panel.Close();}
        }
    }

    public sealed partial class CombatWorkbench
    {
        public static void VerifyAssistant()
        {
            var w=CreateInstance<CombatWorkbench>();
            var model=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var equipment=CreateInstance<WeaponActionSet>();
            try
            {
                w.EnsureDraft(); w.Reload(); w.action=0; w.resourceAction=null; w.baseline=false;
                w.selectedObjectId=null; w.poseDirty=false; w.seconds=18/60f;
                var body=new GameObject("Marker root"); body.transform.SetParent(model.transform);
                equipment.Model=model; w.presentation.SwordEquipment=equipment;
                string initial=w.AssistantIdentity;
                using(var staged=new AssistantDraft(w))
                {
                    staged.Edit(new ActionEdit {kind="recovery",frame=23});
                    staged.Edit(new ActionEdit {kind="rotate",index=2,frame=18,point=new Vector3(0,35,0)});
                    staged.Edit(new ActionEdit {kind="effect",index=8,frame=18,end=30});
                    staged.Edit(new ActionEdit {kind="markers"});
                    Check(staged.Changes.Count==4 && staged.Data.Get(SwordMove.Horizontal).Score.Poses.Any(p=>Mathf.Abs(p.Pose.RightWristEuler.y-35)<.01f),
                        "Actual articulation is written to the variant");
                    Check(w.AssistantIdentity==initial && staged.Presentation.SwordEquipment!=equipment,"Proposals cannot change shared equipment or action");
                    var layer=staged.Presentation.FindVisuals(staged.Key).Objects.Last();
                    Check(layer.Visible(18) && !layer.Visible(30),"Assistant uses the same effect interval as editor");
                    staged.Commit(); Undo.FlushUndoRecordObjects();
                    Check(Mathf.Abs(w.draft.Data.Get(SwordMove.Horizontal).Recovery-23/60f)<.0001f && equipment.Markers.Enabled,"Applied action and markers");
                    Undo.PerformUndo();
                    Check(Mathf.Abs(w.draft.Data.Get(SwordMove.Horizontal).Recovery-23/60f)>.0001f && !equipment.Markers.Enabled,"Atomic undo across draft and equipment");
                }
                using(var staged=new AssistantDraft(w))
                {
                    staged.Edit(new ActionEdit {kind="tip",frame=18,point=new Vector3(.16f,1.1f,1.07f)});
                    var path=staged.Data.Get(SwordMove.Horizontal).Score.WeaponTrajectory;
                    Check(path.TrySample(.3f,out var position,out _) && (position-new Vector3(.16f,1.1f,1.07f)).magnitude<.001f,"Authored path includes requested contact frame");
                    staged.Edit(new ActionEdit {kind="leftFoot"});
                    Check(path.LockLeftFoot && path.LeftFootAnchor.sqrMagnitude>.000001f,"Foot lock captures the actual sole");
                    w.action=1;
                    bool blocked=false; try {staged.Commit();} catch(ArgumentException) {blocked=true;}
                    Check(blocked,"A stale proposal cannot overwrite another action"); w.action=0;
                }
                using(var staged=new AssistantDraft(w))
                {
                    bool refused=false; try { staged.Edit(new ActionEdit {kind="unknown"}); } catch(ArgumentException) {refused=true;}
                    Check(refused && staged.Changes.Count==0,"Unknown commands cannot mutate data");
                }
                Check(WorkbenchAssistantModel.ValidEndpoint("http://127.0.0.1:1234/v1/chat/completions",out _) &&
                    !WorkbenchAssistantModel.ValidEndpoint("http://example.org/v1",out _),"Local and remote service URLs");
                string decoded=WorkbenchAssistantModel.Decode("{\"choices\":[{\"message\":{\"content\":\"{\\\"operations\\\":[{\\\"kind\\\":\\\"windup\\\",\\\"frame\\\":12}]}\"}}]}");
                Check(JsonUtility.FromJson<ActionEditList>(decoded).operations[0].frame==12,"Provider response decoding");
                WorkbenchAssistantWindow.VerifyPanel(w);
                Debug.Log("WORKBENCH ASSISTANT VERIFIED");
            }
            finally { DestroyImmediate(w); DestroyImmediate(equipment); DestroyImmediate(model); }
        }
        public static void VerifyLocalModel()
        {
            string model=Environment.GetEnvironmentVariable("BLADELAB_QA_MODEL");
            if(string.IsNullOrEmpty(model)) throw new InvalidOperationException("请设置本机验收模型名 BLADELAB_QA_MODEL");
            string schema=WorkbenchAssistantWindow.ActionSchema;
            var response=Task.Run(()=>WorkbenchAssistantModel.Generate("http://127.0.0.1:1234/v1/chat/completions",model,"",schema,
                "动作=横斩 (Horizontal)，当前=18f，收招=24f。只将收招时长设为 19 帧。",CancellationToken.None,0)).GetAwaiter().GetResult();
            var list=JsonUtility.FromJson<ActionEditList>(response);
            Check(list?.operations?.Length==1 && list.operations[0].kind=="recovery" && list.operations[0].frame==19,"Local model returns requested edit");
            var window=CreateInstance<CombatWorkbench>();
            try
            {
                window.EnsureDraft(); window.action=0; window.baseline=false;
                using var staged=new AssistantDraft(window); staged.Edit(list.operations[0]);
                Check(Mathf.RoundToInt(staged.Data.Get(SwordMove.Horizontal).Recovery*60)==19,"Real model edit reaches draft");
            }
            finally { DestroyImmediate(window); }
            Debug.Log("WORKBENCH LOCAL MODEL VERIFIED");
        }
    }
}
