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

        /// <summary>
        /// Обратная к Evaluate: дробная позиция на периметре, ближайшая к точке стола.
        /// Бот так находит место «за битком», куда ему нужно встать.
        /// </summary>
        public static float SeatAt(TableSettings table, int count, float margin, Vector2 point)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float perimeter = 4 * (hx + hy);

            // ближайшая сторона прямоугольника
            float dl = Mathf.Abs(point.x + hx), dr = Mathf.Abs(point.x - hx);
            float db = Mathf.Abs(point.y + hy), dt = Mathf.Abs(point.y - hy);
            float x = Mathf.Clamp(point.x, -hx, hx), y = Mathf.Clamp(point.y, -hy, hy);
            float min = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));

            float s;
            if (min == db) s = hy + (x + hx);                         // нижняя сторона: x от −hx к hx
            else if (min == dr) s = hy + 2 * hx + (y + hy);           // правая: y от −hy к hy
            else if (min == dt) s = 3 * hy + 2 * hx + (hx - x);       // верхняя: x от hx к −hx
            else s = y <= 0 ? -y : perimeter - y;                      // левая (точка 0 — её середина)

            return Mathf.Repeat(s / perimeter * count, count);
        }

        /// <summary>Точка, где луч из точки стола (изнутри) пересекает периметр точек.</summary>
        public static Vector2 RayToPerimeter(TableSettings table, float margin, Vector2 from, Vector2 dir)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float tx = Mathf.Abs(dir.x) > 1e-6f ? ((dir.x > 0 ? hx : -hx) - from.x) / dir.x : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-6f ? ((dir.y > 0 ? hy : -hy) - from.y) / dir.y : float.MaxValue;
            return from + dir * Mathf.Min(tx, ty);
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
