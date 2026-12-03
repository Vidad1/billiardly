using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    /// <summary>
    /// Economy numbers (balance): starting money, win reward, prices, roulette.
    /// Defaults live here; in the game they are replaced by the asset Resources/Balance/EconomyBalance or by Developer mode.
    /// </summary>
    [Serializable]
    public sealed class EconomyTuning
    {
        [UnityEngine.Tooltip("Деньги в новом профиле.")]
        [UnityEngine.Min(0)] public int startMoney = 10;
        [UnityEngine.Tooltip("Награда за победу в матче.")]
        [UnityEngine.Min(0)] public int winReward = 300;
        [UnityEngine.Tooltip("Множитель цен косметики: 1 — как в каталоге, 0.5 — вдвое дешевле.")]
        [UnityEngine.Min(0f)] public float priceMultiplier = 1f;
        [UnityEngine.Tooltip("Рулетка: выплата за красное/чёрное (ставка × это число; 2 — выигрыш 1 к 1).")]
        [UnityEngine.Min(0)] public int redBlackPayout = 2;
        [UnityEngine.Tooltip("Рулетка: выплата за зелёное (ставка × это число; 36 — выигрыш 35 к 1).")]
        [UnityEngine.Min(0)] public int greenPayout = 36;
        [UnityEngine.Tooltip("Рулетка: минимальная ставка и шаг кнопок «−» / «+».")]
        [UnityEngine.Min(1)] public int betStep = 10;
        [UnityEngine.Tooltip("Рулетка: быстрые кнопки под экраном (сколько добавить к ставке).")]
        public int[] quickAdds = { 100, 300, 500 };

        public EconomyTuning Clone()
        {
            var c = (EconomyTuning)MemberwiseClone();
            c.quickAdds = (int[])quickAdds?.Clone() ?? new[] { 100, 300, 500 };
            return c;
        }
    }

    /// <summary>Current economy numbers (read by the profile, the shop and the roulette).</summary>
    public static class EconomyRules
    {
        private static EconomyTuning _t = new EconomyTuning();

        public static EconomyTuning Defaults => new EconomyTuning();
        public static EconomyTuning Current => _t;

        /// <summary>Apply the balance (null — default values).</summary>
        public static void Configure(EconomyTuning tuning) => _t = tuning?.Clone() ?? new EconomyTuning();

        public static int StartMoney => _t.startMoney;
        public static int WinReward => _t.winReward;
        public static float PriceMultiplier => _t.priceMultiplier;
        public static int RedBlackPayout => _t.redBlackPayout;
        public static int GreenPayout => _t.greenPayout;
        public static int BetStep => Math.Max(1, _t.betStep);

        public static IReadOnlyList<int> QuickAdds =>
            _t.quickAdds != null && _t.quickAdds.Length > 0 ? _t.quickAdds : new[] { 100, 300, 500 };
    }
}
