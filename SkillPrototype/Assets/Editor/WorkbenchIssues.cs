using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed class WorkbenchIssue
    {
        internal ScriptableObject Source;
        internal string Rule, Field, Item, Message, Revision;
        internal string Action;
        internal int Frame;
        internal bool Warning;
    }

    internal static class WorkbenchIssues
    {
        internal static readonly Type[] Types = { typeof(LevelLayout), typeof(WeaponActionSet), typeof(WorkbenchGraph), typeof(SkillDefinition), typeof(EnemyArchetype), typeof(CombatPresentation), typeof(SlashDefinition) };
        internal static ScriptableObject Effective(ScriptableObject source) =>
            WorkbenchDocumentStore.ExistingDraft(source) ?? source;
        internal static string Revision(ScriptableObject source) => Hash128.Compute(EditorJsonUtility.ToJson(Effective(source))).ToString();

        internal static IEnumerable<ScriptableObject> Dependencies(ScriptableObject source)
        {
            if (!source) yield break;
            using var data = new SerializedObject(Effective(source));
            var p = data.GetIterator();
            while (p.Next(true))
                if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue is ScriptableObject asset &&
                    Types.Contains(asset.GetType()) && asset != source) yield return WorkbenchDocumentStore.Source(asset);
        }

        internal static IEnumerable<ScriptableObject> Closure(params ScriptableObject[] sources)
        {
            var pending = new Queue<ScriptableObject>(sources.Where(x => x));
            var seen = new HashSet<ScriptableObject>();
            while (pending.Count > 0)
            {
                var asset = pending.Dequeue();
                if (!seen.Add(asset)) continue;
                yield return asset;
                foreach (var dep in Dependencies(asset)) pending.Enqueue(dep);
            }
        }

        internal static List<WorkbenchIssue> Check(ScriptableObject source, ScriptableObject view = null)
        {
            var list = new List<WorkbenchIssue>();
            string rev = Revision(source);
            void Add(string rule,string field,string message,string item=null,bool warning=false) =>
                list.Add(new WorkbenchIssue {Source=source,Rule=rule,Field=field,Item=item,Message=message,Revision=rev,Warning=warning});
            var asset = view ? view : Effective(source);
            void CheckWindows(ActionVisuals action)
            {
                if (action?.Objects == null) return;
                foreach (var obj in action.Objects)
                {
                    if (obj?.Windows == null) continue;
                    foreach (var span in obj.Windows)
                    {
                        if (span != null && span.First>=0 && span.End>span.First) continue;
                        Add("timeline.window","Windows","显示区间需要非负起点，结束帧必须晚于开始帧。",obj.Id);
                        var issue=list[list.Count-1];
                        issue.Action=action.Key;
                        issue.Frame=Math.Max(0,span?.First??0);
                    }
                }
            }
            if(asset is CombatPresentation presentation && presentation.VisualActions!=null)
                foreach(var action in presentation.VisualActions) CheckWindows(action);
            if (asset is SlashDefinition definition)
            {
                CheckWindows(definition.OpeningVisuals);
                var settings = definition.Settings;
                foreach (var fault in AttackShapeIssues(settings))
                {
                    Add("action.collision", "Score.Hits", fault.message, fault.id);
                    var issue = list[list.Count - 1];
                    issue.Action = definition.Template.ToString();
                    issue.Frame = fault.frame;
                }
            }
            if (asset is WeaponActionSet weapon)
            {
                if (weapon.ArrowSlots?.Length > 0 && !weapon.ArrowPrefab)
                    Add("weapon.arrow","ArrowPrefab","箭矢槽已启用，请指定发射的弹体。");
                if (!weapon.Model) Add("weapon.model","Model","没有绑定装备显示模型。",warning:true);
                var projectile = weapon.ProjectileCollision;
                if (!string.IsNullOrEmpty(projectile.Id) && !projectile.Validate(out var collisionError))
                    Add("weapon.collision", "ProjectileCollision", collisionError);
            }
            if (asset is WorkbenchGraph graph && !graph.Validate(out string error,out string node))
                Add("graph.structure","Nodes",error,node);
            if (asset is SkillDefinition skill)
            {
                var copy = UnityEngine.Object.Instantiate(skill);
                try
                {
                    if (copy.Flow) copy.Flow = (WorkbenchGraph)Effective(copy.Flow);
                    if (!copy.Validate(out var reason)) Add("skill.rule","Flow",reason);
                }
                finally {UnityEngine.Object.DestroyImmediate(copy);}
            }
            if (asset is EnemyArchetype enemy)
            {
                var copy=UnityEngine.Object.Instantiate(enemy);
                try
                {
                    if(copy.Behavior) copy.Behavior=(WorkbenchGraph)Effective(copy.Behavior);
                    if(copy.Logic) copy.Logic=(WorkbenchGraph)Effective(copy.Logic);
                    if(copy.WeaponSet) copy.WeaponSet=(WeaponActionSet)Effective(copy.WeaponSet);
                    if (!copy.Collision.Validate(out string collisionError))
                        Add("enemy.collision", "Collision", collisionError);
                    else if (!copy.Validate(out var why)) Add("enemy.definition","Tuning",why);
                    foreach (var shape in MissingEnemyBones(copy.Collision, copy.ModelPrefab))
                        Add("enemy.hurtbox.bone", "Collision", $"受击体 {shape.DisplayName} 的骨骼 {shape.Anchor} 已缺失。", shape.Id, warning: true);
                }
                finally {UnityEngine.Object.DestroyImmediate(copy);}
            }
            if (asset is LevelLayout level)
            {
                var data=level.Data?.Copy();
                foreach (var spawn in data?.Elements ?? Array.Empty<LevelElement>())
                    if (spawn.Kind == LevelElementKind.EnemySpawn && spawn.OverrideCollision)
                    {
                        var archetype = (EnemyArchetype)Effective(spawn.Enemy);
                        foreach (var shape in MissingEnemyBones(spawn.ActorCollision, archetype ? archetype.ModelPrefab : null))
                            Add("level.hurtbox.bone", "Elements", $"{spawn.DisplayName} 的受击体 {shape.DisplayName} 缺少骨骼 {shape.Anchor}。",
                                spawn.Id, warning: true);
                    }
                // Validate related enemies separately against their effective graphs and equipment.
                if(data?.Elements!=null)
                    for(int index=0;index<data.Elements.Length;index++)
                        if(data.Elements[index].Enemy)
                        {
                            data.Elements[index].EnemyKind=data.Elements[index].Enemy.Kind;
                            data.Elements[index].Enemy=null;
                        }
                var report = LevelLayoutValidation.Check(data);
                foreach (var reason in report.Errors.Concat(report.Warnings))
                {
                    string id = level.Data?.Elements?.FirstOrDefault(e => !string.IsNullOrEmpty(e.Id) &&
                        (reason.StartsWith(e.Id + " ", StringComparison.Ordinal) || reason.StartsWith(e.Id + "：", StringComparison.Ordinal))).Id;
                    Add("level.layout","Elements",reason,id,report.Warnings.Contains(reason));
                }
            }
            return list;
        }

        private static IEnumerable<CombatShape> MissingEnemyBones(CombatBody body, GameObject model)
        {
            if (!body.Enabled) yield break;
            foreach (var shape in body.Hurtboxes ?? Array.Empty<CombatShape>())
            {
                if (shape.Disabled || string.IsNullOrEmpty(shape.Anchor)) continue;
                if (shape.Anchor == "Model" && !model || shape.Anchor.StartsWith("Model/", StringComparison.Ordinal) &&
                    (!model || !model.transform.Find(shape.Anchor.Substring(6)))) yield return shape;
            }
        }

        internal static string FirstError(params ScriptableObject[] roots)
        {
            foreach (var asset in Closure(roots))
            {
                var issue = Check(asset).FirstOrDefault(i => !i.Warning);
                if (issue != null) return asset.name+" · "+issue.Message;
            }
            return null;
        }

        internal static string CheckTrial(WorkbenchTrialRequest request, LevelLayout level)
        {
            var roots = new List<ScriptableObject> { level, WorkbenchTrials.Selected<SkillDefinition>("Skill"),
                WorkbenchTrials.Selected<WorkbenchGraph>("BehaviorTree"), WorkbenchTrials.Selected<WorkbenchGraph>("LogicStateMachine"),
                WorkbenchTrials.Selected<WorkbenchGraph>("AnimationStateMachine") };
            if (!string.IsNullOrEmpty(request.PresentationJson))
            {
                var loadout = ScriptableObject.CreateInstance<CombatPresentation>();
                try { EditorJsonUtility.FromJsonOverwrite(request.PresentationJson, loadout); roots.Add(loadout.SwordEquipment); }
                finally { UnityEngine.Object.DestroyImmediate(loadout); }
            }
            string error = FirstError(roots.ToArray());
            if (error != null || !PracticeSettingsData.TryRead(request.SettingsJson, out var settings)) return error;
            if (Enum.TryParse(request.Action, out SwordMove move) && Enum.IsDefined(typeof(SwordMove), move))
                return AttackShapeIssues(settings.Get(move)).Select(fault => fault.message).FirstOrDefault();
            if (Enum.TryParse(request.Action, out GunKind gun) && gun is GunKind.Pistol or GunKind.MachineGun)
            {
                var shape = settings.GetGun(gun).ProjectileCollision;
                if (!string.IsNullOrEmpty(shape.Id) && !shape.Validate(out string errorProjectile)) return errorProjectile;
            }
            return null;
        }

        private static IEnumerable<(string message, string id, int frame)> AttackShapeIssues(SlashSettings settings)
        {
            var score = settings.Score;
            foreach (var hurt in score?.HurtboxWindows ?? Array.Empty<ActionHurtboxWindow>())
            {
                if (hurt == null || !hurt.Enabled) continue;
                if (string.IsNullOrEmpty(hurt.HurtboxId) || !float.IsFinite(hurt.Start) || !float.IsFinite(hurt.End) ||
                    hurt.Start < 0f || hurt.End <= hurt.Start)
                    yield return ("受击关闭窗口需要指定受击体，且关闭帧须早于恢复帧。", hurt.Id,
                        float.IsFinite(hurt.Start) ? ActionVisuals.Frame(hurt.Start) : 0);
            }
            if (score?.UseAttackShapes != true || !score.RowEnabled(2)) yield break;
            var windows = score.Hits ?? Array.Empty<ActionHitWindow>();
            foreach (var window in windows)
            {
                if (window == null || !window.Enabled) continue;
                float begin = window.From(settings), end = window.Until(settings);
                int frame = float.IsFinite(begin) ? ActionVisuals.Frame(begin) : 0;
                if (!float.IsFinite(begin) || !float.IsFinite(end) || begin < 0f || end <= begin)
                    yield return ("攻击体窗口需要有效的首帧和晚于首帧的关闭帧。", window.Id, frame);
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var shape in window.AttackShapes ?? Array.Empty<CombatShape>())
                {
                    if (!shape.Validate(out string error)) yield return (error, window.Id, frame);
                    else if (!ids.Add(shape.Id)) yield return ("同一攻击窗口内有两个判定体使用相同标识。", window.Id, frame);
                }
            }
        }
    }
}

