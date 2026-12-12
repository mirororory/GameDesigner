using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal ActionVisuals VisualSequence { get; private set; }
        internal float VisualTime { get; private set; }
        internal string HiddenAttachment;
        internal bool ExternalVisualClock;
        private GameObject characterSource, characterInstance;
        private Animator human;
        private Transform[] joints;
        private Quaternion[] restRotation;
        private Vector3[] restPosition;
        private Renderer[] originalRenderers, characterRenderers;
        internal bool BodyVisible { get; private set; } = true;
        internal bool WeaponVisible { get; private set; } = true;
        private bool bodyMaskApplied;
        private PlayableGraph graph;
        private AnimationClip playingClip;
        private AnimationClipPlayable clipPlayer;
        private static readonly HumanBodyBones[] BoneMap = { HumanBodyBones.Hips, HumanBodyBones.Neck,
            HumanBodyBones.RightHand, HumanBodyBones.LeftHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
            HumanBodyBones.RightHand, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg };
        private sealed class AttachmentInstance
        {
            internal GameObject Source, Instance;
            internal ParticleSystem[] Particles;
        }
        private readonly Dictionary<string, AttachmentInstance> attachments = new Dictionary<string, AttachmentInstance>();
        private readonly List<string> obsoleteAttachments = new List<string>();

        internal Transform HumanJoint(int control) => joints != null && control >= 0 && control < joints.Length ? joints[control] : null;
        internal bool HasCharacter => human;
        internal Renderer[] WorkbenchBodyRenderers => human ? characterRenderers : originalRenderers;
        internal Transform AttachmentTransform(string id) => id != null && attachments.TryGetValue(id, out var item) && item.Instance ? item.Instance.transform : null;
        internal void SetVisualTime(CombatPresentation settings, string key, float time)
        {
            var sequence = settings ? settings.FindVisuals(key) : null;
            if (!ExternalVisualClock && (sequence != VisualSequence || time < VisualTime)) ClearEffectHistory();
            VisualSequence = sequence;
            VisualTime = Mathf.Max(0, time);
            SetCharacter(settings ? settings.Character : null);
        }

#if UNITY_EDITOR
        static string savedPath;
        internal static string PrivateAvatarPath
        {
            get => savedPath ??= UnityEditor.EditorPrefs.GetString("BladeLab.PrivateAvatar."+Application.dataPath,"");
            set
            {
                UnityEditor.EditorPrefs.SetString("BladeLab.PrivateAvatar."+Application.dataPath,value);
                savedPath=value;
                privatePath=null;
            }
        }
        static string privatePath;
        static GameObject privateModel;
#endif
        private void SetCharacter(GameObject source)
        {
            bool normalize=false;
#if UNITY_EDITOR
            var path=PrivateAvatarPath;
            if (path!=privatePath)
            {
                privatePath=path;
                privateModel=path.StartsWith("Assets/PrivateAvatars/",System.StringComparison.OrdinalIgnoreCase)
                    ? UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            }
            if (privateModel) { source=privateModel; normalize=true; }
#endif
            if (source == characterSource && (source || !characterInstance)) return;
            RestoreBoneOffsets();
            poseBones = null;
            if (equippedModel) equippedModel.transform.SetParent(rightArm.Hand, true);
            if (swordVisual && swordVisual.parent != rightArm.Hand) swordVisual.SetParent(rightArm.Hand, false);
            foreach (var item in attachments.Values)
                if (item.Instance) item.Instance.transform.SetParent(transform, true);
            foreach (var item in effectInstances.Values)
                if (item.Root) item.Root.transform.SetParent(transform, true);
            if (graph.IsValid()) graph.Destroy();
            playingClip = null;
            if (characterInstance)
            {
                characterInstance.SetActive(false);
                ArenaArtParts.DestroyOwned(characterInstance);
            }
            characterInstance = null; human = null; joints = null; characterSource = source;
            if (originalRenderers == null) originalRenderers = GetComponentsInChildren<Renderer>(true);
            if (source)
            {
                characterInstance = Instantiate(source, transform, false);
                human = characterInstance.GetComponentInChildren<Animator>(true);
                if (human && human.avatar && human.avatar.isValid && human.avatar.isHuman)
                {
                    characterRenderers = characterInstance.GetComponentsInChildren<Renderer>(true);
                    human.applyRootMotion = false;
                    human.fireEvents = false;
                    human.runtimeAnimatorController = null;
                    human.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    joints = new Transform[BoneMap.Length];
                    restRotation = new Quaternion[joints.Length];
                    restPosition = new Vector3[joints.Length];
                    for (int i = 0; i < joints.Length; i++)
                    {
                        joints[i] = human.GetBoneTransform(BoneMap[i]);
                        if (i == 1 && !joints[i]) joints[i] = human.GetBoneTransform(HumanBodyBones.Head);
                        if (!joints[i]) continue;
                        restRotation[i] = joints[i].localRotation;
                        restPosition[i] = joints[i].localPosition;
                    }
                }
                else { ArenaArtParts.DestroyOwned(characterInstance); human = null; }
            }
            MeasureCharacter(normalize);
            CalibrateEndpoints();
            ResetContacts();
            bodyMaskApplied = !bodyMaskApplied;
            ApplyBodyVisibility(true);
        }

        private void SampleCharacter(RigAdjustment pose, WorkbenchGraphNode graphState)
        {
            if (!human) return;
            if (fit!=null && fit.Twisted)
            {
                fit.Spine.localRotation=fit.SpineRest;
                fit.Twisted=false;
            }
            VisualClip active = null;
            if (VisualSequence != null)
                foreach (var clip in VisualSequence.Clips)
                    if (clip.Animation && VisualTime >= clip.First / 60f && VisualTime < clip.First / 60f + clip.Length
                        && (active == null || clip.First >= active.First)) active = clip;
            AnimationClip graphClip = graphState?.Clip;
            AnimationClip next = graphClip ? graphClip : active?.Animation;
            float spellTime=0;
            if(Magic?.Busy==true)
            {
                var seq=Magic.Stats.Spell.Sequence;
                (next,spellTime)=Magic.Stage switch
                {
                    SpellStage.举杖=>(seq.RaiseClip,Magic.Time/Magic.Stats.Raise),
                    SpellStage.引导=>(seq.LoopClip,Mathf.Repeat(Magic.Held/seq.Period,1)),
                    SpellStage.释放=>(seq.LaunchClip,Magic.Time/seq.Launch),
                    _=>(seq.RecoverClip,Magic.Time/Magic.Stats.Recover)
                };
            }
            if (Stance != PlayerStance.Standing) next = null;
            if (next != playingClip)
            {
                if (graph.IsValid()) graph.Destroy();
                human.Rebind();
                playingClip = next;
                if (next)
                {
                    graph = PlayableGraph.Create("战斗动作取样");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    clipPlayer = AnimationClipPlayable.Create(graph, next);
                    AnimationPlayableOutput.Create(graph, "角色", human).SetSourcePlayable(clipPlayer);
                    graph.Play();
                }
            }
            for (int i = 0; i < joints.Length; i++)
                if (joints[i] && i != 6) { joints[i].localPosition = restPosition[i]; joints[i].localRotation = restRotation[i]; }
            if (next)
            {
                clipPlayer.SetTime(Magic?.Busy==true ? next.length*Mathf.Clamp01(spellTime) : graphClip ? GraphAnimationTime(graphState, graphClip.length) : VisualTime - active.First / 60f);
                graph.Evaluate(0f);
            }
            if (!next)
            {
                ApplyProceduralToHuman();
                return;
            }
            for (int i = 0; i < joints.Length; i++)
            {
                if (!joints[i] || i == 6) continue;
                Vector3 euler = i switch { 0 => pose.ChestEuler, 1 => pose.HeadEuler, 2 => pose.RightWristEuler + pose.WeaponEuler,
                    3 => pose.LeftHandEuler, 4 => pose.LeftFootEuler, 5 => pose.RightFootEuler, 7 => pose.RightUpperEuler,
                    8 => pose.RightLowerEuler, 9 => pose.LeftUpperEuler, 10 => pose.LeftLowerEuler, 11 => pose.LeftThighEuler,
                    12 => pose.LeftShinEuler, 13 => pose.RightThighEuler, _ => pose.RightShinEuler };
                joints[i].localRotation *= Quaternion.Euler(euler);
                Vector3 offset = i switch { 0 => pose.Hips, 1 => pose.HeadOffset, 2 => pose.RightHand, 3 => pose.LeftHand,
                    4 => pose.LeftFoot, 5 => pose.RightFoot, 7 => pose.RightShoulder, 8 => pose.RightElbow,
                    9 => pose.LeftShoulder, 10 => pose.LeftElbow, 12 => pose.LeftKnee, 14 => pose.RightKnee, _ => Vector3.zero };
                joints[i].position += transform.TransformVector(offset);
            }
        }

        private void ApplyProceduralToHuman()
        {
            void Aim(int from, int to, Vector3 direction)
            {
                if (!joints[from] || !joints[to] || direction.sqrMagnitude < .000001f) return;
                Vector3 bone = joints[to].position - joints[from].position;
                if (bone.sqrMagnitude > .000001f) joints[from].rotation = Quaternion.FromToRotation(bone, direction) * joints[from].rotation;
            }
            if (joints[0])
            {
                joints[0].position += transform.TransformVector(body.localPosition - Vector3.up * .62f);
                joints[0].rotation = transform.rotation * body.localRotation * hipsBind;
            }
            if (joints[1])
            {
                var frame=transform.rotation*body.localRotation;
                joints[1].rotation=frame*neck.localRotation*head.localRotation*Quaternion.Inverse(frame)*joints[1].rotation;
            }
            Aim(7, 8, rightArm.ElbowPosition - rightArm.ShoulderPosition);
            Aim(8, 2, rightArm.Hand.position - rightArm.ElbowPosition);
            Aim(9, 10, leftArm.ElbowPosition - leftArm.ShoulderPosition);
            Aim(10, 3, leftArm.Hand.position - leftArm.ElbowPosition);
            Aim(11, 12, leftLeg.KneePosition - leftLeg.HipPosition);
            Aim(12, 4, leftLeg.SolePosition - leftLeg.KneePosition);
            Aim(13, 14, rightLeg.KneePosition - rightLeg.HipPosition);
            Aim(14, 5, rightLeg.SolePosition - rightLeg.KneePosition);
            if (joints[2]) joints[2].rotation = rightArm.Hand.rotation * restRotation[2];
            if (joints[3]) joints[3].rotation = leftArm.Hand.rotation * restRotation[3];
        }

        internal Transform SocketTransform(VisualSocket socket) => socket switch
        {
            VisualSocket.RightHand => HumanJoint(2) ?? rightArm.Hand,
            VisualSocket.LeftHand => HumanJoint(3) ?? leftArm.Hand,
            VisualSocket.Head => HumanJoint(1) ?? neck,
            VisualSocket.Body => HumanJoint(0) ?? body,
            VisualSocket.Muzzle => DrawnGun?.Root && DrawnGun.Root.gameObject.activeInHierarchy
                ? DrawnGun.Muzzle : HumanJoint(2) ?? rightArm.Hand,
            VisualSocket.Weapon => DrawnGun?.Root && DrawnGun.Root.gameObject.activeInHierarchy ? DrawnGun.Root
                : equippedModel && equippedModel.activeInHierarchy ? equippedModel.transform
                : swordVisual && swordVisual.gameObject.activeInHierarchy ? swordVisual : HumanJoint(2) ?? rightArm.Hand,
            _ => transform
        };

        internal Transform WorkbenchVisualTransform(VisualTarget target) => target switch
        {
            VisualTarget.Character => transform,
            VisualTarget.EquippedWeapon => equippedModel && equippedModel.activeInHierarchy ? equippedModel.transform
                : swordVisual && swordVisual.gameObject.activeInHierarchy ? swordVisual
                : machineVisual?.Root && machineVisual.Root.gameObject.activeInHierarchy ? machineVisual.Root
                : pistolVisual?.Root && pistolVisual.Root.gameObject.activeInHierarchy ? pistolVisual.Root : null,
            VisualTarget.BladeTrail => ribbon ? ribbon.transform : null,
            _ => null
        };

        private void ApplyBodyVisibility(bool force = false)
        {
            bool mask = HasCharacter || !BodyVisible;
            if (force || mask != bodyMaskApplied)
            {
                bodyMaskApplied = mask;
                if (originalRenderers != null)
                    foreach (var view in originalRenderers)
                        if (view && !IsEquipmentRenderer(view) && !(view is LineRenderer)) view.forceRenderingOff = mask;
            }
            if (human && characterRenderers != null)
                foreach (var view in characterRenderers) if (view) view.forceRenderingOff = !BodyVisible;
        }

        internal bool IsEquipmentRenderer(Renderer view) => swordVisual && view.transform.IsChildOf(swordVisual)
            || pistolVisual?.Root && view.transform.IsChildOf(pistolVisual.Root)
            || machineVisual?.Root && view.transform.IsChildOf(machineVisual.Root);

        private void ApplyVisualFrame(RigAdjustment pose, ActionScore score, float elapsed, bool attacking)
        {
            PrepareTrajectoryWeapon(score);
            SyncEquipment();
            int frame = ActionVisuals.Frame(VisualTime);
            WeaponVisible = BodyVisible = true;
            if (VisualSequence != null)
                foreach (var binding in VisualSequence.Objects)
                {
                    bool show = binding.Visible(frame) && binding.Id != HiddenAttachment;
                    if (binding.Target == VisualTarget.Character) BodyVisible &= show;
                    if (binding.Target == VisualTarget.EquippedWeapon) WeaponVisible &= show;
                    if (binding.Target == VisualTarget.BladeTrail && !show && ribbon) ribbon.enabled = false;
                }
            if ((HandsAvailable || Life?.Active==true || Stance==PlayerStance.Prone && !gunEquipped) && !attacking) WeaponVisible=false;
            ApplyBodyVisibility();
            if (!ExternalVisualClock)
            {
                if (FirstEffectHistoryFrame(frame) < int.MaxValue) CaptureEffectPose();
                ApplyEffectFrame();
            }
            if (!WeaponVisible)
            {
                ShowWeapon(swordVisual, false);
                ShowWeapon(pistolVisual?.Root, false);
                ShowWeapon(machineVisual?.Root, false);
                if (equippedModel) equippedModel.SetActive(false);
            }
            obsoleteAttachments.Clear();
            foreach (var id in attachments.Keys) obsoleteAttachments.Add(id);
            bool replacesSword = false;
            if (VisualSequence != null)
            foreach (var obj in VisualSequence.Objects)
            {
                if (!obj.Model || obj.Target != VisualTarget.Model) continue;
                obsoleteAttachments.Remove(obj.Id);
                if (!attachments.TryGetValue(obj.Id, out var item) || item.Source != obj.Model || !item.Instance)
                {
                    if (item != null && item.Instance) ArenaArtParts.DestroyOwned(item.Instance);
                    var instance = Instantiate(obj.Model, transform, false);
                    foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                    item = new AttachmentInstance { Source = obj.Model, Instance = instance,
                        Particles = instance.GetComponentsInChildren<ParticleSystem>(true) };
                    attachments[obj.Id] = item;
                }
                var model = item.Instance.transform;
                bool weapon = obj.Socket == VisualSocket.RightHand && item.Particles.Length == 0;
                replacesSword |= weapon;
                SetAttachmentPose(obj, model, pose, weapon);
                bool visible = obj.Visible(frame) && obj.Id != HiddenAttachment && (!weapon || WeaponVisible);
                if (item.Instance.activeSelf != visible) item.Instance.SetActive(visible);
                if (weapon && visible) MarkTrajectoryAttachment(obj, model);
                if (visible && item.Particles.Length > 0)
                {
                    int first = 0;
                    foreach (var window in obj.Windows) if (window.Contains(frame)) first = Mathf.Max(first, window.First);
                    foreach (var particle in item.Particles)
                    {
                        particle.useAutoRandomSeed = false;
                        particle.Simulate(Mathf.Max(0f, VisualTime - first / 60f), false, true, true);
                        particle.Pause(false);
                    }
                }
            }
            foreach (var id in obsoleteAttachments)
            {
                if (attachments[id].Instance) ArenaArtParts.DestroyOwned(attachments[id].Instance);
                attachments.Remove(id);
            }
            if (replacesSword)
            {
                if (swordVisual) swordVisual.gameObject.SetActive(false);
                if (equippedModel) equippedModel.SetActive(false);
            }
            ApplyBladeTrajectory(attacking ? score?.WeaponTrajectory : null, elapsed);
        }

        private void SetAttachmentPose(VisualAttachment obj, Transform model, RigAdjustment pose, bool weapon)
        {
            var parent = SocketTransform(obj.Socket);
            if (model.parent != parent) model.SetParent(parent, false);
            var grip = weapon ? Quaternion.Euler(pose.GripEuler) : Quaternion.identity;
            model.localPosition = (weapon ? pose.GripOffset : Vector3.zero) + grip * obj.LocalOrigin;
            model.localRotation = grip * Quaternion.Euler(obj.Euler);
            model.localScale = obj.Scale;
            if (obj.Socket == VisualSocket.Ground)
                model.SetPositionAndRotation(obj.LocalOrigin, Quaternion.Euler(obj.Euler));
        }

        private void MarkTrajectoryAttachment(VisualAttachment obj, Transform model)
        {
            if (obj.Markers != null && obj.Markers.Enabled)
                model.localPosition -= model.localRotation * Vector3.Scale(obj.Markers.PrimaryGrip, obj.Scale);
            UseTrajectoryWeapon(model, obj.Markers, obj.Id);
        }
    }
}
