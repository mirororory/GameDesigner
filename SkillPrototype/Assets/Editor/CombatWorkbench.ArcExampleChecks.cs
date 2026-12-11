using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyArcExample()
        {
            VerifyTangentOrientation();
            var window = CreateInstance<CombatWorkbench>();
            window.draft = CreateInstance<WorkbenchDraft>();
            window.presentation = CreateInstance<CombatPresentation>();
            window.draft.Data = PracticeSettingsData.FromShared(SlashSettings.Default, false);
            var previous = window.draft.Data.Horizontal;
            var source = JsonUtility.FromJson<SettingsEnvelope>(JsonUtility.ToJson(new SettingsEnvelope { Settings = previous })).Settings;
            source.VisualKey = Guid.NewGuid().ToString("N");
            window.draft.Data.Horizontal = source;
            var example = CreateInstance<SlashDefinition>();
            example.Template = SwordMove.Horizontal;
            example.SetAuthoredSettings(source);
            window.resourceAction = example;
            window.action = (int)SwordMove.Horizontal;
            string assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/TempWorkbenchArcExample.asset");
            try
            {
                AssetDatabase.CreateAsset(example, assetPath);
                window.FillArcExample(example);
                TrajectoryCheck(previous.Score?.WeaponTrajectory?.Enabled != true && string.IsNullOrEmpty(previous.VisualKey),
                    "An example starts from a detached copy of the current move.");
                window.resourceAction = null;
                Resources.UnloadAsset(example);
                var reopened = AssetDatabase.LoadAssetAtPath<SlashDefinition>(assetPath);
                var arc = reopened.Settings.Score.WeaponTrajectory;
                TrajectoryCheck(arc.Enabled && arc.Points.Length == 5 && arc.End > arc.Start && arc.Progress.length > 2
                    && arc.Points.All(point => point.InTangent.sqrMagnitude > .0001f),
                    "The independently saved variant reopens as a complete curved action.");
                var restored = CreateInstance<CombatPresentation>();
                try
                {
                    RestoreOpeningVisuals(reopened, restored);
                    RestoreOpeningVisuals(reopened, restored);
                    var fx = restored.FindVisuals(source.VisualKey);
                    TrajectoryCheck(restored.VisualActions.Count == 1 && fx != reopened.OpeningVisuals &&
                        fx.Objects.Any(o => o.BuiltinEffect == BuiltinWorkbenchEffect.BladeTrail && o.Windows.Count > 0)
                        && fx.Objects.Any(o => o.BuiltinEffect == BuiltinWorkbenchEffect.SlamRing && o.Windows.Count > 0),
                        "Reopening the example restores independent authored effect tracks without duplication.");
                }
                finally { DestroyImmediate(restored); }
                Debug.Log("WORKBENCH TANGENT ORIENTATION AND ARC EXAMPLE VERIFIED");
            }
            finally
            {
                var draftForTest = window.draft;
                window.draft = null;
                DestroyImmediate(window);
                DestroyImmediate(draftForTest);
                if (!AssetDatabase.DeleteAsset(assetPath) && example) DestroyImmediate(example);
            }
        }

        private static void VerifyTangentOrientation()
        {
            var path = new BladeTrajectory
            {
                Orientation = BladeOrientationMode.PathTangent,
                Points = new[]
                {
                    new BladeTrajectoryPoint { Time = 0f, OutTangent = Vector3.forward * .2f },
                    new BladeTrajectoryPoint { Time = 1f, Position = Vector3.right + Vector3.forward, InTangent = Vector3.left * .2f, Roll = 180f }
                }
            };
            path.TrySampleProgress(0f, out _, out var start);
            path.TrySampleProgress(.5f, out _, out var middle);
            path.TrySampleProgress(1f, out _, out var end);
            TrajectoryCheck(Vector3.Angle(Vector3.forward, start * Vector3.forward) < .1f &&
                Vector3.Angle(Vector3.right, end * Vector3.forward) < .1f &&
                Vector3.Angle(Vector3.up, middle * Vector3.right) < .1f,
                "Analytic endpoint tangents and interpolated roll drive the blade orientation.");
            path.Orientation = BladeOrientationMode.Keyframed;
            path.TrySampleProgress(.5f, out _, out middle);
            TrajectoryCheck(Quaternion.Angle(middle, Quaternion.identity) < .1f, "Keyframed orientation remains independent of tangents and roll.");
        }
    }
}
