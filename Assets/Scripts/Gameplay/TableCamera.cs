using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Камера над столом под наклоном (как в стилистике How to Fish — виден объём и тени),
    /// которая всегда вписывает стол с точками вокруг в кадр. Наклон и запас настраиваются в инспекторе.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [ExecuteAlways]
    public sealed class TableCamera : MonoBehaviour
    {
        [SerializeField] private TableSettings table;
        [SerializeField] private Transform target;

        [Tooltip("Наклон камеры: 90 — строго сверху")]
        [Range(40f, 90f)] public float pitch = 62f;
        [Range(15f, 70f)] public float fieldOfView = 32f;
        [Tooltip("Запас вокруг стола, метры")]
        [Min(0f)] public float margin = 0.45f;

        private Camera _camera;

        private void OnEnable() => _camera = GetComponent<Camera>();

        private void LateUpdate() => Fit();

        private void OnValidate()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            Fit();
        }

        public void Fit()
        {
            if (table == null || _camera == null) return;
            _camera.fieldOfView = fieldOfView;

            var center = target != null ? target.position : Vector3.zero;
            float halfX = table.HalfLength + table.railWidth + margin;
            float halfZ = table.HalfWidth + table.railWidth + margin;

            // Подбираем расстояние так, чтобы прямоугольник стола (с учётом наклона) поместился по обеим осям.
            float tanV = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * _camera.aspect;
            float pitchRad = pitch * Mathf.Deg2Rad;
            float depthZ = halfZ * Mathf.Sin(pitchRad);
            float distForWidth = halfX / tanH + halfZ * Mathf.Cos(pitchRad);
            float distForHeight = depthZ / tanV + halfZ * Mathf.Cos(pitchRad);
            float distance = Mathf.Max(distForWidth, distForHeight);

            var rotation = Quaternion.Euler(pitch, 0f, 0f);
            transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
        }
    }
}
