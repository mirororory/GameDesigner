using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static partial class WorkbenchTrials
    {
        private const string LevelKey = Session + "AuthoredLevel";

        internal static LevelLayout SelectedLevel
        {
            get
            {
                string guid = SessionState.GetString(LevelKey, "");
                string path = string.IsNullOrEmpty(guid) ? "" : AssetDatabase.GUIDToAssetPath(guid);
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<LevelLayout>(path);
            }
            set => SessionState.SetString(LevelKey, value
                ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "");
        }

        internal static bool StartLevel(LevelLayout layout, string action, string settingsJson, CombatPresentation presentation,
            Vector2 target, float charge, GunPreviewOptions options, Func<bool> prepare = null, Action begin = null, int courseEntry = 0)
        {
            if (!layout || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            try
            {
                if (!PracticeSettingsData.TryRead(settingsJson, out _))
                    throw new InvalidOperationException("当前战斗草稿的参数无效。");
                if (prepare != null && !prepare()) return false;
                if (EditorUtility.IsDirty(layout)) AssetDatabase.SaveAssetIfDirty(layout);
                SelectedLevel = layout;
                SceneAsset scene = LevelSceneAuthoring.Generate(layout,
                    WorkbenchDocumentStore.IsDirty(layout) ? WorkbenchDocumentStore.ExistingDraft(layout) : null);
                var request = CreateRequest(action, settingsJson, presentation, target, charge, options);
                request.AuthoredLevel = true;
                request.CourseEntry = courseEntry;
                begin?.Invoke();
                Launch(request, scene, level: layout);
                return true;
            }
            catch (Exception error)
            {
                problem = error.Message;
                return false;
            }
        }

        private static void DrawAuthoredLevel(string action, string settingsJson, CombatPresentation presentation,
            Vector2 target, float charge, GunPreviewOptions options, Func<bool> prepare, Action begin)
        {
            EditorGUILayout.LabelField("自建关卡手动试招", EditorStyles.boldLabel);
            LevelLayout current = SelectedLevel;
            var chosen = (LevelLayout)EditorGUILayout.ObjectField("关卡布局", current, typeof(LevelLayout), false);
            if (chosen != current) SelectedLevel = chosen;
            using (new EditorGUI.DisabledScope(!chosen || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("使用当前工作台草稿进入关卡", WorkbenchChrome.Standard))
                    StartLevel(chosen, action, settingsJson, presentation, target, charge, options, prepare, begin);
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("固定编排试验", EditorStyles.boldLabel);
        }
    }
}
