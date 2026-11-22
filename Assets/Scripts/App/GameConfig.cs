using PocketHex.Core;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Game rules editable in the Inspector. Asset: Assets/Settings/Game/GameConfig.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Players")]
        [Range(1, 4)] public int minPlayers = 2;
        [Range(1, 4)] public int maxPlayers = 4;

        [Header("Time")]
        [Tooltip("Seconds to aim and shoot")]
        [Min(1)] public float turnTimeSeconds = 15f;
        [Tooltip("Seconds to play cards before the shot")]
        [Min(0)] public float cardWindowSeconds = 7f;

        [Header("Table spots")]
        [Tooltip("How many spots around the table you can shoot from")]
        [Range(1, 32)] public int seatCount = 8;
        [Tooltip("Spot offset from the outer cushion edge, meters")]
        [Min(0)] public float seatMargin = 0.25f;

        [Header("Cards")]
        [Tooltip("How many cards are offered at a time (one is taken)")]
        [Range(1, 6)] public int cardsOffered = 2;
        [Tooltip("Hand slots")]
        [Range(1, 6)] public int handSize = 3;
        [Tooltip("Draft — before the game and then every N rounds")]
        [Range(1, 10)] public int draftEveryRounds = 3;

        [Header("Points")]
        public int pointsPerBall = 1;
        public int foulPenalty = 1;
        [Tooltip("Points needed to win (0 — until all balls are potted)")]
        [Min(0)] public int targetScore = 10;

        public GameRules ToRules() => new GameRules
        {
            MinPlayers = minPlayers,
            MaxPlayers = maxPlayers,
            TurnTimeSeconds = turnTimeSeconds,
            CardWindowSeconds = cardWindowSeconds,
            SeatCount = seatCount,
            CardsOffered = cardsOffered,
            HandSize = handSize,
            DraftEveryRounds = draftEveryRounds,
            PointsPerBall = pointsPerBall,
            FoulPenalty = foulPenalty,
            TargetScore = targetScore,
        };

        private void OnValidate()
        {
            if (maxPlayers < minPlayers) maxPlayers = minPlayers;
            var error = ToRules().Validate();
            if (error != null) Debug.LogWarning($"GameConfig: {error}", this);
        }
    }
}
