using UnityEngine;

namespace BladeLab
{
    public static class SkillExamples
    {
        private const string Mark = "练习印记";
        private const string ComboWindow = "horizontal-thrust-window";

        public static SkillDefinition CreateCombo()
        {
            var skill = Create("blade-lab.horizontal-thrust", "横斩命中接突刺");
            skill.StaminaCost = 8f;
            skill.EntryEvents = new[]
            {
                new ActionGameplayEvent
                {
                    Id = ComboWindow, EventId = ComboWindow, FollowWindup = true, Time = .04f, Duration = .18f
                }
            };
            skill.Rules = new[]
            {
                new SkillRule
                {
                    Id = "capture-horizontal-input", Trigger = SkillTrigger.Input, MatchMove = true,
                    Move = SwordMove.Horizontal, EventId = nameof(SwordMove.Horizontal), CaptureDuringCast = true,
                    Conditions = new[]
                    {
                        new SkillCondition { Kind = SkillConditionKind.HitConfirmed },
                        new SkillCondition { Kind = SkillConditionKind.InWindow, Key = ComboWindow }
                    },
                    Atoms = new[] { new SkillAtom { Kind = SkillAtomKind.ConsumeInput } }
                },
                new SkillRule
                {
                    Id = "horizontal-confirmed", Trigger = SkillTrigger.CastEnd, MatchMove = true,
                    Move = SwordMove.Horizontal, Conditions = new[]
                    {
                        new SkillCondition { Kind = SkillConditionKind.HitConfirmed },
                        new SkillCondition { Kind = SkillConditionKind.InputConfirmed }
                    }
                }
            };
            AddNode(skill.Flow, "entry", "技能输入", WorkbenchGraphNodeKind.Entry, 0, 80);
            AddNode(skill.Flow, "horizontal", "横斩", WorkbenchGraphNodeKind.SkillAction, 200, 80);
            AddNode(skill.Flow, "wait", "等横斩收招", WorkbenchGraphNodeKind.Wait, 400, 80, SkillTrigger.CastEnd.ToString());
            AddNode(skill.Flow, "confirm", "命中且已接收派生输入？", WorkbenchGraphNodeKind.SkillCondition, 600, 80, "horizontal-confirmed");
            AddNode(skill.Flow, "thrust", "突刺", WorkbenchGraphNodeKind.SkillAction, 800, 20, action: SwordMove.Thrust);
            AddNode(skill.Flow, "end", "技能结束", WorkbenchGraphNodeKind.End, 1000, 80);
            Link(skill.Flow, "entry", "horizontal");
            Link(skill.Flow, "horizontal", "wait");
            Link(skill.Flow, "wait", "confirm");
            Link(skill.Flow, "confirm", "thrust", WorkbenchGraphCondition.True);
            Link(skill.Flow, "confirm", "end", WorkbenchGraphCondition.False);
            Link(skill.Flow, "thrust", "end");
            return skill;
        }

        public static SkillDefinition CreateMarks()
        {
            var skill = Create("blade-lab.three-marks", "三层印记引爆");
            skill.BaseDamageScale = .5f;
            skill.FlowTrigger = SkillTrigger.Hit;
            skill.Rules = new[]
            {
                new SkillRule
                {
                    Id = "add-mark", Trigger = SkillTrigger.Hit,
                    Atoms = new[] { new SkillAtom { Kind = SkillAtomKind.AddBuff, Key = Mark, Value = 1f, Duration = 8f } }
                },
                new SkillRule
                {
                    Id = "third-mark", Trigger = SkillTrigger.Input,
                    Condition = new SkillCondition { Kind = SkillConditionKind.BuffStacks, Key = Mark, Value = 3f }
                },
                new SkillRule
                {
                    Id = "detonate", Trigger = SkillTrigger.Input,
                    Condition = new SkillCondition { Kind = SkillConditionKind.BuffStacks, Key = Mark, Value = 3f },
                    Atoms = new[]
                    {
                        new SkillAtom { Kind = SkillAtomKind.RemoveBuff, Key = Mark },
                        new SkillAtom { Kind = SkillAtomKind.DealDamage, Key = "印记引爆", Value = 36f, Radius = 1.25f },
                        new SkillAtom { Kind = SkillAtomKind.EmitEvent, Key = "三层印记引爆" }
                    }
                }
            };
            AddNode(skill.Flow, "entry", "命中后检查", WorkbenchGraphNodeKind.Entry, 0, 80);
            AddNode(skill.Flow, "check", "达到三层印记？", WorkbenchGraphNodeKind.SkillCondition, 200, 80, "third-mark");
            AddNode(skill.Flow, "burst", "消耗印记并引爆", WorkbenchGraphNodeKind.SkillAction, 400, 20, "detonate");
            AddNode(skill.Flow, "end", "结算结束", WorkbenchGraphNodeKind.End, 600, 80);
            Link(skill.Flow, "entry", "check");
            Link(skill.Flow, "check", "burst", WorkbenchGraphCondition.True);
            Link(skill.Flow, "check", "end", WorkbenchGraphCondition.False);
            Link(skill.Flow, "burst", "end");
            return skill;
        }

        private static SkillDefinition Create(string id, string label)
        {
            var skill = ScriptableObject.CreateInstance<SkillDefinition>();
            skill.name = label;
            skill.hideFlags = HideFlags.HideAndDontSave;
            skill.Id = id;
            skill.DisplayName = label;
            skill.Flow = ScriptableObject.CreateInstance<WorkbenchGraph>();
            skill.Flow.name = label + "流程";
            skill.Flow.hideFlags = HideFlags.HideAndDontSave;
            skill.Flow.Kind = WorkbenchGraphKind.SkillFlow;
            skill.Flow.EntryNode = "entry";
            return skill;
        }

        private static void AddNode(WorkbenchGraph graph, string id, string title, WorkbenchGraphNodeKind kind,
            float x, float y, string key = null, SwordMove action = SwordMove.Horizontal)
        {
            graph.Nodes.Add(new WorkbenchGraphNode
            {
                Id = id, Title = title, Kind = kind, Key = key, Action = action, Position = new Vector2(x, y)
            });
        }

        private static void Link(WorkbenchGraph graph, string from, string to,
            WorkbenchGraphCondition condition = WorkbenchGraphCondition.Always)
        {
            graph.Edges.Add(new WorkbenchGraphEdge { From = from, To = to, Condition = condition });
        }
    }
}
