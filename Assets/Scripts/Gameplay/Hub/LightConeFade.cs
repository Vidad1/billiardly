using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The visible beams under the pool table lamps (RoomLighting): they would stand between the player and the balls,
    /// so while a match is played (the table camera drives the view) they fade out, and back in once it's over.
    /// </summary>
    public sealed class LightConeFade : MonoBehaviour
    {
        private const float FadeSeconds = 0.8f;

        private Material _material;
        private TableCamera _tableCamera;
        private float _shown = 1f, _nextLook;

        public void Init(Material material) => _material = material;

        private void LateUpdate()
        {
            if (_material == null) return;
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 1f;
                if (_tableCamera == null) _tableCamera = FindAnyObjectByType<TableCamera>();
            }

            bool playing = _tableCamera != null && _tableCamera.isActiveAndEnabled;
            _shown = Mathf.MoveTowards(_shown, playing ? 0f : 1f, Time.unscaledDeltaTime / FadeSeconds);
            var s = RoomLightSettings.Current;
            _material.SetColor("_Color", new Color(s.poolColor.r, s.poolColor.g, s.poolColor.b, s.poolConeStrength * _shown));
        }
    }
}
