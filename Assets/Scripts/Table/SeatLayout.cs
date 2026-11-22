using System;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>A spot around the table from which a player can shoot.</summary>
    public readonly struct Seat
    {
        public readonly int Index;

        /// <summary>Position on the table plane (x, z), outside the cushions.</summary>
        public readonly Vector2 Position;

        /// <summary>Direction "looking" at the table center, radians (from the X axis toward Z).</summary>
        public readonly float FacingAngle;

        public Seat(int index, Vector2 position, float facingAngle)
        {
            Index = index;
            Position = position;
            FacingAngle = facingAngle;
        }
    }

    /// <summary>
    /// Evenly places N spots around the perimeter of a rectangle around the table (N is set in GameConfig).
    /// Spot 0 is at the center of the left short rail, then counter-clockwise.
    /// </summary>
    public static class SeatLayout
    {
        public static List<Seat> Build(TableSettings table, int count, float margin)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), "At least one spot is needed");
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
        /// A point on the perimeter for a fractional seat position (0..count): 1.5 — midway between spots 1 and 2.
        /// Needed for the camera and cue to slide smoothly around the table.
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
        /// Inverse of Evaluate: the fractional perimeter position nearest to a table point.
        /// This is how the bot finds the spot "behind the cue ball" it needs to stand at.
        /// </summary>
        public static float SeatAt(TableSettings table, int count, float margin, Vector2 point)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float perimeter = 4 * (hx + hy);

            // nearest side of the rectangle
            float dl = Mathf.Abs(point.x + hx), dr = Mathf.Abs(point.x - hx);
            float db = Mathf.Abs(point.y + hy), dt = Mathf.Abs(point.y - hy);
            float x = Mathf.Clamp(point.x, -hx, hx), y = Mathf.Clamp(point.y, -hy, hy);
            float min = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));

            float s;
            if (min == db) s = hy + (x + hx);                         // bottom side: x from −hx to hx
            else if (min == dr) s = hy + 2 * hx + (y + hy);           // right: y from −hy to hy
            else if (min == dt) s = 3 * hy + 2 * hx + (hx - x);       // top: x from hx to −hx
            else s = y <= 0 ? -y : perimeter - y;                      // left (spot 0 is its middle)

            return Mathf.Repeat(s / perimeter * count, count);
        }

        /// <summary>The point where a ray from a table point (from inside) crosses the spots' perimeter.</summary>
        public static Vector2 RayToPerimeter(TableSettings table, float margin, Vector2 from, Vector2 dir)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            float tx = Mathf.Abs(dir.x) > 1e-6f ? ((dir.x > 0 ? hx : -hx) - from.x) / dir.x : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-6f ? ((dir.y > 0 ? hy : -hy) - from.y) / dir.y : float.MaxValue;
            return from + dir * Mathf.Min(tx, ty);
        }

        /// <summary>
        /// Which side of the spots' rectangle a perimeter point is on: 0 — left (x = −hx), 1 — bottom (y = −hy),
        /// 2 — right, 3 — top. A corner belongs to both sides (see OnSide).
        /// </summary>
        public static int SideOf(TableSettings table, float margin, Vector2 point)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            // relative distance to each side — the nearest one wins
            float dl = Mathf.Abs(point.x + hx), dr = Mathf.Abs(point.x - hx);
            float db = Mathf.Abs(point.y + hy), dt = Mathf.Abs(point.y - hy);
            float min = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
            return min == dl ? 0 : min == db ? 1 : min == dr ? 2 : 3;
        }

        /// <summary>The two corners of a side (perimeter points), in the order of growing seat position.</summary>
        public static (Vector2 a, Vector2 b) SideCorners(TableSettings table, float margin, int side)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            return side switch
            {
                0 => (new Vector2(-hx, hy), new Vector2(-hx, -hy)),
                1 => (new Vector2(-hx, -hy), new Vector2(hx, -hy)),
                2 => (new Vector2(hx, -hy), new Vector2(hx, hy)),
                _ => (new Vector2(hx, hy), new Vector2(-hx, hy)),
            };
        }

        /// <summary>Is a perimeter point on the side (corners count, with a small tolerance)?</summary>
        public static bool OnSide(TableSettings table, float margin, Vector2 point, int side, float tolerance = 0.02f)
        {
            float hx = table.HalfLength + table.railWidth + margin;
            float hy = table.HalfWidth + table.railWidth + margin;
            return side switch
            {
                0 => point.x <= -hx + tolerance,
                1 => point.y <= -hy + tolerance,
                2 => point.x >= hx - tolerance,
                _ => point.y >= hy - tolerance,
            };
        }

        /// <summary>
        /// Bad Angle: can the cue strike at this angle when the shooter must stand on the given side?
        /// The cue lies behind the cue ball, so the ray backward from the cue ball has to reach that side.
        /// </summary>
        public static bool AngleFromSide(TableSettings table, float margin, Vector2 cueBall, float angle, int side)
        {
            if (side < 0) return true;
            var back = -new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            return OnSide(table, margin, RayToPerimeter(table, margin, cueBall, back), side);
        }

        /// <summary>The nearest allowed angle (Bad Angle): unchanged if allowed, otherwise just inside the nearer corner.</summary>
        public static float ClampAngleToSide(TableSettings table, float margin, Vector2 cueBall, float angle, int side)
        {
            if (AngleFromSide(table, margin, cueBall, angle, side)) return angle;
            var (a, b) = SideCorners(table, margin, side);
            float ToAngle(Vector2 corner) { var d = cueBall - corner; return Mathf.Atan2(d.y, d.x); }
            float aa = ToAngle(a), ab = ToAngle(b);
            float mid = ToAngle((a + b) / 2f);
            float pick = Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, aa * Mathf.Rad2Deg)) <
                         Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, ab * Mathf.Rad2Deg)) ? aa : ab;
            // a little inside, toward the side's middle
            return pick + Mathf.DeltaAngle(pick * Mathf.Rad2Deg, mid * Mathf.Rad2Deg) * Mathf.Deg2Rad * 0.03f;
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
