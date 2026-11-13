using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>Номер шара и его стартовая позиция на столе (x, z). Номер 0 — биток.</summary>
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

    /// <summary>Стартовая расстановка: биток на «доме» и пирамида из 15 шаров (8 в центре).</summary>
    public static class RackLayout
    {
        public const int CueBallNumber = 0;
        public const int ObjectBallCount = 15;

        private static readonly int[] RackOrder = { 1, 9, 2, 10, 8, 3, 11, 7, 14, 4, 5, 13, 15, 6, 12 };

        /// <summary>Небольшой зазор между шарами пирамиды, чтобы разбой не зависел от порядка обработки касаний.</summary>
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
