using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Camera above the table with two modes:
    ///  • "Player view" (default) — the camera stands behind a table spot (like PlayerView) and looks at the cue ball
    ///    while the player aims, and at the table center while the balls roll; when the spot changes it glides along the perimeter;
    ///  • "Overview" — the whole table from above at an angle (for watching; the camera view key).
    /// All parameters are set in the Inspector.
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

        [Header("'Player view' mode")]
        [Tooltip("Camera height above the cloth, m")]
        [Min(0.1f)] public float seatHeight = 0.68f;
        [Tooltip("How far behind the table spot the camera stands, m")]
        public float seatBack = 0.32f;
        [Tooltip("How much the view is shifted toward the cue ball: 1 — right at the cue ball, 0 — at the table center")]
        [Range(0f, 1f)] public float cueBallFocus = 0.85f;
        [Tooltip("Camera downward tilt limits, degrees")]
        [Range(5f, 89f)] public float seatMinPitch = 15f;
        [Range(5f, 89f)] public float seatMaxPitch = 65f;
        [Range(15f, 90f)] public float seatFieldOfView = 60f;

        [Header("'Overview' mode")]
        [Tooltip("Camera tilt: 90 — straight from above")]
        [Range(40f, 90f)] public float pitch = 62f;
        [Range(15f, 70f)] public float fieldOfView = 32f;
        [Tooltip("Margin around the table, meters")]
        [Min(0f)] public float margin = 0.45f;

        [Header("Smoothing")]
        [Tooltip("How fast the camera catches up with the target position")]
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

        // the table camera was turned off (room) — show the ceiling and the lamp again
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

        /// <summary>Stand behind a table spot (position on the table plane x,z and look direction, radians).</summary>
        public void FollowSeat(Vector2 seatPosition, float facingAngle, bool instant = false)
        {
            _seatPosition = seatPosition;
            _seatFacing = facingAngle;
            _hasSeat = true; // the mode is kept: the view key and the results screen can hold the "overview"
            if (instant) _snap = true;
        }

        /// <summary>Point to look at in "Player view" mode (the cue ball); null — table center.</summary>
        public void SetFocus(Vector3? worldPoint) => _focus = worldPoint;

        public void SetMode(Mode mode)
        {
            if (mode == Mode.Seat && !_hasSeat) return;
            _mode = mode;
        }

        /// <summary>Bad Angle on this player: no top view (the camera stays at the player's spot).</summary>
        public bool OverviewLocked
        {
            get => _overviewLocked;
            set
            {
                _overviewLocked = value;
                if (value && _mode == Mode.Overview) SetMode(Mode.Seat);
            }
        }

        private bool _overviewLocked;

        /// <summary>Player view: how much higher / lower than seatHeight the camera is (the camera arrows, only at the pool table).</summary>
        public static float HeightOffset { get; private set; }

        public const float MinHeightOffset = -0.3f, MaxHeightOffset = 0.6f;

        /// <summary>The camera arrows (CameraUp / CameraDown) move the player view up and down. keysFree — the arrows aren't busy (cards, chat).</summary>
        public void UpdateHeight(bool keysFree)
        {
            if (!keysFree || _mode != Mode.Seat) return;
            int k = (PocketHex.App.Controls.Held(PocketHex.App.Control.CameraUp) ? 1 : 0) - (PocketHex.App.Controls.Held(PocketHex.App.Control.CameraDown) ? 1 : 0);
            if (k != 0) HeightOffset = Mathf.Clamp(HeightOffset + k * 0.6f * Time.unscaledDeltaTime, MinHeightOffset, MaxHeightOffset);
        }

        /// <summary>Top view of the whole table right now.</summary>
        public bool IsOverview => _mode == Mode.Overview;

        /// <summary>Camera view key: switch the view and remember the player's choice (a new turn doesn't reset it).</summary>
        public void ToggleOverview()
        {
            if (_overviewLocked && _mode != Mode.Overview) return; // Bad Angle
            SetMode(_mode == Mode.Overview ? Mode.Seat : Mode.Overview);
            PocketHex.App.GameSettings.TopView = _mode == Mode.Overview;
        }

        /// <summary>The view the player chose with the camera view key (top or player view).</summary>
        public void ApplyPreferred() => SetMode(PocketHex.App.GameSettings.TopView && !_overviewLocked ? Mode.Overview : Mode.Seat);

        /// <summary>Debug (DevBridge): like the view key — top view of the table or back.</summary>
        public static string DebugToggleOverview()
        {
            var c = FindAnyObjectByType<TableCamera>();
            if (c == null) return "no table camera";
            c.ToggleOverview();
            return c._mode.ToString();
        }

        private void LateUpdate()
        {
            float t = Application.isPlaying ? 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime) : 1f;
            Apply(t);

            // the ceiling and the lamp above the table don't block the view when the camera is above the lamp (top view)
            if (_camera == null) return;
            int bit = 1 << RoomLighting.OverheadLayer;
            _camera.cullingMask = transform.position.y > 1.1f ? _camera.cullingMask & ~bit : _camera.cullingMask | bit;
        }

        /// <summary>Compatibility: recompute the position at once.</summary>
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
            position = center + new Vector3(flat.x, seatHeight + (Application.isPlaying ? HeightOffset : 0f), flat.y);

            // Look at the cue ball (slightly shifted toward the table center so the context is visible).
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
