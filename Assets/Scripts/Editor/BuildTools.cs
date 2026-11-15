using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace PocketHex.EditorTools
{
    /// <summary>Сборки игры (блок «Сборки» расширит это до Windows и Linux). Вызывается из меню или DevBridge.</summary>
    public static class BuildTools
    {
        [MenuItem("Billiardly/Собрать для macOS (Builds/Mac)", priority = 40)]
        public static void BuildMacMenu() => UnityEngine.Debug.Log("[Billiardly] " + BuildMac());

        /// <summary>Сборка для macOS в Builds/Mac/Billiardly.app. Возвращает итог одной строкой.</summary>
        public static string BuildMac()
        {
            SceneBuilder.ApplyProductSettings();
            RuntimeShaderAssets.Ensure();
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
