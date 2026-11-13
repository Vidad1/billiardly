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
