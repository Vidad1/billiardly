using PocketHex.App;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Main menu background: the same room and table, the camera placed by the author (Cameraformainmenu),
    /// and the player's character (in its profile colors) — sitting on the pool table rail facing the camera, swinging its legs.
    /// </summary>
    public sealed class MenuBackdrop : MonoBehaviour
    {
        // menu camera — placed by the author (object newcamerapoint in the MainMenu scene)
        public static readonly Vector3 CameraPosition = new Vector3(1.132f, 0.922f, 3.020f);
        public static readonly Vector3 CameraEuler = new Vector3(15.85f, 169.65f, 0f);
        public const float CameraFov = 60f;

        /// <summary>Where the character sits: the edge of the long rail nearest the camera, facing the camera, legs hanging and swinging.</summary>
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

        /// <summary>Sit on the rail: hips on top of the rail, facing the camera, legs hanging outside and swinging.</summary>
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
            // a barely visible "breathing" of the camera
            float t = Time.time;
            menuCamera.transform.SetPositionAndRotation(
                _camPos + new Vector3(Mathf.Sin(t * 0.31f) * 0.012f, Mathf.Sin(t * 0.43f) * 0.008f, 0f),
                _camRot * Quaternion.Euler(Mathf.Sin(t * 0.27f) * 0.25f, Mathf.Sin(t * 0.22f) * 0.35f, 0f));
        }

        /// <summary>The appearance changed (bought or put on an item) — redress the menu character.</summary>
        public void RefreshLook()
        {
            if (_avatar != null) _avatar.Apply(ProfileStore.Current.look);
        }

        // ------------------------------------------------------------------ game icon

        /// <summary>
        /// Capture a frame for the icon (square, no UI): the camera at pos looks at look.
        /// The light is a bit brighter during the frame (lamps and ambient ×brighten), then restored.
        /// </summary>
        public static Texture2D CaptureIcon(Vector3 pos, Vector3 look, float fov, int size, float brighten)
        {
            var go = new GameObject("IconCamera");
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            cam.fieldOfView = fov;
            cam.cullingMask = ~0;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var lights = FindObjectsByType<Light>();
            var saved = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                saved[i] = lights[i].intensity;
                lights[i].intensity *= brighten;
            }

            float ambient = RenderSettings.ambientIntensity;
            RenderSettings.ambientIntensity = ambient * brighten;

            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request))
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
            else cam.Render();

            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = active;

            for (int i = 0; i < lights.Length; i++) lights[i].intensity = saved[i];
            RenderSettings.ambientIntensity = ambient;
            cam.targetTexture = null;
            rt.Release();
            Destroy(go);
            return tex;
        }

        /// <summary>Debug (DevBridge): «x,y,z,lookX,lookY,lookZ,fov,brightness|path.png» — icon frame to a file.</summary>
        public static string DebugIcon(string args)
        {
            var parts = args.Split('|');
            var v = System.Array.ConvertAll(parts[0].Split(','), s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture));
            var tex = CaptureIcon(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]), v[6], 1024, v.Length > 7 ? v[7] : 1.25f);
            System.IO.File.WriteAllBytes(parts[1], tex.EncodeToPNG());
            Destroy(tex);
            return "icon: " + parts[1];
        }

        // ------------------------------------------------------------------ debug (DevBridge)

        /// <summary>Move the character: «x,z,legs forward,swing».</summary>
        public static string DebugPlace(string args)
        {
            var b = FindAnyObjectByType<MenuBackdrop>();
            if (b == null || b._avatar == null) return "no menu backdrop";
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
            return $"character {root}";
        }
    }
}
