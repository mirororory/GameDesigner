namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private WorkbenchGraph workbenchBehaviorGraph, workbenchLogicGraph;

        public void SetWorkbenchGraphs(WorkbenchGraph behavior, WorkbenchGraph logic, WorkbenchGraph animation)
            => SetWorkbenchGraphs(behavior, logic, animation, null);

        internal void SetWorkbenchGraphs(WorkbenchGraph behavior, WorkbenchGraph logic, WorkbenchGraph animation,
            System.Func<WorkbenchGraph, WorkbenchGraph> authoredGraph)
        {
            workbenchBehaviorGraph = behavior;
            workbenchLogicGraph = logic;
            SetEncounterGraphs(authoredGraph);
            if (fighterArt)
                fighterArt.SetAnimationGraph(animation, (graph, node, detail) =>
                    RecordGraphStep(graph, node, "玩家", detail, Elapsed), SettingsFor, key => Presentation.FindVisuals(key));
        }

        private void SetEncounterGraphs(System.Func<WorkbenchGraph, WorkbenchGraph> authoredGraph = null)
        {
            if (Encounter == null) return;
            for (int i = 0; i < Encounter.Count; i++)
            {
                var slime = Encounter[i];
                if (slime.IsRangeTarget) continue;
                slime.DecisionSubscribed = () => Watching(slime);
                slime.DecisionTrace = RecordEnemyDecision;
                var archetype = slime.Archetype;
                var behavior = archetype && archetype.Behavior ? archetype.Behavior : workbenchBehaviorGraph;
                var logic = archetype && archetype.Logic ? archetype.Logic : workbenchLogicGraph;
                if (authoredGraph != null && archetype)
                {
                    if (archetype.Behavior) behavior = authoredGraph(archetype.Behavior);
                    if (archetype.Logic) logic = authoredGraph(archetype.Logic);
                }
                slime.SetGraphs(behavior, logic, (graph, node, detail) =>
                    RecordGraphStep(graph, node, $"{slime.DisplayName} {slime.Id + 1}", detail, slime.PhaseElapsed));
                if (archetype && fighter) slime.InitializeAuthoredGraphState(fighter.position);
            }
        }
    }
}
