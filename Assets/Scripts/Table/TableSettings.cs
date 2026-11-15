using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>
    /// Размеры стола и шаров в метрах. Начало координат — центр сукна (в локальных координатах стола),
    /// X — вдоль длинной стороны, Z — вдоль короткой. «Нос» бортов проходит по |x| = length/2 и |z| = width/2.
    /// Ассет: Assets/Settings/Game/TableSettings.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Table Settings", fileName = "TableSettings")]
    public sealed class TableSettings : ScriptableObject
    {
        [Header("Игровая поверхность")]
        [Tooltip("Длина игровой поверхности (8-футовый стол ≈ 2.24 м)")]
        [Min(0.5f)] public float length = 2.24f;
        [Min(0.25f)] public float width = 1.12f;

        [Header("Шары")]
        [Tooltip("Радиус шара (стандарт: диаметр 57.15 мм)")]
        [Min(0.01f)] public float ballRadius = 0.028575f;

        [Header("Лузы")]
        [Tooltip("На сколько борт не доходит до угла по каждой стороне — ширина «рта» угловой лузы")]
        [Min(0.02f)] public float cornerPocketCut = 0.075f;
        [Tooltip("Ширина «рта» средней лузы")]
        [Min(0.02f)] public float sidePocketMouth = 0.125f;
        [Tooltip("Радиус лузы (для модели и точки падения шара)")]
        [Min(0.02f)] public float pocketRadius = 0.062f;
        [Tooltip("На сколько радиусов шара центр должен уйти за линию борта в «рту» лузы, чтобы шар считался забитым")]
        [Range(0.1f, 1.5f)] public float pocketCaptureDepth = 0.5f;

        [Header("Борта")]
        [Tooltip("Ширина борта от носа до внешнего края дерева")]
        [Min(0.02f)] public float railWidth = 0.12f;
        [Tooltip("Высота коллайдера борта (шары не подпрыгивают, поэтому важна только для вида)")]
        [Min(0.02f)] public float cushionHeight = 0.045f;

        public float HalfLength => length / 2f;
        public float HalfWidth => width / 2f;

        /// <summary>Точка установки битка («дом», четверть длины от левого края).</summary>
        public Vector2 HeadSpot => new Vector2(-length / 4f, 0f);

        /// <summary>Точка вершины пирамиды.</summary>
        public Vector2 FootSpot => new Vector2(length / 4f, 0f);

        /// <summary>Проверка параметров. Возвращает текст ошибки или null.</summary>
        public string Validate()
        {
            if (length < width) return "Длина стола должна быть не меньше ширины";
            if (cornerPocketCut < ballRadius * 2) return "Угловая луза уже шара — шар не пролезет";
            if (sidePocketMouth < ballRadius * 2) return "Средняя луза уже шара — шар не пролезет";
            if (cornerPocketCut * 2 + sidePocketMouth >= length) return "Лузы занимают весь борт";
            return null;
        }

        private void OnValidate()
        {
            var error = Validate();
            if (error != null) Debug.LogWarning($"TableSettings: {error}", this);
        }
    }
}
