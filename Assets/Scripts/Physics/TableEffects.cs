using System;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Temporary changes to the table physics for one shot (turned on by cards).
    /// Default values are a normal table.
    /// </summary>
    [Serializable]
    public struct TableEffects
    {
        /// <summary>Rolling resistance multiplier: below 1 — "ice", above 1 — "sticky cloth".</summary>
        public float RollingScale;

        /// <summary>Pocket pull strength, m/s² (0 — off).</summary>
        public float PocketPull;

        /// <summary>Shot speed multiplier ("Weak Arm").</summary>
        public float PowerScale;

        /// <summary>Pockets blocked by a wall ("Brick Wall"): bits 0..5 in the order of TableColliders.PocketCenters.</summary>
        public int WallMask;

        /// <summary>Pocket mouth width multiplier: above 1 — Big Pockets, below 1 — Tiny Pockets (0 is treated as 1).</summary>
        public float PocketScale;

        public static TableEffects None => new TableEffects { RollingScale = 1f, PocketPull = 0f, PowerScale = 1f, WallMask = 0, PocketScale = 1f };

        public override string ToString() => $"rolling×{RollingScale:0.##}, pull {PocketPull:0.##}, power×{PowerScale:0.##}, walls {WallMask}, pockets×{PocketScale:0.##}";
    }
}
