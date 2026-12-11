using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum PetriKind { Classic, Ribbon, Fold, Thorn, Pike }
    public enum PetriPart { None, Cilia, Flagellum, Filter, Reservoir, Digestive }
    public enum PetriElement { Crystal, Bead, Branch }

    [Flags]
    public enum PetriBehavior { Drift = 0, Flee = 1, Hunt = 2 }

    [Serializable]
    public sealed class PetriSpecies
    {
        public PetriBehavior Behavior;
        [Min(0)] public float FleeRange = 4f, HuntRange = 5f;
        [Range(0, 2)] public float Speed = .55f;
        public PetriPart Drop;

        public PetriSpecies(PetriBehavior behavior, float speed, PetriPart drop)
        {
            Behavior = behavior;
            Speed = speed;
            Drop = drop;
        }
    }

    [Serializable]
    public struct PetriElementSeed
    {
        public Vector2 Position;
        public PetriElement Kind;
    }

    [Serializable]
    public struct PetriSeed
    {
        public Vector2 Position;
        public float Radius;
        public PetriKind Kind;
        public PetriPart DropOverride;

        public PetriSeed(float x, float y, float radius)
        {
            Position = new Vector2(x, y);
            Radius = radius;
            Kind = PetriKind.Classic;
            DropOverride = PetriPart.None;
        }
    }

    [CreateAssetMenu(menuName = "Blade Lab/培养皿布局")]
    public sealed class PetriDishLayout : ScriptableObject
    {
        public const float DishRadius = 10f;
        public float Acceleration = 15f;
        public float TopSpeed = 4.5f;
        public float CoastDistance = 1.2f;
        public float TurnSpeed = 240f;
        public float TurnSlowdown = .65f;
        public float EatRatio = 1.15f;
        public float Growth = .85f;
        public PetriSpecies Ribbon = new PetriSpecies(PetriBehavior.Flee, .40f, PetriPart.Cilia);
        public PetriSpecies Fold = new PetriSpecies(PetriBehavior.Flee, .32f, PetriPart.Filter);
        public PetriSpecies Thorn = new PetriSpecies(PetriBehavior.Hunt, .48f, PetriPart.Flagellum);
        public PetriSpecies Pike = new PetriSpecies(PetriBehavior.Hunt | PetriBehavior.Flee, .50f, PetriPart.Reservoir);
        public List<PetriElementSeed> Elements = new List<PetriElementSeed>();
        [Range(1, 4)] public float CiliaTurn = 1.55f, FlagellumAcceleration = 1.35f, FlagellumSpeed = 1.20f;
        [Range(0, 3)] public float FilterReach = .65f;
        [Range(0, 1)] public float ReservoirSlowdown = .45f;
        [Range(1, 2)] public float DigestiveGrowth = 1.25f;
        public PetriSeed Player = new PetriSeed(-2, 0, .62f);
        public List<PetriSeed> Others = new List<PetriSeed>
        {
            new PetriSeed(0, .2f, .30f), new PetriSeed(-1, 2, .40f),
            new PetriSeed(-4, -1, .45f), new PetriSeed(2, 3, .48f),
            new PetriSeed(-3, 4, .55f), new PetriSeed(1, -4, .56f),
            new PetriSeed(5, -1, .82f)
        };

        public PetriSpecies Species(PetriKind kind)
        {
            switch (kind)
            {
                case PetriKind.Ribbon: return Ribbon;
                case PetriKind.Fold: return Fold;
                case PetriKind.Thorn: return Thorn;
                case PetriKind.Pike: return Pike;
                default: return null;
            }
        }

        public static string KindName(PetriKind kind)
        {
            switch (kind)
            {
                case PetriKind.Ribbon: return "双叶 · 良性";
                case PetriKind.Fold: return "褶膜 · 良性";
                case PetriKind.Thorn: return "棱刺 · 恶性";
                case PetriKind.Pike: return "梭刃 · 恶性";
                default: return "经典菌";
            }
        }

        public static PetriSeed Constrain(PetriSeed seed)
        {
            seed.Radius = Mathf.Clamp(seed.Radius, .15f, DishRadius / 3f);
            seed.Position = Vector2.ClampMagnitude(seed.Position, DishRadius - seed.Radius);
            return seed;
        }

        private void OnValidate()
        {
            Acceleration = Mathf.Clamp(Acceleration, .1f, 100);
            TopSpeed = Mathf.Clamp(TopSpeed, .1f, 20);
            CoastDistance = Mathf.Clamp(CoastDistance, .01f, 8);
            TurnSpeed = Mathf.Clamp(TurnSpeed, 30f, 1080f);
            TurnSlowdown = Mathf.Clamp01(TurnSlowdown);
            EatRatio = Mathf.Clamp(EatRatio, 1.01f, 3);
            Growth = Mathf.Clamp01(Growth);
            Player = Constrain(Player);
            for (int i = 0; i < Others.Count; i++) Others[i] = Constrain(Others[i]);
            for (int i = 0; i < Elements.Count; i++)
            {
                var element = Elements[i];
                element.Position = Vector2.ClampMagnitude(element.Position, DishRadius - .2f);
                Elements[i] = element;
            }
        }
    }
}
