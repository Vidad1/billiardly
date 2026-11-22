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
    /// Рулетка (европейская, 37 номеров). Ставка — только на цвет:
    /// красное / чёрное выигрывает 1 к 1 (возвращается ставка ×2), зелёное (0) — 35 к 1 (ставка ×36).
    /// </summary>
    public static class RouletteRules
    {
        /// <summary>Шаг ставки и минимальная ставка — из баланса экономики (по умолчанию $10).</summary>
        public static int BetStep => EconomyRules.BetStep;
        public static int MinBet => EconomyRules.BetStep;

        /// <summary>Порядок номеров на колесе (как в модели Room.fbx — сектор i против часовой от оси X колеса).</summary>
        public static readonly IReadOnlyList<int> WheelOrder = new[]
        {
            0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26,
        };

        private static readonly HashSet<int> Reds = new HashSet<int> { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

        public static RouletteColor ColorOf(int number) => number == 0 ? RouletteColor.Green : Reds.Contains(number) ? RouletteColor.Red : RouletteColor.Black;

        /// <summary>Номер, на который выпал шарик (каждый из 37 — равновероятно).</summary>
        public static int Spin(Random rng) => WheelOrder[rng.Next(WheelOrder.Count)];

        /// <summary>Сектор колеса для номера.</summary>
        public static int SectorOf(int number)
        {
            for (int i = 0; i < WheelOrder.Count; i++)
                if (WheelOrder[i] == number) return i;
            return -1;
        }

        /// <summary>Сколько вернётся игроку (0 — проигрыш). Ставка уже списана до вращения.</summary>
        public static int Payout(RouletteColor bet, int amount, int number)
        {
            if (amount <= 0 || ColorOf(number) != bet) return 0;
            return bet == RouletteColor.Green ? amount * EconomyRules.GreenPayout : amount * EconomyRules.RedBlackPayout;
        }

        /// <summary>Следующая ставка по кнопкам «−» / «+» (шаг $10, от $10 до всех денег).</summary>
        public static int StepBet(int bet, int direction, int money) => AddBet(bet, direction * BetStep, money);

        /// <summary>Быстрые кнопки +$100 / +$300 / +$500: прибавить к ставке, но не больше всех денег.</summary>
        public static IReadOnlyList<int> QuickAdds => EconomyRules.QuickAdds;

        /// <summary>Ставка + amount (шаг $10), от $10 до всех денег.</summary>
        public static int AddBet(int bet, int amount, int money)
        {
            int max = Math.Max(MinBet, money - money % BetStep);
            return Math.Max(MinBet, Math.Min(max, bet + amount));
        }
    }
}
