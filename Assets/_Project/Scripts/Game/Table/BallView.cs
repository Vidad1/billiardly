using PocketHex.Core.Geometry;
using PocketHex.Game.Util;
using PocketHex.Game.Visuals;
using UnityEngine;

namespace PocketHex.Game.Table
{
    /// <summary>Визуальный шар. Позицию задаёт симуляция ядра, здесь — только отображение и вращение.</summary>
    public sealed class BallView : MonoBehaviour
    {
        public int Number { get; private set; }
        public float Radius { get; private set; }

        public static BallView Create(Transform parent, int number, float radius, Vec2 position)
        {
            var go = Shapes.Create(PrimitiveType.Sphere, number == 0 ? "Ball_Cue" : $"Ball_{number:00}", parent, Palette.Ball(number), 0.85f);
            go.transform.localScale = Vector3.one * radius * 2;
            var view = go.AddComponent<BallView>();
            view.Number = number;
            view.Radius = radius;
            view.SetPosition(position);
            return view;
        }

        /// <summary>Поставить шар в точку стола; если шар сдвинулся — прокрутить его как катящийся.</summary>
        public void SetPosition(Vec2 position, bool roll = false)
        {
            var target = TableSpace.ToWorld(position, Radius);
            if (roll)
            {
                var delta = target - transform.localPosition;
                float dist = new Vector2(delta.x, delta.z).magnitude;
                if (dist > 1e-6f)
                {
                    var axis = Vector3.Cross(Vector3.up, new Vector3(delta.x, 0, delta.z).normalized);
                    transform.Rotate(axis, dist / Radius * Mathf.Rad2Deg, Space.World);
                }
            }

            transform.localPosition = target;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
    }
}
