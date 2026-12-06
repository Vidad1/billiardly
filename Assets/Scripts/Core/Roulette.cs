using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    public enum RouletteColor
    {
        Red,
        Black,
        Green,
    }

    /// <summary>
    /// Roulette (European, 37 numbers). Bets are on color only:
    /// red / black wins 1 to 1 (the bet comes back ×2), green (0) — 35 to 1 (bet ×36).
    /// </summary>
    public static class RouletteRules
    {
        /// <summary>Bet step and minimum bet — from the economy balance (default $10).</summary>
        public static int BetStep => EconomyRules.BetStep;
        public static int MinBet => EconomyRules.BetStep;

        /// <summary>Order of numbers on the wheel (as in the Room.fbx model — sector i counter-clockwise from the wheel's X axis).</summary>
        public static readonly IReadOnlyList<int> WheelOrder = new[]
        {
            0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26,
        };

        private static readonly HashSet<int> Reds = new HashSet<int> { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

        public static RouletteColor ColorOf(int number) => number == 0 ? RouletteColor.Green : Reds.Contains(number) ? RouletteColor.Red : RouletteColor.Black;

        /// <summary>The number the ball landed on (each of the 37 is equally likely).</summary>
        public static int Spin(Random rng) => WheelOrder[rng.Next(WheelOrder.Count)];

        /// <summary>
        /// Online: the number of a round two or more players opened at the same moment (each before hearing the other).
        /// Everyone adds up the openers' numbers — the order doesn't matter, so every computer gets the same one,
        /// and it is as random as any one of them.
        /// </summary>
        public static int Combine(int a, int b) => (a + b) % WheelOrder.Count;

        /// <summary>The color's name on screen: RED / BLACK / GREEN in the player's language.</summary>
        public static string ColorName(RouletteColor c) => Loc.Upper(Loc.Ctx("roulette", c.ToString()));

        /// <summary>Wheel sector for a number.</summary>
        public static int SectorOf(int number)
        {
            for (int i = 0; i < WheelOrder.Count; i++)
                if (WheelOrder[i] == number) return i;
            return -1;
        }

        /// <summary>How much goes back to the player (0 — a loss). The bet is already taken before the spin.</summary>
        public static int Payout(RouletteColor bet, int amount, int number)
        {
            if (amount <= 0 || ColorOf(number) != bet) return 0;
            long win = (long)amount * (bet == RouletteColor.Green ? EconomyRules.GreenPayout : EconomyRules.RedBlackPayout);
            return (int)Math.Min(int.MaxValue, win); // a huge bet × 36 must not overflow into a negative payout
        }

        /// <summary>Next bet for the «−» / «+» buttons (step $10, from $10 up to all your money).</summary>
        public static int StepBet(int bet, int direction, int money) => AddBet(bet, direction * BetStep, money);

        /// <summary>Quick buttons +$100 / +$300 / +$500: add to the bet, but not more than all your money.</summary>
        public static IReadOnlyList<int> QuickAdds => EconomyRules.QuickAdds;

        /// <summary>Bet + amount (step $10), from $10 up to all your money.</summary>
        public static int AddBet(int bet, int amount, int money)
        {
            int max = Math.Max(MinBet, money - money % BetStep);
            return Math.Max(MinBet, Math.Min(max, bet + amount));
        }
    }
}
