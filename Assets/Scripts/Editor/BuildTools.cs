using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace PocketHex.EditorTools
{
    /// <summary>Game builds (the "Builds" block will extend this to Windows and Linux). Called from the menu or DevBridge.</summary>
    public static class BuildTools
    {
        public const string IconPath = "Assets/Textures/Icon/AppIcon.png";

        /// <summary>
        /// Game icon for Windows, macOS and Linux (one image for all sizes; Unity makes the .ico and .icns itself).
        /// The source frame is Art/Icon/icon_source.png (captured in game: MenuBackdrop.CaptureIcon), rounding and margin — ffmpeg.
        /// </summary>
        [MenuItem("Billiardly/Поставить иконку игры", priority = 39)]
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
            if (icon == null) return "нет иконки " + IconPath;
            // default icon (all platforms) and every desktop size
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            var sizes = PlayerSettings.GetIconSizes(UnityEditor.Build.NamedBuildTarget.Standalone, IconKind.Any);
            var all = new UnityEngine.Texture2D[sizes.Length];
            for (int i = 0; i < all.Length; i++) all[i] = icon;
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Standalone, all, IconKind.Any);
            AssetDatabase.SaveAssets();
            return $"иконка поставлена: {IconPath}, размеров для Windows/macOS/Linux: {sizes.Length}";
        }

        [MenuItem("Billiardly/Собрать для macOS (Builds/Mac)", priority = 40)]
        public static void BuildMacMenu() => UnityEngine.Debug.Log("[Billiardly] " + BuildMac());

        /// <summary>macOS build into Builds/Mac/Billiardly.app. Returns the result as one line.</summary>
        public static string BuildMac()
        {
            SceneBuilder.ApplyProductSettings();
            RuntimeShaderAssets.Ensure();
            SetAppIcon();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = "Builds/Mac/Billiardly.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            });
            var s = report.summary;
            string errors = string.Join(" | ", report.steps.SelectMany(st => st.messages).Where(m => m.type == UnityEngine.LogType.Error).Select(m => m.content).Take(5));
            return $"{s.result} за {s.totalTime.TotalSeconds:0} с, {s.totalSize / (1024 * 1024)} МБ, ошибок {s.totalErrors} {errors}";
        }
    }
}
