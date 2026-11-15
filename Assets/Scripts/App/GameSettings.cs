using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Настройки игрока (PlayerPrefs): мышь и обзор, экран, громкость.
    /// Окно настроек — <see cref="PocketHex.UI.SettingsPanel"/> (главное меню и пауза в комнате).
    /// </summary>
    public static class GameSettings
    {
        private const string SensKey = "PH_MouseSensitivity", InvertKey = "PH_InvertY", FovKey = "PH_FieldOfView";
        private const string MasterKey = "BL_VolumeMaster", MusicKey = "BL_VolumeMusic", EffectsKey = "BL_VolumeEffects";
        private const string FullscreenKey = "BL_Fullscreen", VSyncKey = "BL_VSync";

        public const float MinSensitivity = 0.02f, MaxSensitivity = 0.5f, DefaultSensitivity = 0.12f;
        public const float MinFov = 55f, MaxFov = 95f;

        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(SensKey, DefaultSensitivity);
            set => PlayerPrefs.SetFloat(SensKey, Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
        }

        public static bool InvertY
        {
            get => PlayerPrefs.GetInt(InvertKey, 0) == 1;
            set => PlayerPrefs.SetInt(InvertKey, value ? 1 : 0);
        }

        public static float FieldOfView
        {
            get => PlayerPrefs.GetFloat(FovKey, 70f);
            set => PlayerPrefs.SetFloat(FovKey, Mathf.Clamp(value, MinFov, MaxFov));
        }

        /// <summary>Общая громкость 0..1 (сразу применяется ко всему звуку игры).</summary>
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterKey, 0.8f);
            set
            {
                PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value));
                AudioListener.volume = MasterVolume;
            }
        }

        /// <summary>Музыка 0..1 (для блока «Звук»).</summary>
        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 0.6f);
            set => PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value));
        }

        /// <summary>Звуки игры 0..1 (удары, шары, карты).</summary>
        public static float EffectsVolume
        {
            get => PlayerPrefs.GetFloat(EffectsKey, 1f);
            set => PlayerPrefs.SetFloat(EffectsKey, Mathf.Clamp01(value));
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                ApplyScreen();
            }
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
                QualitySettings.vSyncCount = value ? 1 : 0;
            }
        }

        public static void Save() => PlayerPrefs.Save();

        private static void ApplyScreen()
        {
#if !UNITY_EDITOR
            bool full = PlayerPrefs.GetInt(FullscreenKey, 1) == 1;
            if (full != Screen.fullScreen)
            {
                if (full) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                else Screen.SetResolution(Mathf.RoundToInt(Display.main.systemWidth * 0.75f), Mathf.RoundToInt(Display.main.systemHeight * 0.75f), FullScreenMode.Windowed);
            }
#endif
        }

        /// <summary>При запуске игры: громкость, экран, вертикальная синхронизация — как сохранил игрок.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnStart()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            ApplyScreen();
        }
    }
}
