using System;

namespace PocketHex.Core
{
    /// <summary>Фазы матча (заполняются логикой в блоке «Правила и ходы»).</summary>
    public enum MatchPhase
    {
        None = 0,
        CardDraft,   // перед кругом: каждому 3 карты на выбор
        CardWindow,  // 5 секунд: баффы активного игрока и дебаффы соперников
        Aiming,      // прицел и удар, идёт таймер хода
        BallsMoving, // шары катятся, таймер стоит
        TurnResolve, // подсчёт: забил — ещё удар, фол, переход хода
        MatchOver,
    }

    /// <summary>
    /// Настраиваемые параметры игры (без Unity). В редакторе редактируются через GameConfig.
    /// </summary>
    [Serializable]
    public sealed class GameRules
    {
        public int MinPlayers = 2;
        public int MaxPlayers = 4;

        /// <summary>Время на прицел и удар.</summary>
        public double TurnTimeSeconds = 15;

        /// <summary>Окно, когда можно сыграть карту перед ударом.</summary>
        public double CardWindowSeconds = 7;

        /// <summary>Сколько точек вокруг стола доступно для удара.</summary>
        public int SeatCount = 8;

        /// <summary>Сколько карт предлагается на выбор за один раз (берётся одна).</summary>
        public int CardsOffered = 2;

        /// <summary>Слотов в руке.</summary>
        public int HandSize = 3;

        /// <summary>Раздача карт — перед игрой и затем каждые N кругов (круг — по одному ходу каждого игрока).</summary>
        public int DraftEveryRounds = 3;

        /// <summary>Сетевая игра: сколько секунд на каждый выбор карты при раздаче (потом берётся первая).</summary>
        public double DraftPickSeconds = 15;

        /// <summary>Очков за забитый шар.</summary>
        public int PointsPerBall = 1;

        /// <summary>Штраф за фол (вычитается из очков).</summary>
        public int FoulPenalty = 1;

        /// <summary>До скольких очков идёт игра (0 — пока не забиты все шары).</summary>
        public int TargetScore = 10;

        public string Validate()
        {
            if (MinPlayers < 1 || MaxPlayers > 4 || MinPlayers > MaxPlayers) return "Игроков должно быть от 1 до 4";
            if (TurnTimeSeconds <= 0) return "Время хода должно быть больше нуля";
            if (CardWindowSeconds < 0) return "Окно карт не может быть отрицательным";
            if (TargetScore < 0) return "Цель по очкам не может быть отрицательной";
            if (SeatCount < 1) return "Нужна хотя бы одна точка у стола";
            if (CardsOffered < 1 || HandSize < 1 || DraftEveryRounds < 1) return "Неверные настройки карт";
            return null;
        }
    }
}
