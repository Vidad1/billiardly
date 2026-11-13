using System.Collections.Generic;
using PocketHex.Core.Geometry;
using PocketHex.Core.Table;

namespace PocketHex.Core.Physics
{
    /// <summary>Отрезок борта (линия «носа» борта). Концы отрезка работают как острые углы губок лузы.</summary>
    public readonly struct Cushion
    {
        public readonly Vec2 A;
        public readonly Vec2 B;
        public readonly string Name;

        public Cushion(Vec2 a, Vec2 b, string name)
        {
            A = a;
            B = b;
            Name = name;
        }

        public double Length => Vec2.Distance(A, B);
        public Vec2 Direction => (B - A).Normalized;
    }

    public readonly struct Pocket
    {
        public readonly int Index;
        public readonly Vec2 Center;
        public readonly bool IsCorner;

        public Pocket(int index, Vec2 center, bool isCorner)
        {
            Index = index;
            Center = center;
            IsCorner = isCorner;
        }
    }

    /// <summary>
    /// Геометрия стола для физики: отрезки бортов с разрывами под лузы, губки луз и центры луз.
    /// Строится из TableSpec, поэтому изменение размеров стола в конфиге сразу меняет и физику.
    /// </summary>
    public sealed class TableGeometry
    {
        public readonly TableSpec Spec;
        public readonly List<Cushion> Cushions = new List<Cushion>();
        public readonly List<Vec2> CornerPoints = new List<Vec2>();
        public readonly List<Pocket> Pockets = new List<Pocket>();

        public TableGeometry(TableSpec spec)
        {
            Spec = spec;
            Build();
        }

        private void Build()
        {
            double hx = Spec.HalfLength, hy = Spec.HalfWidth;
            double cut = Spec.CornerPocketCut, side = Spec.SidePocketMouth / 2, jaw = Spec.JawLength;

            // Длинные борта (верх/низ), каждый разделён средней лузой.
            foreach (double sy in new[] { -1.0, 1.0 })
            {
                double y = sy * hy;
                string n = sy < 0 ? "S" : "N";
                AddCushion(new Vec2(-hx + cut, y), new Vec2(-side, y), $"Long{n}_W");
                AddCushion(new Vec2(side, y), new Vec2(hx - cut, y), $"Long{n}_E");

                // Губки: отрезки от конца борта наружу (перпендикулярно борту).
                AddCushion(new Vec2(-hx + cut, y), new Vec2(-hx + cut, y + sy * jaw), $"Jaw{n}_CornerW");
                AddCushion(new Vec2(hx - cut, y), new Vec2(hx - cut, y + sy * jaw), $"Jaw{n}_CornerE");
                AddCushion(new Vec2(-side, y), new Vec2(-side, y + sy * jaw), $"Jaw{n}_SideW");
                AddCushion(new Vec2(side, y), new Vec2(side, y + sy * jaw), $"Jaw{n}_SideE");
            }

            // Короткие борта (лево/право).
            foreach (double sx in new[] { -1.0, 1.0 })
            {
                double x = sx * hx;
                string n = sx < 0 ? "W" : "E";
                AddCushion(new Vec2(x, -hy + cut), new Vec2(x, hy - cut), $"Short{n}");
                AddCushion(new Vec2(x, -hy + cut), new Vec2(x + sx * jaw, -hy + cut), $"Jaw{n}_S");
                AddCushion(new Vec2(x, hy - cut), new Vec2(x + sx * jaw, hy - cut), $"Jaw{n}_N");
            }

            // Лузы: 0..3 угловые (против часовой от левого нижнего), 4..5 средние.
            double r = Spec.BallRadius;
            Pockets.Add(new Pocket(0, new Vec2(-hx - r, -hy - r), true));
            Pockets.Add(new Pocket(1, new Vec2(hx + r, -hy - r), true));
            Pockets.Add(new Pocket(2, new Vec2(hx + r, hy + r), true));
            Pockets.Add(new Pocket(3, new Vec2(-hx - r, hy + r), true));
            Pockets.Add(new Pocket(4, new Vec2(0, -hy - r * 1.5), false));
            Pockets.Add(new Pocket(5, new Vec2(0, hy + r * 1.5), false));
        }

        private void AddCushion(Vec2 a, Vec2 b, string name)
        {
            Cushions.Add(new Cushion(a, b, name));
            AddCorner(a);
            AddCorner(b);
        }

        private void AddCorner(Vec2 p)
        {
            foreach (var c in CornerPoints)
                if (Vec2.DistanceSquared(c, p) < 1e-12) return;
            CornerPoints.Add(p);
        }

        /// <summary>Ушёл ли центр шара за линию бортов (это возможно только в «рту» лузы).</summary>
        public bool IsBeyondRails(Vec2 p, double depth) =>
            System.Math.Abs(p.X) > Spec.HalfLength + depth || System.Math.Abs(p.Y) > Spec.HalfWidth + depth;

        public int NearestPocket(Vec2 p)
        {
            int best = 0;
            double bestD = double.MaxValue;
            foreach (var pocket in Pockets)
            {
                double d = Vec2.DistanceSquared(p, pocket.Center);
                if (d < bestD)
                {
                    bestD = d;
                    best = pocket.Index;
                }
            }

            return best;
        }
    }
}
