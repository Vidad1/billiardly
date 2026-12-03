using System;
using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// Card icons drawn by code (no files): simple shapes with a dark outline in a cartoon style.
    /// Each shape is a "distance field" (negative — inside); they are combined into a 128×128 texture.
    /// </summary>
    public static class CardIcons
    {
        private const int Size = 128;
        private const float Outline = 0.045f;

        private static readonly Dictionary<CardId, Texture2D> Cache = new Dictionary<CardId, Texture2D>();

        private static readonly Color White = new Color(1f, 0.98f, 0.94f);
        private static readonly Color Red = new Color(0.95f, 0.27f, 0.25f);
        private static readonly Color Green = new Color(0.72f, 0.97f, 0.42f);
        private static readonly Color Yellow = new Color(1f, 0.8f, 0.28f);
        private static readonly Color Blue = new Color(0.6f, 0.82f, 1f);
        private static readonly Color Brick = new Color(0.86f, 0.43f, 0.3f);
        private static readonly Color Steel = new Color(0.82f, 0.84f, 0.88f);

        private delegate float Sdf(Vector2 p);

        private readonly struct Layer
        {
            public readonly Sdf Shape;
            public readonly Color Color;

            public Layer(Sdf shape, Color color)
            {
                Shape = shape;
                Color = color;
            }
        }

        public static Texture2D Get(CardId id)
        {
            if (Cache.TryGetValue(id, out var tex) && tex != null) return tex;
            tex = Render(Layers(id));
            tex.name = "CardIcon_" + id;
            Cache[id] = tex;
            return tex;
        }

        // ------------------------------------------------------------------ drawings

        private static List<Layer> Layers(CardId id)
        {
            var l = new List<Layer>();
            switch (id)
            {
                case CardId.LongSight:
                    Crosshair(l, White);
                    break;

                case CardId.BlindAim:
                    Crosshair(l, White);
                    l.Add(new Layer(Capsule(0.16f, 0.16f, 0.84f, 0.84f, 0.11f), Red));
                    break;

                case CardId.ExtraTime:
                    Clock(l);
                    l.Add(new Layer(Union(Capsule(0.8f, 0.66f, 0.8f, 0.94f, 0.1f), Capsule(0.66f, 0.8f, 0.94f, 0.8f, 0.1f)), Green));
                    break;

                case CardId.HurryUp:
                    Clock(l);
                    l.Add(new Layer(Capsule(0.64f, 0.8f, 0.94f, 0.8f, 0.11f), Yellow));
                    break;

                case CardId.SafetyNet:
                    var shield = Polygon(0.5f, 0.93f, 0.85f, 0.8f, 0.83f, 0.46f, 0.72f, 0.25f, 0.5f, 0.07f, 0.28f, 0.25f, 0.17f, 0.46f, 0.15f, 0.8f);
                    l.Add(new Layer(shield, White));
                    l.Add(new Layer(Polygon(0.5f, 0.8f, 0.72f, 0.72f, 0.7f, 0.47f, 0.62f, 0.32f, 0.5f, 0.21f), Blue));
                    break;

                case CardId.MagnetPockets:
                {
                    // horseshoe: the lower half of a ring + two legs, light tips
                    Sdf arc = p => Mathf.Max(Ring(0.5f, 0.46f, 0.22f, 0.15f)(p), p.y - 0.46f);
                    var body = Union(arc, Box(0.28f, 0.6f, 0.075f, 0.15f), Box(0.72f, 0.6f, 0.075f, 0.15f));
                    l.Add(new Layer(body, Red));
                    l.Add(new Layer(Union(Box(0.28f, 0.8f, 0.075f, 0.07f), Box(0.72f, 0.8f, 0.075f, 0.07f)), Steel));
                    break;
                }

                case CardId.DoublePoints:
                {
                    var x = Union(Capsule(0.12f, 0.34f, 0.4f, 0.66f, 0.1f), Capsule(0.12f, 0.66f, 0.4f, 0.34f, 0.1f));
                    var ring2 = Ring(0.67f, 0.6f, 0.13f, 0.1f);
                    // upper arc of the "2": a ring without the lower-left quarter and without the bottom
                    Sdf top = p => Mathf.Max(ring2(p), Mathf.Max(-Mathf.Max(p.x - 0.67f, p.y - 0.6f), 0.54f - p.y));
                    var two = Union(top, Capsule(0.79f, 0.56f, 0.55f, 0.3f, 0.1f), Capsule(0.55f, 0.3f, 0.85f, 0.3f, 0.1f));
                    l.Add(new Layer(Union(x, two), Yellow));
                    break;
                }

                case CardId.WeakArm:
                {
                    // an arm "showing off a bicep", but there's barely any bicep: a thin arm, a tiny muscle, a fist; a drop of sweat
                    var arm = Union(Circle(0.14f, 0.36f, 0.08f), Capsule(0.14f, 0.36f, 0.5f, 0.36f, 0.11f),
                        Capsule(0.5f, 0.36f, 0.6f, 0.66f, 0.1f), Circle(0.62f, 0.74f, 0.095f), Circle(0.33f, 0.43f, 0.045f));
                    l.Add(new Layer(arm, White));
                    l.Add(new Layer(Union(Circle(0.84f, 0.5f, 0.055f), Polygon(0.84f, 0.66f, 0.79f, 0.51f, 0.89f, 0.51f)), Blue));
                    break;
                }

                case CardId.ShakyHands:
                    for (int row = 0; row < 3; row++)
                    {
                        float y = 0.3f + row * 0.2f;
                        Sdf wave = null;
                        for (float x = 0.14f; x < 0.84f; x += 0.07f)
                        {
                            float y0 = y + 0.06f * Mathf.Sin(x * 4f * Mathf.PI), y1 = y + 0.06f * Mathf.Sin((x + 0.07f) * 4f * Mathf.PI);
                            var seg = Capsule(x, y0, x + 0.07f, y1, 0.075f);
                            wave = wave == null ? seg : Union(wave, seg);
                        }

                        l.Add(new Layer(wave, White));
                    }

                    break;

                case CardId.SkipTurn:
                    l.Add(new Layer(Union(Polygon(0.16f, 0.26f, 0.16f, 0.74f, 0.46f, 0.5f), Polygon(0.44f, 0.26f, 0.44f, 0.74f, 0.74f, 0.5f),
                        Box(0.8f, 0.5f, 0.045f, 0.24f)), White));
                    break;

                case CardId.BrickWall:
                {
                    Sdf bricks = null;
                    void Add(float x0, float x1, float y0, float y1)
                    {
                        var b = Box((x0 + x1) / 2f, (y0 + y1) / 2f, (x1 - x0) / 2f, (y1 - y0) / 2f, 0.015f);
                        bricks = bricks == null ? b : Union(bricks, b);
                    }

                    foreach (float y in new[] { 0.2f, 0.58f })
                    {
                        Add(0.1f, 0.36f, y, y + 0.16f);
                        Add(0.39f, 0.61f, y, y + 0.16f);
                        Add(0.64f, 0.9f, y, y + 0.16f);
                    }

                    Add(0.1f, 0.22f, 0.39f, 0.55f);
                    Add(0.25f, 0.48f, 0.39f, 0.55f);
                    Add(0.52f, 0.75f, 0.39f, 0.55f);
                    Add(0.78f, 0.9f, 0.39f, 0.55f);
                    l.Add(new Layer(bricks, Brick));
                    break;
                }

                case CardId.Trajectory:
                {
                    // a ball and a dashed path to the upper right ending in an arrow head
                    l.Add(new Layer(Circle(0.27f, 0.27f, 0.14f), White));
                    Sdf dashes = null;
                    for (int i = 0; i < 4; i++)
                    {
                        float t0 = 0.42f + i * 0.11f;
                        var seg = Capsule(t0, t0, t0 + 0.06f, t0 + 0.06f, 0.07f);
                        dashes = dashes == null ? seg : Union(dashes, seg);
                    }

                    l.Add(new Layer(Union(dashes, Polygon(0.92f, 0.92f, 0.66f, 0.86f, 0.86f, 0.66f)), Blue));
                    break;
                }

                case CardId.BigPockets:
                    l.Add(new Layer(Circle(0.5f, 0.5f, 0.2f), new Color(0.16f, 0.15f, 0.18f)));
                    Arrows(l, 0.3f, 0.44f, outward: true, Green);
                    break;

                case CardId.TinyPockets:
                    l.Add(new Layer(Circle(0.5f, 0.5f, 0.12f), new Color(0.16f, 0.15f, 0.18f)));
                    Arrows(l, 0.22f, 0.42f, outward: false, Red);
                    break;

                case CardId.SteadyHands:
                    // calm straight lines (Shaky Hands has waves) and a check mark
                    for (int row = 0; row < 3; row++)
                    {
                        float y = 0.28f + row * 0.18f;
                        l.Add(new Layer(Capsule(0.12f, y, 0.62f, y, 0.075f), White));
                    }

                    l.Add(new Layer(Union(Capsule(0.62f, 0.62f, 0.72f, 0.5f, 0.1f), Capsule(0.72f, 0.5f, 0.9f, 0.82f, 0.1f)), Green));
                    break;

                case CardId.BallInHand:
                {
                    // a cupped palm (the lower half of a ring) holding the cue ball
                    var skin = new Color(1f, 0.82f, 0.62f);
                    Sdf cup = p => Mathf.Max(Ring(0.5f, 0.52f, 0.33f, 0.13f)(p), p.y - 0.48f);
                    l.Add(new Layer(Union(cup, Circle(0.18f, 0.5f, 0.075f), Circle(0.82f, 0.5f, 0.075f)), skin));
                    l.Add(new Layer(Circle(0.5f, 0.55f, 0.17f), White));
                    break;
                }

                case CardId.Steal:
                    // a card pulled away by an arrow
                    l.Add(new Layer(Box(0.34f, 0.5f, 0.17f, 0.25f, 0.04f), White));
                    l.Add(new Layer(Box(0.34f, 0.5f, 0.09f, 0.15f, 0.03f), Red));
                    l.Add(new Layer(Union(Capsule(0.5f, 0.5f, 0.8f, 0.5f, 0.1f), Polygon(0.95f, 0.5f, 0.76f, 0.66f, 0.76f, 0.34f)), Yellow));
                    break;

                case CardId.Fog:
                {
                    var grey = new Color(0.78f, 0.8f, 0.85f);
                    l.Add(new Layer(Union(Circle(0.34f, 0.58f, 0.15f), Circle(0.54f, 0.66f, 0.19f), Circle(0.72f, 0.55f, 0.13f),
                        Box(0.53f, 0.49f, 0.25f, 0.07f, 0.06f)), White));
                    l.Add(new Layer(Union(Capsule(0.18f, 0.3f, 0.7f, 0.3f, 0.07f), Capsule(0.34f, 0.16f, 0.86f, 0.16f, 0.07f)), grey));
                    break;
                }

                case CardId.MouseInverse:
                {
                    // a computer mouse and a "back" arrow under it
                    l.Add(new Layer(Box(0.5f, 0.6f, 0.17f, 0.25f, 0.16f), White));
                    l.Add(new Layer(Capsule(0.5f, 0.66f, 0.5f, 0.78f, 0.05f), Gui.Ink));
                    Sdf arc = p => Mathf.Max(Ring(0.5f, 0.3f, 0.3f, 0.09f)(p), p.y - 0.22f);
                    l.Add(new Layer(Union(arc, Polygon(0.12f, 0.36f, 0.08f, 0.14f, 0.3f, 0.22f)), Red));
                    break;
                }

                case CardId.BadAngle:
                    // the table from above and two walls across its upper corners
                    l.Add(new Layer(Box(0.5f, 0.45f, 0.36f, 0.22f, 0.05f), new Color(0.35f, 0.7f, 0.45f)));
                    l.Add(new Layer(Union(Capsule(0.05f, 0.62f, 0.25f, 0.88f, 0.1f), Capsule(0.95f, 0.62f, 0.75f, 0.88f, 0.1f)), Brick));
                    break;
            }

            return l;
        }

        /// <summary>Four diagonal arrows around the center: outward (grow) or inward (shrink).</summary>
        private static void Arrows(List<Layer> l, float near, float far, bool outward, Color c)
        {
            Sdf all = null;
            foreach (var (dx, dy) in new[] { (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
            {
                var d = new Vector2(dx, dy).normalized;
                var a = new Vector2(0.5f, 0.5f) + d * near;
                var b = new Vector2(0.5f, 0.5f) + d * far;
                var tip = outward ? b : a;
                var back = tip - (outward ? d : -d) * 0.11f;
                var side = new Vector2(-d.y, d.x) * 0.08f;
                var shaft = Capsule(a.x, a.y, b.x, b.y, 0.075f);
                var head = Polygon(tip.x + (outward ? d.x : -d.x) * 0.03f, tip.y + (outward ? d.y : -d.y) * 0.03f,
                    back.x + side.x, back.y + side.y, back.x - side.x, back.y - side.y);
                var arrow = Union(shaft, head);
                all = all == null ? arrow : Union(all, arrow);
            }

            l.Add(new Layer(all, c));
        }

        private static void Crosshair(List<Layer> l, Color c)
        {
            var shape = Union(Ring(0.5f, 0.5f, 0.27f, 0.075f),
                Capsule(0.5f, 0.07f, 0.5f, 0.3f, 0.075f), Capsule(0.5f, 0.7f, 0.5f, 0.93f, 0.075f),
                Capsule(0.07f, 0.5f, 0.3f, 0.5f, 0.075f), Capsule(0.7f, 0.5f, 0.93f, 0.5f, 0.075f),
                Circle(0.5f, 0.5f, 0.055f));
            l.Add(new Layer(shape, c));
        }

        private static void Clock(List<Layer> l)
        {
            l.Add(new Layer(Circle(0.44f, 0.46f, 0.3f), White));
            l.Add(new Layer(Union(Ring(0.44f, 0.46f, 0.3f, 0.07f), Capsule(0.44f, 0.46f, 0.44f, 0.66f, 0.06f), Capsule(0.44f, 0.46f, 0.58f, 0.4f, 0.06f)),
                Gui.Ink));
        }

        // ------------------------------------------------------------------ distance fields (coordinates 0..1, y up)

        private static Sdf Circle(float cx, float cy, float r) => p => Vector2.Distance(p, new Vector2(cx, cy)) - r;

        private static Sdf Ring(float cx, float cy, float r, float w) => p => Mathf.Abs(Vector2.Distance(p, new Vector2(cx, cy)) - r) - w / 2f;

        private static Sdf Capsule(float ax, float ay, float bx, float by, float w)
        {
            var a = new Vector2(ax, ay);
            var ab = new Vector2(bx, by) - a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-8f);
            return p =>
            {
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                return Vector2.Distance(p, a + ab * t) - w / 2f;
            };
        }

        private static Sdf Box(float cx, float cy, float hx, float hy, float radius = 0f) => p =>
        {
            float qx = Mathf.Abs(p.x - cx) - hx + radius, qy = Mathf.Abs(p.y - cy) - hy + radius;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        };

        /// <summary>Polygon from points (x0, y0, x1, y1, …).</summary>
        private static Sdf Polygon(params float[] xy)
        {
            int n = xy.Length / 2;
            var v = new Vector2[n];
            for (int i = 0; i < n; i++) v[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return p =>
            {
                float d = (p - v[0]).sqrMagnitude, s = 1f;
                for (int i = 0, j = n - 1; i < n; j = i, i++)
                {
                    var e = v[j] - v[i];
                    var w = p - v[i];
                    var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude);
                    d = Mathf.Min(d, b.sqrMagnitude);
                    bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                    if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
                }

                return s * Mathf.Sqrt(d);
            };
        }

        private static Sdf Union(params Sdf[] shapes) => p =>
        {
            float d = float.MaxValue;
            foreach (var s in shapes) d = Mathf.Min(d, s(p));
            return d;
        };

        // ------------------------------------------------------------------ building the texture

        private static Texture2D Render(List<Layer> layers)
        {
            var pixels = new Color32[Size * Size];
            float px = 1f / Size;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2((x + 0.5f) * px, (y + 0.5f) * px);
                float union = float.MaxValue;
                var ds = new float[layers.Count];
                for (int i = 0; i < layers.Count; i++)
                {
                    ds[i] = layers[i].Shape(p);
                    union = Mathf.Min(union, ds[i]);
                }

                // the outline is shared by all shapes, then the shapes in order
                float a = Coverage(union - Outline, px);
                var c = new Color(Gui.Ink.r, Gui.Ink.g, Gui.Ink.b, a);
                for (int i = 0; i < layers.Count; i++)
                {
                    float k = Coverage(ds[i], px);
                    c = new Color(
                        Mathf.Lerp(c.r, layers[i].Color.r, k),
                        Mathf.Lerp(c.g, layers[i].Color.g, k),
                        Mathf.Lerp(c.b, layers[i].Color.b, k),
                        Mathf.Max(c.a, k));
                }

                pixels[y * Size + x] = c;
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static float Coverage(float d, float px) => Mathf.Clamp01(0.5f - d / px);
    }
}
