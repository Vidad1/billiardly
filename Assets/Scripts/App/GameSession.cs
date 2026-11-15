using PocketHex.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PocketHex.App
{
    public static class SceneNames
    {
        public const string MainMenu = "MainMenu";
        public const string Game = "Game";
    }

    /// <summary>
    /// Данные, которые переходят из меню в матч (состав игроков). Живёт между сценами.
    /// Создаётся главным меню; если запустить сразу сцену Game, GameManager соберёт состав по умолчанию.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }

        public PlayerRoster Roster { get; private set; } = new PlayerRoster();

        public static GameSession GetOrCreate()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[GameSession]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GameSession>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Локальная игра на одном компьютере: люди по очереди + боты.</summary>
        public void StartLocalMatch(int humans, int bots, int maxPlayers, BotLevel botLevel = BotLevel.Medium)
        {
            Roster = new PlayerRoster(maxPlayers);
            for (int i = 0; i < humans && !Roster.IsFull; i++) Roster.Add($"Player {i + 1}");
            for (int i = 0; i < bots && !Roster.IsFull; i++) Roster.Add($"Bot {i + 1}", isBot: true).BotLevel = botLevel;
            SceneManager.LoadScene(SceneNames.Game);
        }

        public static void GoToMenu() => SceneManager.LoadScene(SceneNames.MainMenu);

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
