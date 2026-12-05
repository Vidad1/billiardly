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
        /// Pocket mouth width × the table's own size (a mouth of 10.6 cm ≈ 1.7 balls): every mode is 10 % wider than it
        /// used to be — Normal 1.1, Easy 20 % wider than Normal, Hard 20 % narrower (a mouth ≈ 1.5 balls).
        /// </summary>
        public static float PocketScale(GameMode mode) => mode switch
        {
            GameMode.Easy => 1.32f,
            GameMode.Hard => 0.88f,
            _ => 1.1f,
        };

        /// <summary>A value from the network or the saved settings: anything unknown becomes the default.</summary>
        public static GameMode FromInt(int value) => Enum.IsDefined(typeof(GameMode), value) ? (GameMode)value : Default;

        public static string Label(GameMode mode) => Loc.Upper(Loc.Ctx("mode", mode.ToString()));
    }
}
