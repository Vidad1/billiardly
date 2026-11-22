using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PocketHex.App
{
    /// <summary>
    /// Graphics settings (the GRAPHICS tab, PlayerPrefs):
    ///  • preset Low / Medium / High — render scale, MSAA, shadows (distance, atlas, which lamps cast them), mirror quality;
    ///  • post-processing on / off (bloom, color grading, SMAA);
    ///  • FPS limit (works when VSync is off).
    /// High is the game as it was designed (plus 4x MSAA); Medium and Low save GPU time.
    /// The URP asset is copied at start, so the project file is never changed (not even in the Editor).
    /// </summary>
    public static class GraphicsQuality
    {
        public enum Preset { Low, Medium, High }

        private const string PresetKey = "BL_GfxPreset", PostKey = "BL_GfxPost", FpsKey = "BL_GfxFps";

        /// <summary>FPS limit options; 0 — no limit.</summary>
        public static readonly int[] FpsOptions = { 0, 60, 120, 144, 200, 300 };

        public static Preset Current
        {
            get => (Preset)Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, (int)Preset.High), 0, 2);
            set
            {
                PlayerPrefs.SetInt(PresetKey, (int)value);
                Apply();
            }
        }

        public static bool PostProcessing
        {
            get => PlayerPrefs.GetInt(PostKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(PostKey, value ? 1 : 0);
                Apply();
            }
        }

        /// <summary>FPS limit (0 — unlimited). Only when VSync is off: with VSync the monitor sets the pace.</summary>
        public static int FpsLimit
        {
            get => PlayerPrefs.GetInt(FpsKey, 0);
            set
            {
                PlayerPrefs.SetInt(FpsKey, Mathf.Max(0, value));
                ApplyFrameRate();
            }
        }

        // ------------------------------------------------------------------ what each preset means

        public static float RenderScale => Current switch { Preset.Low => 0.7f, Preset.Medium => 0.85f, _ => 1f };
        public static int Msaa => Current switch { Preset.Low => 1, Preset.Medium => 2, _ => 4 };
        public static float ShadowDistance => Current switch { Preset.Low => 6f, Preset.Medium => 8f, _ => 10f };
        public static int ShadowAtlas => Current == Preset.High ? 4096 : 2048;

        /// <summary>Mirror texture size and whether it updates only every other frame (Low).</summary>
        public static int MirrorResolution => Current switch { Preset.Low => 256, Preset.Medium => 384, _ => 512 };
        public static bool MirrorEveryOtherFrame => Current == Preset.Low;

        /// <summary>
        /// May a room lamp cast shadows? High — all of them; Medium — not the dim lanterns; Low — only the central lamp above the table
        /// (its shadows matter for the game: balls, cues, the table).
        /// </summary>
        public static bool AllowShadow(string lampName, bool centralPoolLamp) => Current switch
        {
            Preset.Low => centralPoolLamp,
            Preset.Medium => lampName != "LanternLight",
            _ => true,
        };

        /// <summary>Raised after any change (the mirror and the lamps re-read the settings).</summary>
        public static event System.Action Changed;

        // ------------------------------------------------------------------ applying

        private static UniversalRenderPipelineAsset _original, _copy;
        private static readonly Dictionary<Camera, (bool post, AntialiasingMode aa)> CameraDefaults = new Dictionary<Camera, (bool, AntialiasingMode)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded += (_, __) => Apply();
            Application.quitting += Restore;
            var runner = new GameObject("GraphicsQuality") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(runner);
            runner.AddComponent<CameraWatcher>();
            Apply();
        }

        public static void Apply()
        {
            ApplyPipeline();
            ApplyCameras();
            ApplyFrameRate();
            PocketHex.Gameplay.RoomLighting.ApplyShadowQuality();
            Changed?.Invoke();
        }

        private static void ApplyPipeline()
        {
            if (_copy == null)
            {
                _original = QualitySettings.renderPipeline as UniversalRenderPipelineAsset ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (_original == null) return;
                _copy = Object.Instantiate(_original);
                _copy.name = _original.name + " (runtime)";
                QualitySettings.renderPipeline = _copy;
            }

            _copy.renderScale = RenderScale;
            _copy.upscalingFilter = UpscalingFilterSelection.FSR; // sharper than bilinear when the scale is below 1
            _copy.msaaSampleCount = Msaa;
            _copy.shadowDistance = ShadowDistance;
            SetField(_copy, "m_AdditionalLightsShadowmapResolution", ShadowAtlas);
            SetField(_copy, "m_MainLightShadowmapResolution", ShadowAtlas);
        }

        private static void SetField(object target, string field, int value)
        {
            var f = typeof(UniversalRenderPipelineAsset).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(int)) f.SetValue(target, value);
            else if (f != null && f.FieldType.IsEnum) f.SetValue(target, System.Enum.ToObject(f.FieldType, value));
        }

        /// <summary>Post-processing and SMAA on every camera that had them (UI and mirror cameras stay as they were).</summary>
        internal static void ApplyCameras()
        {
            bool post = PostProcessing;
            foreach (var cam in Camera.allCameras)
                ApplyCamera(cam, post);
        }

        private static void ApplyCamera(Camera cam, bool post)
        {
            if (cam == null || cam.cameraType != CameraType.Game) return;
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data == null) return;
            if (!CameraDefaults.TryGetValue(cam, out var d))
            {
                d = (data.renderPostProcessing, data.antialiasing);
                CameraDefaults[cam] = d;
            }

            data.renderPostProcessing = d.post && post;
            data.antialiasing = post ? d.aa : AntialiasingMode.None;
        }

        private static void ApplyFrameRate()
        {
            int limit = FpsLimit;
            Application.targetFrameRate = GameSettings.VSync || limit <= 0 ? -1 : limit;
        }

        /// <summary>The Editor: give the project's own URP asset back when Play stops.</summary>
        private static void Restore()
        {
            if (_original != null) QualitySettings.renderPipeline = _original;
            if (_copy != null) Object.Destroy(_copy);
            _copy = null;
        }

        /// <summary>Cameras appear later (the room, the table, the mirror) — check them twice a second.</summary>
        private sealed class CameraWatcher : MonoBehaviour
        {
            private float _next;

            private void Update()
            {
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 0.5f;
                ApplyCameras();
            }
        }
    }
}
