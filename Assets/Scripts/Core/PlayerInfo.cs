using System;

namespace PocketHex.Core
{
    /// <summary>Player id in the match (0..3). Online it matches the lobby slot number.</summary>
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

    /// <summary>Bot level.</summary>
    public enum BotLevel
    {
        Easy = 0,   // misses noticeably, doesn't always pick the best shot
        Medium = 1, // the best shot "by eye", small error
        Hard = 2,   // plays out options with physics and thinks about the next shot
    }

    /// <summary>
    /// Match participant data — without any visuals.
    /// How the player looks at the table (cue, later a character) is decided by the "avatar" in the Game layer.
    /// </summary>
    [Serializable]
    public sealed class PlayerInfo
    {
        public PlayerId Id;
        public string DisplayName;
        public bool IsBot;

        /// <summary>Level (bots only).</summary>
        public BotLevel BotLevel = BotLevel.Medium;

        /// <summary>Player color index (for the cue and the UI).</summary>
        public int ColorIndex;

        /// <summary>Chosen cue skin (cosmetics, stored locally by the player).</summary>
        public string CueSkinId = "default";

        public int Score;

        /// <summary>Left the online match: their turns are skipped and they can't be among the winners.</summary>
        public bool Left;

        /// <summary>Team mode: 0 or 1; −1 — everyone for themselves.</summary>
        public int Team = -1;

        /// <summary>Index of the table spot where the player currently stands.</summary>
        public int SeatIndex;

        public PlayerInfo(PlayerId id, string displayName, bool isBot = false)
        {
            Id = id;
            DisplayName = displayName;
            IsBot = isBot;
            ColorIndex = id.Value;
        }

        public override string ToString() => $"{DisplayName} ({Id}{(IsBot ? ", bot" : "")})";
    }
}
