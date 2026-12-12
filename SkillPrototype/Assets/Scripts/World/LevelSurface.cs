using UnityEngine;

namespace BladeLab
{
    [ExecuteAlways]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class LevelSurface : MonoBehaviour
    {
        [SerializeField] private Color color;

        public OcclusionTarget Visibility;

        public void SetColor(Color value, OcclusionTarget visibility = default)
        {
            color = value;
            Visibility = visibility;
            ApplyColor();
        }

        private void OnEnable() => ApplyColor();

        private void ApplyColor()
        {
            var renderer = GetComponent<MeshRenderer>();
            if (!renderer) return;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor("_Color", color);
            properties.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(properties);
        }
    }
}
