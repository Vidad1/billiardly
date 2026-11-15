using PocketHex.Core;
using PocketHex.Net;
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
    /// Данные, которые переходят из меню в комнату и матч (состав игроков, сеть). Живёт между сценами.
    /// Создаётся главным меню; если запустить сразу сцену Game, GameManager соберёт состав по умолчанию.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }

        public PlayerRoster Roster { get; private set; } = new PlayerRoster();

        /// <summary>Сетевая игра: состав комнаты ведёт <see cref="NetSession"/>, в Roster — только этот игрок.</summary>
        public bool Online { get; private set; }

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

        /// <summary>Ник игрока (из профиля).</summary>
        public static string PlayerName => PlayerProfile.CleanName(ProfileStore.Current.nickname);

        /// <summary>Одиночная игра: игрок и 1–3 бота.</summary>
        public void StartSingleMatch(int bots, int maxPlayers, BotLevel botLevel = BotLevel.Medium)
        {
            Online = false;
            Roster = new PlayerRoster(maxPlayers);
            Roster.Add(PlayerName);
            for (int i = 0; i < bots && !Roster.IsFull; i++) Roster.Add($"Bot {i + 1}", isBot: true).BotLevel = botLevel;
            SceneManager.LoadScene(SceneNames.Game);
        }

        /// <summary>Создать сетевую комнату (код появится в комнате).</summary>
        public void HostOnline() => Net().Host(PlayerName, ProfileStore.Current.look);

        /// <summary>Войти в сетевую комнату по коду.</summary>
        public void JoinOnline(string code) => Net().Join(code, PlayerName, ProfileStore.Current.look);

        /// <summary>Выйти из сетевой комнаты и вернуться в меню.</summary>
        public void LeaveOnline()
        {
            if (NetSession.Instance != null) NetSession.Instance.Leave();
            Online = false;
            GoToMenu();
        }

        private NetSession Net()
        {
            NetSession.ChatFactory ??= go => go.AddComponent<ChatBox>();
            var net = NetSession.GetOrCreate();
            net.Joined -= OnJoined;
            net.Joined += OnJoined;
            net.Disconnected -= OnDisconnected;
            net.Disconnected += OnDisconnected;
            return net;
        }

        /// <summary>Получили место в комнате — загружаем комнату-хаб.</summary>
        private void OnJoined()
        {
            var me = NetSession.Instance.Me;
            Online = true;
            Roster = new PlayerRoster(PlayerRoster.AbsoluteMaxPlayers);
            Roster.AddAt(new PlayerId(me.slot), me.name);
            SceneManager.LoadScene(SceneNames.Game);
        }

        private void OnDisconnected(string reason)
        {
            Online = false;
            if (SceneManager.GetActiveScene().name != SceneNames.MainMenu) GoToMenu();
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
