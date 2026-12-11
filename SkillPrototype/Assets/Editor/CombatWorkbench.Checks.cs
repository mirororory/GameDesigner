using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        internal static void VerifyPreviewAfterPlay(bool afterStop)
        {
            var window = GetWindow<CombatWorkbench>("战斗工作台");
            window.position = new Rect(40, 40, 1180, 780);
            window.EnsureDraft();
            window.page = 0;
            window.action = 0;
            window.seconds = .12f;
            window.PaintForCheck();
            Check(window.viewport != null, "Open action window builds its viewport");
            window.viewport.VerifySceneAlive();
            if (afterStop)
            {
                window.seconds = .24f;
                window.PaintForCheck();
                window.viewport.VerifySceneAlive();
                Debug.Log("WORKBENCH POST-PLAY PREVIEW RESTORED AND SCRUBBED");
                window.Close();
            }
        }
        // Drives the actual window and verifies saving through disposable project assets.
        public static void VerifyEditor()
        {
            WorkbenchDraft.InstallAssets();
            var errors = new List<string>();
            void Listen(string message, string stack, LogType type)
            { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors.Add(message); }
            Application.logMessageReceived += Listen;
            var w = CreateInstance<CombatWorkbench>();
            try
            {
                w.position = new Rect(40, 40, 1180, 780);
                w.ShowUtility();
                w.position = new Rect(40, 40, 1180, 780);
                w.EnsureDraft();
                w.Reload();
                w.action = 0; w.page = 0;
                // This gesture uses unscaled coordinates over the complete action. Other checks can persist a zoomed timeline.
                w.uiScale = 1f; w.selectedObjectId = null; w.seconds = 0f; w.verticalScroll = Vector2.zero;
                w.hiddenRows.Clear(); w.lockedRows.Clear(); w.FitTimeline();
                w.PaintForCheck(); w.PaintForCheck();
                float initial = w.draft.Data.Horizontal.Windup;
                float end = w.Duration();
                Rect timeline = w.timelineRect;
                Check(timeline.width > 100f, "Timeline receives a usable rectangle");
                float x = timeline.x + 128f + (timeline.width - 136f) * initial / end;
                Vector2 at = new Vector2(x, timeline.y + 31f);
                Vector2 early = at + Vector2.left * ((timeline.width - 136f) / end * 2f / 60f);
                w.SendEvent(new Event { type = EventType.MouseDown, mousePosition = at, button = 0 });
                w.SendEvent(new Event { type = EventType.MouseDrag, mousePosition = early, button = 0 });
                w.SendEvent(new Event { type = EventType.MouseUp, mousePosition = early, button = 0 });
                Check(Mathf.Abs(w.draft.Data.Horizontal.Windup - Mathf.Round((initial - 2f / 60f) * 60f) / 60f) < .001f,
                    "Dragging windup by two frames changes the authored draft");
                Check(w.original.Horizontal.Windup == initial, "Project reference stays unchanged while dragging");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(w.draft.Data.Horizontal.Windup == initial, "A single Undo restores the full drag");
                w.VerifySequenceEditing();
                w.VerifySaveRoundtrip();
                for (int i = 0; i < Actions.Length; i++)
                {
                    w.action = i;
                    w.seconds = .12f; w.PaintForCheck();
                    Check(w.Duration() > 0f, Labels[i] + " has a preview duration");
                }
                w.position = new Rect(40, 40, 800, 600);
                w.page = 1;
                for (int i = 0; i < Configs.Length; i++)
                { w.config = i; w.PaintForCheck(); }
                w.page = 2; w.PaintForCheck();
                w.page = 0; w.action = 0; w.PaintForCheck(); w.VerifyInteractionRepairs();
                WorkbenchViewport.VerifyPoseInput();
                Check(errors.Count == 0, string.Join("\n", errors));
                Debug.Log("BLADE LAB WORKBENCH EDITOR VERIFIED · drag, Undo, isolated asset roundtrip, 14 actions, 7 configuration pages, trial panel");
            }
            finally
            {
                Application.logMessageReceived -= Listen;
                w.Close();
            }
        }

        private void PaintForCheck()
        {
            SendEvent(new Event { type = EventType.Layout });
            SendEvent(new Event { type = EventType.Repaint });
        }

        public static void VerifyWorkspaceLayout()
        {
            var w = CreateInstance<CombatWorkbench>();
            try
            {
                w.ShowUtility(); w.EnsureDraft(); w.Reload(); w.action = 0; w.page = 0;
                w.editControls = false; w.assetInventory = false;
                foreach (var size in new[] { new Vector2(1180, 780), new Vector2(800, 600), new Vector2(3840, 2160) })
                {
                    w.position = new Rect(40, 40, size.x, size.y); w.timelineHeight = 240;
                    w.PaintForCheck(); w.PaintForCheck();
                    Check(w.viewportInputClip.height + w.timelineRect.height > w.position.height * .7f,
                        $"Preview and timeline use the window height at {size}: preview={w.viewportInputClip} timeline={w.timelineRect}");
                    if (w.position.height > 1000)
                        Check(w.viewportInputClip.height > w.position.height * .55f, "Large windows must give the preview their remaining height");
                    if (size.y > 1000) continue; // The batch display cannot send mouse input beyond its physical desktop.
                    float oldHeight = w.timelineHeight, oldPreview = w.viewportInputClip.height;
                    Vector2 at = w.previewSplitterRect.center;
                    w.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = at });
                    w.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = at + Vector2.up * 60, delta = Vector2.up * 60 });
                    w.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = at + Vector2.up * 60 });
                    Check(Mathf.Abs(w.timelineHeight - (oldHeight - 60)) < .01f, $"Dragging the divider downward enlarges the preview old={oldHeight} new={w.timelineHeight} at={at} bar={w.previewSplitterRect} clip={w.viewportInputClip} hot={GUIUtility.hotControl}");
                    w.PaintForCheck(); w.PaintForCheck();
                    Check(w.viewportInputClip.height > oldPreview + 50, "The visible preview grows when its divider moves down");
                    at = w.previewSplitterRect.center;
                    w.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = at });
                    w.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = at - Vector2.up * 45, delta = -Vector2.up * 45 });
                    w.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = at - Vector2.up * 45 });
                    Check(Mathf.Abs(w.timelineHeight - (oldHeight - 15)) < .01f, "Dragging the divider upward enlarges the timeline");
                }
                Debug.Log("WORKBENCH RESPONSIVE HEIGHT VERIFIED · 1180x780, 800x600, 3840x2160; TWO-WAY SPLITTER VERIFIED at desktop sizes");
            }
            finally { w.Close(); }
        }

        private void VerifyInteractionRepairs()
        {
            Check((draft.hideFlags & HideFlags.NotEditable) == 0 && (presentation.hideFlags & HideFlags.NotEditable) == 0,
                "Serialized draft and presentation controls must remain editable");
            baseline = false; seconds = Duration() * .35f; PaintForCheck();
            Rect t = timelineRect;
            float x = t.x + 128 + (t.width - 136) * seconds / Duration();
            Vector2 from = new Vector2(x, t.y + 105), to = from + Vector2.right * 20;
            float before = seconds;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = from });
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = to });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = to });
            Check(seconds > before, "Dragging the playhead body scrubs forward");
            Vector2 at = viewport.ViewForCheck.position + new Vector2(60, 30) - guiOrigin;
            Vector3 pan = viewport.CameraPanForCheck;
            SendEvent(new Event { type = EventType.MouseDown, button = 2, mousePosition = at });
            SendEvent(new Event { type = EventType.MouseDrag, button = 2, mousePosition = at + new Vector2(24, 16), delta = new Vector2(24, 16) });
            SendEvent(new Event { type = EventType.MouseUp, button = 2, mousePosition = at + new Vector2(24, 16) });
            Check(Vector3.Distance(pan, viewport.CameraPanForCheck) > .01f, "Middle mouse drag pans the preview camera");
            viewLength = Duration() * .5f; viewStart = 0; PaintForCheck();
            t = timelineRect;
            Vector2 scroll = new Vector2(t.x + 128 + (t.width - 136) * .18f, t.yMax - 7);
            float oldStart = viewStart;
            SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = scroll });
            SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = scroll + Vector2.right * 30, delta = Vector2.right * 30 });
            SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = scroll + Vector2.right * 30 });
            Check(viewStart > oldStart, "Native bottom scrollbar receives and drags its thumb");
            FitTimeline();
            seconds = .1f; ChangePoseDraft(new RigAdjustment { RightLowerEuler = new Vector3(15, 0, 0) });
            seconds = .2f; PaintForCheck();
            Check(Mathf.Abs(seconds - .2f) < .0001f, "Pending pose does not lock the playhead");
            poseDirty = false;
            Debug.Log("WORKBENCH SKELETON INPUT REPAIRS VERIFIED");
        }

        private void VerifySequenceEditing()
        {
            action = 0; page = 0; PaintForCheck();
            float duration = Duration(), beforeView = viewLength;
            string before = JsonUtility.ToJson(draft.Data);
            SendEvent(new Event { type = EventType.ScrollWheel, control = true, mousePosition = timelineRect.center, delta = new Vector2(0, -2) });
            Check(viewLength < beforeView && JsonUtility.ToJson(draft.Data) == before, $"Zoom changes the view while preserving action timing new={viewLength} old={beforeView} same={JsonUtility.ToJson(draft.Data) == before} hot={GUIUtility.hotControl} timeline={timelineRect} window={position}");
            FitTimeline();
            AddPose(.12f);
            var score = EditableScore();
            var pose = Array.Find(score.Poses, p => Mathf.Abs(p.Time - .12f) < .0001f);
            pose.Pose.RightHand = new Vector3(.09f, .07f, 0);
            int count = score.Poses.Length;
            selectedItems.Clear(); selectedItems.Add(pose.Id);
            CopySequence(); PasteSequence(.3f);
            Check(score.Poses.Length == count + 1 && score.Poses[count].Id != pose.Id && Mathf.Abs(score.Poses[count].Time - .3f) < .0001f,
                "Copied pose gets a stable distinct identity at its pasted time");
            lockedRows.Add(1); DeleteSelected();
            Check(score.Poses.Length == count + 1, "Locked pose track blocks deletion");
            lockedRows.Remove(1);
            selectedItems.Add(pose.Id); ToggleSelected();
            Check(!pose.Enabled, "Selected pose can be disabled");
            pose.Enabled = true;
            selectedItems.Clear(); selectedItems.Add(pose.Id); DeleteSelected();
            Check(!Array.Exists(score.Poses, p => p.Id == pose.Id), "Delete removes the selected authored key");
            AddSound(.1f); AddTrail(.1f); AddHit(.25f);
            string encoded = JsonUtility.ToJson(draft.Data);
            Check(PracticeSettingsData.TryRead(encoded, out var decoded) && decoded.Horizontal.Score.Sounds.Length > 0
                && decoded.Horizontal.Score.Hits.Length == 2, "New events and multi-hit windows roundtrip through runtime settings");
            draft.Data = JsonUtility.FromJson<PracticeSettingsData>(before);
            selectedItems.Clear(); hasSelected = false; FitTimeline();
            Debug.Log("WORKBENCH V2 SEQUENCE EDITING VERIFIED");
        }

        internal static void VerifySequenceRuntime(PracticeGame game)
        {
            string saved = game.ExportSettingsJson();
            try
            {
                game.SetMonstersEnabled(false);
                game.SelectMove(SwordMove.Horizontal);
                var settings = game.Settings;
                settings.Score = ActionScore.FromLegacy(SwordMove.Horizontal, settings, game.Presentation);
                settings.Score.Hits = new[]
                {
                    new ActionHitWindow {Start=0,End=.04f,Group="one"},
                    new ActionHitWindow {Start=.07f,End=.10f,Group="two"}
                };
                settings.Score.CustomHits = true;
                settings.Score.Sounds = new[]
                {
                    new ActionSound {Cue=CombatCue.Horizontal,Time=-.05f},
                    new ActionSound {Cue=CombatCue.Horizontal,Time=.08f}
                };
                game.SetMoveSettings(SwordMove.Horizontal, settings);
                game.ResetTrial(); game.PositionDummy(1, 0);
                int sounds = game.Sound.Requests(CombatCue.Horizontal);
                game.CastForward(); game.Simulate(settings.Duration + .04f, Vector3.zero);
                Check(game.Health == 100 - settings.Damage * 2, "Two damage groups each hit the dummy once across many simulation slices");
                Check(game.Sound.Requests(CombatCue.Horizontal) == sounds + 2, "Each authored audio event fires once");
                settings.Score.Rows[2].Enabled = false; settings.Score.Rows[5].Enabled = false;
                game.SetMoveSettings(SwordMove.Horizontal, settings);
                game.ResetTrial(); game.PositionDummy(1, 0); sounds = game.Sound.Requests(CombatCue.Horizontal);
                game.CastForward(); game.Simulate(settings.Duration + .04f, Vector3.zero);
                Check(game.Health == 100 && game.Sound.Requests(CombatCue.Horizontal) == sounds, "Disabled tracks suppress actual damage and audio");
                Debug.Log("WORKBENCH V2 AUTHORED RUNTIME VERIFIED");
            }
            finally { game.ImportSettingsJson(saved); game.ResetTrial(); }
        }

        private void VerifySaveRoundtrip()
        {
            string folder = "Assets/WorkbenchCheck_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var candidate = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(original));
            try
            {
                var lib = Instantiate(WorkbenchDraft.Library);
                lib.swords = new SlashDefinition[WorkbenchDraft.Library.swords.Length];
                for (int i = 0; i < lib.swords.Length; i++)
                {
                    lib.swords[i] = Instantiate(WorkbenchDraft.Library.swords[i]);
                    AssetDatabase.CreateAsset(lib.swords[i], folder + "/" + i + ".asset");
                }
                AssetDatabase.CreateAsset(lib, folder + "/CombatLibrary.asset");
                var output = Instantiate(WorkbenchDraft.Presentation);
                AssetDatabase.CreateAsset(output, folder + "/Presentation.asset");
                candidate.Horizontal.Windup += .031f;
                candidate.Horizontal.ContactPose.TorsoYaw = 13f;
                candidate.Horizontal.AllowAttackChain = true;
                candidate.Horizontal.Score = ActionScore.FromLegacy(SwordMove.Horizontal, candidate.Horizontal, presentation);
                candidate.Horizontal.Score.Poses = new[] { new ActionPoseKey { Time = .1f, Pose = new RigAdjustment { RightHand = Vector3.up * .08f } } };
                candidate.Horizontal.ChainUntil = .08f;
                candidate.Motion.Roll.CustomRecovery = true;
                candidate.Motion.Roll.ChainAt = .31f;
                candidate.MachineGun.AimBurstStability = .89f;
                WorkbenchDraft.WriteAssets(candidate, presentation, lib, output);
                AssetDatabase.ImportAsset(folder + "/CombatLibrary.asset", ImportAssetOptions.ForceUpdate);
                var saved = AssetDatabase.LoadAssetAtPath<CombatLibrary>(folder + "/CombatLibrary.asset").Read(WorkbenchDraft.Seed);
                Check(saved.Horizontal.Windup == candidate.Horizontal.Windup && saved.Horizontal.ContactPose.TorsoYaw == 13f
                    && saved.Horizontal.CanChainAt(saved.Horizontal.Windup + .04f), "Authored timing, pose and chain survive reimport");
                Check(saved.Horizontal.Score != null && saved.Horizontal.Score.Poses.Length == 1 &&
                    saved.Horizontal.Score.Poses[0].Id == candidate.Horizontal.Score.Poses[0].Id,
                    "Managed action content and key identities survive Unity asset reimport");
                Check(saved.Vertical.Equals(original.Vertical) && saved.Motion.Roll.ChainTime == .31f
                    && saved.MachineGun.AimBurstStability == .89f, "Only the selected action, gun and roll change");
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        internal static void VerifyTerrainIntegration(PracticeGame game)
        {
            var root = new GameObject("Environment regression fixture");
            var originalPosition = game.WorkbenchPlayerPosition;
            var environment = root.AddComponent<PracticeEnvironment>();
            environment.GroundLayers = environment.ObstacleLayers = 1 << 30;
            GameObject Box(Vector3 at, Vector3 size)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.layer = 30; box.transform.SetParent(root.transform); box.transform.position = at; box.transform.localScale = size;
                return box;
            }
            try
            {
                game.SetMonstersEnabled(false); game.ResetTrial();
                Box(new Vector3(0, -.1f, 0), new Vector3(17, .2f, 15));
                var wall = Box(originalPosition + Vector3.right * 1.3f + Vector3.up, new Vector3(.2f, 2, 2));
                Physics.SyncTransforms();
                game.SetEnvironment(environment);
                game.Simulate(.6f, Vector3.right);
                Check(game.WorkbenchPlayerPosition.x < wall.transform.position.x - .3f, "Physical wall stops the terrain character");
                game.ResetTrial(); game.TryJump(Vector3.zero); game.Simulate(1.5f, Vector3.zero);
                Check(!game.IsAirborne && Mathf.Abs(game.WorkbenchPlayerPosition.y) < .03f, "Environment jump lands on the physical floor");
                var slope = Box(new Vector3(0, .7f, 4), new Vector3(2, .15f, 3));
                slope.transform.rotation = Quaternion.Euler(20, 0, 0); Physics.SyncTransforms();
                Check(environment.GroundAt(new Vector3(0, 1, 4), out var ground) && Vector3.Angle(ground.normal, Vector3.up) > 15,
                    "Environment reports slope height and normal");
                Debug.Log("WORKBENCH V2 TERRAIN INTEGRATION VERIFIED");
            }
            finally { game.SetEnvironment(null); UnityEngine.Object.DestroyImmediate(root); game.ResetTrial(); }
        }

        private static void Check(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException("工作台验证失败 " + detail);
        }

        internal static void VerifyCombatRules(PracticeGame game, Transform target, PracticeSettingsData defaults)
        {
            var data = JsonUtility.FromJson<PracticeSettingsData>(JsonUtility.ToJson(defaults));
            var sword = data.Horizontal;
            sword.ActiveSeconds = .12f;
            sword.AllowAttackChain = true;
            sword.ChainFrom = .04f; sword.ChainUntil = .10f;
            sword.HasArmor = true; sword.ArmorFrom = .02f; sword.ArmorUntil = .12f;
            sword.HitYaw = 70f; sword.Angle = 40f;
            data.Set(SwordMove.Horizontal, sword);
            game.SelectMove(SwordMove.Horizontal);
            game.ResetWorkbenchTake(data, Vector3.forward * 1.7f);
            game.TryCast(Vector3.forward);
            game.Simulate(.04f, Vector3.zero);
            game.Interrupt();
            Check(game.IsCasting && !game.IsStunned, "Configured armor resists interruption inside its window");
            game.Simulate(sword.Windup - .04f, Vector3.zero);
            Check(game.Health == 100 && !game.TryCast(Vector3.forward), "Rotated attack misses the forward target, and chaining is still closed");
            target.position = Quaternion.Euler(0, 70, 0) * (Vector3.forward * 1.7f);
            game.Simulate(.06f, Vector3.zero);
            Check(game.Health == 100 - sword.Damage, "Target entering the active interval receives damage once");
            game.Simulate(.01f, Vector3.zero);
            Check(game.Health == 100 - sword.Damage && game.TryCast(Vector3.forward), "The same hit cannot repeat; next action starts inside its own window");
            data.Motion.Roll.CustomRecovery = true; data.Motion.Roll.ChainAt = .22f; data.Motion.Roll.StandAt = .35f;
            game.ResetWorkbenchTake(data, Vector3.forward * 4);
            Check(game.TryRoll(Vector3.forward), "Roll starts");
            game.Simulate(.21f, Vector3.zero);
            Check(!game.TryCast(Vector3.forward), "Roll blocks attacks before the chain point");
            game.Simulate(.02f, Vector3.zero);
            Check(game.IsRolling && game.TryCast(Vector3.forward) && !game.IsRolling, "Sword can start before the visual stand point");
            game.ResetWorkbenchTake(defaults, Vector3.forward * 1.8f);
        }
    }
}
