using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeLab.Editor
{
    public static class WorkbenchContentWorkflowChecks
    {
        [MenuItem("Tools/Blade Lab/验证敌人变体和遭遇模板")]
        public static void Run()
        {
            string name = "BladeLabContentWorkflow_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", name);
            string folder = "Assets/" + name;
            try
            {
                CheckVariant(folder);
                CheckTemplates(folder);
                Debug.Log("BladeLab content workflow checks passed.");
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        private static T Create<T>(string path) where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static GameObject Prefab(string folder, string name)
        {
            var preview = new GameObject(name);
            try { return PrefabUtility.SaveAsPrefabAsset(preview, folder + "/" + name + ".prefab"); }
            finally { UnityEngine.Object.DestroyImmediate(preview); }
        }

        private static void CheckVariant(string folder)
        {
            var transaction = EnemyVariantTransaction.instance;
            Require(transaction.Active == null, "Finish the current variant transaction before running the check.");
            EnemyArchetype original = Create<EnemyArchetype>(folder + "/Original.asset");
            WeaponActionSet weapon = Create<WeaponActionSet>(folder + "/Weapon.asset");
            SlashDefinition action = Create<SlashDefinition>(folder + "/Action.asset");
            GameObject model = Prefab(folder, "SharedModel");
            GameObject orb = Prefab(folder, "Orb");
            GameObject ice = Prefab(folder, "Ice");
            weapon.Actions = new[]
            {
                new WeaponActionBinding { Action = action, InputSlot = SwordMove.Horizontal },
                new WeaponActionBinding { Action = action, InputSlot = SwordMove.Vertical }
            };
            original.Kind = SlimeKind.Spitter;
            original.Tuning = SlimeTuning.Default(SlimeKind.Spitter);
            original.WeaponSet = weapon;
            original.AttackAction = action;
            original.ProjectilePrefab = orb;
            original.ModelPrefab = model;
            foreach (var asset in new ScriptableObject[] { original, weapon, action })
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            var sourceLayout = Create<LevelLayout>(folder + "/Binding.asset");
            sourceLayout.Data = LevelEditorWindow.StarterLayout();
            int spawnIndex = Array.FindIndex(sourceLayout.Data.Elements, e => e.Kind == LevelElementKind.EnemySpawn);
            sourceLayout.Data.Elements[spawnIndex].Enemy = original;
            EditorUtility.SetDirty(sourceLayout);
            AssetDatabase.SaveAssetIfDirty(sourceLayout);
            var draft = WorkbenchDocumentStore.Edit(original);
            draft.Tuning.AttackRange += 1f;
            var weaponDraft = WorkbenchDocumentStore.Edit(weapon);
            weaponDraft.ArrowHalfWidth = .25f;
            var trial = new WorkbenchTrialRequest { AuthoredLevel = true };
            const string practiceScene = "Assets/Scenes/Practice.unity";
            string initialVersion = WorkbenchTrials.CheckableTrialVersion(trial, sourceLayout, practiceScene);
            var actionDraft = WorkbenchDocumentStore.Edit(action);
            SlashSettings changedAttack = actionDraft.Settings;
            changedAttack.Damage += 1;
            actionDraft.SetAuthoredSettings(changedAttack);
            Require(WorkbenchTrials.CheckableTrialVersion(trial, sourceLayout, practiceScene) != initialVersion,
                "Editing a referenced attack action affects the next trial version.");
            WorkbenchDocumentStore.Discard(action);
            string variantPath = folder + "/Variant.asset";
            string copiedWeapon = folder + "/VariantWeapon.asset";
            string copiedAction = folder + "/VariantAction.asset";
            string originalId = EnemyVariantTransaction.Id(original);
            string weaponId = EnemyVariantTransaction.Id(weapon);
            string actionId = EnemyVariantTransaction.Id(action);
            EnemyVariantJob BuildJob()
            {
                var job = new EnemyVariantJob
                {
                    DisplayName = "冰箭哨兵",
                    Layout = EnemyVariantTransaction.Id(sourceLayout),
                    SpawnId = sourceLayout.Data.Elements[spawnIndex].Id
                };
                job.Copies.Add(new EnemyVariantCopy { Original = originalId, Path = variantPath });
                job.Copies.Add(new EnemyVariantCopy { Original = weaponId, Path = copiedWeapon });
                job.Copies.Add(new EnemyVariantCopy { Original = actionId, Path = copiedAction });
                job.References.Add(new EnemyVariantReference { Owner = originalId, Property = "WeaponSet", Original = weaponId });
                job.References.Add(new EnemyVariantReference { Owner = originalId, Property = "AttackAction", Original = actionId });
                job.References.Add(new EnemyVariantReference { Owner = weaponId, Property = "Actions.Array.data[0].Action", Original = actionId });
                job.References.Add(new EnemyVariantReference { Owner = weaponId, Property = "Actions.Array.data[1].Action", Original = actionId });
                job.References.Add(new EnemyVariantReference
                {
                    Owner = originalId, Property = "ProjectilePrefab", Original = EnemyVariantTransaction.Id(orb),
                    Replacement = EnemyVariantTransaction.Id(ice)
                });
                return job;
            }

            try
            {
                transaction.Begin(BuildJob());
                Create<WeaponActionSet>(copiedWeapon);
                bool interrupted = false;
                try { transaction.Complete(); }
                catch (InvalidOperationException) { interrupted = true; }
                var layout = WorkbenchDocumentStore.Edit(sourceLayout);
                Require(interrupted && layout.Data.Elements[spawnIndex].Enemy == original, "A path collision never changes the spawn binding.");
                Require(AssetDatabase.DeleteAsset(copiedWeapon), "The check can remove the colliding fixture.");
                Require(!EnemyVariantTransaction.PathIsOccupied(copiedWeapon), "A recently deleted asset must not keep its path occupied.");
                transaction.Complete();
                EnemyArchetype variant = AssetDatabase.LoadAssetAtPath<EnemyArchetype>(variantPath);
                Require(variant && variant.DisplayName == "冰箭哨兵" && variant.ModelPrefab == model &&
                    variant.EffectiveProjectile == ice && original.EffectiveProjectile == orb, "The variant shares the model and changes only its projectile.");
                Require(variant.Tuning.AttackRange == draft.Tuning.AttackRange &&
                    variant.Tuning.AttackRange != original.Tuning.AttackRange, "The variant copies the current draft values.");
                Require(variant.AttackAction != action && variant.WeaponSet != weapon &&
                    variant.WeaponSet.Actions.All(binding => binding.Action == variant.AttackAction),
                    "Repeated references to the attack use the same copy.");
                Require(variant.WeaponSet.ArrowHalfWidth == .25f && weapon.ArrowHalfWidth != .25f,
                    "A copied dependency carries its current draft values.");
                Require(layout.Data.Elements[spawnIndex].Enemy == variant && sourceLayout.Data.Elements[spawnIndex].Enemy == original,
                    "Applying the variant only updates the selected spawn in the draft.");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Require(layout.Data.Elements[spawnIndex].Enemy == original && AssetDatabase.LoadAssetAtPath<EnemyArchetype>(variantPath) == variant,
                    "Undo restores the spawn binding while keeping the Unity asset files.");
            }
            finally
            {
                if (transaction.Active != null) transaction.Clean();
                WorkbenchDocumentStore.Discard(original);
                WorkbenchDocumentStore.Discard(weapon);
                WorkbenchDocumentStore.Discard(sourceLayout);
            }
        }

        private static void CheckTemplates(string folder)
        {
            var layout = Create<LevelLayout>(folder + "/Layout.asset");
            layout.Data = LevelEditorWindow.StarterLayout();
            layout.Data.LayerNames = new[] { "旧关卡", "地形细节", "灯光", "交互", "敌军" };
            LevelElement anchor = layout.Data.Elements.First(e => e.Kind == LevelElementKind.Encounter);
            anchor.Rotation = Vector3.up * 40f;
            LevelElement guard = layout.Data.Elements.First(e => e.Kind == LevelElementKind.EnemySpawn);
            LevelElement exit = layout.Data.Elements.First(e => e.Kind == LevelElementKind.Exit);
            LevelElement trigger = LevelEditorWindow.DefaultElement(LevelElementKind.Trigger);
            trigger.Id = "external";
            trigger.EncounterId = "distant";
            var template = Create<LevelEncounterTemplate>(folder + "/Encounter.asset");
            template.Elements = LevelEditorWindow.CaptureEncounterTemplate(new[] { anchor, guard, exit, trigger }, anchor);
            EditorUtility.SetDirty(template);
            AssetDatabase.SaveAssetIfDirty(template);
            var first = LevelEditorWindow.ExpandEncounterTemplate(template, new Vector3(-3f, 0f, -1f),
                Quaternion.Euler(0f, 90f, 0f), new Dictionary<string, string> { [trigger.Id] = anchor.Id });
            var second = LevelEditorWindow.ExpandEncounterTemplate(template, new Vector3(3f, 0f, 1f),
                Quaternion.Euler(0f, 180f, 0f), new Dictionary<string, string> { [trigger.Id] = "" });
            Require(first[1].EncounterId == first[0].Id && second[1].EncounterId == second[0].Id &&
                first[2].EncounterId == first[0].Id && second[2].EncounterId == second[0].Id &&
                first[0].Id != second[0].Id && first[3].EncounterId == anchor.Id && second[3].EncounterId == "",
                "Both placements have unique IDs, independently remapped internal links and explicit external links.");
            Require(first[0].TemplateSource == template && first[0].TemplateInstanceId == first[1].TemplateInstanceId &&
                first[0].TemplateInstanceId != second[0].TemplateInstanceId &&
                first[1].TemplateElementId == guard.Id && first[1].WorkLayer == guard.WorkLayer &&
                Vector3.Distance(first[1].Position, first[0].Position +
                    Quaternion.Euler(0f, 50f, 0f) * (guard.Position - anchor.Position)) < .001f,
                "Placement preserves source metadata and transforms the authored offset relative to its original anchor.");
            var operations = first.Concat(second).Select(e => new LevelDraftOperation
                { Kind = LevelDraftOperationKind.Upsert, Element = e }).ToArray();
            Require(LevelLayoutDraft.TryApply(layout.Data, operations, out LevelLayoutData next, out string error), error);
            Require(next.LayerNames.SequenceEqual(layout.Data.LayerNames) && !ReferenceEquals(next.LayerNames, layout.Data.LayerNames),
                "Draft operations preserve a separate copy of saved layer names.");
            layout.Data = next;
            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssetIfDirty(layout);
            string scenePath = AssetDatabase.GetAssetPath(LevelSceneAuthoring.Generate(layout));
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                PracticeLevel practice = scene.GetRootGameObjects().Select(root => root.GetComponent<PracticeLevel>()).First(level => level);
                Require(practice.Enemies.Count == 3 &&
                    practice.Enemies.Any(e => e.Id == first[1].Id && e.EncounterId == first[0].Id) &&
                    practice.Enemies.Any(e => e.Id == second[1].Id && e.EncounterId == second[0].Id),
                    "The generated scene includes each encounter's enemies with its own links.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(scenePath);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
