using PocketHex.Core.Table;
using UnityEngine;

namespace PocketHex.Game.Configs
{
    /// <summary>
    /// Размеры стола и цвета-заглушки (до появления моделей из Blender).
    /// Ассет: Assets/_Project/Resources/Configs/TableConfig.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Pocket Hex/Table Config", fileName = "TableConfig")]
    public sealed class TableConfig : ScriptableObject
    {
        public const string ResourcePath = "Configs/TableConfig";

        [Header("Размеры, метры")]
        [Min(0.5f)] public float length = 2.24f;
        [Min(0.25f)] public float width = 1.12f;
        [Min(0.01f)] public float ballRadius = 0.028575f;
        [Min(0.02f)] public float cornerPocketCut = 0.075f;
        [Min(0.02f)] public float sidePocketMouth = 0.125f;
        [Min(0f)] public float jawLength = 0.06f;
        [Min(0.02f)] public float pocketRadius = 0.062f;
        [Min(0.02f)] public float railWidth = 0.1f;

        [Header("Цвета-заглушки")]
        public Color clothColor = new Color(0.09f, 0.42f, 0.33f);
        public Color cushionColor = new Color(0.07f, 0.33f, 0.26f);
        public Color railColor = new Color(0.36f, 0.2f, 0.11f);
        public Color pocketColor = new Color(0.03f, 0.03f, 0.03f);
        public Color floorColor = new Color(0.16f, 0.14f, 0.18f);

        public TableSpec ToSpec() => new TableSpec
        {
            Length = length,
            Width = width,
            BallRadius = ballRadius,
            CornerPocketCut = cornerPocketCut,
            SidePocketMouth = sidePocketMouth,
            JawLength = jawLength,
            PocketRadius = pocketRadius,
            RailWidth = railWidth,
        };

        public static TableConfig LoadOrDefault()
        {
            var config = Resources.Load<TableConfig>(ResourcePath);
            return config != null ? config : CreateInstance<TableConfig>();
        }

        private void OnValidate()
        {
            string error = ToSpec().Validate();
            if (error != null) Debug.LogWarning($"TableConfig: {error}", this);
        }
    }
}
