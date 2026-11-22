using System;

namespace PocketHex.Core
{
    /// <summary>Match phases (filled in by the logic of the "Rules and turns" block).</summary>
    public enum MatchPhase
    {
        None = 0,
        CardDraft,   // before a round: everyone picks cards
        CardWindow,  // the card window: the shooter's buffs and the opponents' debuffs
        Aiming,      // aim and shoot, the turn timer runs
        BallsMoving, // balls rolling, the timer is stopped
        TurnResolve, // scoring: potted — shoot again, foul, next player
        MatchOver,
    }

    /// <summary>
    /// Tunable game parameters (without Unity). Edited in the Editor via GameConfig.
    /// </summary>
    [Serializable]
    public sealed class GameRules
    {
        public int MinPlayers = 2;
        public int MaxPlayers = 4;

        /// <summary>Time to aim and shoot.</summary>
        public double TurnTimeSeconds = 15;

        /// <summary>Window when a card can be played before the shot.</summary>
        public double CardWindowSeconds = 7;

        /// <summary>How many spots around the table are available for shooting.</summary>
        public int SeatCount = 8;

        /// <summary>How many cards are offered at a time (one is taken).</summary>
        public int CardsOffered = 2;

        /// <summary>Hand slots.</summary>
        public int HandSize = 3;

        /// <summary>Card draft — before the game and then every N rounds (a round is one turn of each player).</summary>
        public int DraftEveryRounds = 3;

        /// <summary>Online game: seconds for each card pick in the draft (then the first one is taken).</summary>
        public double DraftPickSeconds = 15;

        /// <summary>Points per potted ball.</summary>
        public int PointsPerBall = 1;

        /// <summary>Foul penalty (subtracted from points).</summary>
        public int FoulPenalty = 1;

        /// <summary>Points needed to win (0 — until all balls are potted).</summary>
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
