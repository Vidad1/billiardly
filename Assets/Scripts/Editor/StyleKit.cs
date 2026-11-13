using System.IO;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Палитра и материалы в духе How to Fish: мягкие, чуть приглушённые цвета, почти матовые поверхности.
    /// Материалы сохраняются в Assets/Materials и дальше редактируются как обычные ассеты.
    /// </summary>
    public static class StyleKit
    {
        public const string MaterialsDir = "Assets/Materials";

        public static readonly Color Cloth = Hex("3C8A6E");
        public static readonly Color CushionCloth = Hex("327560");
        public static readonly Color Wood = Hex("8C5A3A");
        public static readonly Color WoodDark = Hex("5E3A28");
        public static readonly Color Pocket = Hex("2A2630");
        public static readonly Color Brass = Hex("D9B45A");
        public static readonly Color Floor = Hex("C7A07A");
        public static readonly Color Wall = Hex("E8D7B9");
        public static readonly Color WallTrim = Hex("A8734E");
        public static readonly Color CueShaft = Hex("EBD6AA");
        public static readonly Color CueButt = Hex("3B2C3E");
        public static readonly Color CueTip = Hex("4C7BC9");
        public static readonly Color AccentDefault = Hex("F07A2A");

        public static readonly Color SunColor = Hex("FFF0D8");
        public static readonly Color AmbientSky = Hex("A9C9E8");
        public static readonly Color AmbientEquator = Hex("D8C8AE");
        public static readonly Color AmbientGround = Hex("6E5C4C");
        public static readonly Color Fog = Hex("B4CDE3");

        /// <summary>Цвета шаров 0–8 (9–15 — те же, что 1–7, но с полосой).</summary>
        public static readonly Color[] BallColors =
        {
            Hex("F5F1E6"), Hex("F2C230"), Hex("2F5FBF"), Hex("D8402F"), Hex("6E3FA0"),
            Hex("F07A2A"), Hex("2F8A55"), Hex("8A2E35"), Hex("26232B"),
        };

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.magenta;

        public static Material GetOrCreate(string name, Color color, float smoothness = 0.15f, Texture2D map = null)
        {
            Directory.CreateDirectory(MaterialsDir);
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (map != null) mat.SetTexture("_BaseMap", map);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
