using UnityEngine;

namespace BladeLab
{
    [AddComponentMenu("Blade Lab/内置特效")]
    public sealed class WorkbenchBuiltinEffect : MonoBehaviour, IWorkbenchEffectSampler
    {
        public BuiltinWorkbenchEffect Effect;
        private BuiltinWorkbenchEffect builtEffect;
        private GameObject art;
        private FighterArt fighter;
        private WaveArt wave;
        private GunShotArt gun;
        private DummyArt dummy;
        private SlimeOrbArt goo;
        private SlimeArt slime;
        internal GunKind Gun = GunKind.Pistol;
        internal SwordMove Move = SwordMove.Horizontal;

        public void SampleEffect(WorkbenchEffectSample sample)
        {
            if (!art || builtEffect != Effect) Build();
            float progress = sample.Progress;
            switch (Effect)
            {
                case BuiltinWorkbenchEffect.BladeTrail:
                case BuiltinWorkbenchEffect.SlamRing:
                case BuiltinWorkbenchEffect.Muzzle:
                    fighter.SampleStandaloneEffect(Effect, progress, Move, Gun);
                    break;
                case BuiltinWorkbenchEffect.WaveFlight:
                    wave.Sample(Vector3.zero, Vector3.forward, 2.5f * progress, 3f, 6f, .55f, Vector3.up * .8f, .4f);
                    ApplyLocalPose();
                    break;
                case BuiltinWorkbenchEffect.WaveTail:
                    wave.SampleTail(Vector3.back * 2.1f, Vector3.forward, 2.1f, 8f, .55f, sample.Time, sample.Duration);
                    ApplyLocalPose();
                    break;
                case BuiltinWorkbenchEffect.WaveImpact:
                    wave.SampleImpact(Vector3.zero, Vector3.forward, sample.Time, .55f, sample.Duration);
                    ApplyLocalPose();
                    break;
                case BuiltinWorkbenchEffect.Tracer:
                    gun.Build(Gun);
                    gun.Track(Vector3.forward * (3f * progress), Vector3.forward, sample.Time);
                    ApplyLocalPose();
                    break;
                case BuiltinWorkbenchEffect.GunImpact:
                    gun.Build(Gun);
                    gun.Impact(Vector3.zero, Vector3.forward, true, new TimedEffect(sample.Duration));
                    gun.TickImpact(Mathf.Min(sample.Time, sample.Duration - .00001f));
                    ApplyLocalPose();
                    break;
                case BuiltinWorkbenchEffect.WoodChips:
                    dummy.SampleWorkbenchChips(sample.Time, sample.Duration, 1f);
                    break;
                case BuiltinWorkbenchEffect.GooSplash:
                    goo.SampleWorkbenchSplash(sample.Time, sample.Duration, 1f);
                    break;
                case BuiltinWorkbenchEffect.EnemyWarning:
                    slime.SampleWorkbenchWarning(progress);
                    break;
            }
        }

        private void Build()
        {
            if (art) ArenaArtParts.DestroyOwned(art);
            builtEffect = Effect;
            art = ArenaArtParts.Child(transform, Effect.ToString());
            switch (Effect)
            {
                case BuiltinWorkbenchEffect.BladeTrail:
                case BuiltinWorkbenchEffect.SlamRing:
                case BuiltinWorkbenchEffect.Muzzle:
                    fighter = art.AddComponent<FighterArt>();
                    break;
                case BuiltinWorkbenchEffect.WaveFlight:
                case BuiltinWorkbenchEffect.WaveTail:
                case BuiltinWorkbenchEffect.WaveImpact:
                    wave = art.AddComponent<WaveArt>();
                    break;
                case BuiltinWorkbenchEffect.Tracer:
                case BuiltinWorkbenchEffect.GunImpact:
                    gun = art.AddComponent<GunShotArt>();
                    break;
                case BuiltinWorkbenchEffect.WoodChips:
                    dummy = art.AddComponent<DummyArt>();
                    break;
                case BuiltinWorkbenchEffect.GooSplash:
                    goo = art.AddComponent<SlimeOrbArt>();
                    break;
                case BuiltinWorkbenchEffect.EnemyWarning:
                    slime = art.AddComponent<SlimeArt>();
                    break;
            }
        }

        private void ApplyLocalPose()
        {
            Transform view = art.transform;
            view.SetLocalPositionAndRotation(view.position, view.rotation);
        }
    }
}
