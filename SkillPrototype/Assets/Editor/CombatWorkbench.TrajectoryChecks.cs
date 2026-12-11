using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyWeaponTrajectory()
        {
            var root = new GameObject("Weapon trajectory verification") { hideFlags = HideFlags.HideAndDontSave };
            var fighter = root.AddComponent<FighterArt>();
            var presentation = CreateInstance<CombatPresentation>();
            var equipment = CreateInstance<WeaponActionSet>();
            var asset = CreateInstance<SlashDefinition>();
            string assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/TempWeaponTrajectoryVerification.asset");
            string fixturePath = AssetDatabase.GenerateUniqueAssetPath("Assets/TempWeaponTrajectoryRig");
            try
            {
                fighter.Build();
                var target = new GameObject("Trajectory target").transform;
                target.SetParent(root.transform, false);
                target.position = new Vector3(0f, 0f, 2f);
                fighter.TrajectoryTarget = target;
                var score = new ActionScore();
                var settings = new SlashSettings { Windup = .3f, Recovery = .4f, Score = score };
                void Sample(float time) => fighter.Pose(time, .3f, .4f, true, 0f, 0f, SwordMove.Horizontal, 0f, settings);
                Sample(.21f);
                Vector3 original = fighter.BladeTipPosition;
                Sample(.21f);
                TrajectoryCheck((fighter.BladeTipPosition - original).sqrMagnitude < .000001f && !fighter.TrajectoryDiagnostics.Active,
                    "An old score still samples the original sword.");

                equipment.Model = new GameObject("Calibrated blade");
                equipment.Model.transform.SetParent(root.transform, false);
                equipment.LocalScale = new Vector3(1.2f, .8f, 2f);
                equipment.LocalEuler = new Vector3(4f, 9f, -3f);
                equipment.Markers = new WeaponMarkers
                {
                    Enabled = true, PrimaryGrip = Vector3.forward * .12f,
                    Guard = Vector3.forward * .2f, Tip = Vector3.forward * .75f, SupportGrip = new Vector3(-.05f, 0f, .035f)
                };
                fighter.SetEquipment(equipment);
                Sample(.21f);
                var model = fighter.CurrentWeaponMarkers.model;
                var markers = equipment.Markers;
                TrajectoryCheck(Vector3.Distance(model.TransformPoint(markers.PrimaryGrip), fighter.ControlPosition(2)) < .001f,
                    "The marked main grip aligns to the wrist under non-uniform scaling.");
                Vector3 tip = fighter.BladeTipPosition;
                TrajectoryCheck(WeaponMarkers.TryBasis(tip - model.TransformPoint(markers.Guard), model.TransformVector(markers.EdgeDirection),
                    model.TransformVector(markers.UpDirection), out Quaternion edge), "The calibrated blade has a valid basis.");

                Vector3 foot = fighter.ControlPosition(11) + new Vector3(0f, -.40f, .10f);
                var path = new BladeTrajectory
                {
                    Enabled = true, Start = .2f, End = .25f, Space = BladeTrajectorySpace.Target,
                    FootSpace = BladeTrajectorySpace.World, LockLeftFoot = true, LeftFootAnchor = foot,
                    SupportHand = 1f, Progress = AnimationCurve.Linear(0f, 0f, 1f, .5f),
                    Points = new[]
                    {
                        new BladeTrajectoryPoint { Time = 1f, Position = tip - target.position + Vector3.up * .04f, EdgeEuler = edge.eulerAngles },
                        new BladeTrajectoryPoint { Time = 0f, Position = tip - target.position, EdgeEuler = edge.eulerAngles, OutTangent = Vector3.up * .02f }
                    }
                };
                score.WeaponTrajectory = path;
                Sample(.225f);
                var first = fighter.TrajectoryDiagnostics;
                TrajectoryCheck(first.Active && first.MarkersValid && first.RightArmAvailable && first.SupportArmAvailable && first.LeftFootAvailable,
                    "Trajectory solves the marked blade, both hands and the locked foot.");
                TrajectoryCheck(first.TipError < .015f && first.EdgeError < .5f && first.LeftFootError < .001f,
                    $"Reachable target error is bounded. Tip {first.TipError:F3}, edge {first.EdgeError:F3}, foot {first.LeftFootError:F3}.");
                Sample(.24f);
                Sample(.225f);
                TrajectoryCheck(Vector3.Distance(first.ActualTip, fighter.TrajectoryDiagnostics.ActualTip) < .001f,
                    "Backward scrubbing reproduces the same sword pose.");
                target.position += Vector3.up * .02f;
                Sample(.225f);
                TrajectoryCheck(Vector3.Distance(fighter.TrajectoryDiagnostics.TargetTip, first.TargetTip + Vector3.up * .02f) < .001f,
                    "Target-local path follows the moving target.");
                target.position += Vector3.up * 10f;
                Sample(.225f);
                TrajectoryCheck(fighter.TrajectoryDiagnostics.TipError > 8f,
                    "Unreachable points preserve arm length and report residual tip error.");
                Sample(.1f);
                TrajectoryCheck(!fighter.TrajectoryDiagnostics.Active, "The solve is limited to its authored time interval.");

                var attachment = new VisualAttachment
                {
                    Model = equipment.Model, Target = VisualTarget.Model, Socket = VisualSocket.RightHand,
                    Markers = WeaponMarkers.Default(), Scale = new Vector3(.8f, .8f, .8f)
                };
                var visual = new ActionVisuals { Key = "Horizontal" };
                visual.Objects.Add(attachment);
                presentation.VisualActions.Add(visual);
                fighter.SetVisualTime(presentation, "Horizontal", .21f);
                Sample(.1f);
                TrajectoryCheck(fighter.CurrentWeaponMarkers.model == fighter.AttachmentTransform(attachment.Id)
                    && fighter.CurrentWeaponMarkers.markers == attachment.Markers, "The marked right-hand attachment owns the visual sword.");

                var head = fighter.PoseBones.Single(bone => bone.Key == "procedural/head");
                var neck = fighter.PoseBones.Single(bone => bone.Key == "procedural/neck");
                TrajectoryCheck(head.Parent == neck.Key && head.Joint.parent == neck.Joint, "Procedural head and neck are independent.");
                Quaternion neutralNeck = neck.Joint.localRotation;
                score.BoneTracks = new[]
                {
                    new ActionBoneTrack { Path = head.Key, Keys = new[] { new ActionBoneKey { Time = .1f, Euler = Vector3.up * 20f } } }
                };
                Sample(.1f);
                Quaternion correctedHead = head.Joint.localRotation;
                Sample(.2f);
                Sample(.1f);
                TrajectoryCheck(Quaternion.Angle(correctedHead, head.Joint.localRotation) < .1f &&
                    Quaternion.Angle(neutralNeck, neck.Joint.localRotation) < .1f, "Procedural local key seeks without changing its parent.");

                string folderName = fixturePath.Substring("Assets/".Length);
                AssetDatabase.CreateFolder("Assets", folderName);
                presentation.Character = WorkbenchHumanoidCheck.Create(fixturePath, true);
                fighter.SetVisualTime(presentation, "Horizontal", .21f);
                Sample(.1f);
                var hips = fighter.PoseBones.Single(bone => bone.Joint.name == nameof(HumanBodyBones.Hips));
                var chest = fighter.PoseBones.Single(bone => bone.Joint.name == nameof(HumanBodyBones.Chest));
                var humanHead = fighter.PoseBones.Single(bone => bone.Joint.name == nameof(HumanBodyBones.Head));
                var humanNeck = fighter.PoseBones.Single(bone => bone.Joint.name == nameof(HumanBodyBones.Neck));
                var finger = fighter.PoseBones.Single(bone => bone.Joint.name == nameof(HumanBodyBones.RightIndexDistal));
                TrajectoryCheck(hips.Key != chest.Key && humanHead.Parent == humanNeck.Key,
                    "Humanoid body parts have distinct authored controls.");
                var baseFinger = finger.Joint.localRotation;
                score.BoneTracks = score.BoneTracks.Append(new ActionBoneTrack
                {
                    Path = finger.Key,
                    Keys = new[]
                    {
                        new ActionBoneKey { Time = .1f, Euler = Vector3.up * 20f, Interpolation = PoseInterpolation.Linear },
                        new ActionBoneKey { Time = .2f, Euler = Vector3.up * 40f }
                    }
                }).ToArray();
                Sample(.15f);
                var correctedFinger = finger.Joint.localRotation;
                Sample(.19f); Sample(.14f); Sample(.15f);
                TrajectoryCheck(Mathf.Abs(Quaternion.Angle(baseFinger, correctedFinger) - 30f) < .2f &&
                    Quaternion.Angle(correctedFinger, finger.Joint.localRotation) < .1f, "Humanoid finger key interpolates without accumulating across scrubs.");

                var (humanWeapon, humanMarkers) = fighter.CurrentWeaponMarkers;
                Vector3 humanTip = fighter.BladeTipPosition;
                TrajectoryCheck(WeaponMarkers.TryBasis(humanTip - humanWeapon.TransformPoint(humanMarkers.Guard),
                    humanWeapon.TransformVector(humanMarkers.EdgeDirection), humanWeapon.TransformVector(humanMarkers.UpDirection),
                    out Quaternion humanEdge), "The human hand carries the calibrated marker basis.");
                Vector3 towardShoulder = (fighter.ControlPosition(7) - fighter.ControlPosition(2)).normalized;
                score.WeaponTrajectory = new BladeTrajectory
                {
                    Enabled = true, Start = .14f, End = .17f, Space = BladeTrajectorySpace.World, ChestFollow = 0f,
                    Points = new[] { new BladeTrajectoryPoint { Position = humanTip + towardShoulder * .025f, EdgeEuler = humanEdge.eulerAngles } }
                };
                Sample(.15f);
                var humanStatus = fighter.TrajectoryDiagnostics;
                TrajectoryCheck(humanStatus.RightArmAvailable && humanStatus.TipError < .015f && humanStatus.EdgeError < .5f,
                    "Humanoid arm solves the sword target with its imported arm lengths.");
                score.WeaponTrajectory = path;

                asset.SetAuthoredSettings(settings);
                AssetDatabase.CreateAsset(asset, assetPath);
                AssetDatabase.SaveAssetIfDirty(asset);
                string originalPath = JsonUtility.ToJson(asset.Settings.Score.WeaponTrajectory);
                Undo.RecordObject(asset, "Temporary trajectory change");
                asset.Settings.Score.WeaponTrajectory.Points[0].EdgeEuler += Vector3.up * 45f;
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                TrajectoryCheck(JsonUtility.ToJson(asset.Settings.Score.WeaponTrajectory) == originalPath,
                    "Trajectory control points participate in Unity Undo.");
                Resources.UnloadAsset(asset);
                var reopened = AssetDatabase.LoadAssetAtPath<SlashDefinition>(assetPath);
                TrajectoryCheck(reopened && JsonUtility.ToJson(reopened.Settings.Score.WeaponTrajectory) == originalPath,
                    "Saved path, foot lock, space, progress curve and control points reopen on disk.");
                TrajectoryCheck(reopened.Settings.Score.BoneTracks.Length == 2 && reopened.Settings.Score.BoneTracks[1].Path == finger.Key,
                    "Saved procedural and Humanoid bone tracks reopen on disk.");
                Debug.Log("WORKBENCH WEAPON TRAJECTORY VERIFIED");
            }
            finally
            {
                fighter.ReleaseArt();
                DestroyImmediate(root);
                DestroyImmediate(equipment);
                DestroyImmediate(presentation);
                if (!AssetDatabase.DeleteAsset(assetPath) && asset) DestroyImmediate(asset);
                if (AssetDatabase.IsValidFolder(fixturePath)) AssetDatabase.DeleteAsset(fixturePath);
            }
        }

        private static void TrajectoryCheck(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
