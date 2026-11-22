using PocketHex.App;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// First-person view in the room: WASD — walk (Shift — faster), mouse — look.
    /// The camera is the scene's main camera (during the hub this component drives it, not TableCamera).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        public const float EyeHeight = 1.62f;

        public float walkSpeed = 2.2f;
        public float runSpeed = 3.6f;

        private CharacterController _cc;
        private Camera _camera;
        private float _yaw, _pitch, _fall;
        private Vector3 _lastPos;
        private bool _seated;
        private Vector3 _seatEye;

        /// <summary>Horizontal head rotation, degrees.</summary>
        public float Yaw => _yaw;

        /// <summary>Speed over the floor, m/s (for the body animation in the mirror).</summary>
        public float PlanarSpeed { get; private set; }

        public bool Seated => _seated;

        /// <summary>Whether walking and looking are allowed now (off while a window is open).</summary>
        public bool ControlEnabled { get; set; } = true;

        public Camera Camera => _camera;
        public Vector3 EyePosition => transform.position + Vector3.up * (EyeHeight + _eyeOffset);

        // Mouse wheel (two fingers up/down on a touchpad): camera higher or lower, smoothly, within body height
        private const float EyeOffsetMin = -0.55f, EyeOffsetMax = 0.3f, EyeOffsetPerNotch = 0.06f, EyeOffsetSpeed = 1.6f, EyeOffsetKeySpeed = 0.8f;
        private float _eyeOffset, _eyeOffsetTarget;
        public Vector3 LookDirection => _camera != null ? _camera.transform.forward : transform.forward;

        public void Init(Camera cam, float yaw)
        {
            _cc = GetComponent<CharacterController>();
            _cc.height = 1.75f;
            _cc.radius = 0.25f;
            _cc.center = new Vector3(0f, 0.875f, 0f);
            _cc.stepOffset = 0.3f;
            _cc.slopeLimit = 50f;
            _cc.skinWidth = 0.02f;
            _camera = cam;
            _yaw = yaw;
            _pitch = 8f;
            PlaceCamera();
        }

        private void Update()
        {
            if (_camera == null) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            _camera.fieldOfView = GameSettings.FieldOfView;
            bool control = ControlEnabled && !ChatBox.Typing; // while typing in chat — stand still
            if (control && locked && mouse != null)
            {
                var d = mouse.delta.ReadValue();
                float sens = GameSettings.MouseSensitivity;
                _yaw += d.x * sens;
                _pitch = Mathf.Clamp(_pitch - d.y * sens * (GameSettings.InvertY ? -1f : 1f), -75f, 80f);

                // the Input System brings scrolling to one scale: a wheel notch ≈ 1, a touchpad gives fractional values
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.001f)
                    _eyeOffsetTarget = Mathf.Clamp(_eyeOffsetTarget + scroll * EyeOffsetPerNotch, EyeOffsetMin, EyeOffsetMax);
            }
            // arrow keys (CameraUp / CameraDown): the same height change as the wheel, works on any laptop
            if (control)
            {
                int k = (Controls.Held(Control.CameraUp) ? 1 : 0) - (Controls.Held(Control.CameraDown) ? 1 : 0);
                if (k != 0) _eyeOffsetTarget = Mathf.Clamp(_eyeOffsetTarget + k * EyeOffsetKeySpeed * Time.deltaTime, EyeOffsetMin, EyeOffsetMax);
            }
            _eyeOffset = Mathf.MoveTowards(_eyeOffset, _eyeOffsetTarget, EyeOffsetSpeed * Time.deltaTime);

            if (_seated)
            {
                PlanarSpeed = 0f;
                PlaceCamera();
                return;
            }

            var move = Vector3.zero;
            if (control && kb != null)
            {
                if (Controls.Held(Control.MoveForward)) move.z += 1;
                if (Controls.Held(Control.MoveBack)) move.z -= 1;
                if (Controls.Held(Control.MoveRight)) move.x += 1;
                if (Controls.Held(Control.MoveLeft)) move.x -= 1;
            }

            float speed = Controls.Held(Control.Run) ? runSpeed : walkSpeed;
            var world = Quaternion.Euler(0f, _yaw, 0f) * Vector3.ClampMagnitude(move, 1f) * speed;
            _fall = _cc.isGrounded ? -1f : _fall - 9.81f * Time.deltaTime;
            world.y = _fall;
            _cc.Move(world * Time.deltaTime);
            var p = transform.position;
            PlanarSpeed = Time.deltaTime > 0f ? new Vector2(p.x - _lastPos.x, p.z - _lastPos.z).magnitude / Time.deltaTime : 0f;
            _lastPos = p;
            PlaceCamera();
        }

        /// <summary>Sit down: the player's feet at the seat point, eyes at seated height, facing yaw.</summary>
        public void SitAt(Vector3 seatFeet, float eyeHeight, float yaw)
        {
            _seated = true;
            _cc.enabled = false;
            transform.position = seatFeet;
            _seatEye = seatFeet + Vector3.up * eyeHeight;
            _yaw = yaw;
            _pitch = 20f;
            PlaceCamera();
        }

        /// <summary>Stand up and step out to point feet.</summary>
        public void StandUp(Vector3 feet)
        {
            _seated = false;
            transform.position = feet;
            _cc.enabled = true;
            _lastPos = feet;
            PlaceCamera();
        }

        private void LateUpdate() => PlaceCamera();

        private void PlaceCamera()
        {
            if (_camera == null) return;
            _camera.transform.SetPositionAndRotation(_seated ? _seatEye : EyePosition, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        public void SetYawPitch(float yaw, float pitch)
        {
            _yaw = yaw;
            SetPitch(pitch);
        }

        public void SetPitch(float pitch)
        {
            _pitch = Mathf.Clamp(pitch, -75f, 80f);
            PlaceCamera();
        }

        /// <summary>Move the player somewhere (e.g. to the door).</summary>
        public void Teleport(Vector3 feet, float yaw)
        {
            _cc.enabled = false;
            transform.position = feet;
            _cc.enabled = true;
            _yaw = yaw;
            PlaceCamera();
        }
    }
}
