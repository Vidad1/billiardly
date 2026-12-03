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
                    // a thin arm trying to flex: a tiny bicep, a small fist, a drop of sweat
                    Arm(l, strong: false);
                    l.Add(new Layer(Union(Circle(0.3f, 0.6f, 0.05f), Polygon(0.3f, 0.75f, 0.255f, 0.6f, 0.345f, 0.6f)), Blue));
                    break;

                case CardId.ShakyHands:
                {
                    // an open palm and soft wavy tremor lines around it, each at its own angle
                    Palm(l);
                    Sdf tremor = null;
                    foreach (var (x, y, deg) in new[] { (0.12f, 0.5f, 95f), (0.88f, 0.5f, 85f), (0.24f, 0.86f, 30f), (0.77f, 0.86f, 150f) })
                    {
                        var z = Wave(x, y, deg, 0.24f, 0.028f, 1.5f);
                        tremor = tremor == null ? z : Union(tremor, z);
                    }

                    l.Add(new Layer(tremor, White));
                    break;
                }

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
                    // the aim line goes at an angle to a ball; a second line shows where that ball goes — to the right
                    l.Add(new Layer(Circle(0.17f, 0.2f, 0.1f), White));
                    l.Add(new Layer(Circle(0.5f, 0.56f, 0.11f), Yellow));
                    l.Add(new Layer(Dashes(0.23f, 0.27f, 0.43f, 0.48f, 3), White));
                    l.Add(new Layer(Union(Dashes(0.64f, 0.56f, 0.84f, 0.56f, 3), Polygon(0.95f, 0.56f, 0.84f, 0.65f, 0.84f, 0.47f)), Blue));
                    break;
                }

                case CardId.BigPockets:
                    // a table corner from above: a huge corner pocket, a small ball next to it
                    TableCorner(l, pocket: 0.19f);
                    l.Add(new Layer(Circle(0.36f, 0.36f, 0.07f), White));
                    break;

                case CardId.TinyPockets:
                    // the same corner, but the pocket is smaller than the ball
                    TableCorner(l, pocket: 0.09f);
                    l.Add(new Layer(Circle(0.4f, 0.4f, 0.14f), White));
                    break;

                case CardId.SteadyHands:
                    // the other side of Weak Arm: a strong arm with a big bicep
                    Arm(l, strong: true);
                    break;

                case CardId.BallInHand:
                {
                    // a hand from the side, curled into a "C" (as in a real grip): the index finger in three bent joints arches over
                    // the cue ball, the middle finger peeks out under it, the thumb holds the ball from below; nails and knuckle creases
                    var shade = new Color(0.93f, 0.7f, 0.5f);
                    var nail = new Color(1f, 0.91f, 0.82f);
                    l.Add(new Layer(Circle(0.39f, 0.48f, 0.135f), White));
                    l.Add(new Layer(Union(Capsule(0.69f, 0.54f, 0.62f, 0.67f, 0.1f), Capsule(0.62f, 0.67f, 0.49f, 0.7f, 0.09f),
                        Capsule(0.49f, 0.7f, 0.43f, 0.64f, 0.08f)), shade));                                   // middle finger, behind
                    var hand = Union(
                        Capsule(0.9f, 0.04f, 0.76f, 0.3f, 0.19f),                                           // forearm and wrist
                        Capsule(0.77f, 0.3f, 0.64f, 0.5f, 0.22f), Circle(0.66f, 0.47f, 0.115f),               // back of the hand
                        Capsule(0.63f, 0.56f, 0.53f, 0.76f, 0.105f),                                         // index: first joint
                        Capsule(0.53f, 0.76f, 0.38f, 0.81f, 0.095f),                                         // second joint
                        Capsule(0.38f, 0.81f, 0.29f, 0.72f, 0.085f),                                         // the tip, bent down
                        Capsule(0.62f, 0.37f, 0.47f, 0.27f, 0.11f), Capsule(0.47f, 0.27f, 0.33f, 0.3f, 0.09f)); // thumb
                    l.Add(new Layer(hand, Skin));
                    l.Add(new Layer(Union(Capsule(0.3f, 0.75f, 0.27f, 0.71f, 0.035f), Capsule(0.35f, 0.3f, 0.31f, 0.32f, 0.035f)), nail));
                    l.Add(new Layer(Union(Capsule(0.52f, 0.72f, 0.55f, 0.79f, 0.012f), Capsule(0.39f, 0.77f, 0.4f, 0.84f, 0.012f),
                        Capsule(0.46f, 0.25f, 0.48f, 0.3f, 0.012f)), shade));                                  // knuckle creases
                    break;
                }

                case CardId.Steal:
                {
                    // a thief's balaclava: slits for the eyes and the mouth
                    var mask = new Color(0.26f, 0.25f, 0.29f);
                    Sdf head = p => Mathf.Max(Union(Circle(0.5f, 0.58f, 0.33f), Box(0.5f, 0.32f, 0.27f, 0.2f, 0.12f))(p),
                        -Union(Box(0.5f, 0.6f, 0.24f, 0.075f, 0.06f), Box(0.5f, 0.3f, 0.1f, 0.035f, 0.03f))(p));
                    l.Add(new Layer(head, mask));
                    l.Add(new Layer(Union(Circle(0.39f, 0.6f, 0.055f), Circle(0.61f, 0.6f, 0.055f)), White));
                    l.Add(new Layer(Union(Circle(0.41f, 0.59f, 0.025f), Circle(0.63f, 0.59f, 0.025f)), Gui.Ink));
                    break;
                }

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
                    // a computer mouse and a two-way arrow under it (it turns the other way)
                    l.Add(new Layer(Box(0.5f, 0.64f, 0.14f, 0.21f, 0.13f), White));
                    l.Add(new Layer(Capsule(0.5f, 0.7f, 0.5f, 0.8f, 0.045f), Gui.Ink));
                    Sdf arc = p => Mathf.Max(Ring(0.5f, 0.42f, 0.27f, 0.08f)(p), p.y - 0.36f);
                    l.Add(new Layer(Union(arc, Polygon(0.23f, 0.5f, 0.13f, 0.34f, 0.33f, 0.34f), Polygon(0.77f, 0.5f, 0.67f, 0.34f, 0.87f, 0.34f)), Red));
                    break;
                }

                case CardId.BadAngle:
                {
                    // the table from above (with its six pockets) and two walls across its upper corners
                    l.Add(new Layer(Box(0.5f, 0.45f, 0.36f, 0.22f, 0.05f), new Color(0.35f, 0.7f, 0.45f)));
                    var dark = new Color(0.16f, 0.15f, 0.18f);
                    l.Add(new Layer(Union(Circle(0.16f, 0.25f, 0.045f), Circle(0.5f, 0.24f, 0.04f), Circle(0.84f, 0.25f, 0.045f),
                        Circle(0.16f, 0.65f, 0.045f), Circle(0.5f, 0.66f, 0.04f), Circle(0.84f, 0.65f, 0.045f)), dark));
                    l.Add(new Layer(Union(Capsule(0.05f, 0.62f, 0.25f, 0.88f, 0.1f), Capsule(0.95f, 0.62f, 0.75f, 0.88f, 0.1f)), Brick));
                    break;
                }

            }

            return l;
        }

        private static readonly Color Skin = new Color(1f, 0.82f, 0.62f);
        private static readonly Color Sleeve = new Color(0.31f, 0.5f, 0.79f);

        /// <summary>A flexing arm (side view): a sleeve at the shoulder, the upper arm, the forearm up, a fist. Strong — thick with a big bicep.</summary>
        private static void Arm(List<Layer> l, bool strong)
        {
            float w = strong ? 0.17f : 0.1f;
            var upper = Capsule(0.2f, 0.3f, 0.56f, 0.3f, w);
            var fore = Capsule(0.56f, 0.3f, 0.7f, 0.66f, w * 0.92f);
            var fist = Box(0.71f, 0.75f, strong ? 0.1f : 0.07f, strong ? 0.09f : 0.065f, strong ? 0.05f : 0.035f);
            var bicep = strong ? Circle(0.38f, 0.4f, 0.13f) : Circle(0.36f, 0.355f, 0.04f);
            l.Add(new Layer(Union(upper, fore, fist, bicep), Skin));
            l.Add(new Layer(Box(0.15f, 0.3f, 0.07f, strong ? 0.13f : 0.1f, 0.03f), Sleeve));
            if (strong) l.Add(new Layer(Capsule(0.31f, 0.47f, 0.42f, 0.49f, 0.03f), new Color(1f, 0.93f, 0.82f))); // a highlight on the muscle
        }

        /// <summary>An open palm facing us: the wrist, the palm, four fingers and the thumb.</summary>
        private static void Palm(List<Layer> l)
        {
            var palm = Union(Capsule(0.5f, 0.06f, 0.5f, 0.22f, 0.17f), Box(0.5f, 0.38f, 0.15f, 0.15f, 0.07f),
                Capsule(0.39f, 0.5f, 0.37f, 0.76f, 0.075f), Capsule(0.465f, 0.52f, 0.465f, 0.84f, 0.075f),
                Capsule(0.54f, 0.52f, 0.555f, 0.82f, 0.075f), Capsule(0.61f, 0.5f, 0.64f, 0.72f, 0.07f),
                Capsule(0.37f, 0.34f, 0.23f, 0.5f, 0.08f));
            l.Add(new Layer(palm, Skin));
        }

        /// <summary>A table corner from above: felt, the two rails meeting at the top right, the corner pocket cut into them.</summary>
        private static void TableCorner(List<Layer> l, float pocket)
        {
            var felt = new Color(0.35f, 0.7f, 0.45f);
            var rail = new Color(0.62f, 0.4f, 0.24f);
            var hole = Circle(0.8f - pocket * 0.35f, 0.8f - pocket * 0.35f, pocket); // a big pocket moves in so its outline stays inside the icon
            l.Add(new Layer(Box(0.46f, 0.46f, 0.38f, 0.38f, 0.04f), felt));
            l.Add(new Layer(p => Mathf.Max(Union(Box(0.5f, 0.84f, 0.42f, 0.08f, 0.03f), Box(0.84f, 0.5f, 0.08f, 0.42f, 0.03f))(p), -hole(p)), rail));
            l.Add(new Layer(hole, new Color(0.16f, 0.15f, 0.18f)));
        }

        /// <summary>A smooth wavy stroke centred at (x, y) along the angle deg: length, amplitude, how many periods.</summary>
        private static Sdf Wave(float x, float y, float deg, float length, float amp, float periods)
        {
            var dir = new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
            var side = new Vector2(-dir.y, dir.x);
            var start = new Vector2(x, y) - dir * (length / 2f);
            const int steps = 14;
            Sdf all = null;
            Vector2 prev = start;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                var next = start + dir * (length * t) + side * (amp * Mathf.Sin(t * periods * 2f * Mathf.PI));
                var seg = Capsule(prev.x, prev.y, next.x, next.y, 0.034f);
                all = all == null ? seg : Union(all, seg);
                prev = next;
            }

            return all;
        }

        /// <summary>A dashed line from a to b: count dashes with gaps between them.</summary>
        private static Sdf Dashes(float ax, float ay, float bx, float by, int count)
        {
            Sdf all = null;
            for (int i = 0; i < count; i++)
            {
                float t0 = i / (float)count, t1 = t0 + 0.45f / count;
                var dash = Capsule(Mathf.Lerp(ax, bx, t0), Mathf.Lerp(ay, by, t0), Mathf.Lerp(ax, bx, t1), Mathf.Lerp(ay, by, t1), 0.05f);
                all = all == null ? dash : Union(all, dash);
            }

            return all;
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
