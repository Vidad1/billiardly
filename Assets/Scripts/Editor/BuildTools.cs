using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace PocketHex.EditorTools
{
    /// <summary>Game builds for macOS, Windows and Linux. Called from the menu or DevBridge.</summary>
    public static class BuildTools
    {
        public const string IconPath = "Assets/Textures/Icon/AppIcon.png";

        /// <summary>
        /// Game icon for Windows, macOS and Linux (one image for all sizes; Unity makes the .ico and .icns itself).
        /// The source frame is Art/Icon/icon_source.png (captured in game: MenuBackdrop.CaptureIcon), rounding and margin — ffmpeg.
        /// </summary>
        [MenuItem("Billiardly/Set Game Icon", priority = 39)]
        public static void SetIconMenu() => UnityEngine.Debug.Log("[Billiardly] " + SetAppIcon());

        public static string SetAppIcon()
        {
            if (AssetImporter.GetAtPath(IconPath) is TextureImporter imp)
            {
                imp.textureType = TextureImporterType.Default;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.maxTextureSize = 1024;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }

            var icon = AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>(IconPath);
            if (icon == null) return "no icon " + IconPath;
            // default icon (all platforms) and every desktop size
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            var sizes = PlayerSettings.GetIconSizes(UnityEditor.Build.NamedBuildTarget.Standalone, IconKind.Any);
            var all = new UnityEngine.Texture2D[sizes.Length];
            for (int i = 0; i < all.Length; i++) all[i] = icon;
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Standalone, all, IconKind.Any);
            AssetDatabase.SaveAssets();
            return $"icon set: {IconPath}, sizes for Windows/macOS/Linux: {sizes.Length}";
        }

        [MenuItem("Billiardly/Build for macOS (Builds/Mac)", priority = 40)]
        public static void BuildMacMenu() => UnityEngine.Debug.Log("[Billiardly] " + BuildMac());

        [MenuItem("Billiardly/Build for Windows (Builds/Windows)", priority = 41)]
        public static void BuildWindowsMenu() => UnityEngine.Debug.Log("[Billiardly] " + BuildWindows());

        [MenuItem("Billiardly/Build for Linux (Builds/Linux)", priority = 42)]
        public static void BuildLinuxMenu() => UnityEngine.Debug.Log("[Billiardly] " + BuildLinux());

        /// <summary>macOS build into Builds/Mac/Billiardly.app. Returns the result as one line.</summary>
        public static string BuildMac() => Build(BuildTarget.StandaloneOSX, "Builds/Mac/Billiardly.app");

        /// <summary>Windows 64-bit build into Builds/Windows/Billiardly.exe.</summary>
        public static string BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/Billiardly.exe");

        /// <summary>Linux 64-bit build into Builds/Linux/Billiardly.x86_64 (pack it as .tar.gz so the file stays executable).</summary>
        public static string BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Builds/Linux/Billiardly.x86_64");

        /// <summary>
        /// One build with the same name on every platform (the README refers to "Billiardly").
        /// Do not ship the "*_DoNotShipItWithYourGame" / "*_ButDontShipItWithYourGame" folders next to the build.
        /// </summary>
        private static string Build(BuildTarget target, string path)
        {
            SceneBuilder.ApplyProductSettings();
            RuntimeShaderAssets.Ensure();
            SetAppIcon();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var s = report.summary;
            string errors = string.Join(" | ", report.steps.SelectMany(st => st.messages).Where(m => m.type == UnityEngine.LogType.Error).Select(m => m.content).Take(5));
            return $"{target}: {s.result} in {s.totalTime.TotalSeconds:0} s, {s.totalSize / (1024 * 1024)} MB, errors {s.totalErrors} {errors}";
        }
    }
}
