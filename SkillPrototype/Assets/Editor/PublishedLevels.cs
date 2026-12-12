using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed class PublishedLevels : ScriptableObject
    {
        internal const string DefaultPath = "Assets/Settings/Levels/综合测试场.asset";
        private const string Path = "Assets/Settings/PublishedLevels.asset";
        [SerializeField] private List<LevelLayout> levels = new List<LevelLayout>();
        internal static PublishedLevels Catalog => AssetDatabase.LoadAssetAtPath<PublishedLevels>(Path);
        internal bool Contains(LevelLayout level) => levels.Contains(level);

        internal static void Toggle(LevelLayout level)
        {
            var catalog = Catalog;
            if (!catalog)
            {
                catalog = CreateInstance<PublishedLevels>();
                AssetDatabase.CreateAsset(catalog,Path);
            }
            Undo.RecordObject(catalog,"修改发布关卡");
            catalog.levels.RemoveAll(item => !item);
            if (!catalog.levels.Remove(level)) catalog.levels.Add(level);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        public static void PrepareExample()
        {
            var level=AssetDatabase.LoadAssetAtPath<LevelLayout>(DefaultPath);
            if (!level)
            {
                level=CreateInstance<LevelLayout>();
                level.Data=LevelEditorWindow.CreateCourseLayout();
                AssetDatabase.CreateAsset(level,DefaultPath);
            }
            if (!Catalog || !Catalog.Contains(level)) Toggle(level);
            LevelSceneAuthoring.Generate(level);
            AssetDatabase.SaveAssets();
        }

        internal static string[] BuildScenes(string original)
        {
            var paths = new List<string> { original };
            var catalog=Catalog;
            if (catalog)
            {
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var level in catalog.levels)
                {
                    if (!level) throw new InvalidOperationException("发布列表包含已删除的关卡，请重新整理发布列表。");
                    if (!names.Add(level.name)) throw new InvalidOperationException("发布关卡同名：" + level.name);
                    paths.Add(AssetDatabase.GetAssetPath(LevelSceneAuthoring.Generate(level)));
                }
            }
            return paths.ToArray();
        }
    }
}
