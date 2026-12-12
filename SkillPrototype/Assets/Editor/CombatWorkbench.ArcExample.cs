using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private const string ArcExampleFolder = "Assets/Settings/CombatActions";
        private const string BundledArcExamplePath = ArcExampleFolder + "/剑尖弧斩示例.asset";
        private const string BundledArcExampleKey = "bladelab.example.horizontal-arc.v1";

        public static void InstallBundledArcExample()
        {
            var source = AssetDatabase.LoadAssetAtPath<SlashDefinition>(ArcExampleFolder + "/Horizontal.asset");
            if (!source) throw new InvalidOperationException("找不到默认横斩动作。");
            var existing = AssetDatabase.LoadMainAssetAtPath(BundledArcExamplePath);
            if (existing && !(existing is SlashDefinition installed && installed.Settings.VisualKey == BundledArcExampleKey))
                throw new InvalidOperationException("示例路径已被其他资产使用。");
            var collision = AssetDatabase.FindAssets("t:SlashDefinition", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(path => path != BundledArcExamplePath)
                .Select(AssetDatabase.LoadAssetAtPath<SlashDefinition>)
                .Any(asset => asset && asset.Settings.VisualKey == BundledArcExampleKey);
            if (collision || WorkbenchDraft.Presentation?.FindVisuals(BundledArcExampleKey) != null)
                throw new InvalidOperationException("示例的表现键已被其他动作使用。");
            if (existing)
            {
                Debug.Log("WORKBENCH BUNDLED ARC EXAMPLE ALREADY INSTALLED");
                return;
            }

            var settings = JsonUtility.FromJson<SettingsEnvelope>(JsonUtility.ToJson(new SettingsEnvelope { Settings = source.Settings })).Settings;
            settings.VisualKey = BundledArcExampleKey;
            var basePresentation = WorkbenchDraft.Presentation ? WorkbenchDraft.Presentation : CombatPresentation.Current;
            settings.Score ??= ActionScore.FromLegacy(SwordMove.Horizontal, settings, basePresentation);
            var arc = BuildArcTrajectory(SwordMove.Horizontal, settings, new Vector3(.28f, 1.02f, .41f),
                Vector3.forward * 1.34f, Quaternion.identity);
            settings.Score.WeaponTrajectory = arc;
            settings.Score.Trails = new[] { new ActionEffectWindow { Start = arc.Start, End = arc.End } };
            var visuals = new ActionVisuals { Key = BundledArcExampleKey };
            int first = ActionVisuals.Frame(arc.Start), end = Mathf.CeilToInt(arc.End * 60f);
            visuals.Objects.Add(MakeBuiltinEffect((int)BuiltinWorkbenchEffect.BladeTrail - 1, first, end, false));
            visuals.Objects.Add(MakeBuiltinEffect((int)BuiltinWorkbenchEffect.SlamRing - 1, (first + end) / 2, end + 8, false));
            var example = CreateInstance<SlashDefinition>();
            example.Template = SwordMove.Horizontal;
            example.SetAuthoredSettings(settings);
            example.SetOpeningVisuals(visuals);
            AssetDatabase.CreateAsset(example, BundledArcExamplePath);
            AssetDatabase.SaveAssetIfDirty(example);
            Debug.Log("WORKBENCH BUNDLED ARC EXAMPLE INSTALLED · " + BundledArcExamplePath);
        }

        private static string ArcExamplePath(SwordMove template)
        {
            if (!AssetDatabase.IsValidFolder(ArcExampleFolder))
                AssetDatabase.CreateFolder("Assets/Settings", "CombatActions");
            return ArcExampleFolder + "/剑尖弧斩示例 - " + SwordMoves.Label(template) + ".asset";
        }

        private void AddArcExampleMenu(WorkbenchMenu menu)
        {
            const string create = "剑尖弧斩示例/从当前动作新建";
            if (!Sword) { menu.AddDisabledItem(new GUIContent(create)); return; }
            int template = action;
            menu.AddItem(new GUIContent(create), false, () => CreateResourceAction(template, arcExample: true));
            if (!AssetDatabase.IsValidFolder(ArcExampleFolder)) return;
            foreach (var example in AssetDatabase.FindAssets("t:SlashDefinition", new[] { ArcExampleFolder })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<SlashDefinition>)
                .Where(asset => asset && (int)asset.Template == template && asset.OpeningVisuals != null)
                .OrderBy(asset => asset.name, StringComparer.Ordinal))
            {
                menu.AddItem(new GUIContent("剑尖弧斩示例/打开/" + example.name), false, () =>
                {
                    if (resourceAction == example) { trajectoryExpanded = true; Repaint(); return; }
                    if (ResolvePoseDraft() && LeaveResourceAction()) SelectResourceAction(example);
                });
            }
        }

        private void FillArcExample(SlashDefinition definition)
        {
            var score = EditableScore();
            var settings = draft.Data.Get(definition.Template);
            Vector3 grip = new Vector3(.28f, 1.02f, .41f);
            Vector3 blade = Vector3.forward * 1.34f;
            Quaternion basis = Quaternion.identity;
            if (viewport != null && viewport.TryCaptureArcBasis(out var currentGrip, out var currentBlade, out var currentBasis))
            {
                grip = currentGrip;
                blade = currentBlade;
                basis = currentBasis;
            }
            var arc = BuildArcTrajectory(definition.Template, settings, grip, blade, basis);
            score.WeaponTrajectory = arc;
            score.Trails = new[] { new ActionEffectWindow { Start = arc.Start, End = arc.End } };
            var visuals = EnsureVisuals();
            visuals.Objects.RemoveAll(obj => obj.Target == VisualTarget.Effect &&
                (obj.BuiltinEffect == BuiltinWorkbenchEffect.BladeTrail || obj.BuiltinEffect == BuiltinWorkbenchEffect.SlamRing));
            float shift = TrajectoryClockOffset;
            int first = ActionVisuals.Frame(arc.Start + shift), end = Mathf.CeilToInt((arc.End + shift) * 60f);
            AddBuiltinEffect((int)BuiltinWorkbenchEffect.BladeTrail - 1, first, end, false);
            AddBuiltinEffect((int)BuiltinWorkbenchEffect.SlamRing - 1, (first + end) / 2, end + 8, false);
            definition.SetAuthoredSettings(settings);
            definition.SetOpeningVisuals(JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(visuals)));
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssetIfDirty(definition);
            WorkbenchDocumentStore.RefreshCleanSource(definition);
            selectedObjectId = null;
            trajectoryExpanded = true; trajectoryMode = 1; trajectoryPoint = 0;
            compactPage = 0; focusWorkspace = false;
            seconds = arc.Start + shift;
            status = "已建立独立剑尖弧斩示例";
            Repaint();
        }

        private static BladeTrajectory BuildArcTrajectory(SwordMove move, SlashSettings settings, Vector3 grip, Vector3 blade, Quaternion basis)
        {
            float contact = move == SwordMove.Spin ? .25f : settings.VisualContact;
            float start = Mathf.Max(0f, contact - .17f);
            float end = Mathf.Max(start + 5f / 60f, contact + .13f);
            var path = new BladeTrajectory
            {
                Enabled = true, Start = start, End = end, Space = BladeTrajectorySpace.Fighter,
                Progress = new AnimationCurve(new Keyframe(0f, 0f, 0f, .36f), new Keyframe(.5f, .31f, 1.3f, 1.3f), new Keyframe(1f, 1f, 0f, 0f)),
                Points = new BladeTrajectoryPoint[5]
            };
            for (int i = 0; i < path.Points.Length; i++)
            {
                float t = i / (path.Points.Length - 1f);
                Quaternion sweep = Quaternion.Euler(-10f * Mathf.Sin(t * Mathf.PI), Mathf.Lerp(44f, -44f, t), 0f);
                path.Points[i] = new BladeTrajectoryPoint
                {
                    Time = t, Position = grip + sweep * blade, EdgeEuler = (sweep * basis * Quaternion.AngleAxis(Mathf.Lerp(-12f, 16f, t), Vector3.forward)).eulerAngles,
                    Roll = Mathf.Lerp(-12f, 16f, t)
                };
            }
            for (int i = 0; i < path.Points.Length; i++)
            {
                Vector3 before = path.Points[Mathf.Max(0, i - 1)].Position;
                Vector3 after = path.Points[Mathf.Min(path.Points.Length - 1, i + 1)].Position;
                Vector3 tangent = (after - before) / (i == 0 || i == path.Points.Length - 1 ? 3f : 6f);
                path.Points[i].InTangent = -tangent;
                path.Points[i].OutTangent = tangent;
            }
            return path;
        }

        private static void RestoreOpeningVisuals(SlashDefinition definition, CombatPresentation target)
        {
            var opening = definition.OpeningVisuals;
            if (opening == null || string.IsNullOrEmpty(opening.Key) || target.FindVisuals(opening.Key) != null) return;
            target.VisualActions.Add(JsonUtility.FromJson<ActionVisuals>(JsonUtility.ToJson(opening)));
        }
    }
}
