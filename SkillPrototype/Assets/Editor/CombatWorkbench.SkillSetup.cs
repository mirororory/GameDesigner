using System;
using UnityEngine;
using UnityEditor;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        internal void DrawSkillSetup()
        {
            var source = WorkbenchTrials.Selected<SkillDefinition>("Skill");
            var next = (SkillDefinition)EditorGUILayout.ObjectField("试招技能",source,typeof(SkillDefinition),false);
            if (next != source) { ShowSkill(next); source = next; }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("创建横斩派生", WorkbenchChrome.Standard)) source = CreateSkillExample(true) ?? source;
                if (GUILayout.Button("创建三层印记", WorkbenchChrome.Standard)) source = CreateSkillExample(false) ?? source;
            }
            if (!source) return;
            var skill = WorkbenchDocumentStore.Edit(source);
            var data = new SerializedObject(skill);
            foreach (string key in new[]{"DisplayName","Spell","EntryMove","EntryAction","Passive","RefundOnInterrupt","EntryAction","FlowTrigger","FlowEventId","BaseDamageScale","EntryEvents","StaminaCost","Cooldown","RequiredTag","BlockedTag","Flow","Rules"})
            {
                var prop = data.FindProperty(key);
                if (prop != null) WorkbenchChrome.PropertyField(prop,true);
            }
            if (data.ApplyModifiedProperties()) WorkbenchDocumentStore.Notify();
            if (skill.Flow && GUILayout.Button("定位此技能的流程图", WorkbenchChrome.Standard)) FocusGraphNode(skill.Flow,skill.Flow.EntryNode);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("打开入口动作", WorkbenchChrome.Standard))
                    LocateGraphAction(Actions[(int)skill.EntryMove]);
                if (GUILayout.Button("复制入口动作并绑定…", WorkbenchChrome.Standard))
                    EditorApplication.delayCall += () => { if (this && source) CreateLinkedAction(source); };
            }
            if (skill.EntryAction && GUILayout.Button("查看共享入口的引用", WorkbenchChrome.Standard))
                FindUsage(skill.EntryAction);
        }

        private void CreateLinkedAction(SkillDefinition source)
        {
            if (!ResolvePoseDraft()) return;
            var skill = WorkbenchDocumentStore.Edit(source);
            var previous = skill.EntryAction;
            string path = EditorUtility.SaveFilePanelInProject("复制技能入口动作", source.name + "动作","asset","选择技能专用动作资产。");
            if (string.IsNullOrEmpty(path)) return;
            SyncResourceDrafts(false);
            var settings = CopySettings(previous ? WorkbenchDocumentStore.Edit(previous).Settings : CoreSettings().Get(skill.EntryMove));
            var priorVisual = presentation.FindVisuals(string.IsNullOrEmpty(settings.VisualKey) ? Actions[(int)skill.EntryMove] : settings.VisualKey);
            var variant = CreateInstance<SlashDefinition>();
            variant.Template = skill.EntryMove;
            settings.VisualKey = Guid.NewGuid().ToString("N");
            variant.SetAuthoredSettings(settings);
            AssetDatabase.CreateAsset(variant, AssetDatabase.GenerateUniqueAssetPath(path));
            Undo.RecordObject(skill, "绑定技能入口动作变体");
            skill.EntryAction = variant;
            if (priorVisual != null)
            {
                Undo.RecordObject(presentation, "复制技能动作表现");
                var copy = JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(priorVisual));
                copy.Key = settings.VisualKey;
                presentation.VisualActions.Add(copy);
            }
            WorkbenchDocumentStore.Notify();
            SelectResourceAction(variant);
            compactPage = 0;
            status = "已创建独立动作，技能绑定随草稿保存。";
        }

        private SkillDefinition CreateSkillExample(bool combo)
        {
            string label = combo ? "横斩命中接突刺" : "三层印记引爆";
            string path = EditorUtility.SaveFilePanelInProject("创建可编辑技能",label,"asset","为技能选择独立资产路径。");
            if (string.IsNullOrEmpty(path)) return null;
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            var skill = WriteSkillExample(combo,path,label);
            WorkbenchTrials.SelectDocument("Skill",skill);
            if (skill.Flow) FocusGraphNode(skill.Flow,skill.Flow.EntryNode);
            return skill;
        }
        internal static SkillDefinition WriteSkillExample(bool combo,string path,string label)
        {
            var skill = combo ? SkillExamples.CreateCombo() : SkillExamples.CreateMarks();
            skill.name = label;
            if (skill.Flow && !EditorUtility.IsPersistent(skill.Flow))
            {
                var flow = skill.Flow;
                flow.name = label + "流程";
                flow.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(flow,AssetDatabase.GenerateUniqueAssetPath(System.IO.Path.ChangeExtension(path,null)+"流程.asset"));
            }
            skill.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(skill,path);
            return skill;
        }
    }

    internal static partial class WorkbenchTrials
    {
        private static bool graphBindingFold;
        private static void DrawGraphBindings()
        {
            graphBindingFold = EditorGUILayout.Foldout(graphBindingFold,"试招使用的技能与角色图",true, WorkbenchChrome.Foldout);
            if (!graphBindingFold) return;
            var skill = Selected<SkillDefinition>("Skill");
            var next = (SkillDefinition)EditorGUILayout.ObjectField("技能",skill,typeof(SkillDefinition),false);
            if (next != skill) SelectDocument("Skill",next);
            DrawSeedControls();
            PickGraph(WorkbenchGraphKind.BehaviorTree,"敌人决策");
            PickGraph(WorkbenchGraphKind.LogicStateMachine,"敌人阶段");
            PickGraph(WorkbenchGraphKind.AnimationStateMachine,"角色动画");
            int frame=SessionState.GetInt(Session+"FollowFrame",-1);
            int nextFrame=EditorGUILayout.DelayedIntField("追加攻击帧（-1 关闭）",frame, WorkbenchChrome.Number);
            if(nextFrame!=frame) SessionState.SetInt(Session+"FollowFrame",Mathf.Clamp(nextFrame,-1,3600));
            if (GUILayout.Button("将当前绑定应用为游戏默认值", WorkbenchChrome.Standard))
            {
                var library=Resources.Load<CombatLibrary>("CombatLibrary");
                if (!library) return;
                Undo.RecordObject(library,"配置游戏默认技能与角色图");
                if (next)
                {
                    var slots=new System.Collections.Generic.List<SkillDefinition>(library.skills??Array.Empty<SkillDefinition>());
                    slots.RemoveAll(s=>!s || s==next || !s.Passive && !next.Passive && s.EntryMove==next.EntryMove); slots.Add(next); library.skills=slots.ToArray();
                }
                library.behavior=Selected<WorkbenchGraph>("BehaviorTree"); library.logic=Selected<WorkbenchGraph>("LogicStateMachine");
                library.animationGraph=Selected<WorkbenchGraph>("AnimationStateMachine");
                EditorUtility.SetDirty(library); AssetDatabase.SaveAssetIfDirty(library);
            }
        }
        private static void PickGraph(WorkbenchGraphKind kind,string label)
        {
            string key = kind.ToString();
            var current = Selected<WorkbenchGraph>(key);
            var picked = (WorkbenchGraph)EditorGUILayout.ObjectField(label,current,typeof(WorkbenchGraph),false);
            if (picked == current) return;
            if (!picked || picked.Kind == kind) SelectDocument(key,picked);
            else problem = label+"需要对应类型的图。";
        }
    }
}
