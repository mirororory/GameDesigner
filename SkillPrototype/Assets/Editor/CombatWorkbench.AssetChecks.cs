using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyAssetExtensions()
        {
            var window = CreateInstance<CombatWorkbench>();
            window.presentation = CreateInstance<CombatPresentation>();
            window.action = System.Array.IndexOf(Actions, "Roll");
            var package = CreateInstance<CombatPresentation>();
            var equipment = CreateInstance<WeaponActionSet>();
            var level = CreateInstance<LevelLayout>();
            var previousLevel = WorkbenchTrials.SelectedLevel;
            var root = new GameObject("Extension model");
            string folder = AssetDatabase.GenerateUniqueAssetPath("Assets/TempWorkbenchAssetCheck");
            bool registered = false;
            try
            {
                AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
                package.Character = PrefabUtility.SaveAsPrefabAsset(root, folder + "/ExtensionModel.prefab");
                AssetDatabase.CreateAsset(package, folder + "/Ext Skill.asset");
                AssetDatabase.SetLabels(package, new[] { "Combo Blue", "WorkbenchExtension" });
                AssetDatabase.CreateAsset(equipment, folder + "/Test Equipment.asset");
                AssetDatabase.CreateAsset(level, folder + "/Test Level.asset");
                string category = "com.blade-lab.checks.fixture";
                int previewCount = 0;
                Check(WorkbenchAssetRegistry.Find(package) == null, "Temporary type is free to register.");
                WorkbenchAssetRegistry.Register<CombatPresentation>(category, "扩展测试",
                    (asset, context) => context.AddBuiltIn(asset.Character),
                    (asset, drop) => asset.Character && drop.Destination == WorkbenchAssetDestination.Timeline,
                    (asset, rect) => { if (asset == package && rect.width > 0f) previewCount++; });
                registered = true;

                window.assetQuery = $"name:\"Ext Skill\" path:{folder} label:\"Combo Blue\"";
                window.registeredAssetCategory = category;
                window.RefreshLibrary();
                Check(window.libraryItems.SequenceEqual(new[] { package }), "Name, path and labels combine in the registered category.");
                window.assetQuery = $"path:{folder} tag:Missing";
                window.RefreshLibrary();
                Check(window.libraryItems.Count == 0, "A missing tag excludes a matching path.");
                window.assetQuery = $"path:{folder} workbenchextension";
                window.RefreshLibrary();
                Check(window.libraryItems.Contains(package), "Plain text can match an asset label.");
                WorkbenchAssetRegistry.Find(package).Preview(package, new Rect(0f, 0f, 40f, 40f));
                Check(previewCount == 1, "An extension can provide a custom preview.");

                var library = new WorkbenchAssetDrop(WorkbenchAssetDestination.Action, VisualSocket.RightHand, .4f, true, "Roll");
                var timeline = new WorkbenchAssetDrop(WorkbenchAssetDestination.Timeline, VisualSocket.RightHand, .4f, true, "Roll");
                Check(!window.AllowsAssetDrop(package, library) && window.AllowsAssetDrop(package, timeline), "Extension validates destination before accepting a drop.");
                window.AddRegisteredAsset(package, timeline);
                var attachment = window.presentation.FindVisuals("Roll").Objects.Single();
                Check(attachment.Model == package.Character && attachment.Socket == VisualSocket.RightHand && attachment.Windows[0].First == 24,
                    "Extension reuses the existing attachment and frame authoring path.");

                window.assetQuery = $"path:{folder}";
                window.SelectBuiltinAssetType(EquipmentAssetType);
                window.RefreshLibrary();
                Check(window.libraryItems.SequenceEqual(new[] { equipment }), "Equipment has its own category.");
                window.SelectBuiltinAssetType(LevelAssetType);
                window.RefreshLibrary();
                Check(window.libraryItems.SequenceEqual(new[] { level }), "Level layouts have their own category.");
                window.AddRegisteredAsset(level, library);
                Check(WorkbenchTrials.SelectedLevel == level, "Adding the level asset selects it for the practice workflow.");
                window.SelectBuiltinAssetType(1);
                window.RefreshLibrary();
                Check(window.libraryItems.SequenceEqual(new[] { package.Character }), "The legacy model filter keeps index 1.");
                Debug.Log("WORKBENCH ASSET SEARCH AND EXTENSIONS VERIFIED");
            }
            finally
            {
                if (registered) WorkbenchAssetRegistry.Unregister<CombatPresentation>();
                WorkbenchTrials.SelectedLevel = previousLevel;
                DestroyImmediate(window);
                DestroyImmediate(root);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
