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
    /// Data passed from the menu to the room and the match (player roster, network). Lives between scenes.
    /// Created by the main menu; if the Game scene is started directly, GameManager builds a default roster.
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }

        public PlayerRoster Roster { get; private set; } = new PlayerRoster();

        /// <summary>Online game: the room roster is run by <see cref="NetSession"/>, Roster holds only this player.</summary>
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

        /// <summary>Player nickname (from the profile).</summary>
        public static string PlayerName => PlayerProfile.CleanName(ProfileStore.Current.nickname);

        /// <summary>The tutorial: a guided singleplayer game against a friendly coach bot (see Gameplay.Tutorial).</summary>
        public bool Tutorial { get; private set; }

        public const string CoachName = "Coach";

        public void StartTutorial()
        {
            Online = false;
            Tutorial = true;
            Roster = new PlayerRoster(2);
            Roster.Add(PlayerName);
            Roster.Add(Loc.T(CoachName), isBot: true).BotLevel = BotLevel.Easy;
            SceneManager.LoadScene(SceneNames.Game);
        }

        /// <summary>Singleplayer: the player and 1–3 bots.</summary>
        public void StartSingleMatch(int bots, int maxPlayers, BotLevel botLevel = BotLevel.Medium)
        {
            Online = false;
            Tutorial = false;
            Roster = new PlayerRoster(maxPlayers);
            Roster.Add(PlayerName);
            for (int i = 0; i < bots && !Roster.IsFull; i++) Roster.Add(Loc.F("Bot {0}", i + 1), isBot: true).BotLevel = botLevel;
            SceneManager.LoadScene(SceneNames.Game);
        }

        /// <summary>Create an online room (the code appears in the room).</summary>
        public void HostOnline() => Net().Host(PlayerName, ProfileStore.Current.look);

        /// <summary>Join an online room by code.</summary>
        public void JoinOnline(string code) => Net().Join(code, PlayerName, ProfileStore.Current.look);

        /// <summary>Leave the online room and return to the menu.</summary>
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

        /// <summary>Got a slot in the room — load the hub room.</summary>
        private void OnJoined()
        {
            var me = NetSession.Instance.Me;
            Online = true;
            Tutorial = false;
            Roster = new PlayerRoster(PlayerRoster.AbsoluteMaxPlayers);
            Roster.AddAt(new PlayerId(me.slot), me.name);
            SceneManager.LoadScene(SceneNames.Game);
        }

        private void OnDisconnected(string reason)
        {
            Online = false;
            if (SceneManager.GetActiveScene().name != SceneNames.MainMenu) GoToMenu();
        }

        public static void GoToMenu()
        {
            if (Instance != null) Instance.Tutorial = false;
            SceneManager.LoadScene(SceneNames.MainMenu);
        }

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
