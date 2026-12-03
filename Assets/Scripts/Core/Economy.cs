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
        [UnityEngine.Tooltip("Money in a new profile.")]
        [UnityEngine.Min(0)] public int startMoney = 10;
        [UnityEngine.Tooltip("Reward for winning a match against people (online).")]
        [UnityEngine.Min(0)] public int winReward = 1000;
        [UnityEngine.Tooltip("Reward for beating an easy bot (the hardest bot on the other side counts).")]
        [UnityEngine.Min(0)] public int winRewardEasy = 100;
        [UnityEngine.Tooltip("Reward for beating a medium bot.")]
        [UnityEngine.Min(0)] public int winRewardMedium = 300;
        [UnityEngine.Tooltip("Reward for beating a hard bot.")]
        [UnityEngine.Min(0)] public int winRewardHard = 1000;
        [UnityEngine.Tooltip("Cosmetics price multiplier: 1 — catalog price, 0.5 — half price.")]
        [UnityEngine.Min(0f)] public float priceMultiplier = 1f;
        [UnityEngine.Tooltip("Roulette: red/black payout (bet × this number; 2 — pays 1 to 1).")]
        [UnityEngine.Min(0)] public int redBlackPayout = 2;
        [UnityEngine.Tooltip("Roulette: green payout (bet × this number; 36 — pays 35 to 1).")]
        [UnityEngine.Min(0)] public int greenPayout = 36;
        [UnityEngine.Tooltip("Roulette: minimum bet and the step of the '−' / '+' buttons.")]
        [UnityEngine.Min(1)] public int betStep = 10;
        [UnityEngine.Tooltip("Roulette: quick buttons under the screen (how much to add to the bet).")]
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

        /// <summary>The win reward: by the hardest bot among the opponents (null — no bots, a match against people).</summary>
        public static int WinRewardAgainst(BotLevel? hardestBot) => hardestBot switch
        {
            BotLevel.Easy => _t.winRewardEasy,
            BotLevel.Medium => _t.winRewardMedium,
            BotLevel.Hard => _t.winRewardHard,
            _ => _t.winReward,
        };
        public static float PriceMultiplier => _t.priceMultiplier;
        public static int RedBlackPayout => _t.redBlackPayout;
        public static int GreenPayout => _t.greenPayout;
        public static int BetStep => Math.Max(1, _t.betStep);

        public static IReadOnlyList<int> QuickAdds =>
            _t.quickAdds != null && _t.quickAdds.Length > 0 ? _t.quickAdds : new[] { 100, 300, 500 };
    }
}
