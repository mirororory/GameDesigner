using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        internal const string EffectExamplePath = "Assets/Settings/WorkbenchEffects/青蓝迸光.prefab";

        [MenuItem("工具/战斗工作台/生成组合特效样例")]
        public static void CreateEffectExample()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(EffectExamplePath);
            if (existing) { EditorGUIUtility.PingObject(existing); return; }
            const string directory = "Assets/Settings/WorkbenchEffects";
            if (!AssetDatabase.IsValidFolder(directory)) AssetDatabase.CreateFolder("Assets/Settings", "WorkbenchEffects");
            string materialPath = directory + "/青蓝火花.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Sprites/Default")) { name = "青蓝火花" };
                AssetDatabase.CreateAsset(material, materialPath);
            }

            var source = new GameObject("青蓝迸光");
            try
            {
                var pulse = new GameObject("程序控制的能量环");
                pulse.transform.SetParent(source.transform, false);
                var curve = pulse.AddComponent<WorkbenchEffectPulse>();
                curve.AuthoredScale = Vector3.one * .78f;
                curve.Scale = new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.26f, 1.15f), new Keyframe(1, 1.48f));
                pulse.AddComponent<WorkbenchBuiltinEffect>().Effect = BuiltinWorkbenchEffect.WaveImpact;

                var sparks = new GameObject("青蓝火花粒子");
                sparks.transform.SetParent(source.transform, false);
                sparks.transform.localPosition = Vector3.up * .12f;
                var particles = sparks.AddComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = .65f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.30f, .60f);
                main.startSize = new ParticleSystem.MinMaxCurve(.045f, .095f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.7f, 2.6f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(.32f, .86f, 1f), new Color(.83f, .99f, 1f));
                main.gravityModifier = .26f;
                main.maxParticles = 64;

                var shape = particles.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.rotation = Vector3.left * 90f;
                shape.radius = .12f;
                var emission = particles.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
                var tint = particles.colorOverLifetime;
                tint.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(.3f, .72f, 1f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.9f, .3f), new GradientAlphaKey(0f, 1f) });
                tint.color = new ParticleSystem.MinMaxGradient(gradient);

                var view = sparks.GetComponent<ParticleSystemRenderer>();
                view.sharedMaterial = material;
                view.renderMode = ParticleSystemRenderMode.Stretch;
                view.lengthScale = 1.7f;
                view.velocityScale = .2f;
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, EffectExamplePath);
                if (!prefab) throw new InvalidOperationException("无法保存组合特效样例");
                AssetDatabase.SaveAssets();
                EditorGUIUtility.PingObject(prefab);
                Debug.Log("WORKBENCH_EFFECT_EXAMPLE_OK " + EffectExamplePath);
            }
            finally { DestroyImmediate(source); }
        }
    }
}
