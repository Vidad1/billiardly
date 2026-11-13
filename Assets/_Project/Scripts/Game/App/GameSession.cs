using System;
using PocketHex.Core.Players;
using PocketHex.Core.Rules;
using PocketHex.Core.Table;
using PocketHex.Game.Configs;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PocketHex.Game.App
{
    /// <summary>Экраны приложения верхнего уровня.</summary>
    public enum AppState
    {
        Boot,
        Menu,
        Lobby,   // сетевое лобби (блок «Мультиплеер»)
        Match,
        Results,
    }

    public static class SceneNames
    {
        public const string Boot = "Boot";
        public const string Menu = "Menu";
        public const string Game = "Game";
    }

    /// <summary>
    /// Живёт всё время работы игры (DontDestroyOnLoad): настройки, состав игроков, текущий экран.
    /// Если нажать Play прямо в сцене Game, сессия создастся сама с игроком и ботом — удобно для отладки.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }

        public GameRules Rules { get; private set; }
        public TableSpec Table { get; private set; }
        public GameConfig GameConfig { get; private set; }
        public TableConfig TableConfig { get; private set; }
        public PlayerRoster Roster { get; private set; }
        public AppState State { get; private set; } = AppState.Boot;

        public event Action<AppState> StateChanged;

        public static GameSession EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[GameSession]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GameSession>();
            Instance.LoadConfigs();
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
            if (Rules == null) LoadConfigs();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LoadConfigs()
        {
            GameConfig = GameConfig.LoadOrDefault();
            TableConfig = TableConfig.LoadOrDefault();
            Rules = GameConfig.ToRules();
            Table = TableConfig.ToSpec();
            Roster = new PlayerRoster(Rules.MaxPlayers);
        }

        public void SetState(AppState state)
        {
            if (State == state) return;
            State = state;
            Debug.Log($"[GameSession] → {state}");
            StateChanged?.Invoke(state);
        }

        public void GoToMenu()
        {
            SetState(AppState.Menu);
            SceneManager.LoadScene(SceneNames.Menu);
        }

        /// <summary>Локальная игра на одном компьютере: люди по очереди + боты.</summary>
        public void StartLocalMatch(int humans, int bots)
        {
            Roster = new PlayerRoster(Rules.MaxPlayers);
            for (int i = 0; i < humans && !Roster.IsFull; i++) Roster.Add($"Игрок {i + 1}");
            for (int i = 0; i < bots && !Roster.IsFull; i++) Roster.Add($"Бот {i + 1}", isBot: true);
            SetState(AppState.Match);
            SceneManager.LoadScene(SceneNames.Game);
        }

        /// <summary>Сцена Game запущена напрямую из редактора — создать состав по умолчанию.</summary>
        public void EnsureDefaultRoster()
        {
            if (Roster.Count > 0) return;
            Roster.Add("Игрок 1");
            Roster.Add("Бот 1", isBot: true);
            SetState(AppState.Match);
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
