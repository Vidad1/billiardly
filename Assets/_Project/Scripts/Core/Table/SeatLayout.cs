using System;
using System.Collections.Generic;
using PocketHex.Core.Geometry;

namespace PocketHex.Core.Table
{
    /// <summary>Точка вокруг стола, с которой игрок может бить.</summary>
    public readonly struct Seat
    {
        public readonly int Index;

        /// <summary>Позиция точки на плоскости стола (снаружи бортов).</summary>
        public readonly Vec2 Position;

        /// <summary>Направление «взгляда» с точки на центр стола, радианы.</summary>
        public readonly double FacingAngle;

        public Seat(int index, Vec2 position, double facingAngle)
        {
            Index = index;
            Position = position;
            FacingAngle = facingAngle;
        }
    }

    /// <summary>
    /// Равномерно расставляет N точек по периметру прямоугольника вокруг стола.
    /// Количество точек настраивается (GameConfig.SeatCount). Точка 0 — по центру левого (короткого) борта.
    /// </summary>
    public static class SeatLayout
    {
        public static List<Seat> Build(TableSpec spec, int count, double margin)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), "Нужна хотя бы одна точка");

            double hx = spec.HalfLength + spec.RailWidth + margin;
            double hy = spec.HalfWidth + spec.RailWidth + margin;
            double perimeter = 4 * (hx + hy);
            var seats = new List<Seat>(count);

            for (int i = 0; i < count; i++)
            {
                // Старт в середине левой стороны (-hx, 0), обход против часовой стрелки.
                double s = perimeter * i / count;
                Vec2 p = PointOnPerimeter(hx, hy, s);
                seats.Add(new Seat(i, p, (-p).Angle));
            }

            return seats;
        }

        /// <summary>Точка на периметре прямоугольника [-hx,hx]x[-hy,hy] на расстоянии s от (-hx, 0) против часовой.</summary>
        private static Vec2 PointOnPerimeter(double hx, double hy, double s)
        {
            // Отрезки: левая нижняя половина, низ, правая, верх, левая верхняя половина.
            if (s < hy) return new Vec2(-hx, -s);
            s -= hy;
            if (s < 2 * hx) return new Vec2(-hx + s, -hy);
            s -= 2 * hx;
            if (s < 2 * hy) return new Vec2(hx, -hy + s);
            s -= 2 * hy;
            if (s < 2 * hx) return new Vec2(hx - s, hy);
            s -= 2 * hx;
            return new Vec2(-hx, hy - s);
        }
    }
}
