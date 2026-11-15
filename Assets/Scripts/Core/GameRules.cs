using System;

namespace PocketHex.Core
{
    /// <summary>Редкость карты — от неё зависит шанс выпадения.</summary>
    public enum CardRarity
    {
        Common = 0,
        Rare = 1,
        Epic = 2,
    }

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
        public double CardWindowSeconds = 5;

        /// <summary>Сколько точек вокруг стола доступно для удара.</summary>
        public int SeatCount = 8;

        /// <summary>Сколько карт предлагается на выбор перед кругом.</summary>
        public int CardsOffered = 3;

        /// <summary>Максимум карт в руке.</summary>
        public int HandSize = 3;

        /// <summary>Веса выпадения по редкости (не обязательно в сумме 100).</summary>
        public int CommonWeight = 65;
        public int RareWeight = 28;
        public int EpicWeight = 7;

        /// <summary>Очков за забитый шар.</summary>
        public int PointsPerBall = 1;

        /// <summary>Штраф за фол (вычитается из очков).</summary>
        public int FoulPenalty = 1;

        /// <summary>До скольких очков идёт игра (0 — пока не забиты все шары).</summary>
        public int TargetScore = 8;

        public int WeightOf(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return CommonWeight;
                case CardRarity.Rare: return RareWeight;
                case CardRarity.Epic: return EpicWeight;
                default: return 0;
            }
        }

        /// <summary>Вероятность выпадения редкости, 0..1.</summary>
        public double ChanceOf(CardRarity rarity)
        {
            int total = CommonWeight + RareWeight + EpicWeight;
            return total <= 0 ? 0 : (double)WeightOf(rarity) / total;
        }

        public string Validate()
        {
            if (MinPlayers < 1 || MaxPlayers > 4 || MinPlayers > MaxPlayers) return "Игроков должно быть от 1 до 4";
            if (TurnTimeSeconds <= 0) return "Время хода должно быть больше нуля";
            if (CardWindowSeconds < 0) return "Окно карт не может быть отрицательным";
            if (TargetScore < 0) return "Цель по очкам не может быть отрицательной";
            if (SeatCount < 1) return "Нужна хотя бы одна точка у стола";
            if (CardsOffered < 1 || HandSize < 1) return "Неверные настройки карт";
            if (CommonWeight < 0 || RareWeight < 0 || EpicWeight < 0) return "Веса редкости не могут быть отрицательными";
            if (CommonWeight + RareWeight + EpicWeight == 0) return "Хотя бы один вес редкости должен быть больше нуля";
            return null;
        }
    }
}
