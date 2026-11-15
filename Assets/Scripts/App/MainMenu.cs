using PocketHex.Core;
using PocketHex.Net;
using PocketHex.UI;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Главное меню (временное, на IMGUI — настоящий интерфейс будет в блоке «Интерфейс»).
    ///  • Singleplayer — игрок и 1–3 бота;
    ///  • Multiplayer — ник, «Host game» (создать комнату с кодом) или вход по коду (до 4 человек, без ботов).
    /// Для проверки сети копию игры можно запустить с ключами: -bl-host, -bl-join КОД, -bl-name НИК.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private enum Screen { Main, Single, Multi, Settings }

        [SerializeField] private GameConfig config;

        private Screen _screen = Screen.Main;
        private int _bots = 1;
        private BotLevel _botLevel = BotLevel.Medium;
        private string _name;
        private string _code = "";

        private void Start()
        {
            _name = GameSession.PlayerName;
            // вернулись в меню из-за обрыва связи — показать причину на экране сетевой игры
            if (NetSession.Instance != null && !string.IsNullOrEmpty(NetSession.Instance.LastError)) _screen = Screen.Multi;
            HandleCommandLine();
        }

        private static bool _commandLineHandled; // ключи срабатывают один раз за запуск, а не при каждом возврате в меню

        private void HandleCommandLine()
        {
            if (_commandLineHandled) return;
            _commandLineHandled = true;
            var args = System.Environment.GetCommandLineArgs();
            string join = null;
            bool host = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-bl-name" && i + 1 < args.Length) _name = args[i + 1];
                if (args[i] == "-bl-join" && i + 1 < args.Length) join = args[i + 1];
                if (args[i] == "-bl-host") host = true;
            }

            if (join == null && !host) return;
            _screen = Screen.Multi;
            SaveName();
            if (host) GameSession.GetOrCreate().HostOnline();
            else GameSession.GetOrCreate().JoinOnline(join);
        }

        private void SaveName()
        {
            _name = PlayerProfile.CleanName(_name);
            if (ProfileStore.Current.nickname == _name) return;
            ProfileStore.Current.nickname = _name;
            ProfileStore.Save();
        }

        private static bool Connecting => NetSession.Instance != null && NetSession.Instance.State != NetSession.Status.Offline;

        private void OnGUI()
        {
            if (config == null) return;
            Gui.Begin();

            GUI.Label(new Rect(0, 70, Gui.Width, 60), "Billiardly", Gui.Title);
            GUI.Label(new Rect(0, 130, Gui.Width, 30), "billiards with ability cards",
                new GUIStyle(Gui.Label) { alignment = TextAnchor.MiddleCenter });

            switch (_screen)
            {
                case Screen.Settings:
                    if (GameSettings.Draw(Gui.Centered(420, 330, 70))) _screen = Screen.Main;
                    break;
                case Screen.Single:
                    DrawSingle();
                    break;
                case Screen.Multi:
                    DrawMulti();
                    break;
                default:
                    DrawMain();
                    break;
            }
        }

        private void DrawMain()
        {
            GUILayout.BeginArea(Gui.Centered(360, 290, 80), Gui.Box);
            if (GUILayout.Button("Singleplayer", Gui.Button, GUILayout.Height(48))) _screen = Screen.Single;
            GUILayout.Space(8);
            if (GUILayout.Button("Multiplayer", Gui.Button, GUILayout.Height(48))) _screen = Screen.Multi;
            GUILayout.Space(8);
            if (GUILayout.Button("Settings", Gui.Button, GUILayout.Height(40))) _screen = Screen.Settings;
            GUILayout.Space(8);
            if (GUILayout.Button("Quit", Gui.Button, GUILayout.Height(40))) GameSession.Quit();
            GUILayout.EndArea();
        }

        private void DrawSingle()
        {
            GUILayout.BeginArea(Gui.Centered(420, 250, 80), Gui.Box);
            GUILayout.Label("Singleplayer", Gui.Label);
            GUILayout.Space(8);
            int maxBots = Mathf.Min(3, config.maxPlayers - 1);
            _bots = Stepper("Bots", _bots, 1, maxBots);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Bot level: {_botLevel}", Gui.Label, GUILayout.Width(200));
            if (GUILayout.Button("<", Gui.Button, GUILayout.Width(48))) _botLevel = (BotLevel)(((int)_botLevel + 2) % 3);
            if (GUILayout.Button(">", Gui.Button, GUILayout.Width(48))) _botLevel = (BotLevel)(((int)_botLevel + 1) % 3);
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            if (GUILayout.Button($"Play (you + {_bots} bot{(_bots > 1 ? "s" : "")})", Gui.Button, GUILayout.Height(46)))
                GameSession.GetOrCreate().StartSingleMatch(_bots, config.maxPlayers, _botLevel);
            GUILayout.Space(6);
            if (GUILayout.Button("Back", Gui.Button, GUILayout.Height(36))) _screen = Screen.Main;
            GUILayout.EndArea();
        }

        private void DrawMulti()
        {
            var net = NetSession.Instance;
            bool busy = Connecting;
            GUILayout.BeginArea(Gui.Centered(440, 370, 90), Gui.Box);
            GUILayout.Label("Multiplayer (up to 4 players)", Gui.Label);
            GUILayout.Space(6);

            GUI.enabled = !busy;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Your name", Gui.Label, GUILayout.Width(130));
            _name = GUILayout.TextField(_name ?? "", PlayerProfile.MaxNameLength, Field, GUILayout.Height(36));
            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            if (GUILayout.Button("Host game", Gui.Button, GUILayout.Height(46)))
            {
                SaveName();
                GameSession.GetOrCreate().HostOnline();
            }

            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Room code", Gui.Label, GUILayout.Width(130));
            _code = GUILayout.TextField(_code ?? "", 10, Field, GUILayout.Height(36)).ToUpperInvariant().Trim();
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUI.enabled = !busy && _code.Length >= 4;
            if (GUILayout.Button("Join", Gui.Button, GUILayout.Height(46)))
            {
                SaveName();
                GameSession.GetOrCreate().JoinOnline(_code);
            }

            GUI.enabled = true;
            GUILayout.Space(8);
            if (busy) GUILayout.Label("Connecting…", Status(new Color(0.25f, 0.45f, 0.75f)));
            else if (net != null && !string.IsNullOrEmpty(net.LastError)) GUILayout.Label(net.LastError, Status(new Color(0.8f, 0.25f, 0.2f)));
            else GUILayout.Label(" ", Gui.Label);

            GUILayout.Space(4);
            if (GUILayout.Button(busy ? "Cancel" : "Back", Gui.Button, GUILayout.Height(36)))
            {
                if (busy) net.Leave();
                else
                {
                    if (net != null) net.LastError = null;
                    _screen = Screen.Main;
                }
            }

            GUILayout.EndArea();
        }

        private static GUIStyle _field;

        private static GUIStyle Field => _field ??= new GUIStyle(GUI.skin.textField)
        {
            fontSize = Gui.Label.fontSize,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(10, 10, 4, 4),
        };

        private static GUIStyle Status(Color c)
        {
            var s = new GUIStyle(Gui.Label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            s.normal.textColor = s.hover.textColor = s.active.textColor = c;
            return s;
        }

        private static int Stepper(string label, int value, int min, int max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value}", Gui.Label, GUILayout.Width(200));
            if (GUILayout.Button("−", Gui.Button, GUILayout.Width(48))) value--;
            if (GUILayout.Button("+", Gui.Button, GUILayout.Width(48))) value++;
            GUILayout.EndHorizontal();
            return Mathf.Clamp(value, min, max);
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        public static string DebugHost()
        {
            GameSession.GetOrCreate().HostOnline();
            return "создаём комнату";
        }

        /// <summary>Одиночная игра с n ботами.</summary>
        public static string DebugSingle(string bots)
        {
            GameSession.GetOrCreate().StartSingleMatch(int.Parse(bots), PlayerRoster.AbsoluteMaxPlayers);
            return "одиночная игра, ботов: " + bots;
        }

        /// <summary>Открыть экран меню: Main, Single, Multi.</summary>
        public static string DebugScreen(string screen)
        {
            var menu = FindAnyObjectByType<MainMenu>();
            if (menu == null) return "нет меню";
            menu._screen = (Screen)System.Enum.Parse(typeof(Screen), screen);
            return "экран " + menu._screen;
        }

        public static string DebugJoin(string code)
        {
            GameSession.GetOrCreate().JoinOnline(code);
            return "входим " + code;
        }
    }
}
