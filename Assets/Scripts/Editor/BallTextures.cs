using System.IO;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Генерирует текстуры шаров (развёртка «долгота × широта»): сплошные 1–8, полосатые 9–15,
    /// белые круги с номером спереди и сзади. Цифры рисуются собственным штриховым шрифтом (DigitStamp).
    /// Результат — обычные PNG в Assets/Textures/Balls, их можно перерисовать вручную.
    /// </summary>
    public static class BallTextures
    {
        public const string Dir = "Assets/Textures/Balls";
        private const int W = 1024, H = 512;
        private static readonly Color Ink = StyleKit.Hex("26232B");

        public static Texture2D GetOrCreate(int number)
        {
            Directory.CreateDirectory(Dir);
            string path = $"{Dir}/Ball_{number:00}.png";
            if (!File.Exists(path))
            {
                File.WriteAllBytes(path, Generate(number).EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Texture2D Generate(int number)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var baseColor = StyleKit.BallColors[number <= 8 ? number : number - 8];
            bool stripe = number >= 9;
            var white = StyleKit.BallColors[0];

            var pixels = new Color[W * H];
            for (int y = 0; y < H; y++)
            {
                float lat = (y + 0.5f) / H * 180f - 90f; // −90 низ … +90 верх
                // Полоса шире стандартной: камера смотрит сверху, и узкая полоса делает шар похожим на биток.
                Color c = stripe ? (Mathf.Abs(lat) < 62f ? baseColor : white) : baseColor;
                for (int x = 0; x < W; x++) pixels[y * W + x] = c;
            }

            if (number > 0)
            {
                // Два круга с номером: спереди и сзади (долготы 90° и 270°).
                foreach (float lon in new[] { 90f, 270f })
                    StampCircle(pixels, lon, 0f, 21f, white);
                var digits = DigitStamp.Render(number.ToString());
                if (digits != null)
                    foreach (float lon in new[] { 90f, 270f })
                        StampDigits(pixels, digits, lon, 0f, 26f);
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>Круг на сфере (угловой радиус в градусах) — в развёртке это растянутый по долготе круг.</summary>
        private static void StampCircle(Color[] px, float lon0, float lat0, float radiusDeg, Color color)
        {
            var center = Dir3(lon0, lat0);
            float cosR = Mathf.Cos(radiusDeg * Mathf.Deg2Rad);
            float edge = 0.0015f;
            for (int y = 0; y < H; y++)
            {
                float lat = (y + 0.5f) / H * 180f - 90f;
                if (Mathf.Abs(lat - lat0) > radiusDeg + 2f) continue;
                for (int x = 0; x < W; x++)
                {
                    float lon = (x + 0.5f) / W * 360f;
                    float d = Vector3.Dot(Dir3(lon, lat), center);
                    float a = Mathf.Clamp01((d - cosR) / edge);
                    if (a > 0f) px[y * W + x] = Color.Lerp(px[y * W + x], color, a);
                }
            }
        }

        /// <summary>Номер, «натянутый» на сферу вокруг точки: проекция из касательной плоскости.</summary>
        private static void StampDigits(Color[] px, DigitStamp.Bitmap digits, float lon0, float lat0, float heightDeg)
        {
            var n = Dir3(lon0, lat0);
            var up = Vector3.up;
            var right = Vector3.Cross(up, n).normalized;
            float scale = Mathf.Tan(heightDeg * 0.5f * Mathf.Deg2Rad) * 2f; // высота текста в касательной плоскости
            float aspect = (float)digits.Width / digits.Height;

            for (int y = 0; y < H; y++)
            {
                float lat = (y + 0.5f) / H * 180f - 90f;
                if (Mathf.Abs(lat - lat0) > heightDeg) continue;
                for (int x = 0; x < W; x++)
                {
                    float lon = (x + 0.5f) / W * 360f;
                    var p = Dir3(lon, lat);
                    float dn = Vector3.Dot(p, n);
                    if (dn < 0.5f) continue;
                    var q = p / dn; // точка на касательной плоскости
                    float u = 0.5f - Vector3.Dot(q, right) / (scale * aspect); // без зеркального отражения
                    float v = Vector3.Dot(q, up) / scale + 0.5f;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                    float a = digits.Sample(u, v);
                    if (a > 0f) px[y * W + x] = Color.Lerp(px[y * W + x], Ink, a);
                }
            }
        }

        /// <summary>Единичный вектор по долготе/широте в той же развёртке, что у сферы Unity/Blender.</summary>
        private static Vector3 Dir3(float lonDeg, float latDeg)
        {
            float lon = lonDeg * Mathf.Deg2Rad, lat = latDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
        }
    }

    /// <summary>
    /// Цифры для шаров: собственный «штриховой» шрифт (ломаные с круглыми концами).
    /// Не зависит от системных шрифтов и всегда рисуется одинаково.
    /// </summary>
    public static class DigitStamp
    {
        public sealed class Bitmap
        {
            public int Width, Height;
            public float[] Alpha;

            public float Sample(float u, float v)
            {
                float fx = u * (Width - 1), fy = v * (Height - 1);
                int x0 = Mathf.Clamp((int)fx, 0, Width - 1), y0 = Mathf.Clamp((int)fy, 0, Height - 1);
                int x1 = Mathf.Min(x0 + 1, Width - 1), y1 = Mathf.Min(y0 + 1, Height - 1);
                float tx = fx - x0, ty = fy - y0;
                float a = Mathf.Lerp(Alpha[y0 * Width + x0], Alpha[y0 * Width + x1], tx);
                float b = Mathf.Lerp(Alpha[y1 * Width + x0], Alpha[y1 * Width + x1], tx);
                return Mathf.Lerp(a, b, ty);
            }
        }

        // Цифра в клетке x 0..1, y 0..1.6 (y вверх); каждая цифра — набор ломаных.
        private static readonly Vector2[][][] Glyphs =
        {
            new[] { P(0.5f, 1.55f, 0.15f, 1.3f, 0.15f, 0.3f, 0.5f, 0.05f, 0.85f, 0.3f, 0.85f, 1.3f, 0.5f, 1.55f) },
            new[] { P(0.22f, 1.2f, 0.55f, 1.55f, 0.55f, 0.05f) },
            new[] { P(0.15f, 1.25f, 0.35f, 1.52f, 0.68f, 1.52f, 0.86f, 1.25f, 0.8f, 0.92f, 0.15f, 0.05f, 0.9f, 0.05f) },
            new[] { P(0.15f, 1.5f, 0.82f, 1.5f, 0.45f, 0.92f, 0.78f, 0.78f, 0.87f, 0.38f, 0.6f, 0.06f, 0.15f, 0.15f) },
            new[] { P(0.66f, 0.05f, 0.66f, 1.55f, 0.12f, 0.5f, 0.92f, 0.5f) },
            new[] { P(0.84f, 1.52f, 0.22f, 1.52f, 0.16f, 0.9f, 0.58f, 0.96f, 0.86f, 0.62f, 0.76f, 0.16f, 0.45f, 0.05f, 0.14f, 0.16f) },
            new[] { P(0.78f, 1.5f, 0.42f, 1.42f, 0.16f, 0.92f, 0.15f, 0.36f, 0.46f, 0.05f, 0.82f, 0.26f, 0.82f, 0.7f, 0.46f, 0.86f, 0.15f, 0.68f) },
            new[] { P(0.12f, 1.52f, 0.88f, 1.52f, 0.36f, 0.05f) },
            new[]
            {
                P(0.5f, 1.55f, 0.2f, 1.36f, 0.24f, 1.0f, 0.5f, 0.88f, 0.76f, 1.0f, 0.8f, 1.36f, 0.5f, 1.55f),
                P(0.5f, 0.88f, 0.15f, 0.64f, 0.18f, 0.24f, 0.5f, 0.05f, 0.82f, 0.24f, 0.85f, 0.64f, 0.5f, 0.88f),
            },
            new[] { P(0.22f, 0.1f, 0.58f, 0.18f, 0.84f, 0.68f, 0.85f, 1.24f, 0.54f, 1.55f, 0.18f, 1.34f, 0.18f, 0.9f, 0.54f, 0.74f, 0.85f, 0.92f) },
        };

        private static Vector2[] P(params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return pts;
        }

        private const int PixelsPerUnit = 64;
        private const float Stroke = 0.14f, Advance = 1.05f, Pad = 0.2f;

        public static Bitmap Render(string text)
        {
            float widthUnits = text.Length * Advance - (Advance - 1f) + Pad * 2, heightUnits = 1.6f + Pad * 2;
            var bmp = new Bitmap { Width = Mathf.CeilToInt(widthUnits * PixelsPerUnit), Height = Mathf.CeilToInt(heightUnits * PixelsPerUnit) };
            bmp.Alpha = new float[bmp.Width * bmp.Height];
            float aa = 1.5f / PixelsPerUnit;

            for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = new Vector2((x + 0.5f) / PixelsPerUnit - Pad, (y + 0.5f) / PixelsPerUnit - Pad);
                float best = float.MaxValue;
                for (int c = 0; c < text.Length; c++)
                {
                    int digit = text[c] - '0';
                    if (digit < 0 || digit > 9) continue;
                    var offset = new Vector2(c * Advance, 0f);
                    foreach (var line in Glyphs[digit])
                        for (int i = 0; i + 1 < line.Length; i++)
                            best = Mathf.Min(best, DistanceToSegment(p, line[i] + offset, line[i + 1] + offset));
                }

                bmp.Alpha[y * bmp.Width + x] = Mathf.Clamp01((Stroke - best) / aa + 0.5f);
            }

            return bmp;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
