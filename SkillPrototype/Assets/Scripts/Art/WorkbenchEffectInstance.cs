using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal sealed class WorkbenchEffectInstance
    {
        internal readonly GameObject Root;
        private readonly GameObject source;
        private readonly BuiltinWorkbenchEffect effect;
        private readonly ParticleSystem[] particles;
        private readonly IWorkbenchEffectSampler[] samplers;
        internal readonly bool HasHistoryParticles;

        internal WorkbenchEffectInstance(Transform parent, string title, GameObject prefab, BuiltinWorkbenchEffect builtin)
        {
            source = prefab;
            effect = builtin;
            Root = parent ? ArenaArtParts.Child(parent, title) : new GameObject(title) { hideFlags = HideFlags.HideAndDontSave };
            Root.SetActive(false);
            if (prefab)
            {
                var instance = Object.Instantiate(prefab, Root.transform, false);
                foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            }
            else if (builtin != BuiltinWorkbenchEffect.None)
                Root.AddComponent<WorkbenchBuiltinEffect>().Effect = builtin;
            particles = Root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var particle in particles)
            {
                var main = particle.main;
                main.playOnAwake = false;
                HasHistoryParticles |= UsesHistory(particle);
            }
            samplers = Root.GetComponentsInChildren<MonoBehaviour>(true).OfType<IWorkbenchEffectSampler>().ToArray();
        }

        internal bool Matches(GameObject prefab, BuiltinWorkbenchEffect builtin) => Root && source == prefab && effect == builtin;

        internal static bool UsesHistory(ParticleSystem particle) => particle.main.simulationSpace != ParticleSystemSimulationSpace.Local;

        internal void Sample(WorkbenchEffectSample sample, SwordMove move = SwordMove.Horizontal, GunKind gun = GunKind.Pistol,
            Func<float, Pose> historicalPose = null)
        {
            Root.SetActive(true);
            for (int i = 0; i < particles.Length; i++)
            {
                var particle = particles[i];
                if (!particle) continue;
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                uint seed = unchecked(sample.Seed + 2654435761u * (uint)(i + 1));
                if (seed == 0) seed = 1u;
                if (particle.useAutoRandomSeed || particle.randomSeed != seed)
                {
                    particle.useAutoRandomSeed = false;
                    particle.randomSeed = seed;
                }
            }
            if (HasHistoryParticles && sample.Time > 0f)
            {
                Transform root = Root.transform;
                var finalPose = new Pose(root.position, root.rotation);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(sample.Time, sample.HistoryEnd - sample.HistoryStart) * 60f));
                for (int i = 0; i <= steps; i++)
                {
                    var historical = sample.HistorySample(i / (float)steps);
                    var pose = historicalPose?.Invoke(historical.ActionTime) ?? finalPose;
                    root.SetPositionAndRotation(pose.position, pose.rotation);
                    SampleScripts(historical, move, gun);
                    SimulateParticles(i == 0 ? 0f : sample.Time / steps, i == 0, false);
                }
                root.SetPositionAndRotation(finalPose.position, finalPose.rotation);
                SampleScripts(sample, move, gun);
            }
            else
            {
                SampleScripts(sample, move, gun);
                SimulateParticles(sample.Time, true, true);
            }
            foreach (var particle in particles)
                if (particle && particle.gameObject.activeInHierarchy) particle.Pause(false);
        }

        private void SampleScripts(WorkbenchEffectSample sample, SwordMove move, GunKind gun)
        {
            foreach (var sampler in samplers)
            {
                if (sampler is MonoBehaviour behaviour && (!behaviour || !behaviour.isActiveAndEnabled)) continue;
                if (sampler is WorkbenchBuiltinEffect builtin)
                {
                    builtin.Move = move;
                    builtin.Gun = gun;
                }
                sampler.SampleEffect(sample);
            }
        }

        private void SimulateParticles(float time, bool restart, bool fixedTimeStep)
        {
            foreach (var particle in particles)
            {
                if (!particle || !particle.gameObject.activeInHierarchy) continue;
                particle.Simulate(time, false, restart, fixedTimeStep);
            }
        }

        internal void Dispose() => ArenaArtParts.DestroyOwned(Root);
    }
}
