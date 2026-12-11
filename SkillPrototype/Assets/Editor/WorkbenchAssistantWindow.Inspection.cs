using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchAssistantWindow
    {
        [Serializable] private sealed class SearchTerms { public string keyword; public int type; }
        private Object[] results = Array.Empty<Object>();
        private string[] paths = Array.Empty<string>();
        private int searchType, resultType;
        private string resultQuery;
        private static readonly string[] SearchTypes =
        {
            "全部", "模型", "人物", "动作", "声音", "特效", "装备", "关卡", "状态图", "技能", "敌人原型", "状态效果"
        };
        private static readonly string[] GameplayAssetTypes =
        {
            nameof(WeaponActionSet), nameof(LevelLayout), nameof(WorkbenchGraph), nameof(SkillDefinition),
            nameof(EnemyArchetype), nameof(SkillStatusDefinition)
        };
        private void Search(SearchTerms terms)
        {
            if (terms == null || terms.type < 0 || terms.type >= SearchTypes.Length || (terms.keyword?.Length ?? 0)>128)
                throw new ArgumentException("检索条件无效");
            var tokens=(terms.keyword ?? "").Split(new[]{' ','、',','},StringSplitOptions.RemoveEmptyEntries);
            string[] types = terms.type switch {
                1 => new[]{"GameObject"}, 2 => new[]{"GameObject"}, 3 => new[]{"AnimationClip","SlashDefinition"},
                4 => new[]{"AudioClip"}, 5 => new[]{"GameObject"},
                0 => new[]{"GameObject","AnimationClip","SlashDefinition","AudioClip"}.Concat(GameplayAssetTypes).ToArray(),
                _ => new[]{GameplayAssetTypes[terms.type - 6]} };
            var found=types.SelectMany(t=>AssetDatabase.FindAssets("t:"+t,new[]{"Assets"})).Distinct()
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p)
                .SelectMany(p=>AssetDatabase.LoadAllAssetsAtPath(p).Where(a=>a && !a.name.StartsWith("__preview__")
                    && (a is AnimationClip || a==AssetDatabase.LoadMainAssetAtPath(p))).Select(a=>(asset:a,path:p)))
                .Where(v=>MatchesType(v.asset,terms.type))
                .Where(v=>tokens.All(word=>(v.asset.name+" "+v.path+" "+string.Join(" ",AssetDatabase.GetLabels(v.asset)))
                    .IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)).Take(100).ToArray();
            results=found.Select(v=>v.asset).ToArray(); paths=found.Select(v=>v.path).ToArray();
            searchType=resultType=terms.type; resultQuery=terms.keyword ?? ""; notice=$"{SearchTypes[terms.type]} · {results.Length} 项（最多显示 100 项）";
        }
        private static bool MatchesType(Object a,int type)
        {
            if(type==2) return a is GameObject character && character.GetComponentInChildren<Animator>(true);
            if(type==3) return a is AnimationClip || a is SlashDefinition;
            if(type==5) return a is GameObject effect && (effect.GetComponentInChildren<ParticleSystem>(true) ||
                effect.GetComponentsInChildren<MonoBehaviour>(true).Any(c=>c is IWorkbenchEffectSampler));
            if (type >= 6) return a.GetType().Name == GameplayAssetTypes[type - 6];
            return type==1?a is GameObject:type==4?a is AudioClip:true;
        }
        private void DrawAssetResults()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                searchType=WorkbenchChrome.Popup(searchType, SearchTypes);
                if(GUILayout.Button("按关键词在本地检索", WorkbenchChrome.Standard)) Search(new SearchTerms {keyword=prompt,type=searchType});
            }
            if(resultQuery!=null && GUILayout.Button("在工作台资产库查看与添加", WorkbenchChrome.Standard))
                owner.FindAssistantAssets(resultQuery, resultType >= 6 ? resultType + 2 : resultType);
            for(int i=0;i<results.Length;i++)
            {
                var asset=results[i]; if(!asset) continue;
                var row=EditorGUILayout.GetControlRect(false,23);
                if(row.Contains(Event.current.mousePosition) && Event.current.type==EventType.MouseDrag)
                {
                    DragAndDrop.PrepareStartDrag(); DragAndDrop.objectReferences=new[]{asset}; DragAndDrop.StartDrag(asset.name); Event.current.Use();
                }
                if(GUI.Button(row,new GUIContent(asset.name,AssetPreview.GetMiniThumbnail(asset),paths[i]),WorkbenchChrome.Small))
                { EditorGUIUtility.PingObject(asset); Selection.activeObject=asset; }
            }
        }
        private WorkbenchTrialRecord? selectedRecord;
        private void DrawRecords()
        {
            var records=owner.AssistantRecords();
            if(records.Length==0) EditorGUILayout.HelpBox("当前动作尚无试招记录。在试验场完成一次实战并返回后，可在此定位具体帧。",MessageType.Info);
            foreach(var r in records.Reverse().Take(12))
            {
                if(GUILayout.Button($"{ActionVisuals.Frame(r.TimelineSeconds)}f · {r.Detail}",WorkbenchChrome.Small))
                { selectedRecord=r; owner.FocusAssistantRecord(r); }
            }
            if(selectedRecord.HasValue && selectedRecord.Value.HasMeleeGeometry)
            {
                var r=selectedRecord.Value;
                var rect=GUILayoutUtility.GetRect(100,190,GUILayout.ExpandWidth(true));
                DrawFootprint(rect,r);
                GUILayout.Label($"木桩距判定起点 {Vector3.Distance(r.AttackOrigin,r.TargetPosition):F2} m · 判定距离 {r.AttackReach:F2} m",EditorStyles.wordWrappedLabel);
                GUILayout.Label("俯视记录  ·  橙色为木桩，青色为画面剑尖，轮廓为判定范围",EditorStyles.wordWrappedMiniLabel);
            }
            DrawTrajectoryAudit();
        }
        private static void DrawFootprint(Rect rect,WorkbenchTrialRecord r)
        {
            if(Event.current.type!=EventType.Repaint) return;
            EditorGUI.DrawRect(rect,new Color(.1f,.13f,.15f));
            Vector3 side=Vector3.Cross(Vector3.up,r.AttackForward.normalized);
            float scale=Mathf.Min(rect.width*.38f,rect.height*.7f)/Mathf.Max(1,r.AttackReach,(r.TargetPosition-r.AttackOrigin).magnitude,(r.RenderedTip-r.AttackOrigin).magnitude);
            Vector2 origin=new Vector2(rect.center.x,rect.yMax-24);
            Vector3 P(Vector3 p) { var d=p-r.AttackOrigin; return origin+new Vector2(Vector3.Dot(d,side),-Vector3.Dot(d,r.AttackForward))*scale; }
            Handles.BeginGUI(); Color previous=Handles.color; Handles.color=new Color(.53f,.76f,.72f);
            if(r.AttackHalfWidth<=0f)
            {
                var points=new Vector3[35]; points[0]=points[34]=origin;
                for(int i=0;i<=32;i++) points[i+1]=P(r.AttackOrigin+Quaternion.AngleAxis(Mathf.Lerp(-r.AttackAngle*.5f,r.AttackAngle*.5f,i/32f),Vector3.up)*r.AttackForward*r.AttackReach);
                Handles.DrawAAPolyLine(2,points);
            }
            else
            {
                float w=r.AttackHalfWidth;
                var pts=new Vector3[35];
                for(int i=0;i<=16;i++)
                {
                    float a=i*Mathf.PI/16f;
                    pts[i]=P(r.AttackOrigin+r.AttackForward*(r.AttackReach-w+w*Mathf.Sin(a))+side*w*Mathf.Cos(a));
                    pts[i+17]=P(r.AttackOrigin+r.AttackForward*(w-w*Mathf.Sin(a))-side*w*Mathf.Cos(a));
                }
                pts[34]=pts[0]; Handles.DrawAAPolyLine(2,pts);
            }
            Handles.color=new Color(1,.67f,.24f); Handles.DrawSolidDisc(P(r.TargetPosition),Vector3.forward,4);
            Handles.color=Color.cyan; Handles.DrawSolidDisc(P(r.RenderedTip),Vector3.forward,3);
            Handles.color=previous; Handles.EndGUI();
        }
        private string auditSummary;
        private (SlashDefinition asset,int frame,float error)[] auditResults=Array.Empty<(SlashDefinition,int,float)>();
        private float tolerance=.03f;
        private void DrawTrajectoryAudit()
        {
            EditorGUILayout.Space(); GUILayout.Label("项目剑尖轨迹检查",EditorStyles.boldLabel);
            tolerance=Mathf.Max(.001f,EditorGUILayout.FloatField("允许误差 (m)",tolerance, WorkbenchChrome.Number));
            if(GUILayout.Button("用当前装备逐帧检查各动作", WorkbenchChrome.Standard))
            {
                var hits=new System.Collections.Generic.List<(SlashDefinition asset,int frame,float error)>(); int count=0;
                string[] ids=AssetDatabase.FindAssets("t:SlashDefinition",new[]{"Assets"});
                try
                {
                    using var basis=new CombatWorkbench.AssistantDraft(owner);
                    for(int i=0;i<ids.Length;i++)
                    {
                        var asset=AssetDatabase.LoadAssetAtPath<SlashDefinition>(AssetDatabase.GUIDToAssetPath(ids[i]));
                        var path=asset.Settings.Score?.WeaponTrajectory;
                        if(path==null || !path.Enabled) continue;
                        if(EditorUtility.DisplayCancelableProgressBar("逐帧检查剑尖轨迹",asset.name,(float)i/ids.Length))
                        { auditSummary=$"已取消，已检查 {count} 个动作"; break; }
                        count++;
                        using var view=new WorkbenchViewport();
                        var finding=view.AuditPath(basis,asset,path,tolerance);
                        if(finding.HasValue) hits.Add((asset,finding.Value.frame,finding.Value.error));
                        auditSummary=$"已检查 {count} 个带轨迹的动作，{hits.Count} 个超差";
                    }
                    if(count==0) auditSummary="项目里还没有保存过启用剑尖轨迹的动作";
                }
                catch(Exception e) {auditSummary=e.Message;}
                finally {EditorUtility.ClearProgressBar(); auditResults=hits.OrderByDescending(h=>h.error).ToArray();}
            }
            if(!string.IsNullOrEmpty(auditSummary)) GUILayout.Label(auditSummary,EditorStyles.wordWrappedLabel);
            foreach(var hit in auditResults)
                if(GUILayout.Button($"{hit.asset.name} · {hit.frame}f · {hit.error:F3} m", WorkbenchChrome.Standard))
                    owner.OpenAuditFrame(hit.asset,hit.frame);
        }
    }
    internal sealed partial class WorkbenchViewport
    {
        internal string AssistantGeometry()
        {
            if(!fighter || !dummy) return "";
            var root=fighter.transform;
            return $"角色局部剑尖={root.InverseTransformPoint(fighter.BladeTipPosition):F3}，木桩中心={root.InverseTransformPoint(dummy.transform.position+Vector3.up*.98f):F3}，单位米";
        }
        internal bool ShowAssistantMarkers;
        internal Vector3 AssistantFootAnchor(CombatWorkbench.AssistantDraft take,SwordMove move,float time,BladeTrajectorySpace space)
        {
            SetPresentation(take.Presentation); EnsureScene(take.Data); fighter.ExternalVisualClock=true; VisualKey=take.Key;
            SampleTake(take.Data,take.Action,GunKind.None,true,move,take.Options,Vector3.forward,
                new Vector3(take.Target.x,0,take.Target.y),take.Charge,time);
            return CaptureFootAnchor(true,space);
        }
        internal (int frame,float error)? AuditPath(CombatWorkbench.AssistantDraft basis,SlashDefinition asset,BladeTrajectory path,float tolerance)
        {
            var move=asset.Template;
            var lib=WorkbenchDraft.Library;
            int slot=lib?Array.IndexOf(lib.swords,asset):-1;
            if(slot>=0) move=(SwordMove)slot;
            var data=JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(basis.Data));
            data.Set(move,asset.Settings); SetPresentation(basis.Presentation); EnsureScene(data);
            fighter.ExternalVisualClock=true; string action=move.ToString();
            VisualKey=string.IsNullOrEmpty(asset.Settings.VisualKey)?action:asset.Settings.VisualKey;
            var target=new Vector3(basis.Target.x,0,basis.Target.y);
            int first=Mathf.Max(0,Mathf.CeilToInt(path.Start*60f)),end=Mathf.FloorToInt(path.End*60f);
            if(end-first>3600) throw new ArgumentException(asset.name+" 的轨迹超过单次检查范围（3600帧）");
            for(int f=first;f<=end;f++)
            {
                SampleTake(data,action,GunKind.None,true,move,basis.Options,Vector3.forward,target,basis.Charge,f/60f);
                var d=fighter.TrajectoryDiagnostics;
                if(d.Active && d.TipError>tolerance) return (f,d.TipError);
            }
            return null;
        }
    }

    public sealed partial class CombatWorkbench
    {
        internal void OpenAuditFrame(SlashDefinition asset,int frame)
        {
            if(!ResolvePoseDraft() || !LeaveResourceAction()) return;
            SelectResourceAction(asset); seconds=frame/60f; StopPlayback(); page=0; Repaint();
        }
    }
}
