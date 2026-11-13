using System;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>Точка вокруг стола, с которой игрок может бить.</summary>
    public readonly struct Seat
    {
        public readonly int Index;

        /// <summary>Позиция на плоскости стола (x, z), снаружи бортов.</summary>
        public readonly Vector2 Position;

        /// <summary>Направление «взгляда» на центр стола, радианы (от оси X к оси Z).</summary>
        public readonly float FacingAngle;

        public Seat(int index, Vector2 position, float facingAngle)
        {
            Index = index;
            Position = position;
            FacingAngle = facingAngle;
        }
    }

    /// <summary>
    /// Равномерно расставляет N точек по периметру прямоугольника вокруг стола (N настраивается в GameConfig).
    /// Точка 0 — по центру левого короткого борта, дальше — против часовой стрелки.
    /// </summary>
    public static class SeatLayout
    {
        public static List<Seat> Build(TableSettings table, int count, float margin)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), "Нужна хотя бы одна точка");
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float perimeter = 4 * (hx + hy);
            var seats = new List<Seat>(count);
            for (int i = 0; i < count; i++)
            {
                var p = PointOnPerimeter(hx, hy, perimeter * i / count);
                seats.Add(new Seat(i, p, Mathf.Atan2(-p.y, -p.x)));
            }

            return seats;
        }

        /// <summary>
        /// Точка на периметре для дробной позиции seat (0..count): 1.5 — середина между точками 1 и 2.
        /// Нужна для плавного скольжения камеры и кия вокруг стола.
        /// </summary>
        public static Seat Evaluate(TableSettings table, int count, float margin, float seat)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float perimeter = 4 * (hx + hy);
            float t = Mathf.Repeat(seat, count) / count;
            var p = PointOnPerimeter(hx, hy, perimeter * t);
            return new Seat(Mathf.RoundToInt(Mathf.Repeat(seat, count)) % count, p, Mathf.Atan2(-p.y, -p.x));
        }

        private static Vector2 PointOnPerimeter(float hx, float hy, float s)
        {
            if (s < hy) return new Vector2(-hx, -s);
            s -= hy;
            if (s < 2 * hx) return new Vector2(-hx + s, -hy);
            s -= 2 * hx;
            if (s < 2 * hy) return new Vector2(hx, -hy + s);
            s -= 2 * hy;
            if (s < 2 * hx) return new Vector2(hx - s, hy);
            s -= 2 * hx;
            return new Vector2(-hx, hy - s);
        }
    }
}
