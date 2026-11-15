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

        /// <summary>«Рот» лузы: точка прицеливания посередине и две губки (концы бортов) по краям.</summary>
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

        /// <summary>«Рты» луз в том же порядке, что PocketCenters. Боту выгоднее целиться сюда, а не в центр лузы за углом.</summary>
        public static PocketMouth[] PocketMouths(TableSettings s)
        {
            float hx = s.HalfLength, hz = s.HalfWidth, cut = s.cornerPocketCut, side = s.sidePocketMouth / 2f, r = s.ballRadius;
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
