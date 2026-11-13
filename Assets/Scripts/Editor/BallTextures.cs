using System.IO;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Генерирует текстуры шаров (развёртка «долгота × широта»): сплошные 1–8, полосатые 9–15,
    /// белые круги с номером спереди и сзади. Цифры берутся из системного шрифта через атлас шрифта Unity.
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
                Color c = stripe ? (Mathf.Abs(lat) < 34f ? baseColor : white) : baseColor;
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
                    float u = Vector3.Dot(q, right) / (scale * aspect) + 0.5f;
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

    /// <summary>Рендер цифр в чёрно-белую маску через динамический шрифт Unity (только в редакторе).</summary>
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

        private const int FontSize = 96;

        public static Bitmap Render(string text)
        {
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Arial Rounded MT Bold", "Arial Black", "Arial" }, FontSize);
            if (font == null) return null;
            font.RequestCharactersInTexture(text, FontSize, FontStyle.Bold);
            var atlas = ReadableAtlas(font);
            if (atlas == null) return null;

            int width = 0, minY = int.MaxValue, maxY = int.MinValue;
            foreach (char ch in text)
            {
                font.GetCharacterInfo(ch, out var ci, FontSize, FontStyle.Bold);
                width += ci.advance;
                minY = Mathf.Min(minY, ci.minY);
                maxY = Mathf.Max(maxY, ci.maxY);
            }

            int pad = 4;
            var bmp = new Bitmap { Width = width + pad * 2, Height = maxY - minY + pad * 2 };
            bmp.Alpha = new float[bmp.Width * bmp.Height];
            int penX = pad;
            foreach (char ch in text)
            {
                font.GetCharacterInfo(ch, out var ci, FontSize, FontStyle.Bold);
                for (int gy = 0; gy < ci.glyphHeight; gy++)
                for (int gx = 0; gx < ci.glyphWidth; gx++)
                {
                    float s = (gx + 0.5f) / ci.glyphWidth, t = (gy + 0.5f) / ci.glyphHeight;
                    var uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, s), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, s), t);
                    // Атлас после копирования через RenderTexture читается перевёрнутым по вертикали.
                    float a = atlas.GetPixelBilinear(uv.x, 1f - uv.y).a;
                    int bx = penX + ci.minX + gx, by = pad + (ci.minY - minY) + gy;
                    if (bx >= 0 && bx < bmp.Width && by >= 0 && by < bmp.Height) bmp.Alpha[by * bmp.Width + bx] = a;
                }

                penX += ci.advance;
            }

            Object.DestroyImmediate(atlas);
            return bmp;
        }

        private static Texture2D ReadableAtlas(Font font)
        {
            var src = font.material != null ? font.material.mainTexture : null;
            if (src == null) return null;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
            tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }
    }
}
