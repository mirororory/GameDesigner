using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    [Serializable] internal sealed class ActionEditList { public ActionEdit[] operations; }
    [Serializable] internal sealed class ActionEdit
    {
        public string kind;
        public int frame, end, index, percent;
        public Vector3 point;
        public bool onHit;
    }

    public sealed partial class CombatWorkbench
    {
        internal static string[] AssistantEffects => EffectNames;
        internal string AssistantAction => resourceAction ? resourceAction.name : Labels[action];
        internal int AssistantFrame => ActionVisuals.Frame(seconds);
        internal string AssistantGraphNode => GraphEditor.SelectedNodeId;
        internal SkillDefinition AssistantSkill
        {
            get
            {
                var skill = WorkbenchDocumentStore.Edit(WorkbenchTrials.Selected<SkillDefinition>("Skill"));
                return skill && skill.Flow && WorkbenchDocumentStore.Source(skill.Flow) == WorkbenchDocumentStore.Source(ActiveGraph)
                    ? skill : null;
            }
        }
        internal string AssistantIdentity => VisualKey + "|" + selectedObjectId + "|" + (resourceAction ? resourceAction.GetInstanceID() : 0)
            + "|" + Hash128.Compute(JsonUtility.ToJson(draft.Data) + EditorJsonUtility.ToJson(presentation)
                + (presentation.SwordEquipment ? EditorJsonUtility.ToJson(presentation.SwordEquipment) : ""));
        internal string AssistantContext()
        {
            var rows = WorkbenchTrials.ReadRecords().Where(r => r.Action == Id).Reverse().Take(6)
                .Select(r => ActionVisuals.Frame(r.TimelineSeconds) + "f " + r.Result + " " + r.Detail);
            string timing = Sword ? $" 起手={Mathf.RoundToInt(Shown.Get((SwordMove)action).Windup*60)}f 收招={Mathf.RoundToInt(Shown.Get((SwordMove)action).Recovery*60)}f" : "";
            string range = loopSelection ? $"循环选区 {ActionVisuals.Frame(loopFrom)}–{ActionVisuals.Frame(loopUntil)}f" : "未设循环选区";
            return $"{range} · 动作={AssistantAction} ({Id}) 当前={AssistantFrame}f 总长={Mathf.CeilToInt(Duration()*60)}f{timing}\n目标地面 X/Z={target.x:F2}/{target.y:F2}m；选中={SelectedObject?.Name ?? ControlNames[editControl]} {viewport?.AssistantGeometry()}\n上次试招：" + string.Join(" / ", rows);
        }
        internal void OpenAssistant()
        {
            EnsureDraft();
            if (!ResolvePoseDraft()) return;
            baseline = false;
            ShowAssistantPanel();
        }
        internal void FindAssistantAssets(string query, int type)
        {
            assetQuery = query ?? ""; SelectBuiltinAssetType(type); lastLibraryFilter = null;
            page = 0; libraryTab = 1; compactPage = 2; focusWorkspace = false; Repaint();
        }
        internal void FocusAssistantRecord(WorkbenchTrialRecord record) => WorkbenchTrials.FocusRecord(record, FocusTrialRecord);
        internal WorkbenchTrialRecord[] AssistantRecords() => WorkbenchTrials.ReadRecords().Where(r => r.Action == Id).ToArray();
        internal IEnumerable<WorkbenchTrialRecord> AssistantGraphRecords(string graphPath)
        {
            string guid = string.IsNullOrEmpty(graphPath) ? "" : AssetDatabase.AssetPathToGUID(graphPath);
            return WorkbenchTrials.ReadRecords().Where(r => r.Action == Id || !string.IsNullOrEmpty(guid) && r.GraphGuid == guid)
                .Reverse().Take(12).Reverse();
        }

        internal sealed class AssistantDraft : IDisposable
        {
            private readonly CombatWorkbench window;
            internal readonly string Identity;
            internal readonly PracticeSettingsData Data;
            internal readonly CombatPresentation Presentation;
            internal readonly List<string> Changes = new List<string>();
            internal string Key;
            internal readonly string Action;
            internal readonly float Charge;
            internal readonly GunPreviewOptions Options;
            internal Vector2 Target;
            private WeaponActionSet originalEquipment, workingEquipment;
            private readonly SwordMove move;
            private readonly bool sword;
            private readonly string selected;
            private bool changedVisuals;
            private readonly string variantKey;
            

            internal AssistantDraft(CombatWorkbench window)
            {
                this.window = window;
                Identity = window.AssistantIdentity; Action = window.Id; Key = window.VisualKey;
                selected = window.selectedObjectId;
                move = (SwordMove)window.action; sword = window.Sword;
                if (sword && window.resourceAction && string.IsNullOrEmpty(window.draft.Data.Get(move).VisualKey)
                    && Array.IndexOf(WorkbenchDraft.Library.swords, window.resourceAction) < 0)
                    variantKey = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(window.resourceAction));
                Target = window.target; Charge = window.charge; Options = window.Options;
                Data = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(window.draft.Data));
                Presentation = Instantiate(window.presentation);
                Presentation.hideFlags = HideFlags.HideAndDontSave;
            }
            private ActionVisuals Visuals()
            {
                if (!string.IsNullOrEmpty(variantKey) && Key != variantKey)
                {
                    var source = Presentation.FindVisuals(Key);
                    var settings = Data.Get(move); settings.VisualKey = Key = variantKey; Data.Set(move, settings);
                    if (source != null && Presentation.FindVisuals(Key) == null)
                    {
                        var copy = JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(source));
                        copy.Key = Key; Presentation.VisualActions.Add(copy);
                    }
                }
                changedVisuals = true;
                var seq = Presentation.FindVisuals(Key);
                if (seq != null) return seq;
                seq = new ActionVisuals { Key = Key }; Presentation.VisualActions.Add(seq); return seq;
            }
            private ActionScore Score()
            {
                if (!sword || move == SwordMove.Spin) return Visuals().Pose;
                var settings = Data.Get(move);
                if (settings.Score == null)
                {
                    settings.Score = ActionScore.FromLegacy(move, settings, Presentation);
                    Data.Set(move, settings);
                }
                return settings.Score;
            }
            private static void Require(bool value, string message)
            {
                if (!value) throw new ArgumentException(message);
            }
            internal void Edit(ActionEdit op)
            {
                Require(op != null && !string.IsNullOrEmpty(op.kind), "缺少编辑操作");
                Require(op.frame >= 0 && op.frame <= 3600, "帧超出 0–3600");
                Require(!float.IsNaN(op.point.sqrMagnitude) && op.point.sqrMagnitude <= 1e6f, "坐标或旋转无效");
                switch (op.kind)
                {
                    case "recovery": case "windup":
                        Require(sword && move != SwordMove.Spin, "当前动作没有该剑招时段");
                        var s = Data.Get(move); bool recovery = op.kind == "recovery";
                        Require(op.frame >= 2 && op.frame <= (recovery ? 102 : 120), "时长超出该阶段支持范围");
                        float before = recovery ? s.Recovery : s.Windup;
                        if (recovery) s.Recovery = op.frame / 60f; else s.Windup = op.frame / 60f;
                        Data.Set(move,s.Clamped());
                        Changes.Add($"{(recovery ? "收招" : "起手")}  {before*60:F1} → {op.frame} 帧");
                        break;
                    case "rotate":
                        Require(op.index >= 0 && op.index < ControlNames.Length, "未知关节");
                        Require(Mathf.Max(Mathf.Abs(op.point.x),Mathf.Abs(op.point.y),Mathf.Abs(op.point.z)) <= 180f,"单轴角度超出 ±180°");
                        var score = Score(); float time = op.frame / 60f;
                        var pose = score.SamplePose(time);
                        var key = score.Poses.FirstOrDefault(k => Mathf.Abs(k.Time-time)<.00001f);
                        if (key == null)
                        {
                            key = new ActionPoseKey { Time = time };
                            score.Poses = score.Poses.Append(key).ToArray();
                        }
                        key.Enabled = true;
                        key.Pose = SetControl(pose,op.index,true,op.point);
                        Changes.Add($"{ControlNames[op.index]} · {op.frame}f  {ControlValue(pose,op.index,true)} → {op.point}°");
                        break;
                    case "sound":
                        Require(sword && move != SwordMove.Spin && Enum.IsDefined(typeof(CombatCue),op.index),"动作或音效无效");
                        var soundScore=Score();
                        var cue=new ActionSound { Cue=(CombatCue)op.index, Time=op.frame/60f, FollowContact=op.onHit };
                        soundScore.Sounds=soundScore.Sounds.Append(cue).ToArray();
                        Changes.Add($"声音 {cue.Cue} · {(op.onHit ? "接触帧后" : "固定帧")} {op.frame}f");
                        break;
                    case "effect":
                        Require(op.index >= 0 && op.index < EffectNames.Length && op.end > op.frame && op.end <= 3600,"无效的特效或显示区间");
                        Visuals().Objects.Add(MakeBuiltinEffect(op.index,op.frame,op.end,op.onHit));
                        Changes.Add($"{EffectNames[op.index]}  {op.frame}–{op.end}f · {(op.onHit ? "接触触发" : "固定帧")}");
                        break;
                    case "markers": SuggestMarkers(); break;
                    case "tip": case "leftFoot": case "progress": case "edge": case "roll":
                        EditTrajectory(op); break;
                    default: throw new ArgumentException("不支持的编辑操作 " + op.kind);
                }
            }

            private void EditTrajectory(ActionEdit op)
            {
                Require(sword && move != SwordMove.Spin, "请先选择横斩、竖劈、快刺或剑气");
                var score = Score();
                var path = score.WeaponTrajectory;
                if (op.kind == "leftFoot")
                {
                    Require(path != null && path.Enabled, "请先创建剑尖轨迹");
                    if (!path.LockLeftFoot)
                    {
                        using var sample = new WorkbenchViewport();
                        path.LeftFootAnchor = sample.AssistantFootAnchor(this,move,path.Start,path.FootSpace);
                    }
                    path.LockLeftFoot = true; Changes.Add("轨迹约束 · 锁定左脚"); return;
                }
                if(op.kind=="progress")
                {
                    Require(path!=null && path.Enabled && path.End>path.Start,"请先创建剑尖轨迹");
                    float t=op.frame/60f;
                    Require(t>=path.Start && t<=path.End && op.percent>=0 && op.percent<=100,"进度设置超出轨迹或 0–100% 范围");
                    path.Progress ??= AnimationCurve.Linear(0,0,1,1);
                    float clock=Mathf.InverseLerp(path.Start,path.End,t);
                    var keys=path.Progress.keys.Where(k=>Mathf.Abs(k.time-clock)>.00001f).Append(new Keyframe(clock,op.percent/100f));
                    path.Progress.keys=keys.OrderBy(k=>k.time).ToArray();
                    Changes.Add($"路径进度 · {op.frame}f → {op.percent}%"); return;
                }
                if(op.kind=="edge" || op.kind=="roll")
                {
                    Require(path!=null && path.Enabled && path.Points?.Length>=2,"请先创建剑尖轨迹");
                    Require(op.point.magnitude<=312,"刃向需要输入欧拉角度");
                    Require(op.kind=="roll" ? path.Orientation==BladeOrientationMode.PathTangent : path.Orientation==BladeOrientationMode.Keyframed,
                        "沿路径切线模式请调整滚转，逐点朝向模式请调整欧拉角");
                }
                else Require(op.point.magnitude <= 12f,"目标点应在 12 米以内，以角色局部米为单位");
                if (path == null || !path.Enabled || path.Points == null || path.Points.Length < 2)
                {
                    float finish = Mathf.Max(Data.Get(move).Duration, (op.frame + 6)/60f);
                    path = score.WeaponTrajectory = new BladeTrajectory { Enabled = true, Start = 0, End = finish,
                        Space = BladeTrajectorySpace.Fighter, Progress = AnimationCurve.Linear(0,0,1,1),
                        Points = new[] { new BladeTrajectoryPoint { Time=0, Position=op.point + new Vector3(.4f,.2f,-.3f) },
                            new BladeTrajectoryPoint { Time=1, Position=op.point + new Vector3(-.4f,-.15f,-.15f) } } };
                }
                Require(op.kind!="tip" || path.Space == BladeTrajectorySpace.Fighter,"已有轨迹使用其他空间，请在轨迹面板转换后再应用角色局部点");
                float at = op.frame/60f;
                Require(at >= path.Start && at <= path.End && path.End > path.Start,"选定帧不在当前轨迹区间内");
                float fraction = Mathf.InverseLerp(path.Start,path.End,at);
                float u = Mathf.Clamp01(path.Progress != null && path.Progress.length > 0 ? path.Progress.Evaluate(fraction) : fraction);
                var points = path.Points.ToList();
                int i = points.FindIndex(p => Mathf.Abs(p.Time-u)<.0001f);
                var pnt = i >= 0 ? points[i] : InsertPathPoint(path,points,u);
                if(op.kind=="edge") pnt.EdgeEuler=op.point;
                else if(op.kind=="roll") pnt.Roll=op.point.z;
                else pnt.Position=op.point;
                path.Points = points.OrderBy(p => p.Time).ToArray();
                Changes.Add(op.kind=="roll" ? $"刃面滚转 · {op.frame}f → {op.point.z}°" : op.kind=="edge" ? $"刃向 · {op.frame}f → {op.point}°" : $"剑尖目标 · {op.frame}f → {op.point} m");
            }

            // Split the existing cubic before changing a channel, preserving the spatial path for an edge-only edit.
            private static BladeTrajectoryPoint InsertPathPoint(BladeTrajectory path,List<BladeTrajectoryPoint> points,float u)
            {
                path.TrySampleProgress(u,out var position,out var angle);
                var inserted=new BladeTrajectoryPoint { Time=u,Position=position,EdgeEuler=angle.eulerAngles };
                var before=points.Where(p=>p.Time<u).OrderByDescending(p=>p.Time).FirstOrDefault();
                var after=points.Where(p=>p.Time>u).OrderBy(p=>p.Time).FirstOrDefault();
                if(before!=null && after!=null)
                {
                    float t=Mathf.InverseLerp(before.Time,after.Time,u);
                    inserted.Roll=Mathf.Lerp(before.Roll,after.Roll,t);
                    var a=before.Position+before.OutTangent;
                    var b=after.Position+after.InTangent;
                    var p01=Vector3.Lerp(before.Position,a,t);
                    var p12=Vector3.Lerp(a,b,t);
                    var p23=Vector3.Lerp(b,after.Position,t);
                    inserted.InTangent=Vector3.Lerp(p01,p12,t)-position;
                    inserted.OutTangent=Vector3.Lerp(p12,p23,t)-position;
                    before.OutTangent=p01-before.Position; after.InTangent=p23-after.Position;
                }
                points.Add(inserted); return inserted;
            }

            private void SuggestMarkers()
            {
                var attachment = Presentation.FindVisuals(Key)?.Objects.Find(o => o.Id == selected && o.Target == VisualTarget.Model && o.Model && o.Socket == VisualSocket.RightHand);
                GameObject model = attachment?.Model ?? (Presentation.SwordEquipment ? Presentation.SwordEquipment.Model : null);
                Require(model, "请选中右手上的模型，或先绑定有模型的装备");
                var markers = WorkbenchWeaponSuggestions.Estimate(model);
                if (attachment != null) Visuals().Objects.Find(o=>o.Id == selected).Markers = markers;
                else
                {
                    if (!workingEquipment)
                    {
                        originalEquipment = Presentation.SwordEquipment;
                        workingEquipment = Instantiate(originalEquipment); workingEquipment.hideFlags = HideFlags.HideAndDontSave;
                        Presentation.SwordEquipment = workingEquipment;
                    }
                    workingEquipment.Markers = markers;
                }
                Changes.Add($"{model.name} · {(attachment != null ? "动作附件" : "共享装备")} 主握点 {markers.PrimaryGrip}，副握点 {markers.SupportGrip}，剑尖 {markers.Tip} m");
            }

            internal void Commit(int? transactionGroup = null)
            {
                Require(Changes.Count > 0 && Identity == window.AssistantIdentity && !window.poseDirty && !window.baseline,
                    "当前资产或草稿已变化，请重新生成");
                if (!transactionGroup.HasValue)
                {
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName("采纳编辑助手草稿");
                }
                int group = transactionGroup ?? Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(window.draft,"修改动作");
                if (changedVisuals) Undo.RegisterCompleteObjectUndo(window.presentation,"修改动作表现");
                if (workingEquipment) Undo.RegisterCompleteObjectUndo(originalEquipment,"设置武器标记");
                window.StopPlayback();
                try
                {
                    window.draft.Data = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(Data));
                    if (workingEquipment)
                    {
                        originalEquipment.Markers = workingEquipment.Markers;
                        EditorUtility.SetDirty(originalEquipment);
                    }
                    if (changedVisuals)
                    {
                        var old = window.presentation.FindVisuals(Key);
                        if (old != null) window.presentation.VisualActions.Remove(old);
                        window.presentation.VisualActions.Add(JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(Presentation.FindVisuals(Key))));
                    }
                    if (!transactionGroup.HasValue) Undo.CollapseUndoOperations(group);
                }
                catch
                {
                    if (!transactionGroup.HasValue) Undo.RevertAllDownToGroup(group);
                    throw;
                }
                window.status = "已采纳编辑助手草稿"; window.Repaint();
            }
            public void Dispose()
            {
                if (Presentation) DestroyImmediate(Presentation);
                if (workingEquipment) DestroyImmediate(workingEquipment);
            }
        }
    }
}
