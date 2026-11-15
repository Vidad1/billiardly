using NUnit.Framework;
using PocketHex.Gameplay;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Поиск пути ботов в комнате: обход препятствий.</summary>
    public class HubNavTests
    {
        private GameObject _box;

        [TearDown]
        public void TearDown()
        {
            if (_box != null) Object.DestroyImmediate(_box);
            HubNav.Clear();
        }

        [Test]
        public void Path_GoesAroundObstacle_NeverThroughIt()
        {
            // «бочка» 1×1 м посреди комнаты 6×4 м, далеко от остальных тестов
            var origin = new Vector3(200f, 0f, 0f);
            _box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _box.transform.position = origin + new Vector3(0f, 0.5f, 0f);
            _box.transform.localScale = new Vector3(1f, 1f, 1f);

            HubNav.Build(new Vector2(origin.x - 3f, -2f), new Vector2(origin.x + 3f, 2f), 0f);
            Assert.IsTrue(HubNav.IsBlocked(origin), "клетка с препятствием занята");
            Assert.IsFalse(HubNav.IsBlocked(origin + new Vector3(2f, 0f, 0f)), "свободное место свободно");

            var from = origin + new Vector3(-2.5f, 0f, 0f);
            var to = origin + new Vector3(2.5f, 0f, 0f);
            var path = HubNav.FindPath(from, to);
            Assert.Greater(path.Count, 1, "прямо нельзя — есть поворот");
            var prev = from;
            foreach (var p in path)
            {
                // каждый отрезок пути не проходит через препятствие (проверка с шагом 5 см)
                for (float t = 0f; t <= 1f; t += 0.02f)
                {
                    var q = Vector3.Lerp(prev, p, t);
                    Assert.IsFalse(Mathf.Abs(q.x - origin.x) < 0.5f && Mathf.Abs(q.z - origin.z) < 0.5f, $"путь прошёл сквозь препятствие в {q}");
                }

                prev = p;
            }

            Assert.AreEqual(to, path[path.Count - 1], "путь заканчивается в цели");
        }
    }
}
