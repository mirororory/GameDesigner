using System;
using UnityEngine;
using UnityEngine.Audio;

namespace BladeLab
{
    public sealed class CombatPresentation : ScriptableObject
    {
        public WeaponActionSet SwordEquipment;
        public GameObject Character;
        public CharacterBodyProfile BodyProfile;
        public bool OverrideBody;
        public PostureSettings Rest = new PostureSettings();
        public System.Collections.Generic.List<ActionVisuals> VisualActions = new System.Collections.Generic.List<ActionVisuals>();
        public ActionVisuals FindVisuals(string key)
        {
            if (VisualActions != null)
                foreach (var action in VisualActions) if (action.Key == key) return action;
            return null;
        }
        public const string ResourcePath = "CombatPresentation";
        private static CombatPresentation saved;
        private static CombatPresentation trialOverride;

        public static CombatPresentation Current
        {
            get
            {
                if (!Application.isPlaying)
                    return Resources.Load<CombatPresentation>(ResourcePath) ?? Defaults;
                return trialOverride != null ? trialOverride : saved != null ? saved
                    : saved = Resources.Load<CombatPresentation>(ResourcePath) ?? Defaults;
            }
        }

        private static CombatPresentation defaults;
        private static CombatPresentation Defaults
        {
            get
            {
                if (defaults == null)
                {
                    defaults = CreateInstance<CombatPresentation>();
                    defaults.hideFlags = HideFlags.HideAndDontSave;
                }
                return defaults;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntime()
        {
            // The editor may set the trial snapshot before entering Play Mode.
            saved = null;
        }

        public static void SetTrialOverride(CombatPresentation draft) => trialOverride = draft;

        public CombatFeedbackSettings Feedback = new CombatFeedbackSettings();
        public CombatSoundMix Audio = new CombatSoundMix();
        public CombatEffectsSettings Effects = new CombatEffectsSettings();
        public WorkbenchInputBindings Inputs = new WorkbenchInputBindings();
        public SlimeTuning Hopper = SlimeTuning.Default(SlimeKind.Hopper);
        public SlimeTuning Spitter = SlimeTuning.Default(SlimeKind.Spitter);
        [SerializeField] private CombatAudioCue[] cues = CreateCues();

        public SlimeTuning SlimeFor(SlimeKind kind) => kind == SlimeKind.Hopper ? Hopper : Spitter;

        public CombatAudioCue AudioFor(CombatCue cue)
        {
            int index = (int)cue;
            return index < cues.Length && cues[index] != null ? cues[index] : Defaults.cues[index];
        }

        private static CombatAudioCue[] CreateCues()
        {
            var cues = (CombatCue[])Enum.GetValues(typeof(CombatCue));
            var result = new CombatAudioCue[cues.Length];
            foreach (CombatCue cue in cues) result[(int)cue] = CombatAudioCue.Default(cue);
            return result;
        }
    }

    [Serializable]
    public sealed class CombatFeedbackSettings
    {
        [Range(1, 200)] public int HeavyDamage = 35;
        [Range(0f, 5f)] public float HeavyPush = .7f;
        public HitFeedback Light = new HitFeedback();
        public HitFeedback Heavy = new HitFeedback();
        [Range(0f, 2f)] public float InterruptStun = .40f;
        [Range(.01f, 1f)] public float ContactFlash = .20f;
        [Range(.01f, 5f)] public float DummyRefill = .35f;
        [Range(.01f, 1f)] public float PlayerReaction = .30f;
        [Range(.01f, 2f)] public float PlayerStun = .22f;
        [Range(0f, 3f)] public float PlayerImmunity = .45f;
        [Range(.05f, 10f)] public float PlayerRespawn = 1.25f;
    }

    [Serializable]
    public sealed class HitFeedback
    {
        public bool Knockback = true;
        [Range(0f, 3f)] public float PushScale = 1f;
        public bool Stun = true;
        [Range(0f, 3f)] public float StunScale = 1f;
        public bool Flash = true;
        [Range(0f, 1f)] public float FlashStrength = 1f;
        public bool HitStop;
        [Range(0f, .20f)] public float HitStopSeconds = .04f;
        public bool Shake;
        [Range(0f, .4f)] public float ShakeSize = .06f;
        [Range(.01f, .6f)] public float ShakeSeconds = .14f;

        public float FlashAmount => Flash ? FlashStrength : 0f;
        public float StunMultiplier => Stun ? StunScale : 0f;
        public Vector3 AdjustPush(Vector3 push) => Knockback ? push * PushScale : Vector3.zero;
    }

    public enum CombatSoundGroup { Sword, Gun, Impact, Enemy }

    [Serializable]
    public sealed class CombatSoundMix
    {
        [Range(0f, 1f)] public float Master = 1f;
        public SoundBus Sword = new SoundBus();
        public SoundBus Gun = new SoundBus();
        public SoundBus Impact = new SoundBus();
        public SoundBus Enemy = new SoundBus();
        [Range(0f, .3f)] public float BladeLead = .065f;
        [Range(0f, .3f)] public float ThrustLead = .055f;
        public Vector3 ReloadPhases = new Vector3(.20f, .77f, .93f);

        public SoundBus Bus(CombatSoundGroup group) => group switch
        {
            CombatSoundGroup.Sword => Sword,
            CombatSoundGroup.Gun => Gun,
            CombatSoundGroup.Impact => Impact,
            _ => Enemy
        };

        public float ReloadPhase(int stage)
        {
            float remove = Mathf.Clamp(ReloadPhases.x, .001f, 1f);
            float seat = Mathf.Clamp(ReloadPhases.y, remove, 1f);
            return stage == 0 ? remove : stage == 1 ? seat : Mathf.Clamp(ReloadPhases.z, seat, 1f);
        }
    }

    [Serializable]
    public sealed class SoundBus
    {
        [Range(0f, 1f)] public float Gain = 1f;
        public AudioMixerGroup Output;
    }

    [Serializable]
    public sealed class CombatAudioCue
    {
        public bool Enabled = true;
        public CombatSoundGroup Group;
        [Range(0f, 1f)] public float Gain;
        [Range(.25f, 3f)] public float BasePitch = 1f;
        [Range(0f, .5f)] public float PitchVariation = .042f;
        [Range(0f, 1f)] public float MinimumInterval;
        [Range(1, 5)] public int Priority;
        [Range(1, 8)] public int VoiceLimit;
        public bool AvoidRepeat = true;
        public bool UseBuiltInClips = true;
        public AudioClip[] Clips = Array.Empty<AudioClip>();
        public CombatSoundLayer[] Layers = Array.Empty<CombatSoundLayer>();

        public AudioClip[] Variants(CombatCue cue) => UseBuiltInClips ? CombatAudio.BuiltInClips(cue) : Clips;

        internal static CombatAudioCue Default(CombatCue cue)
        {
            var (priority, gain) = cue switch
            {
                CombatCue.PistolShot => (4, .82f),
                CombatCue.MachineShot => (4, .61f),
                CombatCue.WoodHeavy or CombatCue.GelHeavy or CombatCue.BodyHeavy or CombatCue.SpinSlam => (4, .72f),
                CombatCue.WoodLight or CombatCue.GelLight or CombatCue.BodyLight or CombatCue.BulletWood => (3, .58f),
                CombatCue.Horizontal or CombatCue.Vertical or CombatCue.Thrust or CombatCue.SpinTurn => (3, .54f),
                CombatCue.Wave or CombatCue.SlimeRush or CombatCue.SlimeDefeat => (3, .65f),
                CombatCue.SlimeHop or CombatCue.SlimeLand => (1, .34f),
                CombatCue.SlimeWarn or CombatCue.SlimeSpit or CombatCue.GooImpact => (2, .53f),
                _ => (2, .52f)
            };
            int value = (int)cue;
            return new CombatAudioCue
            {
                Group = value <= (int)CombatCue.SpinSlam ? CombatSoundGroup.Sword
                    : value <= (int)CombatCue.BulletWood ? CombatSoundGroup.Impact
                    : value <= (int)CombatCue.MachineReady ? CombatSoundGroup.Gun : CombatSoundGroup.Enemy,
                Gain = gain,
                MinimumInterval = cue == CombatCue.MachineShot ? .034f : cue == CombatCue.SlimeHop ? .1f : .047f,
                Priority = priority,
                VoiceLimit = cue == CombatCue.MachineShot ? 4 : 2
            };
        }
    }

    [Serializable]
    public sealed class CombatSoundLayer
    {
        [Range(0f, 1f)] public float Gain = 1f;
        public AudioClip[] Clips = Array.Empty<AudioClip>();
    }

    [Serializable]
    public sealed class CombatEffectsSettings
    {
        public bool BladeTrail = true;
        [Range(.1f, 3f)] public float BladeTrailSize = 1f;
        public bool Muzzle = true;
        [Range(.1f, 3f)] public float MuzzleSize = 1f;
        public Vector3 MuzzleOffset;
        public Vector3 MuzzleEuler;
        public bool Tracer = true;
        [Range(.1f, 3f)] public float TracerSize = 1f;
        public bool WaveFlight = true;
        [Range(.1f, 3f)] public float WaveWidth = 1f;
        public Vector3 WaveStartOffset;
        public Vector3 WaveEndOffset;
        public Vector3 WaveEuler;
        public TimedEffect WaveTail = new TimedEffect(WaveArt.TailDuration);
        public TimedEffect WaveImpact = new TimedEffect(WaveArt.ImpactDuration);
        public TimedEffect GunImpact = new TimedEffect(GunShotArt.ImpactDuration);
        public TimedEffect WoodChips = new TimedEffect(.42f);
        public TimedEffect GooSplash = new TimedEffect(.24f);
        public bool SlamRing = true;
        [Range(.1f, 3f)] public float SlamRingSize = 1f;
        public bool EnemyWarning = true;
        public WaveImpactAnchor WaveAnchor;
    }

    public enum WaveImpactAnchor { ContactPoint, TargetGround, FollowTarget }

    [Serializable]
    public sealed class TimedEffect
    {
        public bool Enabled = true;
        [Range(.02f, 3f)] public float Duration;
        [Range(.1f, 3f)] public float Size = 1f;
        public TimedEffect(float duration) => Duration = duration;
    }

    [Serializable]
    public sealed class SlimeTuning
    {
        [Range(1, 1000)] public int Health;
        [Range(.15f, 2f)] public float BodyRadius;
        [Range(.3f, 24f)] public float DetectionRange = 24f;
        [Range(.3f, 12f)] public float AttackRange;
        [Range(.025f, 4f)] public float Telegraph;
        [Range(.025f, 4f)] public float Recovery;
        [Range(.025f, 6f)] public float InitialWait;
        [Range(.025f, 20f)] public float Respawn;
        [Range(.025f, 2f)] public float HopDuration;
        [Range(.15f, 4f)] public float HopDistance;
        [Range(0f, 2f)] public float HopHeight;
        [Range(1.2f, 20f)] public float Reach;
        [Range(.15f, 30f)] public float Speed;
        [Range(1, 150)] public int Damage;
        [Range(.05f, 1.5f)] public float ProjectileRadius = .16f;

        internal static SlimeTuning Default(SlimeKind kind)
        {
            bool hopper = kind == SlimeKind.Hopper;
            return new SlimeTuning
            {
                Health = hopper ? 90 : 75,
                BodyRadius = hopper ? .62f : .69f,
                AttackRange = hopper ? 2.70f : 5.45f,
                Telegraph = hopper ? .62f : .84f,
                Recovery = hopper ? .79f : 1.08f,
                InitialWait = hopper ? .37f : .80f,
                Respawn = hopper ? 4.2f : 5.2f,
                HopDuration = hopper ? .47f : .56f,
                HopDistance = hopper ? 1.46f : 1.10f,
                HopHeight = hopper ? .57f : .33f,
                Reach = hopper ? 3.8f : 6.8f,
                Speed = hopper ? 14f : 7.1f,
                Damage = hopper ? 18 : 13
            };
        }
    }
}
