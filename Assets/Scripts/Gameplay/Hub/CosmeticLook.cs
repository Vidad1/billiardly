using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// How cosmetics look in Unity: color, special finishes (gold, chrome, neon) and shirt patterns
    /// (stripes, Hawaiian, tuxedo) — the patterns are drawn by code into small textures.
    /// </summary>
    public static class CosmeticLook
    {
        private static readonly Dictionary<string, Texture2D> Patterns = new Dictionary<string, Texture2D>();

        public static Color ColorOf(CosmeticItem item, Color fallback)
        {
            if (item?.Color == null) return fallback;
            return ColorUtility.TryParseHtmlString("#" + item.Color, out var c) ? c : fallback;
        }

        /// <summary>Material properties for an item (color, metal, glow, pattern).</summary>
        public static MaterialPropertyBlock Block(CosmeticItem item, Color? fallback = null)
        {
            var b = new MaterialPropertyBlock();
            var color = ColorOf(item, fallback ?? Color.white);
            b.SetColor("_BaseColor", color);
            b.SetColor("_Color", color);
            switch (item?.Special)
            {
                case "gold":
                    b.SetFloat("_Metallic", 1f);
                    b.SetFloat("_Smoothness", 0.75f);
                    break;
                case "chrome":
                    b.SetFloat("_Metallic", 1f);
                    b.SetFloat("_Smoothness", 0.92f);
                    break;
                case "neon":
                    b.SetColor("_EmissionColor", color * 2.5f);
                    break;
                case "glow": // lava: the skin glows a little by itself
                    b.SetColor("_EmissionColor", color * 0.55f);
                    break;
                case "stripes":
                case "hawaii":
                case "tuxedo":
                case "plaid":
                case "camo":
                    b.SetTexture("_BaseMap", Pattern(item.Special));
                    break;
            }

            return b;
        }

        /// <summary>Shirt pattern. U — around the body (the chest is at 0.75: the character faces −Y in Blender), V — bottom to top.</summary>
        public static Texture2D Pattern(string kind)
        {
            if (Patterns.TryGetValue(kind, out var tex) && tex != null) return tex;
            const int w = 128, h = 128;
            tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Shirt_" + kind };
            var rng = new System.Random(kind.GetHashCode());
            var navy = new Color(0.17f, 0.25f, 0.45f);
            var white = new Color(0.96f, 0.95f, 0.92f);
            var dots = new List<(Vector2 p, float r, Color c)>();
            if (kind == "hawaii")
            {
                Color[] flower = { new Color(0.98f, 0.45f, 0.55f), new Color(1f, 0.85f, 0.3f), new Color(0.98f, 0.98f, 0.95f) };
                for (int i = 0; i < 26; i++)
                    dots.Add((new Vector2((float)rng.NextDouble(), (float)rng.NextDouble()), 0.035f + 0.03f * (float)rng.NextDouble(), flower[rng.Next(3)]));
            }

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                Color c;
                switch (kind)
                {
                    case "stripes":
                        c = Mathf.Repeat(v * 9f, 1f) < 0.5f ? white : navy;
                        break;
                    case "hawaii":
                        c = new Color(0.16f, 0.62f, 0.62f);
                        foreach (var d in dots)
                        {
                            var dd = new Vector2(Mathf.Abs(u - d.p.x), Mathf.Abs(v - d.p.y));
                            dd.x = Mathf.Min(dd.x, 1f - dd.x);
                            dd.y = Mathf.Min(dd.y, 1f - dd.y);
                            float ang = Mathf.Atan2(dd.y, dd.x);
                            float petal = d.r * (0.65f + 0.35f * Mathf.Abs(Mathf.Cos(ang * 2.5f)));
                            if (dd.magnitude < petal) c = dd.magnitude < d.r * 0.3f ? new Color(1f, 0.8f, 0.2f) : d.c;
                        }

                        break;
                    case "plaid": // lumberjack check: red with black stripes
                    {
                        bool bu = Mathf.Repeat(u * 8f, 1f) < 0.38f, bv = Mathf.Repeat(v * 6f, 1f) < 0.38f;
                        c = bu && bv ? new Color(0.12f, 0.08f, 0.09f) : bu || bv ? new Color(0.45f, 0.1f, 0.1f) : new Color(0.78f, 0.17f, 0.15f);
                        if (Mathf.Repeat(u * 8f + 0.5f, 1f) < 0.05f || Mathf.Repeat(v * 6f + 0.5f, 1f) < 0.05f) c = Color.Lerp(c, new Color(0.95f, 0.85f, 0.4f), 0.6f);
                        break;
                    }
                    case "camo": // patches of three shades of green and brown (seamless around)
                    {
                        float n1 = Mathf.PerlinNoise(Mathf.Sin(u * 2f * Mathf.PI) * 2.2f + 10f, Mathf.Cos(u * 2f * Mathf.PI) * 2.2f + v * 3.5f);
                        float n2 = Mathf.PerlinNoise(Mathf.Sin(u * 2f * Mathf.PI) * 3.1f + 40f, Mathf.Cos(u * 2f * Mathf.PI) * 3.1f + v * 5f + 7f);
                        c = n1 > 0.58f ? new Color(0.25f, 0.2f, 0.13f) : n2 > 0.55f ? new Color(0.2f, 0.33f, 0.16f) : n1 < 0.38f ? new Color(0.55f, 0.52f, 0.36f) : new Color(0.37f, 0.45f, 0.25f);
                        break;
                    }
                    default: // tuxedo: black jacket, white shirt front, bow tie
                        float front = Mathf.Abs(Mathf.DeltaAngle(u * 360f, 270f)) / 360f; // 0 — center of the chest (the face looks along −Y: u = 0.75)
                        float shirtWidth = Mathf.Lerp(0.02f, 0.07f, v);
                        c = front < shirtWidth ? white : new Color(0.12f, 0.11f, 0.14f);
                        if (front < 0.035f && Mathf.Abs(v - 0.88f) < 0.035f) c = new Color(0.75f, 0.12f, 0.18f);
                        if (front < 0.004f && v < 0.78f && Mathf.Repeat(v * 12f, 1f) < 0.25f) c = new Color(0.15f, 0.15f, 0.18f);
                        break;
                }

                tex.SetPixel(x, y, c);
            }

            tex.Apply();
            Patterns[kind] = tex;
            return tex;
        }
    }
}
