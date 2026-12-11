using UnityEngine;

namespace BladeLab
{
    [AddComponentMenu("Blade Lab/特效缩放曲线")]
    public sealed class WorkbenchEffectPulse : MonoBehaviour, IWorkbenchEffectSampler
    {
        public Vector3 AuthoredScale = Vector3.one;
        public AnimationCurve Scale = AnimationCurve.EaseInOut(0f, .35f, 1f, 1.4f);

        public void SampleEffect(WorkbenchEffectSample sample)
        {
            transform.localScale = AuthoredScale * Mathf.Max(0f, Scale.Evaluate(sample.Progress));
        }
    }
}
