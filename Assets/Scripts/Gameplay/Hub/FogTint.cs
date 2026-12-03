using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Fog for a TextMesh: the built-in text shader ignores fog, so labels stayed bright through the Fog card.
    /// Each frame the label's color is faded into the fog by its distance from the camera, the same way the scene fog works,
    /// and converted to Linear space (the text shader doesn't do it itself).
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public sealed class FogTint : MonoBehaviour
    {
        private TextMesh _text;
        private Color _base, _written;
        private bool _hasWritten;

        private void Awake() => _text = GetComponent<TextMesh>();

        private void LateUpdate()
        {
            // the owner may set a new color (the casino screen does every frame) — that is the color without fog
            if (!_hasWritten || _text.color != _written) _base = _text.color;
            var cam = Camera.main;
            float k = cam != null ? Visibility(Vector3.Distance(cam.transform.position, transform.position)) : 1f;
            var fog = RenderSettings.fogColor;
            var c = new Color(Mathf.Lerp(fog.r, _base.r, k), Mathf.Lerp(fog.g, _base.g, k), Mathf.Lerp(fog.b, _base.b, k), _base.a * k);
            // the legacy text shader takes the vertex color as is, but the project renders in Linear space:
            // without converting, dark brown came out grey and the bright green — pale
            _written = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
            _text.color = _written;
            _hasWritten = true;
        }

        /// <summary>How much of the object shows through the fog at this distance: 1 — clear, 0 — lost in it.</summary>
        public static float Visibility(float distance)
        {
            if (!RenderSettings.fog) return 1f;
            switch (RenderSettings.fogMode)
            {
                case FogMode.Linear:
                    float start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
                    return end > start ? Mathf.Clamp01((end - distance) / (end - start)) : 1f;
                case FogMode.Exponential:
                    return Mathf.Exp(-RenderSettings.fogDensity * distance);
                default:
                    float d = RenderSettings.fogDensity * distance;
                    return Mathf.Exp(-d * d);
            }
        }
    }
}
