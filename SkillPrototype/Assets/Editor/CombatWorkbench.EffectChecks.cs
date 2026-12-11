using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyEffectWorkbench()
        {
            string folder = "Assets/WorkbenchEffectTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            var window = CreateInstance<CombatWorkbench>();
            var source = new GameObject("组合测试");
            try
            {
                window.position = new Rect(40, 40, 1180, 830);
                window.ShowUtility();
                window.EnsureDraft();
                window.Reload();
                window.recoveryChecked = true;
                window.uiScale = 1;
                window.page = window.action = 0;
                window.VisualResetForCheck();
                window.PaintForCheck();
                window.PaintForCheck();

                for (int index = 0; index < EffectNames.Length; index++)
                {
                    BeginBuiltinEffectDrag(index);
                    window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = window.rulerProbe });
                    var layer = window.SelectedObject;
                    Check(layer != null && layer.BuiltinEffect == (BuiltinWorkbenchEffect)(index + 1),
                        "Built-in effect is added by the actual timeline drop " + index);
                    int first = layer.Windows[0].First;
                    int end = layer.Windows[0].End;
                    window.seconds = (first + 1) / 60f;
                    window.PaintForCheck();
                    var sampled = window.viewport.InspectEffect(layer.Id);
                    Check(sampled && sampled.gameObject.activeInHierarchy && sampled.GetComponentsInChildren<Renderer>().Length > 0,
                        "Built-in effect renders at its authored time " + index);
                    var mesh = sampled.GetComponentInChildren<MeshFilter>();
                    Vector3[] vertices = mesh ? mesh.sharedMesh.vertices : null;
                    window.seconds = end / 60f;
                    window.PaintForCheck();
                    Check(!sampled.gameObject.activeSelf, "Effect end frame is excluded " + index);
                    window.seconds = first / 60f;
                    window.PaintForCheck();
                    Check(sampled.gameObject.activeSelf, "Effect start frame is included " + index);
                    window.seconds = (first + 1) / 60f;
                    window.PaintForCheck();
                    if (vertices != null)
                        Check(SamePositions(vertices, mesh.sharedMesh.vertices), "Reverse seek restores geometry " + index);
                }
                Check(window.Visuals.Objects.Count == 11, "All effect layers coexist independently");
                var solo = window.Visuals.Objects[0];
                var neighbor = window.Visuals.Objects[1];
                window.seconds = (solo.Windows[0].First + 2) / 60f;
                window.soloEffect = solo.Id;
                window.PaintForCheck();
                Check(window.viewport.InspectEffect(solo.Id).gameObject.activeSelf &&
                    !window.viewport.InspectEffect(neighbor.Id).gameObject.activeSelf, "Solo leaves only the selected effect active");
                window.soloEffect = null;
                window.PaintForCheck();
                Check(window.viewport.InspectEffect(neighbor.Id).gameObject.activeSelf, "Exiting solo restores independent layers");
                window.draggingSpan = solo.Windows[0];
                var snapTarget = new FrameSpan { First = 230, End = 260 };
                neighbor.Windows.Add(snapTarget);
                int snapped = window.SnapEffectEdge(231, 0, int.MaxValue, 3f);
                Check(snapped == snapTarget.First, "Edges snap to the closest neighboring effect boundary");
                neighbor.Windows.Remove(snapTarget);
                window.draggingSpan = null;

                var emitter = new GameObject("粒子");
                emitter.transform.SetParent(source.transform, false);
                var particle = emitter.AddComponent<ParticleSystem>();
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particle.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = .5f;
                main.startLifetime = 1f;
                main.startSpeed = 1f;
                var emission = particle.emission;
                emission.rateOverTime = 0;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });
                source.AddComponent<WorkbenchEffectPulse>();
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, folder + "/Composition.prefab");
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.objectReferences = new Object[] { prefab };
                window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = window.rulerProbe });
                var custom = window.SelectedObject;
                Check(custom?.Target == VisualTarget.Effect && custom.Model == prefab, "Custom prefab is routed through the effect drop");
                int start = custom.Windows[0].First;
                window.seconds = (start + 8) / 60f;
                window.PaintForCheck();
                var effect = window.viewport.InspectEffect(custom.Id);
                var sampledParticle = effect.GetComponentInChildren<ParticleSystem>();
                var sampler = effect.GetComponentInChildren<WorkbenchEffectPulse>();
                var state = new ParticleSystem.Particle[16];
                int count = sampledParticle.GetParticles(state);
                Check(count == 8 && sampler, "Custom script and child particles both sample");
                Vector3[] positions = Array.ConvertAll(state, item => item.position);
                Vector3 scale = sampler.transform.localScale;
                window.seconds = (start + 17) / 60f;
                window.PaintForCheck();
                Check(Vector3.Distance(scale, sampler.transform.localScale) > .01f, "Script consumes absolute sample time");
                window.seconds = (start + 8) / 60f;
                window.PaintForCheck();
                Check(sampledParticle.GetParticles(state) == count && SamePositions(positions, Array.ConvertAll(state, item => item.position))
                    && Vector3.Distance(scale, sampler.transform.localScale) < .0001f, "Reverse scrub reproduces both samples");

                custom.EffectTrigger = WorkbenchEffectTrigger.Contact;
                window.PaintForCheck();
                Check(!effect.gameObject.activeSelf, "Contact layer requires a contact event");
                window.viewport.PreviewHit = (start + 2) / 60f;
                window.PaintForCheck();
                Check(effect.gameObject.activeSelf && window.viewport.EffectPreviewContact.Simulated, "Simulation triggers the visual only");
                Check(WorkbenchEffectTiming.Sample(custom, window.seconds,
                    new WorkbenchEffectContact(window.viewport.PreviewHit, Vector3.zero, Vector3.forward), out var hit) &&
                    hit.Contact && !hit.Simulated, "Actual contact is distinguishable in the public sampler context");
                custom.EffectEnabled = false;
                window.PaintForCheck();
                Check(!effect.gameObject.activeSelf, "Layer enable is independent of contact state");
                VerifyMovingEffectParticles();
                WorkbenchViewport.VerifyLiveEffectContact();
                Debug.Log("WORKBENCH_EFFECTS_OK");
            }
            finally
            {
                DragAndDrop.PrepareStartDrag();
                window.recoveryChecked = false;
                window.Close();
                DestroyImmediate(source);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        private static bool SamePositions(Vector3[] a, Vector3[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if ((a[i] - b[i]).sqrMagnitude > .000001f) return false;
            return true;
        }

        private static void VerifyMovingEffectParticles()
        {
            var source = new GameObject("移动发射器");
            var particle = source.AddComponent<ParticleSystem>();
            particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particle.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 2f;
            main.startSpeed = 0f;
            var emission = particle.emission;
            emission.rateOverTime = 60f;
            var shape = particle.shape;
            shape.enabled = false;
            var customEmitter = new GameObject("自定义模拟空间");
            customEmitter.transform.SetParent(source.transform, false);
            var customParticle = customEmitter.AddComponent<ParticleSystem>();
            customParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var customMain = customParticle.main;
            customMain.playOnAwake = false;
            customMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
            customMain.customSimulationSpace = source.transform;
            var effect = new WorkbenchEffectInstance(null, "运动烟带", source, BuiltinWorkbenchEffect.None);
            try
            {
                var world = effect.Root.GetComponentInChildren<ParticleSystem>(true);
                Check(world.main.simulationSpace == ParticleSystemSimulationSpace.World, "The authored particle space is preserved");
                var custom = world.transform.Find(customEmitter.name).GetComponent<ParticleSystem>();
                Check(custom.main.simulationSpace == ParticleSystemSimulationSpace.Custom && custom.main.customSimulationSpace == world.transform,
                    "Custom simulation space retains the instantiated prefab reference");
                Pose Emitter(float time) => new Pose(Vector3.right * (time * 5f), Quaternion.identity);
                WorkbenchEffectSample At(float time) => new WorkbenchEffectSample(time, 1f, time, 15u, false, false, 0f, time);
                var particles = new ParticleSystem.Particle[64];
                effect.Sample(At(.4f), historicalPose: Emitter);
                int count = world.GetParticles(particles);
                Check(count > 4, "Moving world-space effect produces a particle history");
                var positions = new Vector3[count];
                float left = float.PositiveInfinity, right = float.NegativeInfinity;
                for (int i = 0; i < count; i++)
                {
                    positions[i] = particles[i].position;
                    left = Mathf.Min(left, positions[i].x);
                    right = Mathf.Max(right, positions[i].x);
                }
                Check(right - left > .9f, "World-space particles trail emitted poses instead of stacking at the final pose");
                effect.Sample(At(.65f), historicalPose: Emitter);
                effect.Sample(At(.4f), historicalPose: Emitter);
                Check(world.GetParticles(particles) == count, "Reverse scrub reproduces the number of moving particles");
                for (int i = 0; i < count; i++)
                    Check(Vector3.Distance(positions[i], particles[i].position) < .001f, "Reverse scrub reproduces the world-space particle path");
            }
            finally
            {
                effect.Dispose();
                DestroyImmediate(source);
            }
        }
    }

    internal sealed partial class WorkbenchViewport
    {
        internal static void VerifyLiveEffectContact()
        {
            var data = PracticeSettingsData.FromShared(SlashSettings.Default, false);
            using var viewport = new WorkbenchViewport();
            var settings = ScriptableObject.CreateInstance<CombatPresentation>();
            var layer = CombatWorkbench.MakeBuiltinEffect(8, 0, 120, true);
            settings.VisualActions.Add(new ActionVisuals { Key = SwordMove.Horizontal.ToString(), Objects = { layer } });
            try
            {
                viewport.SetPresentation(settings);
                viewport.EnsureScene(data);
                viewport.game.SelectMove(SwordMove.Horizontal);
                viewport.game.ResetWorkbenchTake(data, Vector3.forward * 1.2f);
                Verify(viewport.game.TryCast(Vector3.forward), "Gameplay cast begins before contact");
                Verify(!viewport.fighter.EffectTransform(layer.Id), "Gameplay contact-only effect does not render before a hit");
                viewport.game.AdvanceWorkbenchMotion(data.Get(SwordMove.Horizontal).Windup + .035f, Vector3.zero, false);
                Verify(viewport.game.Health < PracticeGame.MaxHealth, "Gameplay contact actually damages the target");
                var effect = viewport.fighter.EffectTransform(layer.Id);
                Verify(effect && effect.gameObject.activeSelf && !viewport.fighter.VisualContact.Simulated,
                    "Real gameplay damage starts the contact layer");
                int nativeChips = 0;
                foreach (var child in viewport.dummy.GetComponentsInChildren<Transform>())
                    if (child.name == "Impact chip") nativeChips++;
                Verify(nativeChips == 0, "The corresponding native chips are suppressed while the authored track is enabled");

                viewport.fighter.ExternalVisualClock = true;
                viewport.fighter.EffectContacts.Clear();
                viewport.fighter.EffectContacts.Add(new WorkbenchEffectContact(.1f, Vector3.left, Vector3.forward, true, 1));
                viewport.fighter.EffectContacts.Add(new WorkbenchEffectContact(.24f, Vector3.right, Vector3.forward, true, 2));
                viewport.fighter.SetVisualTime(settings, SwordMove.Horizontal.ToString(), .36f);
                viewport.fighter.ApplyEffectFrame();
                Verify(viewport.fighter.VisibleEffectInstances(layer.Id) == 2, "Overlapping contacts get separate live effect instances");
                viewport.fighter.SetVisualTime(settings, SwordMove.Horizontal.ToString(), .18f);
                viewport.fighter.ApplyEffectFrame();
                Verify(viewport.fighter.VisibleEffectInstances(layer.Id) == 1, "Scrubbing backwards hides the later contact instance");
                viewport.fighter.SetVisualTime(settings, SwordMove.Horizontal.ToString(), .36f);
                viewport.fighter.ApplyEffectFrame();
                Verify(viewport.fighter.VisibleEffectInstances(layer.Id) == 2, "Scrubbing forward restores both contact instances");
            }
            finally { Object.DestroyImmediate(settings); }
        }
    }
}
