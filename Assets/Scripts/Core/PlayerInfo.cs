using System;

namespace PocketHex.Core
{
    /// <summary>Идентификатор игрока в матче (0..3). В сети совпадает с номером места в лобби.</summary>
    [Serializable]
    public readonly struct PlayerId : IEquatable<PlayerId>
    {
        public readonly int Value;

        public PlayerId(int value) => Value = value;

        public static readonly PlayerId None = new PlayerId(-1);
        public bool IsValid => Value >= 0;

        public bool Equals(PlayerId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is PlayerId other && Equals(other);
        public override int GetHashCode() => Value;
        public static bool operator ==(PlayerId a, PlayerId b) => a.Value == b.Value;
        public static bool operator !=(PlayerId a, PlayerId b) => a.Value != b.Value;
        public override string ToString() => $"P{Value}";
    }

    /// <summary>Уровень бота.</summary>
    public enum BotLevel
    {
        Easy = 0,   // заметно промахивается, не всегда выбирает лучший удар
        Medium = 1, // лучший удар «на глаз», небольшая ошибка
        Hard = 2,   // проигрывает варианты на физике и думает о следующем ударе
    }

    /// <summary>
    /// Данные участника матча — без какой-либо визуализации.
    /// Как игрок выглядит на столе (кий, в будущем — персонаж) решает «аватар» в слое Game.
    /// </summary>
    [Serializable]
    public sealed class PlayerInfo
    {
        public PlayerId Id;
        public string DisplayName;
        public bool IsBot;

        /// <summary>Уровень (только для ботов).</summary>
        public BotLevel BotLevel = BotLevel.Medium;

        /// <summary>Индекс цвета игрока (для кия и интерфейса).</summary>
        public int ColorIndex;

        /// <summary>Выбранный скин кия (косметика, хранится локально у игрока).</summary>
        public string CueSkinId = "default";

        public int Score;

        /// <summary>Вышел из сетевого матча: его ходы пропускаются, в победители не попадает.</summary>
        public bool Left;

        /// <summary>Индекс точки у стола, где сейчас стоит игрок.</summary>
        public int SeatIndex;

        public PlayerInfo(PlayerId id, string displayName, bool isBot = false)
        {
            Id = id;
            DisplayName = displayName;
            IsBot = isBot;
            ColorIndex = id.Value;
        }

        public override string ToString() => $"{DisplayName} ({Id}{(IsBot ? ", бот" : "")})";
    }
}
