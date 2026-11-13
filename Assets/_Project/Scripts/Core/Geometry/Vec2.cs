using System;

namespace PocketHex.Core.Geometry
{
    /// <summary>
    /// 2D-вектор на плоскости стола (метры). X — вдоль длинной стороны стола, Y — вдоль короткой.
    /// Ядро игры не зависит от Unity, поэтому здесь свой тип вместо UnityEngine.Vector2.
    /// </summary>
    [Serializable]
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly double X;
        public readonly double Y;

        public static readonly Vec2 Zero = new Vec2(0, 0);
        public static readonly Vec2 UnitX = new Vec2(1, 0);
        public static readonly Vec2 UnitY = new Vec2(0, 1);

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double LengthSquared => X * X + Y * Y;
        public double Length => System.Math.Sqrt(LengthSquared);

        /// <summary>Единичный вектор того же направления (или ноль, если длина ~0).</summary>
        public Vec2 Normalized
        {
            get
            {
                double len = Length;
                return len > 1e-12 ? new Vec2(X / len, Y / len) : Zero;
            }
        }

        /// <summary>Перпендикуляр (поворот на +90°).</summary>
        public Vec2 Perp => new Vec2(-Y, X);

        /// <summary>Угол вектора в радианах относительно оси X.</summary>
        public double Angle => System.Math.Atan2(Y, X);

        public static Vec2 FromAngle(double radians) => new Vec2(System.Math.Cos(radians), System.Math.Sin(radians));

        public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
        public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static double DistanceSquared(Vec2 a, Vec2 b) => (a - b).LengthSquared;
        public static Vec2 Lerp(Vec2 a, Vec2 b, double t) => a + (b - a) * t;

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
        public static Vec2 operator *(Vec2 a, double k) => new Vec2(a.X * k, a.Y * k);
        public static Vec2 operator *(double k, Vec2 a) => new Vec2(a.X * k, a.Y * k);
        public static Vec2 operator /(Vec2 a, double k) => new Vec2(a.X / k, a.Y / k);

        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);
        public override int GetHashCode() => (X.GetHashCode() * 397) ^ Y.GetHashCode();
        public static bool operator ==(Vec2 a, Vec2 b) => a.Equals(b);
        public static bool operator !=(Vec2 a, Vec2 b) => !a.Equals(b);

        public override string ToString() => $"({X:0.####}, {Y:0.####})";
    }
}
