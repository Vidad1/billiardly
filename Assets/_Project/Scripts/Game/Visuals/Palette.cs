using UnityEngine;

namespace PocketHex.Game.Visuals
{
    /// <summary>Цвета-заглушки для шаров и игроков (до появления моделей и текстур).</summary>
    public static class Palette
    {
        private static readonly Color[] SolidColors =
        {
            new Color(0.96f, 0.95f, 0.9f),  // 0 — биток
            new Color(0.98f, 0.78f, 0.1f),  // 1 жёлтый
            new Color(0.1f, 0.25f, 0.78f),  // 2 синий
            new Color(0.86f, 0.12f, 0.1f),  // 3 красный
            new Color(0.42f, 0.16f, 0.62f), // 4 фиолетовый
            new Color(1f, 0.46f, 0.06f),    // 5 оранжевый
            new Color(0.06f, 0.52f, 0.26f), // 6 зелёный
            new Color(0.5f, 0.09f, 0.09f),  // 7 бордовый
            new Color(0.05f, 0.05f, 0.06f), // 8 чёрный
        };

        private static readonly Color[] PlayerColors =
        {
            new Color(0.93f, 0.3f, 0.27f),
            new Color(0.27f, 0.55f, 0.95f),
            new Color(0.35f, 0.82f, 0.4f),
            new Color(0.98f, 0.8f, 0.25f),
        };

        /// <summary>Цвет шара: 1–7 сплошные, 9–15 «полосатые» (пока светлее того же цвета).</summary>
        public static Color Ball(int number)
        {
            if (number >= 0 && number <= 8) return SolidColors[number];
            if (number >= 9 && number <= 15) return Color.Lerp(SolidColors[number - 8], Color.white, 0.45f);
            return Color.magenta;
        }

        public static Color Player(int colorIndex) => PlayerColors[((colorIndex % PlayerColors.Length) + PlayerColors.Length) % PlayerColors.Length];
    }
}
