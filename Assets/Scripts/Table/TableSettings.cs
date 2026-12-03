using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>
    /// Table and ball sizes in meters. The origin is the center of the cloth (in table local coordinates),
    /// X — along the long side, Z — along the short side. The cushion "nose" runs along |x| = length/2 and |z| = width/2.
    /// Asset: Assets/Settings/Game/TableSettings.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Table Settings", fileName = "TableSettings")]
    public sealed class TableSettings : ScriptableObject
    {
        [Header("Playing surface")]
        [Tooltip("Playing surface length (an 8-foot table ≈ 2.24 m)")]
        [Min(0.5f)] public float length = 2.24f;
        [Min(0.25f)] public float width = 1.12f;

        [Header("Balls")]
        [Tooltip("Ball radius (standard: 57.15 mm diameter)")]
        [Min(0.01f)] public float ballRadius = 0.028575f;

        [Header("Pockets")]
        [Tooltip("How far the cushion stops short of the corner on each side — the corner pocket mouth width")]
        [Min(0.02f)] public float cornerPocketCut = 0.075f;
        [Tooltip("Side pocket mouth width")]
        [Min(0.02f)] public float sidePocketMouth = 0.106f; // as wide as a corner mouth (cornerPocketCut · √2)
        [Tooltip("Pocket radius (for the model and the ball drop point)")]
        [Min(0.02f)] public float pocketRadius = 0.062f;
        [Tooltip("How many ball radii the center must go past the cushion line in the pocket mouth for the ball to count as pocketed")]
        [Range(0.1f, 1.5f)] public float pocketCaptureDepth = 0.5f;

        [Header("Cushions")]
        [Tooltip("Cushion width from the nose to the outer edge of the wood")]
        [Min(0.02f)] public float railWidth = 0.12f;
        [Tooltip("Cushion collider height (balls don't jump, so it matters only for looks)")]
        [Min(0.02f)] public float cushionHeight = 0.045f;

        public float HalfLength => length / 2f;
        public float HalfWidth => width / 2f;

        /// <summary>Cue ball spot (the "head spot", a quarter of the length from the left end).</summary>
        public Vector2 HeadSpot => new Vector2(-length / 4f, 0f);

        /// <summary>Apex point of the triangle.</summary>
        public Vector2 FootSpot => new Vector2(length / 4f, 0f);

        /// <summary>Validate the settings. Returns an error text or null.</summary>
        public string Validate()
        {
            if (length < width) return "The table length must be at least its width";
            if (cornerPocketCut < ballRadius * 2) return "The corner pocket is narrower than a ball — the ball won't fit";
            if (sidePocketMouth < ballRadius * 2) return "The side pocket is narrower than a ball — the ball won't fit";
            if (cornerPocketCut * 2 + sidePocketMouth >= length) return "The pockets take up the whole cushion";
            return null;
        }

        private void OnValidate()
        {
            var error = Validate();
            if (error != null) Debug.LogWarning($"TableSettings: {error}", this);
        }
    }
}
