using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Where things stand in the room. Coordinates come from Art/Blender/scripts/build_room.py (Blender: X, Y, Z-up)
    /// and are converted to Unity the same way as on FBX import: x → −x, y → −z, z → y. Floor — y = −0.78, cloth — y = 0.
    /// </summary>
    public static class HubLayout
    {
        public const float FloorY = -0.78f;

        /// <summary>Room half-sizes (build_room.py FX, FY): Blender X ↔ Unity X, Blender Y ↔ Unity Z. The walls' inner faces.</summary>
        public const float HalfX = 5.1f, HalfY = 4.14f;

        // build_room.py: DINING, ROULETTE, BAR_Y — the layout's anchors (Blender x, y)
        public const float DiningX = -3.55f, DiningY = 1.94f;
        public const float RouletteX = 2.8f, RouletteY = 3.35f;
        public const float BarY0 = -3.14f, BarY1 = -0.14f;

        /// <summary>A Blender point (x, y) on the floor → Unity.</summary>
        public static Vector3 B(float bx, float by) => new Vector3(-bx, FloorY, -by);

        /// <summary>A Blender point (x, y, z) → Unity.</summary>
        public static Vector3 B(float bx, float by, float bz) => new Vector3(-bx, bz, -by);

        /// <summary>Where the player spawns (by the door in the front wall, Blender y = +FY) and where they look.</summary>
        public static readonly Vector3 Spawn = B(0f, HalfY - 0.9f);
        public const float SpawnYaw = 0f;

        // ---------------------------------------------------------------- interaction points

        /// <summary>The mirror and the dresser under it on the left wall (Blender y).</summary>
        public const float MirrorY = -2.44f;

        /// <summary>Top of the candle on the dresser by the mirror (build_room.py, dresser: x0 + 0.22, cy + 0.33, top + 0.15).</summary>
        public static readonly Vector3 CandleTop = B(-HalfX + 0.24f, MirrorY + 0.33f, 0.19f);

        /// <summary>Center of the round mirror (Blender: left wall x = −FX); faces the room (−X in Unity).</summary>
        public static readonly Vector3 Mirror = B(-HalfX + 0.01f, MirrorY, FloorY + 1.55f);
        public static readonly Vector3 MirrorFacing = Vector3.left;

        /// <summary>Roulette (Blender: table (RouletteX, RouletteY), the wheel 0.35 left of it, betting fields to the right).</summary>
        public static readonly Vector3 RouletteTable = B(RouletteX, RouletteY, 0.128f);
        public static readonly Vector3 BetRed = B(RouletteX + 0.334f, RouletteY + 0.25f, 0.132f);
        public static readonly Vector3 BetBlack = B(RouletteX + 0.334f, RouletteY - 0.01f, 0.132f);
        public static readonly Vector3 BetGreen = B(RouletteX + 0.334f, RouletteY - 0.26f, 0.132f);

        /// <summary>The red dome «reset bet» button on the outer strip of the felt (the fields are centered between the bowl and it).</summary>
        public static readonly Vector3 ResetButton = B(RouletteX + 0.66f, RouletteY + 0.25f, 0.136f);

        /// <summary>Bet console (screen, «−», «+») on the far edge of the roulette table (behind the betting fields), facing the player (+Z).</summary>
        public static readonly Vector3 RouletteConsole = B(RouletteX + 0.375f, RouletteY + 0.435f, 0.205f);

        /// <summary>Dining table with crabs (Blender: center (DiningX, DiningY), tabletop at FZ + 0.76).</summary>
        public static readonly Vector3 DiningTable = B(DiningX, DiningY, FloorY + 0.76f);

        /// <summary>How many of the first Seats are dining chairs (chair k ↔ mug DiningMug_k).</summary>
        public const int DiningSeats = 4;

        // ---------------------------------------------------------------- bot routes

        /// <summary>Ring around the pool table — bots walk around the table along it.</summary>
        public static readonly Vector3[] Ring =
        {
            B(-2.1f, -1.5f), B(0f, -1.5f), B(2.1f, -1.5f), B(2.1f, 0f),
            B(2.1f, 1.5f), B(0f, 1.5f), B(-2.1f, 1.5f), B(-2.1f, 0f),
        };

        /// <summary>Places where a bot stands and looks (point and look direction in Unity).</summary>
        public static readonly (Vector3 pos, Vector3 look)[] Spots =
        {
            (B(RouletteX, RouletteY - 0.95f), Vector3.back),   // at the roulette
            (B(-HalfX + 1.0f, 0f), Vector3.right),            // the painting (left wall in Blender)
            (B(-2.1f, -HalfY + 0.7f), Vector3.forward),       // window
            (B(2.1f, -HalfY + 0.7f), Vector3.forward),        // window
            (B(-HalfX + 1.05f, MirrorY), Vector3.right),      // mirror (in front of the dresser)
            (B(0f, -HalfY + 0.9f), Vector3.forward),          // life buoy
            (B(HalfX - 2.45f, BarY1 + 0.2f), Vector3.left),  // at the bar
        };

        /// <summary>Seats: approach point, seat center, seat height above the floor, where to look, leg angle.</summary>
        public static readonly (Vector3 approach, Vector3 seat, float height, Vector3 look, float legs)[] Seats = BuildSeats();

        private static (Vector3, Vector3, float, Vector3, float)[] BuildSeats()
        {
            var list = new System.Collections.Generic.List<(Vector3, Vector3, float, Vector3, float)>();
            // chairs at the dining table (Blender: center (DiningX, DiningY), radius 0.92, angles 45° + k·90°)
            var center = B(DiningX, DiningY);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                var seat = B(DiningX + 0.92f * Mathf.Cos(a), DiningY + 0.92f * Mathf.Sin(a));
                var outDir = (seat - center).normalized;
                list.Add((seat + outDir * 0.55f, seat, 0.5f, -outDir, 85f));
            }

            // bar stools (Blender: 0.45 in front of the counter x FX − 1.55, y0 + 0.5 + k·(length − 1)/2) — facing the counter
            float stoolX = HalfX - 1.55f - 0.45f;
            for (int k = 0; k < 3; k++)
            {
                float by = BarY0 + 0.5f + k * (BarY1 - BarY0 - 1f) / 2f;
                list.Add((B(stoolX - 0.6f, by), B(stoolX, by), 0.755f, Vector3.left, 40f));
            }
            return list.ToArray();
        }
    }
}
