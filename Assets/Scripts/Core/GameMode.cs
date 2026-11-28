using System;

namespace PocketHex.Core
{
    /// <summary>The game mode — how wide the pockets are (Settings → Game). Online the host's mode is used for everyone.</summary>
    public enum GameMode
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
    }

    public static class GameModes
    {
        public const GameMode Default = GameMode.Normal;

        /// <summary>
        /// Pocket mouth width × the table's own size. Easy is the table as modelled (a corner mouth ≈ 1.7 balls wide),
        /// Normal a bit narrower, Hard just wider than a ball (a corner mouth ≈ 1.3 balls).
        /// </summary>
        public static float PocketScale(GameMode mode) => mode switch
        {
            GameMode.Easy => 1f,
            GameMode.Hard => 0.76f,
            _ => 0.88f,
        };

        /// <summary>A value from the network or the saved settings: anything unknown becomes the default.</summary>
        public static GameMode FromInt(int value) => Enum.IsDefined(typeof(GameMode), value) ? (GameMode)value : Default;

        public static string Label(GameMode mode) => mode.ToString().ToUpperInvariant();
    }
}
