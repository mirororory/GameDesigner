using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        static readonly string[] Roles = { "按类型判断", "楼板 / 房间范围", "墙体", "屋顶", "台阶 / 坡道", "其他构件" };
        static readonly string[] Modes = { "自动判断", "整体消隐", "局部消融", "墙体降矮", "仅跟随楼层", "始终显示" };
        static readonly string[] Stances = { "站立", "蹲下", "趴下" };

        static void DrawVisibility(ref LevelElement element)
        {
            using var area = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            EditorGUILayout.LabelField("遮挡与可见性", EditorStyles.boldLabel);
            var v = element.Visibility;
            v.Building = EditorGUILayout.TextField("所属建筑", v.Building ?? "", WorkbenchChrome.Field).Trim();
            v.Floor = Mathf.Max(1, EditorGUILayout.IntField("所属楼层", Mathf.Max(1,v.Floor)));
            v.Room = EditorGUILayout.TextField("所属房间", v.Room ?? "", WorkbenchChrome.Field).Trim();
            v.Role = (SurfaceRole)WorkbenchChrome.Popup("构件类型", (int)v.Role, Roles);
            v.Mode = (OcclusionMode)WorkbenchChrome.Popup("遮挡方式", (int)v.Mode, Modes);
            if (v.Mode == OcclusionMode.CutWall || v.Mode == OcclusionMode.Auto &&
                v.Resolve(element.Kind).Role == SurfaceRole.Wall)
                v.BaseHeight = EditorGUILayout.Slider("墙基保留高度 / 米", v.BaseHeight > 0 ? v.BaseHeight : .2f, .01f, 1f);
            EditorGUILayout.LabelField("给房间地板和构件填写相同的建筑、楼层和房间。地板决定入室范围，屋顶归属其下方的楼层。消隐保留原碰撞。", EditorStyles.wordWrappedMiniLabel);
            element.Visibility = v;
        }

        static void DrawVisibilitySettings(ref LevelAtmosphere atmosphere)
        {
            using var area = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            EditorGUILayout.LabelField("遮挡过渡与镜头", EditorStyles.boldLabel);
            var v = atmosphere.Visibility.Effective;
            v.Fade = EditorGUILayout.Slider("消隐 / 秒", v.Fade, .02f, .6f);
            v.Restore = EditorGUILayout.Slider("恢复 / 秒", v.Restore, .02f, 1f);
            v.Delay = EditorGUILayout.Slider("恢复延迟 / 秒", v.Delay, 0, .5f);
            v.Margin = EditorGUILayout.Slider("身体保护余量 / 米", v.Margin, .05f, .8f);
            v.CameraTime = EditorGUILayout.Slider("房间镜头过渡 / 秒", v.CameraTime, .05f, 1f);
            atmosphere.Visibility = v;
        }

        static void DrawVisibilityPreview(PracticeGame game)
        {
            var view = game.GetComponent<PracticeScene>()?.Visibility;
            string location = view?.CurrentFloor > 0 ? $"第 {view.CurrentFloor} 层" : "室外";
            EditorGUILayout.LabelField($"遮挡预览  ·  {location}  ·  {Stances[(int)game.Stance]}");
            using var row = new EditorGUILayout.HorizontalScope();
            for (int i = 0; i < Stances.Length; i++)
            {
                using var disabled = new EditorGUI.DisabledScope((int)game.Stance == i);
                if (GUILayout.Button("预览" + Stances[i], WorkbenchChrome.Small))
                    game.TryStance((PlayerStance)i);
            }
        }
    }
}
