using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Камера над столом с двумя режимами:
    ///  • «От игрока» (по умолчанию) — камера стоит за точкой у стола (как PlayerView) и смотрит на биток,
    ///    пока игрок целится, и на центр стола, пока шары катятся; при смене точки плавно скользит по периметру;
    ///  • «Обзор» — весь стол сверху под наклоном (для наблюдения, Tab).
    /// Все параметры настраиваются в инспекторе.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [ExecuteAlways]
    public sealed class TableCamera : MonoBehaviour
    {
        public enum Mode
        {
            Seat,
            Overview,
        }

        [SerializeField] private TableSettings table;
        [SerializeField] private Transform target;

        [Header("Режим «От игрока»")]
        [Tooltip("Высота камеры над сукном, м")]
        [Min(0.1f)] public float seatHeight = 0.68f;
        [Tooltip("Насколько камера стоит позади точки у стола, м")]
        public float seatBack = 0.32f;
        [Tooltip("Насколько взгляд смещён к битку: 1 — ровно на биток, 0 — на центр стола")]
        [Range(0f, 1f)] public float cueBallFocus = 0.85f;
        [Tooltip("Пределы наклона камеры вниз, градусы")]
        [Range(5f, 89f)] public float seatMinPitch = 15f;
        [Range(5f, 89f)] public float seatMaxPitch = 65f;
        [Range(15f, 90f)] public float seatFieldOfView = 60f;

        [Header("Режим «Обзор»")]
        [Tooltip("Наклон камеры: 90 — строго сверху")]
        [Range(40f, 90f)] public float pitch = 62f;
        [Range(15f, 70f)] public float fieldOfView = 32f;
        [Tooltip("Запас вокруг стола, метры")]
        [Min(0f)] public float margin = 0.45f;

        [Header("Плавность")]
        [Tooltip("Скорость, с которой камера догоняет нужное положение")]
        [Min(0.1f)] public float followSharpness = 7f;

        private Camera _camera;
        private Mode _mode = Mode.Overview;
        private Vector2 _seatPosition;
        private float _seatFacing;
        private bool _hasSeat;
        private bool _snap = true;
        private Vector3? _focus;

        public Mode CurrentMode => _mode;

        private void OnEnable() => _camera = GetComponent<Camera>();

        // камеру стола выключили (комната) — потолок и лампу снова показывать
        private void OnDisable()
        {
            if (_camera != null) _camera.cullingMask |= 1 << RoomLighting.OverheadLayer;
        }

        private void OnValidate()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _snap = true;
            Apply(1f);
        }

        /// <summary>Встать за точкой у стола (позиция на плоскости стола x,z и направление взгляда, радианы).</summary>
        public void FollowSeat(Vector2 seatPosition, float facingAngle, bool instant = false)
        {
            _seatPosition = seatPosition;
            _seatFacing = facingAngle;
            _hasSeat = true; // режим не меняем: Tab и экран итогов могут держать «обзор»
            if (instant) _snap = true;
        }

        /// <summary>Точка, на которую смотреть в режиме «От игрока» (биток); null — центр стола.</summary>
        public void SetFocus(Vector3? worldPoint) => _focus = worldPoint;

        public void SetMode(Mode mode)
        {
            if (mode == Mode.Seat && !_hasSeat) return;
            _mode = mode;
        }

        /// <summary>Сейчас вид сверху на весь стол.</summary>
        public bool IsOverview => _mode == Mode.Overview;

        /// <summary>Tab: переключить вид и запомнить выбор игрока (новый ход его не сбрасывает).</summary>
        public void ToggleOverview()
        {
            SetMode(_mode == Mode.Overview ? Mode.Seat : Mode.Overview);
            PocketHex.App.GameSettings.TopView = _mode == Mode.Overview;
        }

        /// <summary>Вид, который игрок выбрал клавишей Tab (сверху или от игрока).</summary>
        public void ApplyPreferred() => SetMode(PocketHex.App.GameSettings.TopView ? Mode.Overview : Mode.Seat);

        /// <summary>Отладка (DevBridge): как Tab — обзор стола сверху или обратно.</summary>
        public static string DebugToggleOverview()
        {
            var c = FindAnyObjectByType<TableCamera>();
            if (c == null) return "нет камеры стола";
            c.ToggleOverview();
            return c._mode.ToString();
        }

        private void LateUpdate()
        {
            float t = Application.isPlaying ? 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime) : 1f;
            Apply(t);

            // потолок и лампа над столом не загораживают вид, когда камера выше лампы (обзор сверху)
            if (_camera == null) return;
            int bit = 1 << RoomLighting.OverheadLayer;
            _camera.cullingMask = transform.position.y > 1.1f ? _camera.cullingMask & ~bit : _camera.cullingMask | bit;
        }

        /// <summary>Совместимость: пересчитать положение сразу.</summary>
        public void Fit()
        {
            _snap = true;
            Apply(1f);
        }

        private void Apply(float blend)
        {
            if (table == null || _camera == null) return;
            var center = target != null ? target.position : Vector3.zero;

            Vector3 position;
            Quaternion rotation;
            float fov;
            if (_mode == Mode.Seat && _hasSeat)
                SeatPose(center, out position, out rotation, out fov);
            else
                OverviewPose(center, out position, out rotation, out fov);

            if (_snap || blend >= 1f)
            {
                transform.SetPositionAndRotation(position, rotation);
                _camera.fieldOfView = fov;
                _snap = false;
                return;
            }

            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, blend),
                Quaternion.Slerp(transform.rotation, rotation, blend));
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fov, blend);
        }

        private void SeatPose(Vector3 center, out Vector3 position, out Quaternion rotation, out float fov)
        {
            var facing = new Vector2(Mathf.Cos(_seatFacing), Mathf.Sin(_seatFacing));
            var flat = _seatPosition - facing * seatBack;
            position = center + new Vector3(flat.x, seatHeight, flat.y);

            // Смотрим на биток (с небольшим смещением к центру стола, чтобы был виден контекст).
            var lookAt = _focus.HasValue ? Vector3.Lerp(center, _focus.Value, cueBallFocus) : center;
            var dir = lookAt - position;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(-dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg;
            rotation = Quaternion.Euler(Mathf.Clamp(pitch, seatMinPitch, seatMaxPitch), yaw, 0f);
            fov = seatFieldOfView;
        }

        private void OverviewPose(Vector3 center, out Vector3 position, out Quaternion rotation, out float fov)
        {
            float halfX = table.HalfLength + table.railWidth + margin;
            float halfZ = table.HalfWidth + table.railWidth + margin;
            float tanV = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * _camera.aspect;
            float pitchRad = pitch * Mathf.Deg2Rad;
            float distForWidth = halfX / tanH + halfZ * Mathf.Cos(pitchRad);
            float distForHeight = halfZ * Mathf.Sin(pitchRad) / tanV + halfZ * Mathf.Cos(pitchRad);
            float distance = Mathf.Max(distForWidth, distForHeight);
            rotation = Quaternion.Euler(pitch, 0f, 0f);
            position = center - rotation * Vector3.forward * distance;
            fov = fieldOfView;
        }
    }
}
