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

        /// <summary>A Blender point (x, y) on the floor → Unity.</summary>
        public static Vector3 B(float bx, float by) => new Vector3(-bx, FloorY, -by);

        /// <summary>A Blender point (x, y, z) → Unity.</summary>
        public static Vector3 B(float bx, float by, float bz) => new Vector3(-bx, bz, -by);

        /// <summary>Where the player spawns (by the door, at y = +4.6 in Blender) and where they look.</summary>
        public static readonly Vector3 Spawn = B(0f, 3.7f);
        public const float SpawnYaw = 0f;

        // ---------------------------------------------------------------- interaction points

        /// <summary>Center of the round mirror (Blender: left wall x = −6, y = −2.9); faces the room (−X in Unity).</summary>
        /// <summary>Top of the candle on the dresser by the mirror (build_room.py, dresser: x0 + 0.22, cy + 0.33, top + 0.15).</summary>
        public static readonly Vector3 CandleTop = B(-5.76f, -2.57f, 0.19f);

        public static readonly Vector3 Mirror = B(-5.99f, -2.9f, FloorY + 1.55f);
        public static readonly Vector3 MirrorFacing = Vector3.left;

        /// <summary>Roulette (Blender: table (3.9, 3.2), wheel (3.55, 3.2), betting fields x 3.95…4.6).</summary>
        public static readonly Vector3 RouletteTable = B(3.9f, 3.2f, 0.128f);
        public static readonly Vector3 BetRed = B(4.2f, 3.45f, 0.132f);
        public static readonly Vector3 BetBlack = B(4.2f, 3.19f, 0.132f);
        public static readonly Vector3 BetGreen = B(4.2f, 2.94f, 0.132f);

        /// <summary>Bet console (screen, «−», «+») on the far edge of the roulette table (behind the betting fields), facing the player (+Z).</summary>
        public static readonly Vector3 RouletteConsole = B(4.275f, 3.635f, 0.205f);

        /// <summary>Dining table with crabs (Blender: center (−4.3, 2.4), tabletop at FZ + 0.76).</summary>
        public static readonly Vector3 DiningTable = B(-4.3f, 2.4f, FloorY + 0.76f);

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
            (B(3.9f, 2.25f), Vector3.back),       // at the roulette
            (B(-5.0f, 0f), Vector3.right),        // the painting (left wall in Blender)
            (B(-2.1f, -3.9f), Vector3.forward),   // window
            (B(2.1f, -3.9f), Vector3.forward),    // window
            (B(-4.95f, -2.9f), Vector3.right),    // mirror (in front of the dresser)
            (B(0f, -3.7f), Vector3.forward),      // life buoy
            (B(3.55f, -0.4f), Vector3.left),      // at the bar
        };

        /// <summary>Seats: approach point, seat center, seat height above the floor, where to look, leg angle.</summary>
        public static readonly (Vector3 approach, Vector3 seat, float height, Vector3 look, float legs)[] Seats = BuildSeats();

        private static (Vector3, Vector3, float, Vector3, float)[] BuildSeats()
        {
            var list = new System.Collections.Generic.List<(Vector3, Vector3, float, Vector3, float)>();
            // chairs at the dining table (Blender: center (−4.3, 2.4), radius 0.92, angles 45° + k·90°)
            var center = B(-4.3f, 2.4f);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                var seat = B(-4.3f + 0.92f * Mathf.Cos(a), 2.4f + 0.92f * Mathf.Sin(a));
                var outDir = (seat - center).normalized;
                list.Add((seat + outDir * 0.55f, seat, 0.5f, -outDir, 85f));
            }

            // bar stools (Blender: x 4.0, y −3.1 / −2.1 / −1.1; the counter is x 4.45…4.95 with a walkway behind it) — facing the counter
            foreach (float by in new[] { -3.1f, -2.1f, -1.1f })
                list.Add((B(3.4f, by), B(4.0f, by), 0.755f, Vector3.left, 40f));
            return list.ToArray();
        }
    }
}
