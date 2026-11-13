using UnityEngine;

namespace PocketHex.Table
{
    /// <summary>
    /// Строит коллайдеры бортов по TableSettings: 6 «брусков» с разрывами под лузы.
    /// Внутренняя грань бруска — нос борта, торцы — губки лузы. Коллайдеры отделены от модели стола,
    /// чтобы игровая геометрия всегда точно совпадала с настройками, как бы ни выглядела модель.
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

            float hx = s.HalfLength, hz = s.HalfWidth, cut = s.cornerPocketCut, side = s.sidePocketMouth / 2f, w = s.railWidth;
            float y = s.ballRadius, h = 0.1f;

            foreach (float sz in new[] { -1f, 1f })
            {
                string n = sz < 0 ? "S" : "N";
                float zc = sz * (hz + w / 2f);
                Box(root, $"Cushion_{n}_W", new Vector3((-hx + cut - side) / 2f, y, zc), new Vector3(hx - cut - side, h, w));
                Box(root, $"Cushion_{n}_E", new Vector3((hx - cut + side) / 2f, y, zc), new Vector3(hx - cut - side, h, w));
            }

            foreach (float sx in new[] { -1f, 1f })
            {
                float xc = sx * (hx + w / 2f);
                Box(root, $"Cushion_{(sx < 0 ? "W" : "E")}", new Vector3(xc, y, 0f), new Vector3(w, h, 2f * (hz - cut)));
            }

            return root;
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

        /// <summary>Центры 6 луз на плоскости стола (x, z): 0–3 угловые против часовой от левой нижней, 4–5 средние.</summary>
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
