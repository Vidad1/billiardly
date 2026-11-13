using PocketHex.Core.Geometry;
using UnityEngine;

namespace PocketHex.Game.Util
{
    /// <summary>
    /// Перевод координат: плоскость стола ядра (x, y) ↔ мир Unity (x, высота, z).
    /// Поверхность сукна — на высоте 0.
    /// </summary>
    public static class TableSpace
    {
        public static Vector3 ToWorld(Vec2 p, float height = 0f) => new Vector3((float)p.X, height, (float)p.Y);

        public static Vec2 ToTable(Vector3 world) => new Vec2(world.x, world.z);

        /// <summary>Угол на плоскости стола (радианы, от оси X к оси Y) → поворот Unity вокруг вертикали.</summary>
        public static Quaternion YawFromTableAngle(double radians) =>
            Quaternion.Euler(0f, 90f - (float)(radians * Mathf.Rad2Deg), 0f);
    }
}
