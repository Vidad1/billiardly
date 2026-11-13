using System.Collections.Generic;
using PocketHex.Core.Geometry;

namespace PocketHex.Core.Table
{
    /// <summary>Номер шара и его стартовая позиция. Номер 0 — биток.</summary>
    public readonly struct BallPlacement
    {
        public readonly int Number;
        public readonly Vec2 Position;

        public BallPlacement(int number, Vec2 position)
        {
            Number = number;
            Position = position;
        }
    }

    /// <summary>Стартовая расстановка: биток на «доме» и пирамида из 15 шаров.</summary>
    public static class RackLayout
    {
        public const int CueBallNumber = 0;
        public const int ObjectBallCount = 15;

        /// <summary>Номера шаров по рядам пирамиды (от вершины к основанию). 8 — в центре.</summary>
        private static readonly int[] RackOrder = { 1, 9, 2, 10, 8, 3, 11, 7, 14, 4, 5, 13, 15, 6, 12 };

        /// <summary>
        /// Расстановка для нового матча. Зазор между шарами — чтобы шары стартовали не вплотную
        /// (иначе разбой зависит от порядка обработки касаний).
        /// </summary>
        public static List<BallPlacement> Standard(TableSpec spec, double gap = 0.0002)
        {
            var result = new List<BallPlacement>(ObjectBallCount + 1)
            {
                new BallPlacement(CueBallNumber, spec.HeadSpot)
            };

            double d = spec.BallRadius * 2 + gap;
            double rowStep = d * System.Math.Sqrt(3) / 2;
            int index = 0;
            for (int row = 0; row < 5; row++)
            {
                for (int i = 0; i <= row; i++)
                {
                    double x = spec.FootSpot.X + row * rowStep;
                    double y = (i - row / 2.0) * d;
                    result.Add(new BallPlacement(RackOrder[index++], new Vec2(x, y)));
                }
            }

            return result;
        }
    }
}
