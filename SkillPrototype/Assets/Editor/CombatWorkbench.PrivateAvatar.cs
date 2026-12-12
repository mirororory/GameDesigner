using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using System;
using System.IO;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        void TryPrivateAvatar(string local)
        {
            if (!PrivateAvatarGuard.IsPrivate(local)) status="请将模型和贴图放在 Assets/PrivateAvatars 下";
            else
            {
                AssetDatabase.ImportAsset(local);
                if (AssetImporter.GetAtPath(local) is ModelImporter importer && importer.animationType!=ModelImporterAnimationType.Human)
                {
                    importer.animationType=ModelImporterAnimationType.Human;
                    importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                }
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(local);
                var rig=source ? source.GetComponentInChildren<Animator>(true) : null;
                if (rig && rig.avatar && rig.avatar.isValid && rig.isHuman)
                {
                    FighterArt.PrivateAvatarPath=local;
                    status="仅编辑器与本机 Play Mode 使用，项目角色未改变";
                }
                else status="Avatar 无效，请检查骨架映射";
            }
            Repaint();
        }

        void DrawPrivateAvatarMenu()
        {
            const string folder="Assets/PrivateAvatars";
            if (!AssetDatabase.IsValidFolder(folder)) return;
            string path=FighterArt.PrivateAvatarPath;
            string name=string.IsNullOrEmpty(path) ? "项目角色":Path.GetFileNameWithoutExtension(path);
            if (!GUILayout.Button("本机试穿  ·  "+name+"  ▾",WorkbenchChrome.Standard)) return;
            var menu=new GenericMenu();
            menu.AddItem(new GUIContent("恢复项目角色"),string.IsNullOrEmpty(path),()=>
            {
                FighterArt.PrivateAvatarPath="";
                Repaint();
            });
            var files=AssetDatabase.FindAssets("t:GameObject",new[]{folder});
            var paths=Array.ConvertAll(files,AssetDatabase.GUIDToAssetPath);
            Array.Sort(paths,StringComparer.OrdinalIgnoreCase);
            foreach(string file in paths)
            {
                if (!file.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)) continue;
                menu.AddItem(new GUIContent(Path.GetFileNameWithoutExtension(file)),path==file,()=>TryPrivateAvatar(file));
            }
            menu.ShowAsContext();
        }

        void DrawAvatarOptions()
        {
            DrawPrivateAvatarMenu();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("选择私有 FBX / 预制体",WorkbenchChrome.Small))
                {
                    string folder=Application.dataPath+"/PrivateAvatars";
                    Directory.CreateDirectory(folder);
                    string file=EditorUtility.OpenFilePanelWithFilters("选择已获授权的私有角色",folder,new[]{"Unity Humanoid","fbx,prefab"});
                    if (!string.IsNullOrEmpty(file))
                    {
                        string local=FileUtil.GetProjectRelativePath(file);
                        TryPrivateAvatar(local);
                    }
                }
                if (GUILayout.Button("取消试穿",WorkbenchChrome.Small)) FighterArt.PrivateAvatarPath="";
            }
            var profile=viewport?.PreviewProfile ?? CharacterBodyProfile.Default;
            EditorGUILayout.LabelField($"身高约 {profile.Height:F2} m · 腿长 {profile.LegLength:F2} m · 臂长 {profile.LeftArm:F2} m",EditorStyles.miniLabel);
            if (GUILayout.Button("将当前骨架测量值填入标定",WorkbenchChrome.Small))
            {
                EditVisuals("标定人物比例");
                presentation.BodyProfile=profile;
                presentation.OverrideBody=true;
            }
        }
    }

    internal sealed class PrivateAvatarGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder=>-100;
        public static bool IsPrivate(string path) => path!=null && path.StartsWith("Assets/PrivateAvatars/",StringComparison.OrdinalIgnoreCase);
        public void OnPreprocessBuild(BuildReport report)
        {
            var roots=new System.Collections.Generic.List<string>();
            foreach(var asset in PlayerSettings.GetPreloadedAssets())
                if (asset) roots.Add(AssetDatabase.GetAssetPath(asset));
            foreach(var path in AssetDatabase.GetAllAssetPaths())
            {
                if (!path.StartsWith("Assets/") || AssetDatabase.IsValidFolder(path)) continue;
                if (!path.Contains("/Resources/") && !path.StartsWith("Assets/StreamingAssets/") && !path.EndsWith(".unity")) continue;
                if (IsPrivate(path)) throw new BuildFailedException("私有模型不能位于 Resources 中 · "+path);
                roots.Add(path);
            }
            foreach(var reference in AssetDatabase.GetDependencies(roots.ToArray(),true))
                if (IsPrivate(reference)) throw new BuildFailedException("发布内容引用了本机试穿资源 · "+reference);
        }
    }
}
