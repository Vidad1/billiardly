using System;
using PocketHex.Core.Geometry;

namespace PocketHex.Core.Table
{
    /// <summary>
    /// Размеры стола и шаров в метрах. Начало координат — центр игровой поверхности,
    /// X — вдоль длинной стороны, Y — вдоль короткой. Борта проходят по линиям |x| = Length/2 и |y| = Width/2
    /// (это «нос» борта — точка касания шара).
    /// </summary>
    [Serializable]
    public sealed class TableSpec
    {
        /// <summary>Длина игровой поверхности (8-футовый стол ≈ 2.24 м).</summary>
        public double Length = 2.24;

        /// <summary>Ширина игровой поверхности.</summary>
        public double Width = 1.12;

        /// <summary>Радиус шара (стандарт 57.15 мм в диаметре).</summary>
        public double BallRadius = 0.028575;

        /// <summary>На сколько борт отступает от угла вдоль каждой стороны — это ширина «рта» угловой лузы.</summary>
        public double CornerPocketCut = 0.075;

        /// <summary>Ширина «рта» средней лузы.</summary>
        public double SidePocketMouth = 0.125;

        /// <summary>Длина «губок» лузы — отрезков, уходящих от борта наружу.</summary>
        public double JawLength = 0.06;

        /// <summary>Радиус лузы для отрисовки и точки «падения» шара.</summary>
        public double PocketRadius = 0.062;

        /// <summary>Толщина борта (только для отрисовки).</summary>
        public double RailWidth = 0.1;

        public double HalfLength => Length / 2;
        public double HalfWidth => Width / 2;

        /// <summary>Точка установки битка (на «доме», четверть длины от левого края).</summary>
        public Vec2 HeadSpot => new Vec2(-Length / 4, 0);

        /// <summary>Точка вершины пирамиды.</summary>
        public Vec2 FootSpot => new Vec2(Length / 4, 0);

        public static TableSpec Default => new TableSpec();

        public TableSpec Clone() => (TableSpec)MemberwiseClone();

        /// <summary>Проверка разумности параметров. Возвращает текст ошибки или null.</summary>
        public string Validate()
        {
            if (Length <= 0 || Width <= 0) return "Размеры стола должны быть положительными";
            if (Length < Width) return "Длина стола должна быть не меньше ширины";
            if (BallRadius <= 0) return "Радиус шара должен быть положительным";
            if (CornerPocketCut < BallRadius * 2) return "Угловая луза уже шара — шар не пролезет";
            if (SidePocketMouth < BallRadius * 2) return "Средняя луза уже шара — шар не пролезет";
            if (CornerPocketCut * 2 + SidePocketMouth >= Length) return "Лузы занимают весь борт";
            return null;
        }
    }
}
