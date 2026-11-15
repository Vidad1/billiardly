using PocketHex.Core;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Правила игры, редактируемые в инспекторе. Ассет: Assets/Settings/Game/GameConfig.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Pocket Hex/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Игроки")]
        [Range(1, 4)] public int minPlayers = 2;
        [Range(1, 4)] public int maxPlayers = 4;

        [Header("Время")]
        [Tooltip("Секунд на прицел и удар")]
        [Min(1)] public float turnTimeSeconds = 15f;
        [Tooltip("Секунд на розыгрыш карт перед ударом")]
        [Min(0)] public float cardWindowSeconds = 5f;

        [Header("Точки у стола")]
        [Tooltip("Сколько точек вокруг стола, с которых можно бить")]
        [Range(1, 32)] public int seatCount = 8;
        [Tooltip("Отступ точек от внешнего края борта, метры")]
        [Min(0)] public float seatMargin = 0.25f;

        [Header("Карты")]
        [Range(1, 6)] public int cardsOffered = 3;
        [Range(1, 6)] public int handSize = 3;
        [Tooltip("Веса выпадения карт по редкости")]
        [Min(0)] public int commonWeight = 65;
        [Min(0)] public int rareWeight = 28;
        [Min(0)] public int epicWeight = 7;

        [Header("Очки")]
        public int pointsPerBall = 1;
        public int foulPenalty = 1;
        [Tooltip("До скольких очков идёт игра (0 — пока не забиты все шары)")]
        [Min(0)] public int targetScore = 8;

        public GameRules ToRules() => new GameRules
        {
            MinPlayers = minPlayers,
            MaxPlayers = maxPlayers,
            TurnTimeSeconds = turnTimeSeconds,
            CardWindowSeconds = cardWindowSeconds,
            SeatCount = seatCount,
            CardsOffered = cardsOffered,
            HandSize = handSize,
            CommonWeight = commonWeight,
            RareWeight = rareWeight,
            EpicWeight = epicWeight,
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
