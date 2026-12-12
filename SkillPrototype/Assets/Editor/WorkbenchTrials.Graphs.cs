using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        [Serializable] private sealed class TrialDocument { public string Guid, Json; }
        [Serializable] private sealed class GraphLoadout
        {
            public MagicDocuments Magic;
            public string MagicDefense;
            public TrialDocument Skill, Flow, EntryAction, Behavior, Logic, Animation, Level, Equipment, SeedStatus;
            public TrialDocument[] EnemyGraphs, Archetypes, EnemyWeapons, EnemyActions;
            public string[] EnemyPresentationGuids;
        }
        private static readonly List<ScriptableObject> trialCopies = new List<ScriptableObject>();

        internal static T Selected<T>(string slot) where T : ScriptableObject =>
            AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(SessionState.GetString(Session + slot, "")));
        internal static void SelectDocument(string slot, ScriptableObject source)
        {
            SessionState.SetString(Session + slot, source ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(WorkbenchDocumentStore.Source(source))) : "");
        }
        private static TrialDocument Capture<T>(T source) where T : ScriptableObject
        {
            if (!source) return null;
            var draft = WorkbenchDocumentStore.Edit(source);
            return new TrialDocument { Guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), Json = EditorJsonUtility.ToJson(draft) };
        }
        private static string EnemyAssetGuid(Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        private static string CaptureGraphLoadout(WorkbenchTrialRequest request, LevelLayout level)
        {
            var skill = Selected<SkillDefinition>("Skill");
            var effectiveSkill = skill ? WorkbenchDocumentStore.Edit(skill) : null;
            var enemies = level ? WorkbenchDocumentStore.Edit(level).Data.Elements.Where(e => e.Kind == LevelElementKind.EnemySpawn && e.Enemy)
                .Select(e => e.Enemy).Distinct().ToArray() : Array.Empty<EnemyArchetype>();
            var enemyDrafts = enemies.Select(WorkbenchDocumentStore.Edit).ToArray();
            var weapons = enemyDrafts.Select(e => e.WeaponSet).Where(weapon => weapon).Distinct().ToArray();
            var weaponDrafts = weapons.Select(WorkbenchDocumentStore.Edit).ToArray();
            var attacks = enemyDrafts.Select(e => e.AttackAction)
                .Concat(weaponDrafts.SelectMany(weapon => (weapon.Actions ?? Array.Empty<WeaponActionBinding>())
                    .Where(binding => binding != null).Select(binding => binding.Action)))
                .Where(action => action).Distinct().ToArray();
            var enemyVisuals = enemyDrafts.SelectMany(e => new Object[] { e.ModelPrefab, e.AttackClip, e.ProjectilePrefab })
                .Concat(weaponDrafts.SelectMany(weapon => new Object[] { weapon.Model, weapon.ArrowPrefab }));
            var presentation = ScriptableObject.CreateInstance<CombatPresentation>();
            if (!string.IsNullOrEmpty(request.PresentationJson)) EditorJsonUtility.FromJsonOverwrite(request.PresentationJson, presentation);
            var magic = new List<ScriptableObject>();
            if(effectiveSkill && effectiveSkill.Spell)
            {
                magic.Add(skill);
                magic.Add(Selected<MagicFactionDefinition>("MagicDefense"));
                magic.Add(AssetDatabase.LoadAssetAtPath<SkillStatusDefinition>(AssetDatabase.GUIDToAssetPath(request.StatusGuid??"")));
            }
            foreach(var enemy in enemyDrafts)if(enemy.MagicSkill)magic.Add(enemy.MagicSkill);
            if(level)foreach(var e in WorkbenchDocumentStore.Edit(level).Data.Elements)
                if(e.Kind==LevelElementKind.Trigger && e.MagicSkill)magic.Add(e.MagicSkill);
            var loadout = new GraphLoadout
            {
                Magic = magic.Count>0 ? MagicDocuments.Capture(magic.ToArray()) : null,
                MagicDefense = AssetDatabase.GetAssetPath(Selected<MagicFactionDefinition>("MagicDefense")),
                Skill = Capture(skill),
                Flow = Capture(effectiveSkill ? effectiveSkill.Flow : null),
                EntryAction = Capture(effectiveSkill ? effectiveSkill.EntryAction : null),
                Behavior = Capture(Selected<WorkbenchGraph>("BehaviorTree")),
                Logic = Capture(Selected<WorkbenchGraph>("LogicStateMachine")),
                Animation = Capture(Selected<WorkbenchGraph>("AnimationStateMachine")),
                EnemyGraphs = enemyDrafts.SelectMany(e => new[] { e.Behavior, e.Logic }).Where(g => g).Distinct().Select(Capture).ToArray(),
                Archetypes = enemies.Select(Capture).ToArray(),
                EnemyWeapons = weapons.Select(Capture).ToArray(),
                EnemyActions = attacks.Select(Capture).ToArray(),
                EnemyPresentationGuids = enemyVisuals.Where(asset => asset).Select(EnemyAssetGuid)
                    .Where(guid => !string.IsNullOrEmpty(guid)).Distinct().OrderBy(guid => guid, StringComparer.Ordinal).ToArray(),
                Level = Capture(level),
                Equipment = Capture(presentation.SwordEquipment),
                SeedStatus = Capture(AssetDatabase.LoadAssetAtPath<SkillStatusDefinition>(AssetDatabase.GUIDToAssetPath(request.StatusGuid ?? "")))
            };
            UnityEngine.Object.DestroyImmediate(presentation);
            return JsonUtility.ToJson(loadout);
        }
        private static T Restore<T>(TrialDocument doc) where T : ScriptableObject
        {
            if (doc == null || string.IsNullOrEmpty(doc.Guid)) return null;
            var copy = ScriptableObject.CreateInstance<T>();
            EditorJsonUtility.FromJsonOverwrite(doc.Json, copy);
            copy.hideFlags = HideFlags.HideAndDontSave;
            trialCopies.Add(copy);
            if (copy is WorkbenchGraph graph && game != null)
            {
                game.TrialGraphIds[graph] = doc.Guid;
                game.TrialGraphRevisions[graph] = ContentRevision(doc.Json);
            }
            return copy;
        }
        private static void BindGraphs(WorkbenchTrialRequest request)
        {
            string json = SessionState.GetString(Session + "GraphLoadout", "");
            if (json.Length == 0 || request == null) return;
            var loadout = JsonUtility.FromJson<GraphLoadout>(json);
            var skill = Restore<SkillDefinition>(loadout.Skill);
            var copies=loadout.Magic?.Restore(trialCopies);
            game.TrialSpellCopies=copies;
            game.TrialSeedStatus = Restore<SkillStatusDefinition>(loadout.SeedStatus);
            foreach(string id in WorkbenchAssetCatalog.FindActive("t:WorkbenchGraph"))
            {
                var source=AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(AssetDatabase.GUIDToAssetPath(id));
                if(source) game.TrialGraphIds[source]=id;
            }
            if (skill)
            {
                skill.Flow = Restore<WorkbenchGraph>(loadout.Flow);
                var entryAction = Restore<SlashDefinition>(loadout.EntryAction);
                if (entryAction) skill.EntryAction = entryAction;
                if(skill.Spell && loadout.Magic?.Items?.Count>0)
                {
                    var root=AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(loadout.Skill.Guid));
                    if(root && copies.TryGetValue(root,out var frozen))skill.Spell=((SkillDefinition)frozen).Spell;
                    if(!string.IsNullOrEmpty(loadout.MagicDefense))
                    {
                        var defense=AssetDatabase.LoadAssetAtPath<MagicFactionDefinition>(loadout.MagicDefense);
                        if(defense && copies.TryGetValue(defense,out var copy))game.DummyFaction=(MagicFactionDefinition)copy;
                    }
                    var seed=AssetDatabase.LoadAssetAtPath<SkillStatusDefinition>(AssetDatabase.GUIDToAssetPath(request.StatusGuid??""));
                    if(seed && copies.TryGetValue(seed,out var initial))game.TrialSeedStatus=(SkillStatusDefinition)initial;
                }
                game.SetSkill(skill);
                if (request.Scenario==WorkbenchScenario.Selected) request.Action=skill.EntryMove.ToString();
            }
            var enemyGraphs = new Dictionary<WorkbenchGraph, WorkbenchGraph>();
            foreach (var doc in loadout.EnemyGraphs ?? Array.Empty<TrialDocument>())
            {
                var source = AssetDatabase.LoadAssetAtPath<WorkbenchGraph>(AssetDatabase.GUIDToAssetPath(doc.Guid));
                if (source) enemyGraphs.Add(source, Restore<WorkbenchGraph>(doc));
            }
            var enemyWeapons = (loadout.EnemyWeapons ?? Array.Empty<TrialDocument>())
                .ToDictionary(doc => doc.Guid, doc => Restore<WeaponActionSet>(doc));
            var enemyActions = (loadout.EnemyActions ?? Array.Empty<TrialDocument>())
                .ToDictionary(doc => doc.Guid, doc => Restore<SlashDefinition>(doc));
            var archetypes = new Dictionary<EnemyArchetype, EnemyArchetype>();
            foreach (var doc in loadout.Archetypes ?? Array.Empty<TrialDocument>())
            {
                var source = AssetDatabase.LoadAssetAtPath<EnemyArchetype>(AssetDatabase.GUIDToAssetPath(doc.Guid));
                if (!source) continue;
                var frozen = Restore<EnemyArchetype>(doc);
                if(frozen.MagicSkill && copies!=null && copies.TryGetValue(frozen.MagicSkill,out var spell))
                    frozen.MagicSkill=(SkillDefinition)spell;
                if (frozen.WeaponSet && enemyWeapons.TryGetValue(EnemyAssetGuid(frozen.WeaponSet), out var weapon))
                    frozen.WeaponSet = weapon;
                SlashDefinition attack = frozen.EffectiveAttack;
                if (attack && enemyActions.TryGetValue(EnemyAssetGuid(attack), out var action))
                    frozen.AttackAction = action;
                archetypes.Add(source, frozen);
            }
            if (request.AuthoredLevel) game.BindWorkbenchEnemyArchetypes(enemy => archetypes.TryGetValue(enemy, out var frozen) ? frozen : enemy);
            game.SetWorkbenchGraphs(Restore<WorkbenchGraph>(loadout.Behavior), Restore<WorkbenchGraph>(loadout.Logic),
                Restore<WorkbenchGraph>(loadout.Animation), graph => enemyGraphs.TryGetValue(graph, out var draft) ? draft : graph);
            game.TrialDraftRevision = ContentRevision(json + request.SettingsJson + request.PresentationJson);
        }

        private static string ContentRevision(string content) => Hash128.Compute(content ?? "").ToString().Substring(0, 8);
        private static void ReleaseGraphCopies()
        {
            foreach (var copy in trialCopies) if (copy) UnityEngine.Object.DestroyImmediate(copy);
            trialCopies.Clear();
        }
    }
}
