using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Player settings (PlayerPrefs): mouse and view, screen, volume.
    /// The settings window is <see cref="PocketHex.UI.SettingsPanel"/> (main menu and pause in the room).
    /// </summary>
    public static class GameSettings
    {
        private const string SensKey = "PH_MouseSensitivity", InvertKey = "PH_InvertY", FovKey = "PH_FieldOfView";
        private const string MasterKey = "BL_VolumeMaster";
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

        /// <summary>Game volume 0..1 — the player's only sound slider (applies to all sound at once).
        /// Individual sound volumes are set in Unity: Resources/SoundLibrary.</summary>
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterKey, 0.8f);
            set
            {
                PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value));
                AudioListener.volume = MasterVolume;
            }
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
            get => PlayerPrefs.GetInt(VSyncKey, 0) == 1; // off by default: the FPS limit (120) keeps the frame rate even
            set
            {
                PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
                QualitySettings.vSyncCount = value ? 1 : 0;
                GraphicsQuality.Apply(); // the FPS limit works only without VSync
            }
        }

        /// <summary>Game mode — the pocket size in singleplayer and in the rooms this player hosts.</summary>
        public static PocketHex.Core.GameMode Mode
        {
            get => PocketHex.Core.GameModes.FromInt(PlayerPrefs.GetInt(ModeKey, (int)PocketHex.Core.GameModes.Default));
            set => PlayerPrefs.SetInt(ModeKey, (int)value);
        }

        private const string ModeKey = "BL_GameMode";

        /// <summary>Top view of the table: the player's choice is kept between turns, rounds and matches.</summary>
        public static bool TopView
        {
            get => PlayerPrefs.GetInt(TopViewKey, 0) == 1;
            set => PlayerPrefs.SetInt(TopViewKey, value ? 1 : 0);
        }

        private const string TopViewKey = "BL_TopView";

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

        /// <summary>On game start: volume, screen and vertical sync — as the player saved them.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnStart()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            ApplyScreen();
        }
    }
}
