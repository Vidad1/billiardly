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
    ///  • preset Low / Medium / High / Ultra — render scale, MSAA, shadows (distance, atlas, which lamps cast them), mirror quality;
    ///  • post-processing on / off (bloom, color grading, SMAA);
    ///  • FPS limit (works when VSync is off).
    /// Ultra is the game as it was designed (plus 4x MSAA); High and Medium save GPU time; Low is the plainest (for weak computers).
    /// Render and shadows have four levels each (0 — Low … 3 — Ultra); before block 25 they had three (Medium, High, Ultra of today),
    /// so the old saved values are read one level up.
    /// The URP asset is copied at start, so the project file is never changed (not even in the Editor).
    /// </summary>
    public static class GraphicsQuality
    {
        public enum Preset { Low, Medium, High, Ultra, Custom }

        /// <summary>Every graphics option on its own (what the GRAPHICS tab edits before APPLY).</summary>
        [System.Serializable]
        public struct Options
        {
            public int Render;   // 0..3 — render scale 60 / 70 / 85 / 100 %, the mirror 128 / 256 (both every other frame) / 384 / 512, ambient occlusion off / off / light / normal
            public int Msaa;     // 0..3 — off / 2x / 4x / 8x
            public int Shadows;  // 0..3 — only the middle pool lamp, 5 m, 512 / no lanterns, 6 m, 1024 (none in the mirror at both) / all lamps, 8 m, 2048 / all lamps, 10 m, 4096
            public bool Post;    // post-processing: color grading, vignette, tonemapping
            public bool Bloom;
            public bool Smaa;
            public int Fps;      // 0 — no limit

            public static Options For(Preset p) => p switch
            {
                // SMAA is off in every preset: only the player turns it on
                Preset.Low => new Options { Render = 0, Msaa = 0, Shadows = 0, Post = true, Bloom = false, Smaa = false },
                Preset.Medium => new Options { Render = 1, Msaa = 0, Shadows = 1, Post = true, Bloom = false, Smaa = false },
                Preset.High => new Options { Render = 2, Msaa = 1, Shadows = 2, Post = true, Bloom = true, Smaa = false },
                _ => new Options { Render = 3, Msaa = 2, Shadows = 3, Post = true, Bloom = true, Smaa = false },
            };

            /// <summary>Which preset these options are (FPS doesn't count), or Custom.</summary>
            public Preset Preset
            {
                get
                {
                    for (var p = Preset.Low; p <= Preset.Ultra; p++)
                    {
                        var o = For(p);
                        if (o.Render == Render && o.Msaa == Msaa && o.Shadows == Shadows && o.Post == Post && o.Bloom == Bloom && o.Smaa == Smaa) return p;
                    }

                    return Preset.Custom;
                }
            }
        }

        private const string LegacyPresetKey = "BL_GfxPreset", PostKey = "BL_GfxPost", FpsKey = "BL_GfxFps",
            RenderKey = "BL_GfxRender4", MsaaKey = "BL_GfxMsaa", ShadowKey = "BL_GfxShadows4",
            OldRenderKey = "BL_GfxRender", OldShadowKey = "BL_GfxShadows", BloomKey = "BL_GfxBloom", SmaaKey = "BL_GfxSmaa";

        /// <summary>FPS limit options; 0 — no limit.</summary>
        public static readonly int[] FpsOptions = { 0, 60, 120, 144, 200, 300 };

        private static Options? _cached;

        /// <summary>
        /// What a new player starts with (chosen by the author): full render scale, MSAA 2x, all lamp shadows,
        /// post-processing and bloom, no SMAA, FPS limited to 120 (VSync is off by default — see GameSettings.VSync).
        /// </summary>
        public static readonly Options Default = new Options { Render = 3, Msaa = 1, Shadows = 3, Post = true, Bloom = true, Smaa = false, Fps = 120 };

        /// <summary>The saved options (the first time — from the old preset if there was one).</summary>
        public static Options Current
        {
            get
            {
                if (_cached.HasValue) return _cached.Value;
                // the oldest saves had just a preset (then Low / Medium / High — today's Medium / High / Ultra)
                var o = PlayerPrefs.HasKey(LegacyPresetKey) ? Options.For((Preset)(Mathf.Clamp(PlayerPrefs.GetInt(LegacyPresetKey), 0, 2) + 1)) : Default;
                // render and shadows saved with three levels: one level up (there is a new, lower one under them)
                if (PlayerPrefs.HasKey(OldRenderKey)) o.Render = Mathf.Clamp(PlayerPrefs.GetInt(OldRenderKey), 0, 2) + 1;
                if (PlayerPrefs.HasKey(OldShadowKey)) o.Shadows = Mathf.Clamp(PlayerPrefs.GetInt(OldShadowKey), 0, 2) + 1;
                o.Render = Mathf.Clamp(PlayerPrefs.GetInt(RenderKey, o.Render), 0, 3);
                o.Msaa = Mathf.Clamp(PlayerPrefs.GetInt(MsaaKey, o.Msaa), 0, 3);
                o.Shadows = Mathf.Clamp(PlayerPrefs.GetInt(ShadowKey, o.Shadows), 0, 3);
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

        /// <summary>Render scale for a render level (the GRAPHICS tab shows it as a percentage).</summary>
        public static float ScaleFor(int render) => render switch { 0 => 0.6f, 1 => 0.7f, 2 => 0.85f, _ => 1f };

        public static float RenderScale => ScaleFor(Current.Render);
        public static int Msaa => Current.Msaa switch { 0 => 1, 1 => 2, 2 => 4, _ => 8 };
        public static float ShadowDistance => Current.Shadows switch { 0 => 5f, 1 => 6f, 2 => 8f, _ => 10f };
        public static int ShadowAtlas => Current.Shadows switch { 0 => 512, 1 => 1024, 2 => 2048, _ => 4096 };

        /// <summary>Does the mirror camera draw lamp shadows (Low and Medium — no; High — yes, at the mirror's smaller size).</summary>
        public static bool MirrorShadows => Current.Shadows > 1;

        /// <summary>Mirror texture size and whether it updates only every other frame (the two lowest render levels).</summary>
        public static int MirrorResolution => Current.Render switch { 0 => 128, 1 => 256, 2 => 384, _ => 512 };
        public static bool MirrorEveryOtherFrame => Current.Render <= 1;

        /// <summary>
        /// May a room lamp cast shadows? Ultra and High — all of them (High at a smaller atlas); Medium — all but the small wall lanterns;
        /// Low — only the middle lamp over the pool table (the balls still have shadows).
        /// </summary>
        public static bool AllowShadow(string lampName, bool centralPoolLamp) => Current.Shadows switch
        {
            0 => centralPoolLamp,
            1 => lampName != "LanternLight" && lampName != "WindowLanternLight",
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
            // no material samples the camera's color copy (_CameraOpaqueTexture) — making it every frame only cost time
            _copy.supportsCameraOpaqueTexture = false;
            ApplyAmbientOcclusion();
        }

        // ------------------------------------------------------------------ ambient occlusion (SSAO)

        private static ScriptableRendererData _rendererCopy;
        private static ScriptableRendererFeature _ssao;

        /// <summary>
        /// SSAO follows the render quality: Low and Medium — off; High — half resolution, few samples; Ultra — half resolution, normal samples.
        /// It reads the depth the frame already has (no second pass of the whole scene for normals).
        /// Changed on runtime copies of the renderer and the feature — the project's assets stay as they are.
        /// </summary>
        private static void ApplyAmbientOcclusion()
        {
            if (_rendererCopy == null && !CopyRenderer()) return;
            if (_ssao == null) return;
            int q = Current.Render;
            _ssao.SetActive(q > 1);
            var field = _ssao.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance);
            var st = field?.GetValue(_ssao);
            if (st != null)
            {
                SetSetting(st, "Downsample", true);
                SetSetting(st, "Source", "Depth");
                SetSetting(st, "Samples", q >= 3 ? "Medium" : "Low");
                SetSetting(st, "BlurQuality", q >= 3 ? "Medium" : "Low");
                field.SetValue(_ssao, st);
            }

            _rendererCopy.SetDirty();
        }

        private static bool CopyRenderer()
        {
            var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            if (list?.GetValue(_copy) is not ScriptableRendererData[] datas || datas.Length == 0 || datas[0] == null) return false;
            _rendererCopy = Object.Instantiate(datas[0]);
            _rendererCopy.name = datas[0].name + " (runtime)";
            var features = _rendererCopy.rendererFeatures;
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i] == null || !features[i].GetType().Name.Contains("AmbientOcclusion")) continue;
                _ssao = Object.Instantiate(features[i]);
                _ssao.name = features[i].name;
                features[i] = _ssao;
            }

            var copyList = (ScriptableRendererData[])datas.Clone();
            copyList[0] = _rendererCopy;
            list.SetValue(_copy, copyList);
            return true;
        }

        private static void SetSetting(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f == null) return;
            if (f.FieldType.IsEnum && value is string text) f.SetValue(target, System.Enum.Parse(f.FieldType, text));
            else if (f.FieldType == value.GetType()) f.SetValue(target, value);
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
            if (_rendererCopy != null) Object.Destroy(_rendererCopy);
            if (_ssao != null) Object.Destroy(_ssao);
            _copy = null;
            _rendererCopy = null;
            _ssao = null;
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
