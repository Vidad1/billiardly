using PocketHex.Core.Table;
using UnityEngine;

namespace PocketHex.Game.Match
{
    /// <summary>Камера сверху, которая целиком вписывает стол в кадр при любом соотношении сторон.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class TableCamera : MonoBehaviour
    {
        [SerializeField] private float margin = 0.35f;
        [SerializeField] private float fieldOfView = 35f;

        private Camera _camera;
        private TableSpec _spec;
        private float _lastAspect;

        public Camera Camera => _camera;

        public static TableCamera Create(Transform parent, TableSpec spec, float extraMargin = 0f)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.07f, 0.1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 50f;
            go.AddComponent<AudioListener>();
            var tc = go.AddComponent<TableCamera>();
            tc._camera = cam;
            tc._spec = spec;
            tc.margin += extraMargin;
            tc.Fit();
            return tc;
        }

        private void LateUpdate()
        {
            if (!Mathf.Approximately(_lastAspect, _camera.aspect)) Fit();
        }

        /// <summary>Подобрать высоту камеры, чтобы стол с бортами и отступом поместился в кадр.</summary>
        public void Fit()
        {
            if (_spec == null) return;
            _camera.fieldOfView = fieldOfView;
            _lastAspect = _camera.aspect;

            float halfX = (float)(_spec.HalfLength + _spec.RailWidth) + margin;
            float halfZ = (float)(_spec.HalfWidth + _spec.RailWidth) + margin;
            float tanV = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
            float height = Mathf.Max(halfZ / tanV, halfX / (tanV * _camera.aspect));

            transform.SetPositionAndRotation(new Vector3(0, height, 0), Quaternion.Euler(90f, 0f, 0f));
        }
    }
}
