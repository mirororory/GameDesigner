using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool assetInventory;
        [SerializeField] private int assetCategory, effectSelection;
        private static readonly string[] EffectFields = { "BladeTrail", "WaveFlight", "WaveTail", "WaveImpact", "SlamRing", "Muzzle", "Tracer", "GunImpact", "WoodChips", "GooSplash", "EnemyWarning" };
        private static readonly string[] EffectNames = { "刀锋拖尾", "剑气飞行", "剑气尾迹", "剑气命中", "落地环斩", "枪口火焰", "弹道曳光", "子弹命中", "木屑", "粘液飞溅", "敌人预警" };
        private static readonly int[] EffectGroups = { 0, 0, 0, 0, 0, 1, 1, 1, 2, 2, 3 };
        private static readonly string[] EffectSources = { "Art/FighterArt.cs", "Art/WaveArt.cs", "Art/WaveArt.cs", "Art/WaveArt.cs", "Art/FighterArt.Spin.cs", "Art/FighterArt.Gun.cs", "Art/GunShotArt.cs", "Art/GunShotArt.cs", "Art/DummyArt.cs", "Art/SlimeOrbArt.cs", "Art/SlimeArt.cs" };

        private void DrawActionAssets()
        {
            assetInventory = EditorGUILayout.Foldout(assetInventory, "资产与特效 · 来源 / 显隐 / 时间", true, WorkbenchChrome.Foldout);
            if (!assetInventory) return;
            EditorGUILayout.LabelField("角色", "程序装配的 FighterArt 骨架与网格");
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("当前装备模型", presentation.SwordEquipment ? presentation.SwordEquipment.Model : null, typeof(GameObject), false);
            EditorGUILayout.LabelField("装备模型为空时使用程序生成的默认剑。", EditorStyles.wordWrappedMiniLabel);
            assetCategory = WorkbenchChrome.Popup("分类", assetCategory, new[] { "刀剑", "枪械", "受击", "敌人" });
            int[] choices = Enumerable.Range(0, EffectFields.Length).Where(i => EffectGroups[i] == assetCategory).ToArray();
            effectSelection = Mathf.Clamp(effectSelection, 0, choices.Length - 1);
            effectSelection = WorkbenchChrome.Popup("特效", effectSelection, choices.Select(i => EffectNames[i]).ToArray());
            int selected = choices[effectSelection];
            if (GUILayout.Button("在特效库中预览", WorkbenchChrome.Small))
            {
                SelectAsset(null);
                libraryEffect = selected;
                SelectBuiltinAssetType(5);
                libraryTab = 1;
                compactPage = 2;
                assetQuery = "";
                DisposeEffectPreview();
            }
            if (GUILayout.Button("查看生成代码 · " + EffectSources[selected], WorkbenchChrome.Small))
                AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/" + EffectSources[selected]));
            var so = new SerializedObject(presentation);
            var effect = so.FindProperty("Effects." + EffectFields[selected]);
            var enabled = effect.propertyType == SerializedPropertyType.Boolean ? effect : effect.FindPropertyRelative("Enabled");
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(enabled, new GUIContent("保存的显示开关"));
            if (effect.propertyType != SerializedPropertyType.Boolean)
            {
                EditorGUILayout.PropertyField(effect.FindPropertyRelative("Duration"), new GUIContent("触发后持续 (s)"));
                EditorGUILayout.PropertyField(effect.FindPropertyRelative("Size"), new GUIContent("大小"));
            }
            if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); baseline = false; }
            if (selected == 0)
            {
                var score = Shown.Get((SwordMove)action).Score;
                EditorGUILayout.LabelField("时间轴的特效轨就是刀光显隐区间；拖动两端调整。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("当前帧", score == null ? "使用招式默认显隐" : score.TrailAt(seconds) ? "刀光区间内" : "刀光区间外");
                if (GUILayout.Button("在当前帧添加刀光区间", WorkbenchChrome.Small)) { baseline = false; AddTrail(seconds); }
            }
            else EditorGUILayout.LabelField(selected >= 8 ? "由命中或敌人动作事件触发。" : selected >= 5 ? "由实际射击、飞行、命中事件触发。" : "由剑气释放、飞行、命中或落地事件触发。", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("定位材质目录", WorkbenchChrome.Small))
                EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings"));
        }
    }
}
