using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private GunRig standaloneFlash;
        private readonly Dictionary<string, WorkbenchEffectInstance> effectInstances = new Dictionary<string, WorkbenchEffectInstance>();
        private readonly List<string> obsoleteEffects = new List<string>();
        internal readonly List<WorkbenchEffectContact> EffectContacts = new List<WorkbenchEffectContact>();
        internal WorkbenchEffectContact VisualContact;
        internal SwordMove VisualEffectMove;
        internal GunKind VisualEffectGun;

        internal void SampleStandaloneEffect(BuiltinWorkbenchEffect effect, float progress, SwordMove move, GunKind gun)
        {
            if (parts == null)
            {
                parts = new ArenaArtParts();
                CombatEffects = new CombatEffectsSettings();
                if (effect == BuiltinWorkbenchEffect.BladeTrail) BuildRibbon();
                if (effect == BuiltinWorkbenchEffect.SlamRing) BuildSpinEffects();
                if (effect == BuiltinWorkbenchEffect.Muzzle)
                {
                    standaloneFlash = new GunRig { Muzzle = transform };
                    BuildGunFlash(standaloneFlash, BuildMuzzleFlash(), parts.RibbonMaterial(), Vector3.one);
                }
            }
            switch (effect)
            {
                case BuiltinWorkbenchEffect.BladeTrail:
                    Stroke stroke = move == SwordMove.Vertical ? Vertical : move == SwordMove.Thrust ? Thrust : move == SwordMove.Wave ? Wave : Horizontal;
                    UpdateRibbon(stroke, move, Mathf.Lerp(.34f, 1.45f, progress), progress * stroke.FollowEnd, .32f);
                    break;
                case BuiltinWorkbenchEffect.SlamRing:
                    SetSpin(new SpinPoseSample(SpinStage.Recovery, 0f, progress, 0f), 2f, .36f);
                    DrawSpinEffects();
                    break;
                case BuiltinWorkbenchEffect.Muzzle:
                    Color tint = gun == GunKind.MachineGun ? MachineLight : PistolLight;
                    tint.a = 1f - Ease(progress);
                    standaloneFlash.FlashProperties.SetColor(GunGlowTint, tint);
                    standaloneFlash.Flash.SetPropertyBlock(standaloneFlash.FlashProperties);
                    standaloneFlash.Flash.enabled = true;
                    break;
            }
        }

        internal bool ReplacesEffect(BuiltinWorkbenchEffect effect) => VisualSequence?.ReplacesEffect(effect) == true;

        internal Transform EffectTransform(string id) => effectInstances.TryGetValue(id, out var effect) ? effect.Root.transform : null;
        internal int VisibleEffectInstances(string layerId)
        {
            int count = 0;
            foreach (var pair in effectInstances)
                if (pair.Value.Root.activeSelf && IsEffectInstanceOf(pair.Key, layerId)) count++;
            return count;
        }

        internal void UnmaskEffectLayer(string layerId)
        {
            foreach (var pair in effectInstances)
                if (pair.Value.Root.activeSelf && IsEffectInstanceOf(pair.Key, layerId))
                    foreach (var view in pair.Value.Root.GetComponentsInChildren<Renderer>()) view.forceRenderingOff = false;
        }

        private static bool IsEffectInstanceOf(string instance, string layerId) =>
            instance == layerId || instance.StartsWith(layerId + "/", StringComparison.Ordinal);

        internal void ApplyEffectFrame(bool effectsVisible = true, string solo = null)
        {
            obsoleteEffects.Clear();
            foreach (var id in effectInstances.Keys) obsoleteEffects.Add(id);
            if (VisualSequence != null)
                foreach (var layer in VisualSequence.Objects)
                {
                    if (layer.Target != VisualTarget.Effect || !layer.Model && layer.BuiltinEffect == BuiltinWorkbenchEffect.None) continue;
                    obsoleteEffects.Remove(layer.Id);
                    bool allowed = effectsVisible && layer.Id != HiddenAttachment && (solo == null || layer.Id == solo);
                    int rendered = 0;
                    if (allowed && layer.EffectTrigger == WorkbenchEffectTrigger.Contact)
                    {
                        foreach (var contact in EffectContacts)
                        {
                            float time = contact.ActionTime >= 0f ? contact.ActionTime : VisualTime;
                            if (!WorkbenchEffectTiming.Sample(layer, time, contact, out var sample)) continue;
                            string key = rendered++ == 0 ? layer.Id : layer.Id + "/" + contact.Identity;
                            SampleEffect(key, layer, sample, contact);
                        }
                    }
                    else if (allowed && WorkbenchEffectTiming.Sample(layer, VisualTime, VisualContact, out var fixedSample))
                    {
                        rendered = 1;
                        SampleEffect(layer.Id, layer, fixedSample, VisualContact);
                    }
                    if (rendered == 0 && effectInstances.TryGetValue(layer.Id, out var item) && item.Root)
                        item.Root.SetActive(false);
                }
            foreach (string id in obsoleteEffects)
            {
                effectInstances[id].Dispose();
                effectInstances.Remove(id);
            }
        }

        private void SampleEffect(string key, VisualAttachment layer, WorkbenchEffectSample sample, WorkbenchEffectContact contact)
        {
            obsoleteEffects.Remove(key);
            if (!effectInstances.TryGetValue(key, out var item) || !item.Matches(layer.Model, layer.BuiltinEffect))
            {
                item?.Dispose();
                item = new WorkbenchEffectInstance(transform, layer.Name, layer.Model, layer.BuiltinEffect);
                effectInstances[key] = item;
            }
            var root = item.Root.transform;
            var anchor = SocketTransform(layer.Socket);
            if (root.parent != anchor) root.SetParent(anchor, false);
            root.SetLocalPositionAndRotation(layer.LocalOrigin, Quaternion.Euler(layer.Euler));
            root.localScale = layer.Scale;
            if (layer.Socket == VisualSocket.Ground)
            {
                Vector3 floor = transform.position;
                floor.y = 0f;
                Quaternion facing = Quaternion.Euler(0, transform.eulerAngles.y, 0);
                root.SetPositionAndRotation(floor + facing * layer.LocalOrigin, facing * root.localRotation);
            }
            if (layer.Socket == VisualSocket.Contact && contact.Valid)
            {
                Quaternion facing = contact.Forward.sqrMagnitude > .0001f
                    ? Quaternion.LookRotation(contact.Forward) : Quaternion.identity;
                root.SetPositionAndRotation(contact.Position + facing * layer.LocalOrigin, facing * root.localRotation);
            }
            if (item.HasHistoryParticles && effectHistory.Count > 0 && layer.Socket != VisualSocket.Contact)
                item.Sample(sample, VisualEffectMove, VisualEffectGun, time => HistoricalEffectPose(time, layer));
            else
                item.Sample(sample, VisualEffectMove, VisualEffectGun);
        }
    }
}
