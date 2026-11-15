using PocketHex.App;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Фон главного меню: та же комната и стол, камера, которую поставил автор (Cameraformainmenu),
    /// и персонаж игрока (в его раскраске из профиля) — сидит на борту бильярдного стола лицом к камере и болтает ногами.
    /// </summary>
    public sealed class MenuBackdrop : MonoBehaviour
    {
        // камера меню — её поставил автор (объект newcamerapoint в сцене MainMenu)
        public static readonly Vector3 CameraPosition = new Vector3(1.132f, 0.922f, 3.020f);
        public static readonly Vector3 CameraEuler = new Vector3(15.85f, 169.65f, 0f);
        public const float CameraFov = 60f;

        /// <summary>Где сидит персонаж: край ближнего к камере длинного борта, лицом к камере, ноги свисают и болтаются.</summary>
        public static readonly Vector3 SeatPoint = new Vector3(0.2f, 0.046f, 0.62f);

        [SerializeField] private CharacterAvatar characterPrefab;
        [SerializeField] private Camera menuCamera;
        [SerializeField] private float legsForward = 55f;
        [SerializeField] private float legsSwing = 15f;

        private CharacterAvatar _avatar;
        private Vector3 _camPos;
        private Quaternion _camRot;

        private void Start()
        {
            RoomLighting.SetupScene();
            if (menuCamera == null) menuCamera = Camera.main;
            if (menuCamera != null)
            {
                menuCamera.transform.SetPositionAndRotation(CameraPosition, Quaternion.Euler(CameraEuler));
                menuCamera.fieldOfView = CameraFov;
                _camPos = CameraPosition;
                _camRot = menuCamera.transform.rotation;
            }

            if (characterPrefab == null) return;
            _avatar = Instantiate(characterPrefab);
            _avatar.name = "MenuCharacter";
            _avatar.Apply(ProfileStore.Current.look);
            _avatar.SetShadows(true, true);
            Place();
        }

        /// <summary>Сесть на борт: таз на верхе борта, лицом к камере, ноги свисают наружу и болтаются.</summary>
        private void Place()
        {
            float seatAboveFloor = SeatPoint.y - HubLayout.FloorY;
            var root = new Vector3(SeatPoint.x, HubLayout.FloorY - CharacterAvatar.SitDrop(seatAboveFloor), SeatPoint.z);
            var toCam = CameraPosition - root;
            toCam.y = 0f;
            _avatar.transform.SetPositionAndRotation(root, Quaternion.LookRotation(toCam.normalized));
            _avatar.Sit(legsForward);
            _avatar.SeatedSwing = legsSwing;
        }

        private void Update()
        {
            if (menuCamera == null) return;
            // едва заметное «дыхание» камеры
            float t = Time.time;
            menuCamera.transform.SetPositionAndRotation(
                _camPos + new Vector3(Mathf.Sin(t * 0.31f) * 0.012f, Mathf.Sin(t * 0.43f) * 0.008f, 0f),
                _camRot * Quaternion.Euler(Mathf.Sin(t * 0.27f) * 0.25f, Mathf.Sin(t * 0.22f) * 0.35f, 0f));
        }

        /// <summary>Внешний вид поменялся (купил или надел вещь) — переодеть персонажа меню.</summary>
        public void RefreshLook()
        {
            if (_avatar != null) _avatar.Apply(ProfileStore.Current.look);
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        /// <summary>Подвинуть персонажа: «x,z,ноги вперёд,размах».</summary>
        public static string DebugPlace(string args)
        {
            var b = FindAnyObjectByType<MenuBackdrop>();
            if (b == null || b._avatar == null) return "нет фона меню";
            var v = System.Array.ConvertAll(args.Split(','), s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture));
            b.legsForward = v[2];
            b.legsSwing = v[3];
            float seatAboveFloor = SeatPoint.y - HubLayout.FloorY;
            var root = new Vector3(v[0], HubLayout.FloorY - CharacterAvatar.SitDrop(seatAboveFloor), v[1]);
            var toCam = CameraPosition - root;
            toCam.y = 0f;
            b._avatar.transform.SetPositionAndRotation(root, Quaternion.LookRotation(toCam.normalized));
            b._avatar.Sit(v[2]);
            b._avatar.SeatedSwing = v[3];
            return $"персонаж {root}";
        }
    }
}
