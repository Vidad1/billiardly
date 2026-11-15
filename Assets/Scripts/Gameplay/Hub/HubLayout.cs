using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Где что стоит в комнате. Координаты взяты из Art/Blender/scripts/build_room.py (Blender: X, Y, Z-вверх)
    /// и переведены в Unity так же, как при импорте FBX: x → −x, y → −z, z → y. Пол — y = −0.78, сукно — y = 0.
    /// </summary>
    public static class HubLayout
    {
        public const float FloorY = -0.78f;

        /// <summary>Точка Blender (x, y) на полу → Unity.</summary>
        public static Vector3 B(float bx, float by) => new Vector3(-bx, FloorY, -by);

        /// <summary>Точка Blender (x, y, z) → Unity.</summary>
        public static Vector3 B(float bx, float by, float bz) => new Vector3(-bx, bz, -by);

        /// <summary>Где появляется игрок (у двери, она в Blender на y = +4.6) и куда смотрит.</summary>
        public static readonly Vector3 Spawn = B(0f, 3.7f);
        public const float SpawnYaw = 0f;

        // ---------------------------------------------------------------- точки взаимодействия

        /// <summary>Центр круглого зеркала (Blender: левая стена x = −6, y = −2.9); смотрит в комнату (−X в Unity).</summary>
        public static readonly Vector3 Mirror = B(-5.99f, -2.9f, FloorY + 1.55f);
        public static readonly Vector3 MirrorFacing = Vector3.left;

        /// <summary>Рулетка (Blender: стол (3.9, 3.2), колесо (3.55, 3.2), поля ставок x 3.95…4.6).</summary>
        public static readonly Vector3 RouletteTable = B(3.9f, 3.2f, 0.128f);
        public static readonly Vector3 BetRed = B(4.275f, 3.45f, 0.132f);
        public static readonly Vector3 BetBlack = B(4.275f, 3.19f, 0.132f);
        public static readonly Vector3 BetGreen = B(4.275f, 2.94f, 0.132f);

        /// <summary>Пульт ставки (экран, «−», «+») на дальнем крае стола рулетки (за полями ставок), лицом к игроку (+Z).</summary>
        public static readonly Vector3 RouletteConsole = B(4.275f, 3.635f, 0.205f);

        /// <summary>Обеденный стол с крабами (Blender: центр (−4.3, 2.4), столешница на высоте FZ + 0.76).</summary>
        public static readonly Vector3 DiningTable = B(-4.3f, 2.4f, FloorY + 0.76f);

        /// <summary>Сколько первых сидений из Seats — стулья обеденного стола (стул k ↔ кружка DiningMug_k).</summary>
        public const int DiningSeats = 4;

        // ---------------------------------------------------------------- маршруты ботов

        /// <summary>Кольцо вокруг бильярдного стола — по нему боты обходят стол.</summary>
        public static readonly Vector3[] Ring =
        {
            B(-2.1f, -1.5f), B(0f, -1.5f), B(2.1f, -1.5f), B(2.1f, 0f),
            B(2.1f, 1.5f), B(0f, 1.5f), B(-2.1f, 1.5f), B(-2.1f, 0f),
        };

        /// <summary>Места, где бот стоит и смотрит (точка и направление взгляда в Unity).</summary>
        public static readonly (Vector3 pos, Vector3 look)[] Spots =
        {
            (B(3.9f, 2.25f), Vector3.back),       // у рулетки
            (B(-5.0f, 0f), Vector3.right),        // картина (левая стена в Blender)
            (B(-2.1f, -3.9f), Vector3.forward),   // окно
            (B(2.1f, -3.9f), Vector3.forward),    // окно
            (B(-4.95f, -2.9f), Vector3.right),    // зеркало (перед комодом)
            (B(0f, -3.7f), Vector3.forward),      // спасательный круг
            (B(4.1f, -0.4f), Vector3.left),       // у бара
        };

        /// <summary>Сиденья: точка подхода, центр сиденья, высота сиденья над полом, куда смотреть, угол ног.</summary>
        public static readonly (Vector3 approach, Vector3 seat, float height, Vector3 look, float legs)[] Seats = BuildSeats();

        private static (Vector3, Vector3, float, Vector3, float)[] BuildSeats()
        {
            var list = new System.Collections.Generic.List<(Vector3, Vector3, float, Vector3, float)>();
            // стулья у обеденного стола (Blender: центр (−4.3, 2.4), радиус 0.92, углы 45° + k·90°)
            var center = B(-4.3f, 2.4f);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                var seat = B(-4.3f + 0.92f * Mathf.Cos(a), 2.4f + 0.92f * Mathf.Sin(a));
                var outDir = (seat - center).normalized;
                list.Add((seat + outDir * 0.55f, seat, 0.5f, -outDir, 85f));
            }

            // табуреты у бара (Blender: x 4.6, y −3.1 / −2.1 / −1.1) — смотрят на стойку
            foreach (float by in new[] { -3.1f, -2.1f, -1.1f })
                list.Add((B(4.0f, by), B(4.6f, by), 0.755f, Vector3.left, 40f));
            return list.ToArray();
        }
    }
}
