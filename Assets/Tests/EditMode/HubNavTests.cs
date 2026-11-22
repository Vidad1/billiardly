using NUnit.Framework;
using PocketHex.Gameplay;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Bot pathfinding in the room: going around obstacles.</summary>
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
            // a 1×1 m "barrel" in the middle of a 6×4 m room, far from the other tests
            var origin = new Vector3(200f, 0f, 0f);
            _box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _box.transform.position = origin + new Vector3(0f, 0.5f, 0f);
            _box.transform.localScale = new Vector3(1f, 1f, 1f);

            HubNav.Build(new Vector2(origin.x - 3f, -2f), new Vector2(origin.x + 3f, 2f), 0f);
            Assert.IsTrue(HubNav.IsBlocked(origin), "a cell with an obstacle is blocked");
            Assert.IsFalse(HubNav.IsBlocked(origin + new Vector3(2f, 0f, 0f)), "a free spot is free");

            var from = origin + new Vector3(-2.5f, 0f, 0f);
            var to = origin + new Vector3(2.5f, 0f, 0f);
            var path = HubNav.FindPath(from, to);
            Assert.Greater(path.Count, 1, "no straight path — there is a turn");
            var prev = from;
            foreach (var p in path)
            {
                // no path segment passes through the obstacle (checked every 5 cm)
                for (float t = 0f; t <= 1f; t += 0.02f)
                {
                    var q = Vector3.Lerp(prev, p, t);
                    Assert.IsFalse(Mathf.Abs(q.x - origin.x) < 0.5f && Mathf.Abs(q.z - origin.z) < 0.5f, $"the path went through the obstacle at {q}");
                }

                prev = p;
            }

            Assert.AreEqual(to, path[path.Count - 1], "the path ends at the target");
        }
    }
}
