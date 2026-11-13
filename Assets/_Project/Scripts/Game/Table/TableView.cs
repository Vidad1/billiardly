using System.Collections.Generic;
using PocketHex.Core.Geometry;
using PocketHex.Core.Table;
using PocketHex.Game.Configs;
using PocketHex.Game.Util;
using PocketHex.Game.Visuals;
using UnityEngine;

namespace PocketHex.Game.Table
{
    /// <summary>
    /// Отрисовка стола из простых фигур по TableSpec: сукно, борта с разрывами под лузы, лузы, рама, пол.
    /// В блоке «3D-модели» заменится на модели из Blender, размеры останутся из TableSpec.
    /// </summary>
    public sealed class TableView : MonoBehaviour
    {
        private const float ClothThickness = 0.04f;
        private const float CushionHeight = 0.04f;
        private const float FrameDrop = 0.75f;

        public TableSpec Spec { get; private set; }

        private readonly List<BallView> _balls = new List<BallView>();
        public IReadOnlyList<BallView> Balls => _balls;

        public static TableView Build(Transform parent, TableSpec spec, TableConfig colors)
        {
            var go = new GameObject("Table");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<TableView>();
            view.Spec = spec;
            view.BuildGeometry(colors);
            return view;
        }

        private void BuildGeometry(TableConfig c)
        {
            var spec = Spec;
            float L = (float)spec.Length, W = (float)spec.Width, rail = (float)spec.RailWidth;
            float hx = L / 2, hy = W / 2;
            float cut = (float)spec.CornerPocketCut, side = (float)spec.SidePocketMouth / 2;

            // Сукно под всей игровой зоной + под лузами.
            Shapes.Box("Cloth", transform, new Vector3(0, -ClothThickness / 2, 0),
                new Vector3(L + rail * 0.6f, ClothThickness, W + rail * 0.6f), c.clothColor, 0.05f);

            // Деревянная рама (ниже бортов) и «ноги»-тумба.
            Shapes.Box("Frame", transform, new Vector3(0, -FrameDrop / 2 - 0.01f, 0),
                new Vector3(L + rail * 2, FrameDrop, W + rail * 2), c.railColor, 0.35f);

            // Пол.
            Shapes.Box("Floor", transform, new Vector3(0, -FrameDrop - 0.05f, 0), new Vector3(12, 0.1f, 9), c.floorColor, 0.1f);

            // Борта: длинные — по 2 отрезка (разрыв под среднюю лузу), короткие — по 1.
            float yRail = CushionHeight / 2;
            foreach (float sy in new[] { -1f, 1f })
            {
                float z = sy * (hy + rail / 2);
                AddRail($"Rail_Long_{(sy < 0 ? "S" : "N")}_W", -hx + cut, -side, z, rail, yRail, c, true);
                AddRail($"Rail_Long_{(sy < 0 ? "S" : "N")}_E", side, hx - cut, z, rail, yRail, c, true);
            }

            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * (hx + rail / 2);
                AddRail($"Rail_Short_{(sx < 0 ? "W" : "E")}", -hy + cut, hy - cut, x, rail, yRail, c, false);
            }

            // Лузы: 4 угловые и 2 средние.
            float pr = (float)spec.PocketRadius;
            float cornerOffset = pr * 0.35f;
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sy in new[] { -1f, 1f })
                Shapes.Disc("Pocket_Corner", transform, new Vector3(sx * (hx + cornerOffset), 0.002f, sy * (hy + cornerOffset)), pr, 0.004f, c.pocketColor);
            foreach (float sy in new[] { -1f, 1f })
                Shapes.Disc("Pocket_Side", transform, new Vector3(0, 0.002f, sy * (hy + pr * 0.55f)), pr, 0.004f, c.pocketColor);
        }

        private void AddRail(string name, float from, float to, float across, float rail, float y, TableConfig c, bool alongX)
        {
            float len = to - from, mid = (from + to) / 2;
            var center = alongX ? new Vector3(mid, y, across) : new Vector3(across, y, mid);
            var size = alongX ? new Vector3(len, CushionHeight, rail) : new Vector3(rail, CushionHeight, len);
            Shapes.Box(name, transform, center, size, c.cushionColor, 0.1f);
        }

        /// <summary>Создать шары в стартовой расстановке.</summary>
        public void SpawnRack()
        {
            ClearBalls();
            foreach (var placement in RackLayout.Standard(Spec))
                _balls.Add(BallView.Create(transform, placement.Number, (float)Spec.BallRadius, placement.Position));
        }

        public void ClearBalls()
        {
            foreach (var b in _balls)
                if (b != null) Destroy(b.gameObject);
            _balls.Clear();
        }

        /// <summary>
        /// Привести шары на экране к состоянию физики: создать недостающие, подвинуть, спрятать забитые.
        /// roll = true — прокручивать шары по пройденному пути.
        /// </summary>
        public void SyncFrom(IReadOnlyList<PocketHex.Core.Physics.BallState> balls, bool roll)
        {
            foreach (var state in balls)
            {
                var view = FindBall(state.Number);
                if (view == null)
                {
                    view = BallView.Create(transform, state.Number, (float)Spec.BallRadius, state.Position);
                    _balls.Add(view);
                }

                view.SetVisible(!state.Pocketed);
                if (!state.Pocketed) view.SetPosition(state.Position, roll);
            }

            for (int i = _balls.Count - 1; i >= 0; i--)
            {
                bool exists = false;
                foreach (var s in balls)
                    if (s.Number == _balls[i].Number) { exists = true; break; }
                if (exists) continue;
                Destroy(_balls[i].gameObject);
                _balls.RemoveAt(i);
            }
        }

        public BallView FindBall(int number)
        {
            foreach (var b in _balls)
                if (b.Number == number) return b;
            return null;
        }

        /// <summary>Мировая точка центра стола на уровне сукна.</summary>
        public Vector3 WorldCenter => transform.position;

        public Vector3 ToWorld(Vec2 p, float height = 0f) => transform.TransformPoint(TableSpace.ToWorld(p, height));
    }
}
