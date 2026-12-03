using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Room light settings (Assets/Resources/RoomLightSettings): brightness, range and shadows of all lamps,
    /// the "sun", ambient light and fog. Changed with sliders in the Inspector; in Play mode you see it in the game at once
    /// (in the menu, the room and the match). Applied by <see cref="RoomLighting"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Room Light Settings", fileName = "RoomLightSettings")]
    public sealed class RoomLightSettings : ScriptableObject
    {
        [Header("Overall brightness")]
        [Tooltip("'Sun' (no shadows): overall brightness of the whole room")]
        [Range(0f, 2f)] public float sunIntensity = 0.22f;
        [Tooltip("Ambient light: 1 — as in the scene, less — darker corners and stronger lamp shadows")]
        [Range(0f, 1.5f)] public float ambient = 0.62f;

        [Header("Lamp above the pool table (3 spotlights)")]
        [Range(0f, 10f)] public float poolIntensity = 4.2f;
        [Tooltip("How far the light reaches, m")]
        [Range(0.5f, 12f)] public float poolRange = 3.4f;
        [Tooltip("Beam width, degrees")]
        [Range(30f, 170f)] public float poolAngle = 125f;
        [Tooltip("Bright center of the beam, degrees (not more than the width)")]
        [Range(0f, 170f)] public float poolInnerAngle = 70f;
        [Tooltip("How dark the shadows are (0 — no shadows)")]
        [Range(0f, 1f)] public float poolShadow = 0.7f;
        public Color poolColor = new Color(1f, 0.86f, 0.64f);

        [Header("Pendant lamps (dining table, bar, roulette)")]
        [Range(0f, 10f)] public float pendantIntensity = 2f;
        [Range(0.5f, 12f)] public float pendantRange = 4.5f;
        [Range(0f, 1f)] public float pendantShadow = 0.6f;
        public Color pendantColor = new Color(1f, 0.86f, 0.64f);
        [Tooltip("A weak narrow beam straight down from each pendant (like a torch)")]
        [Range(0f, 5f)] public float pendantBeamIntensity = 2.4f;
        [Range(10f, 120f)] public float pendantBeamAngle = 60f;
        [Tooltip("How visible the beam under a pendant is (a soft cone of light in the air; 0 — none)")]
        [Range(0f, 0.5f)] public float pendantConeStrength = 0.2f;
        [Tooltip("Light the pendants throw round the room (off the table, the floor and the walls; no shadows)")]
        [Range(0f, 3f)] public float pendantFillIntensity = 0.6f;
        [Tooltip("How visible the beams under the pool table lamps are (they fade out while a match is played)")]
        [Range(0f, 0.5f)] public float poolConeStrength = 0.11f;

        [Header("Wall lanterns")]
        [Range(0f, 5f)] public float lanternIntensity = 0.45f;
        [Range(0.5f, 10f)] public float lanternRange = 2.2f;
        [Range(0f, 1f)] public float lanternShadow = 0.4f;
        public Color lanternColor = new Color(1f, 0.78f, 0.48f);
        [Tooltip("The two lanterns on the window wall (by the ship's wheel, by the life buoy)")]
        [Range(0f, 5f)] public float windowLanternIntensity = 0.55f;
        [Range(0.5f, 20f)] public float windowLanternRange = 14f;

        [Header("Painting lamp")]
        [Range(0f, 5f)] public float pictureIntensity = 1.2f;
        [Range(0.5f, 15f)] public float pictureRange = 10f;
        [Range(20f, 170f)] public float pictureAngle = 95f;

        [Header("Fog")]
        [Range(0f, 30f)] public float fogStart = 5.5f;
        [Range(1f, 100f)] public float fogEnd = 40f;
        public Color fogColor = new Color(0.84f, 0.76f, 0.66f);

        private static RoomLightSettings _current;

        /// <summary>Settings from Resources (or default values if there is no asset).</summary>
        public static RoomLightSettings Current
        {
            get
            {
                if (_current != null) return _current;
                _current = Resources.Load<RoomLightSettings>("RoomLightSettings");
                if (_current == null) _current = CreateInstance<RoomLightSettings>();
                return _current;
            }
        }

        // a slider moved in Play mode — apply at once
        private void OnValidate()
        {
            if (Application.isPlaying) RoomLighting.Apply();
        }
    }
}
