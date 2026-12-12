using System;
using UnityEngine;

namespace BladeLab
{
    public enum LevelWorkLayer { Default, Terrain, Decoration, Interaction, Enemies }

    [Flags]
    public enum LevelCollisionChannel { None = 0, Movement = 1, Melee = 2, Projectile = 4, All = 7 }

    public enum LevelElementKind
    {
        Floor, Wall, Ramp, Step, PlayerSpawn, EnemySpawn, Exit, Trigger, Encounter, Checkpoint, Light
    }

    [Serializable]
    public struct LevelElement
    {
        public string Id, Label;
        public LevelWorkLayer WorkLayer;
        public InteractionSurface Interaction;
        public LevelEncounterTemplate TemplateSource;
        public string TemplateInstanceId, TemplateElementId;
        public LevelElementKind Kind;
        public OcclusionTarget Visibility;
        public Vector3 Position, Rotation, Size;
        public Color Color;
        public string EncounterId;
        public SkillDefinition MagicSkill;
        public float MagicHold;
        public SlimeKind EnemyKind;
        public RangeTarget Target;
        public EnemyArchetype Enemy;
        public bool OverrideRetreatRange;
        [Min(0f)] public float RetreatRange;
        public bool OverrideBlocking;
        public LevelCollisionChannel Blocking;
        public bool OverrideCollision;
        public CombatBody ActorCollision;
        public float LightIntensity;

        public Quaternion Orientation => Quaternion.Euler(Rotation);
        public bool IsSolid => Kind == LevelElementKind.Floor || Kind == LevelElementKind.Wall ||
            Kind == LevelElementKind.Ramp || Kind == LevelElementKind.Step;
        public bool IsVolume => Kind == LevelElementKind.Exit || Kind == LevelElementKind.Trigger ||
            Kind == LevelElementKind.Encounter || Kind == LevelElementKind.Checkpoint;
        public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Id : Label;
        public string EnemyLabel => Enemy ? Enemy.Label : EnemyKind == SlimeKind.Hopper ? "冲撞怪" : "吐球怪";
        public LevelCollisionChannel EffectiveBlocking => !IsSolid ? LevelCollisionChannel.None
            : OverrideBlocking ? Blocking : LevelCollisionChannel.All;
        public CombatBody ConfiguredActorCollision => OverrideCollision ? ActorCollision : Enemy ? Enemy.Collision : default;

        public CombatBody GetActorCollision(float radius, float height)
        {
            CombatBody body = ConfiguredActorCollision;
            if (body.Enabled) return body.Copy();
            body = CombatBody.Create(radius, height);
            body.Hurtboxes[0].Id = "actor-body";
            return body;
        }

        // Positions mark the bottom centre of boxes and the feet of actors.
        public Vector3 Centre => IsSolid || IsVolume ? Position + Vector3.up * Size.y * .5f : Position;

        public bool Contains(Vector3 point)
        {
            Vector3 delta = Quaternion.Inverse(Orientation) * (point - Centre);
            Vector3 half = Size * .5f;
            return Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y &&
                Mathf.Abs(delta.z) <= half.z;
        }
    }

    [Serializable]
    public struct LevelAtmosphere
    {
        public Color AmbientColor, BackgroundColor, FogColor, SunColor;
        public Vector3 SunRotation;
        public float SunIntensity, FogDensity, AmbientVolume;
        public bool Fog;
        public VisibilitySettings Visibility;

        public static LevelAtmosphere Default => new LevelAtmosphere
        {
            AmbientColor = new Color(.65f, .72f, .78f),
            BackgroundColor = new Color(.15f, .21f, .24f),
            FogColor = new Color(.24f, .30f, .33f),
            SunColor = new Color(1f, .92f, .78f),
            SunRotation = new Vector3(48f, -36f, 0f),
            SunIntensity = 1.1f, FogDensity = .018f, AmbientVolume = .35f
        };
    }

    [Serializable]
    public sealed class LevelLayoutData
    {
        public LevelElement[] Elements = Array.Empty<LevelElement>();
        public TrainingCourse Course;
        public string[] LayerNames = Array.Empty<string>();
        public LevelAtmosphere Atmosphere = LevelAtmosphere.Default;

        public LevelLayoutData Copy() => new LevelLayoutData
        {
            Course = Course?.Copy(),
            Elements = Elements == null ? null : Array.ConvertAll(Elements, element =>
            {
                element.ActorCollision = element.ActorCollision.Copy();
                return element;
            }),
            LayerNames = LayerNames == null ? null : (string[])LayerNames.Clone(),
            Atmosphere = Atmosphere
        };
    }

    [CreateAssetMenu(menuName = "Blade Lab/关卡布局", fileName = "Level Layout")]
    public sealed class LevelLayout : ScriptableObject
    {
        public LevelLayoutData Data = new LevelLayoutData();
        public AudioClip AmbientClip;
        public AudioClip MusicClip;
        [Range(0f, 1f)] public float MusicVolume = .36f;
    }
}
