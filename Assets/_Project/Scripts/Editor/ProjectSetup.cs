using System.IO;
using System.Linq;
using PocketHex.Game.App;
using PocketHex.Game.Configs;
using PocketHex.Game.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PocketHex.Editor
{
    /// <summary>
    /// Создаёт сцены Boot/Menu/Game, ассеты настроек и прописывает сцены в Build Settings.
    /// Запускается автоматически, если чего-то не хватает, и вручную: меню Pocket Hex → Setup.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        private const string Root = "Assets/_Project";
        private const string ScenesDir = Root + "/Scenes";
        private const string ConfigsDir = Root + "/Resources/Configs";

        public static readonly string BootScene = $"{ScenesDir}/{SceneNames.Boot}.unity";
        public static readonly string MenuScene = $"{ScenesDir}/{SceneNames.Menu}.unity";
        public static readonly string GameScene = $"{ScenesDir}/{SceneNames.Game}.unity";

        static ProjectSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (!IsComplete()) Run();
            };
        }

        private static bool IsComplete() =>
            File.Exists(BootScene) && File.Exists(MenuScene) && File.Exists(GameScene) &&
            File.Exists($"{ConfigsDir}/GameConfig.asset") && File.Exists($"{ConfigsDir}/TableConfig.asset");

        [MenuItem("Pocket Hex/Setup (сцены и настройки)", priority = 0)]
        public static void Run()
        {
            Directory.CreateDirectory(ScenesDir);
            Directory.CreateDirectory(ConfigsDir);
            AssetDatabase.Refresh();

            CreateConfig<GameConfig>($"{ConfigsDir}/GameConfig.asset");
            CreateConfig<TableConfig>($"{ConfigsDir}/TableConfig.asset");

            CreateScene(BootScene, "Boot", typeof(BootLoader));
            CreateScene(MenuScene, "Menu", typeof(MainMenu));
            CreateScene(GameScene, "Match", typeof(MatchBootstrap));

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScene, true),
                new EditorBuildSettingsScene(MenuScene, true),
                new EditorBuildSettingsScene(GameScene, true),
            };

            PlayerSettings.productName = "Pocket Hex";
            PlayerSettings.companyName = "PocketHex";

            AssetDatabase.SaveAssets();
            Debug.Log("[Pocket Hex] Setup готов: сцены Boot/Menu/Game, настройки в Resources/Configs.");
        }

        private static void CreateConfig<T>(string path) where T : ScriptableObject
        {
            if (File.Exists(path)) return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
        }

        private static void CreateScene(string path, string rootName, System.Type component)
        {
            if (File.Exists(path)) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var go = new GameObject(rootName);
            go.AddComponent(component);
            EditorSceneManager.MoveGameObjectToScene(go, scene);
            EditorSceneManager.SaveScene(scene, path);
            EditorSceneManager.CloseScene(scene, true);
        }

        [MenuItem("Pocket Hex/Открыть сцену Game", priority = 20)]
        public static void OpenGame() => OpenScene(GameScene);

        [MenuItem("Pocket Hex/Открыть сцену Boot (запуск с меню)", priority = 21)]
        public static void OpenBoot() => OpenScene(BootScene);

        private static void OpenScene(string path)
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        /// <summary>Проверка: все ли сцены в Build Settings на месте.</summary>
        [MenuItem("Pocket Hex/Проверить Build Settings", priority = 40)]
        public static void CheckBuildSettings()
        {
            var missing = EditorBuildSettings.scenes.Where(s => !File.Exists(s.path)).Select(s => s.path).ToArray();
            Debug.Log(missing.Length == 0 ? "[Pocket Hex] Build Settings в порядке" : $"[Pocket Hex] Нет сцен: {string.Join(", ", missing)}");
        }
    }
}
