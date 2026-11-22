using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>Ball number and its starting position on the table (x, z). Number 0 is the cue ball.</summary>
    public readonly struct BallPlacement
    {
        public readonly int Number;
        public readonly Vector2 Position;

        public BallPlacement(int number, Vector2 position)
        {
            Number = number;
            Position = position;
        }
    }

    /// <summary>Starting layout: the cue ball on the head spot and a 15-ball triangle (8 in the middle).</summary>
    public static class RackLayout
    {
        public const int CueBallNumber = 0;
        public const int ObjectBallCount = 15;

        private static readonly int[] RackOrder = { 1, 9, 2, 10, 8, 3, 11, 7, 14, 4, 5, 13, 15, 6, 12 };

        /// <summary>A small gap between the rack balls so the break does not depend on the order contacts are processed.</summary>
        public static List<BallPlacement> Standard(TableSettings table, float gap = 0.0003f)
        {
            var result = new List<BallPlacement>(ObjectBallCount + 1) { new BallPlacement(CueBallNumber, table.HeadSpot) };
            float d = table.ballRadius * 2 + gap;
            float rowStep = d * Mathf.Sqrt(3) / 2;
            int index = 0;
            for (int row = 0; row < 5; row++)
            for (int i = 0; i <= row; i++)
                result.Add(new BallPlacement(RackOrder[index++], new Vector2(table.FootSpot.x + row * rowStep, (i - row / 2f) * d)));
            return result;
        }
    }
}
