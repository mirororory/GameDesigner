using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BladeLab
{
    public sealed partial class SlimeArt
    {
        private readonly struct Tint
        {
            internal readonly Renderer Renderer;
            internal readonly int Index, Property;
            internal readonly Color Color;

            internal Tint(Renderer renderer, int index, int property, Color color)
            {
                Renderer = renderer; Index = index; Property = property; Color = color;
            }
        }

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int MainColor = Shader.PropertyToID("_Color");
        private MaterialPropertyBlock presentationBlock;
        private List<Tint> presentationTints;
        private GameObject customModel;
        private AnimationClip customAttack;
        private PlayableGraph attackGraph;
        private AnimationClipPlayable attackPlayback;
        private float previousClipPosition = -1f;

        internal Transform CollisionAnchor(string key)
        {
            if (key == "Body") return body;
            if (key == "Model") return customModel ? customModel.transform : null;
            if (key.StartsWith("Model/", System.StringComparison.Ordinal))
                return customModel ? customModel.transform.Find(key.Substring(6)) : null;
            return transform.Find(key);
        }

        internal static GameObject InstantiatePresentation(GameObject prefab, Transform parent)
        {
            GameObject instance = Instantiate(prefab, parent, false);
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (Rigidbody rigidbody in instance.GetComponentsInChildren<Rigidbody>(true))
            {
                rigidbody.isKinematic = true;
                rigidbody.detectCollisions = false;
            }
            return instance;
        }

        private void BuildPresentation(EnemyArchetype archetype)
        {
            if (!archetype) return;
            Animator animator = null;
            if (archetype.ModelPrefab)
            {
                foreach (MeshRenderer renderer in bodyRenderers) renderer.forceRenderingOff = true;
                customModel = InstantiatePresentation(archetype.ModelPrefab, body);
                customAttack = archetype.AttackClip;
                animator = customModel.GetComponentInChildren<Animator>();
                if (animator && customAttack && !customAttack.legacy)
                {
                    animator.applyRootMotion = false;
                    animator.fireEvents = false;
                    animator.runtimeAnimatorController = null;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    attackGraph = PlayableGraph.Create("Enemy attack animation");
                    attackGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    attackPlayback = AnimationClipPlayable.Create(attackGraph, customAttack);
                    AnimationPlayableOutput.Create(attackGraph, "Enemy", animator).SetSourcePlayable(attackPlayback);
                    attackGraph.Play();
                }
                RegisterPresentationTint(customModel);
            }
            WeaponActionSet weapon = archetype.WeaponSet;
            if (weapon && weapon.Model)
            {
                Transform parent = customModel ? customModel.transform : body;
                if (animator && animator.isHuman)
                {
                    Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                    if (hand) parent = hand;
                }
                GameObject item = InstantiatePresentation(weapon.Model, parent);
                item.transform.SetLocalPositionAndRotation(weapon.LocalPosition, Quaternion.Euler(weapon.LocalEuler));
                item.transform.localScale = weapon.LocalScale;
                RegisterPresentationTint(item);
            }
        }

        private void RegisterPresentationTint(GameObject model)
        {
            presentationBlock ??= new MaterialPropertyBlock();
            presentationTints ??= new List<Tint>();
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (!material) continue;
                    int property = material.HasProperty(BaseColor) ? BaseColor : MainColor;
                    if (material.HasProperty(property))
                        presentationTints.Add(new Tint(renderer, i, property, material.GetColor(property)));
                }
            }
        }

        private void SamplePresentation(SlimePhase phase, float phaseProgress, float hitFlash)
        {
            if (customModel && customAttack)
            {
                float progress = phase == SlimePhase.Telegraph ? phaseProgress * .5f :
                    phase == SlimePhase.Lunge ? .5f : phase == SlimePhase.Recover ? .5f + phaseProgress * .5f : 0f;
                if (progress != previousClipPosition)
                {
                    float time = progress * customAttack.length;
                    if (attackGraph.IsValid())
                    {
                        attackPlayback.SetTime(time);
                        attackGraph.Evaluate(0f);
                    }
                    else customAttack.SampleAnimation(customModel, time);
                    previousClipPosition = progress;
                }
            }
            if (presentationTints == null) return;
            foreach (Tint tint in presentationTints)
            {
                tint.Renderer.GetPropertyBlock(presentationBlock, tint.Index);
                var color = Color.Lerp(tint.Color, Color.white, hitFlash);
                color.a = tint.Color.a;
                presentationBlock.SetColor(tint.Property, color);
                tint.Renderer.SetPropertyBlock(presentationBlock, tint.Index);
            }
        }
    }
}
