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
        public enum Preset { Low, Medium, High, Custom }

        /// <summary>Every graphics option on its own (what the GRAPHICS tab edits before APPLY).</summary>
        [System.Serializable]
        public struct Options
        {
            public int Render;   // 0..2 — render scale 70 / 85 / 100 % and the mirror 256 (every other frame) / 384 / 512
            public int Msaa;     // 0..3 — off / 2x / 4x / 8x
            public int Shadows;  // 0..2 — table lamp only, 6 m, 2048 / no lanterns, 8 m / all lamps, 10 m, 4096
            public bool Post;    // post-processing: color grading, vignette, tonemapping
            public bool Bloom;
            public bool Smaa;
            public int Fps;      // 0 — no limit

            public static Options For(Preset p) => p switch
            {
                Preset.Low => new Options { Render = 0, Msaa = 0, Shadows = 0, Post = true, Bloom = false, Smaa = true },
                Preset.Medium => new Options { Render = 1, Msaa = 1, Shadows = 1, Post = true, Bloom = true, Smaa = true },
                _ => new Options { Render = 2, Msaa = 2, Shadows = 2, Post = true, Bloom = true, Smaa = true },
            };

            /// <summary>Which preset these options are (FPS doesn't count), or Custom.</summary>
            public Preset Preset
            {
                get
                {
                    for (var p = Preset.Low; p <= Preset.High; p++)
                    {
                        var o = For(p);
                        if (o.Render == Render && o.Msaa == Msaa && o.Shadows == Shadows && o.Post == Post && o.Bloom == Bloom && o.Smaa == Smaa) return p;
                    }

                    return Preset.Custom;
                }
            }
        }

        private const string LegacyPresetKey = "BL_GfxPreset", PostKey = "BL_GfxPost", FpsKey = "BL_GfxFps",
            RenderKey = "BL_GfxRender", MsaaKey = "BL_GfxMsaa", ShadowKey = "BL_GfxShadows", BloomKey = "BL_GfxBloom", SmaaKey = "BL_GfxSmaa";

        /// <summary>FPS limit options; 0 — no limit.</summary>
        public static readonly int[] FpsOptions = { 0, 60, 120, 144, 200, 300 };

        private static Options? _cached;

        /// <summary>
        /// What a new player starts with (chosen by the author): full render scale, MSAA 2x, all lamp shadows,
        /// post-processing and bloom, no SMAA, FPS limited to 120 (VSync is off by default — see GameSettings.VSync).
        /// </summary>
        public static readonly Options Default = new Options { Render = 2, Msaa = 1, Shadows = 2, Post = true, Bloom = true, Smaa = false, Fps = 120 };

        /// <summary>The saved options (the first time — from the old preset if there was one).</summary>
        public static Options Current
        {
            get
            {
                if (_cached.HasValue) return _cached.Value;
                var o = PlayerPrefs.HasKey(LegacyPresetKey) ? Options.For((Preset)Mathf.Clamp(PlayerPrefs.GetInt(LegacyPresetKey), 0, 2)) : Default;
                o.Render = Mathf.Clamp(PlayerPrefs.GetInt(RenderKey, o.Render), 0, 2);
                o.Msaa = Mathf.Clamp(PlayerPrefs.GetInt(MsaaKey, o.Msaa), 0, 3);
                o.Shadows = Mathf.Clamp(PlayerPrefs.GetInt(ShadowKey, o.Shadows), 0, 2);
                o.Post = PlayerPrefs.GetInt(PostKey, o.Post ? 1 : 0) == 1;
                o.Bloom = PlayerPrefs.GetInt(BloomKey, o.Bloom ? 1 : 0) == 1;
                o.Smaa = PlayerPrefs.GetInt(SmaaKey, o.Smaa ? 1 : 0) == 1;
                o.Fps = Mathf.Max(0, PlayerPrefs.GetInt(FpsKey, o.Fps));
                _cached = o;
                return o;
            }
        }

        /// <summary>APPLY: save the options and use them now.</summary>
        public static void Set(Options o)
        {
            PlayerPrefs.SetInt(RenderKey, o.Render);
            PlayerPrefs.SetInt(MsaaKey, o.Msaa);
            PlayerPrefs.SetInt(ShadowKey, o.Shadows);
            PlayerPrefs.SetInt(PostKey, o.Post ? 1 : 0);
            PlayerPrefs.SetInt(BloomKey, o.Bloom ? 1 : 0);
            PlayerPrefs.SetInt(SmaaKey, o.Smaa ? 1 : 0);
            PlayerPrefs.SetInt(FpsKey, o.Fps);
            PlayerPrefs.Save();
            _cached = o;
            Apply();
        }

        public static bool PostProcessing => Current.Post;
        public static int FpsLimit => Current.Fps;

        // ------------------------------------------------------------------ what each option means

        public static float RenderScale => Current.Render switch { 0 => 0.7f, 1 => 0.85f, _ => 1f };
        public static int Msaa => Current.Msaa switch { 0 => 1, 1 => 2, 2 => 4, _ => 8 };
        public static float ShadowDistance => Current.Shadows switch { 0 => 6f, 1 => 8f, _ => 10f };
        public static int ShadowAtlas => Current.Shadows == 2 ? 4096 : 2048;

        /// <summary>Mirror texture size and whether it updates only every other frame (the lowest render quality).</summary>
        public static int MirrorResolution => Current.Render switch { 0 => 256, 1 => 384, _ => 512 };
        public static bool MirrorEveryOtherFrame => Current.Render == 0;

        /// <summary>
        /// May a room lamp cast shadows? High — all of them; Medium — not the dim lanterns; Low — only the central lamp above the table
        /// (its shadows matter for the game: balls, cues, the table).
        /// </summary>
        public static bool AllowShadow(string lampName, bool centralPoolLamp) => Current.Shadows switch
        {
            0 => centralPoolLamp,
            1 => lampName != "LanternLight",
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
            foreach (var cam in Camera.allCameras)
                ApplyCamera(cam, true);
            ApplyVolumes();
        }

        private static readonly Dictionary<VolumeComponent, bool> VolumeDefaults = new Dictionary<VolumeComponent, bool>();

        /// <summary>
        /// Bloom and color grading are switched in the volumes' own copies of their profiles (volume.profile — the asset isn't changed).
        /// Color Adjustments stays on: the cards grey the room out with it.
        /// </summary>
        private static void ApplyVolumes()
        {
            var o = Current;
            foreach (var volume in Object.FindObjectsByType<Volume>())
            {
                if (volume.sharedProfile == null) continue;
                foreach (var c in volume.profile.components)
                {
                    if (c == null || c is ColorAdjustments) continue;
                    if (!VolumeDefaults.TryGetValue(c, out bool was)) VolumeDefaults[c] = was = c.active;
                    c.active = was && (c is Bloom ? o.Bloom : o.Post);
                }
            }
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

            var o = Current;
            data.renderPostProcessing = d.post && (o.Post || o.Bloom || o.Smaa);
            data.antialiasing = o.Smaa ? d.aa : AntialiasingMode.None;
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
