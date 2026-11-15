using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Вид от первого лица в комнате: WASD — ходить (Shift — быстрее), мышь — смотреть.
    /// Камера — главная камера сцены (на время хаба её ведёт этот компонент, а не TableCamera).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        public const float EyeHeight = 1.62f;

        public float walkSpeed = 2.2f;
        public float runSpeed = 3.6f;
        public float mouseSensitivity = 0.12f;

        private CharacterController _cc;
        private Camera _camera;
        private float _yaw, _pitch, _fall;

        /// <summary>Можно ли сейчас ходить и смотреть (выключается, пока открыто окно).</summary>
        public bool ControlEnabled { get; set; } = true;

        public Camera Camera => _camera;
        public Vector3 EyePosition => transform.position + Vector3.up * EyeHeight;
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

            if (ControlEnabled && locked && mouse != null)
            {
                var d = mouse.delta.ReadValue();
                _yaw += d.x * mouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - d.y * mouseSensitivity, -75f, 80f);
            }

            var move = Vector3.zero;
            if (ControlEnabled && kb != null)
            {
                if (kb.wKey.isPressed) move.z += 1;
                if (kb.sKey.isPressed) move.z -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
            }

            float speed = kb != null && kb.leftShiftKey.isPressed ? runSpeed : walkSpeed;
            var world = Quaternion.Euler(0f, _yaw, 0f) * Vector3.ClampMagnitude(move, 1f) * speed;
            _fall = _cc.isGrounded ? -1f : _fall - 9.81f * Time.deltaTime;
            world.y = _fall;
            _cc.Move(world * Time.deltaTime);
            PlaceCamera();
        }

        private void LateUpdate() => PlaceCamera();

        private void PlaceCamera()
        {
            if (_camera == null) return;
            _camera.transform.SetPositionAndRotation(EyePosition, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        public void SetPitch(float pitch)
        {
            _pitch = Mathf.Clamp(pitch, -75f, 80f);
            PlaceCamera();
        }

        /// <summary>Переставить игрока (например, к двери).</summary>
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
