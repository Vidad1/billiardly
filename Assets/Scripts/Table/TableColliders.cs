using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>
    /// Builds the cushion colliders from TableSettings: 6 "bars" with gaps for the pockets.
    /// The inner face of a bar is the cushion nose, its ends are the pocket jaws. The colliders are separate from the table model,
    /// so the gameplay geometry always matches the settings exactly, whatever the model looks like.
    /// </summary>
    public static class TableColliders
    {
        public const string RootName = "Cushions";

        public static Transform Build(Transform table, TableSettings s)
        {
            var old = table.Find(RootName);
            if (old != null)
            {
                if (Application.isPlaying) Object.Destroy(old.gameObject);
                else Object.DestroyImmediate(old.gameObject);
            }

            var root = new GameObject(RootName).transform;
            root.SetParent(table, false);

            foreach (var (name, center, size) in Cushions(s, 1f))
                Box(root, name, center, size);

            return root;
        }

        /// <summary>
        /// The six cushions (name, center, size in the table's space) for a pocket width multiplier:
        /// Tiny Pockets (scale &lt; 1) — every cushion end grows into its mouth; Big Pockets (scale &gt; 1) — it pulls back.
        /// The ends move along the cushion so that the gap between the two jaws of a pocket becomes scale × the normal one
        /// (a corner: both jaws move by (1 − scale) · cut; a side pocket: by (1 − scale) · half the mouth).
        /// </summary>
        public static (string name, Vector3 center, Vector3 size)[] Cushions(TableSettings s, float scale)
        {
            float hx = s.HalfLength, hz = s.HalfWidth, cut = s.cornerPocketCut, side = s.sidePocketMouth / 2f, w = s.railWidth;
            float y = s.ballRadius, h = 0.1f;
            float dc = (1f - scale) * cut, ds = (1f - scale) * side;
            var list = new System.Collections.Generic.List<(string, Vector3, Vector3)>();
            foreach (float sz in new[] { -1f, 1f })
            {
                string n = sz < 0 ? "S" : "N";
                float zc = sz * (hz + w / 2f);
                float a = -hx + cut - dc, b = -side + ds; // the west half: from the corner jaw to the side jaw
                list.Add(($"Cushion_{n}_W", new Vector3((a + b) / 2f, y, zc), new Vector3(b - a, h, w)));
                list.Add(($"Cushion_{n}_E", new Vector3(-(a + b) / 2f, y, zc), new Vector3(b - a, h, w)));
            }

            foreach (float sx in new[] { -1f, 1f })
            {
                float xc = sx * (hx + w / 2f);
                list.Add(($"Cushion_{(sx < 0 ? "W" : "E")}", new Vector3(xc, y, 0f), new Vector3(w, h, 2f * (hz - cut + dc))));
            }

            return list.ToArray();
        }

        /// <summary>Resize the cushion colliders (built by Build) for a pocket width multiplier.</summary>
        public static void Resize(Transform root, TableSettings s, float scale)
        {
            if (root == null) return;
            BoxCollider sample = null;
            foreach (var (name, center, size) in Cushions(s, scale))
            {
                var t = root.Find(name);
                if (t == null) continue;
                t.localPosition = center;
                var box = t.GetComponent<BoxCollider>();
                if (box != null) { box.size = size; sample = box; }
            }

            // the corner jaws: angled like the cushions' ends on the table (made here if the prefab has none yet)
            foreach (var (name, center, size, yaw) in Jaws(s, scale))
            {
                var t = root.Find(name);
                if (t == null)
                {
                    if (sample == null) continue;
                    var go = new GameObject(name);
                    go.layer = sample.gameObject.layer;
                    t = go.transform;
                    t.SetParent(root, false);
                    var nb = go.AddComponent<BoxCollider>();
                    nb.sharedMaterial = sample.sharedMaterial;
                }

                t.localPosition = center;
                t.localRotation = Quaternion.Euler(0f, yaw, 0f);
                t.GetComponent<BoxCollider>().size = size;
            }
        }

        /// <summary>
        /// The corner pockets' jaws (name, center, size, yaw in degrees, in the table's space): a thin box behind each
        /// corner jaw whose face runs from the jaw straight into the pocket at 45° — the cushion boxes alone end square,
        /// so a ball rolling into a corner went through the angled end drawn on the table.
        /// </summary>
        public static (string name, Vector3 center, Vector3 size, float yaw)[] Jaws(TableSettings s, float scale)
        {
            float hx = s.HalfLength, hz = s.HalfWidth, cut = s.cornerPocketCut * scale, y = s.ballRadius;
            const float length = 0.08f, thick = 0.03f, h = 0.1f;
            var list = new System.Collections.Generic.List<(string, Vector3, Vector3, float)>();
            int i = 0;
            foreach (var (sx, sz) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                var kk = new Vector2(sx, sz).normalized; // into the pocket
                float yaw = -Mathf.Atan2(kk.y, kk.x) * Mathf.Rad2Deg; // the box's local X along kk
                // the long cushion's jaw (its box is on the long side of the line) and the short cushion's
                foreach (var (jaw, side) in new[]
                         {
                             (new Vector2(sx * (hx - cut), sz * hz), new Vector2(-sx, sz).normalized),
                             (new Vector2(sx * hx, sz * (hz - cut)), new Vector2(sx, -sz).normalized),
                         })
                {
                    var c = jaw + kk * (length / 2f) + side * (thick / 2f);
                    list.Add(($"Jaw_{i++}", new Vector3(c.x, y, c.y), new Vector3(length, h, thick), yaw));
                }
            }

            return list.ToArray();
        }

        private static void Box(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.contactOffset = 0.01f;
        }

        /// <summary>A pocket "mouth": the aim point in the middle and two jaws (cushion ends) at the sides.</summary>
        public readonly struct PocketMouth
        {
            public readonly Vector2 Target;
            public readonly Vector2 JawA;
            public readonly Vector2 JawB;

            public PocketMouth(Vector2 target, Vector2 jawA, Vector2 jawB)
            {
                Target = target;
                JawA = jawA;
                JawB = jawB;
            }
        }

        /// <summary>Pocket "mouths" in the same order as PocketCenters. The bot is better off aiming here than at the pocket center behind the corner.</summary>
        /// <param name="scale">pocket width multiplier (Big / Tiny Pockets): the jaws are where Cushions(s, scale) ends the cushions</param>
        public static PocketMouth[] PocketMouths(TableSettings s, float scale = 1f)
        {
            float hx = s.HalfLength, hz = s.HalfWidth, cut = s.cornerPocketCut * scale, side = s.sidePocketMouth / 2f * scale, r = s.ballRadius;
            PocketMouth Corner(float sx, float sz) => new PocketMouth(
                new Vector2(sx * (hx - cut / 2f), sz * (hz - cut / 2f)),
                new Vector2(sx * (hx - cut), sz * hz),
                new Vector2(sx * hx, sz * (hz - cut)));
            PocketMouth Side(float sz) => new PocketMouth(
                new Vector2(0f, sz * (hz + r * 0.5f)),
                new Vector2(-side, sz * hz),
                new Vector2(side, sz * hz));
            return new[] { Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1), Side(-1), Side(1) };
        }

        /// <summary>Centers of the 6 pockets on the table plane (x, z): 0–3 corners counter-clockwise from bottom-left, 4–5 sides.</summary>
        public static Vector2[] PocketCenters(TableSettings s)
        {
            float hx = s.HalfLength, hz = s.HalfWidth, r = s.ballRadius;
            return new[]
            {
                new Vector2(-hx - r, -hz - r),
                new Vector2(hx + r, -hz - r),
                new Vector2(hx + r, hz + r),
                new Vector2(-hx - r, hz + r),
                new Vector2(0f, -hz - r * 1.5f),
                new Vector2(0f, hz + r * 1.5f),
            };
        }
    }
}
