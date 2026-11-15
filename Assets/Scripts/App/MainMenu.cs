using PocketHex.Core;
using PocketHex.Net;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Главное меню (uGUI) поверх комнаты: слева большое название BILLIARDLY и кнопки
    /// MULTIPLAYER, SINGLEPLAYER, SETTINGS, GAME RULES, QUIT THE GAME; справа на бильярдном столе сидит персонаж игрока.
    ///  • Singleplayer — игрок и 1–3 бота, уровень ботов;
    ///  • Multiplayer — ник, «Host game» (комната с кодом) или вход по коду (до 4 человек, без ботов);
    ///  • Settings и Game rules — отдельные окна.
    /// Для проверки сети копию игры можно запустить с ключами: -bl-host, -bl-join КОД, -bl-name НИК.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private enum Screen { Main, Single, Multi, Settings, Rules }

        [SerializeField] private GameConfig config;

        private Screen _screen = Screen.Main;
        private int _bots = 1;
        private BotLevel _botLevel = BotLevel.Medium;
        private string _name;
        private string _code = "";

        private RectTransform _mainColumn, _single, _multi;
        private TextMeshProUGUI _botsText, _levelText, _status;
        private TMP_InputField _nameInput, _codeInput;
        private Button _hostButton, _joinButton, _backButton;

        private void Start()
        {
            _name = GameSession.PlayerName;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Build();
            // вернулись в меню из-за обрыва связи — показать причину на экране сетевой игры
            if (NetSession.Instance != null && !string.IsNullOrEmpty(NetSession.Instance.LastError)) Show(Screen.Multi);
            else Show(Screen.Main);
            HandleCommandLine();
        }

        // ------------------------------------------------------------------ сборка интерфейса

        private void Build()
        {
            var canvas = UiKit.CreateCanvas("MainMenuCanvas", 10).transform;

            // лёгкое затемнение слева, чтобы меню читалось на фоне комнаты
            var shade = UiKit.Image(UiKit.Rect(canvas, "Shade"), new Color(0.06f, 0.05f, 0.09f, 0.35f));
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = new Vector2(0.42f, 1f);
            shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
            shade.raycastTarget = false;

            var title = UiKit.Text(canvas, "BILLIARDLY", 110, UiKit.Gold, TextAlignmentOptions.Left, 0.28f);
            title.rectTransform.At(new Vector2(0f, 1f), new Vector2(56, -40), new Vector2(760, 130));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.characterSpacing = 4f;
            UiKit.Shadow(title, new Vector2(1.2f, -1.2f));
            var subtitle = UiKit.Text(canvas, "BILLIARDS WITH ABILITY CARDS", 24, Color.white, TextAlignmentOptions.Left, 0.25f);
            subtitle.rectTransform.At(new Vector2(0f, 1f), new Vector2(62, -164), new Vector2(700, 34));

            _mainColumn = UiKit.Rect(canvas, "Buttons").At(new Vector2(0f, 1f), new Vector2(62, -232), new Vector2(380, 380));
            _mainColumn.Column(16f, 0, TextAnchor.UpperLeft);
            UiKit.Button(_mainColumn, "MULTIPLAYER", UiKit.Blue, () => Show(Screen.Multi), 28f).Size(60f);
            UiKit.Button(_mainColumn, "SINGLEPLAYER", UiKit.Green, () => Show(Screen.Single), 28f).Size(60f);
            UiKit.Button(_mainColumn, "SETTINGS", UiKit.Orange, () => Show(Screen.Settings), 28f).Size(60f);
            UiKit.Button(_mainColumn, "GAME RULES", UiKit.Orange, () => Show(Screen.Rules), 28f).Size(60f);
            UiKit.Button(_mainColumn, "QUIT THE GAME", UiKit.Red, GameSession.Quit, 28f).Size(60f);

            BuildSingle(canvas);
            BuildMulti(canvas);
        }

        private void BuildSingle(Transform canvas)
        {
            var box = UiKit.Panel(canvas, "Singleplayer", UiKit.Cream);
            _single = (RectTransform)box.parent;
            _single.At(new Vector2(0f, 1f), new Vector2(56, -224), new Vector2(460, 380));
            box.Column(14f, 22, TextAnchor.UpperCenter);
            UiKit.Text(box, "SINGLEPLAYER", 34, UiKit.Gold, TextAlignmentOptions.Center, 0.25f).Size(44f);

            _botsText = Stepper(box, "", () => { _bots = Mathf.Max(1, _bots - 1); RefreshSingle(); }, () => { _bots = Mathf.Min(MaxBots, _bots + 1); RefreshSingle(); });
            _levelText = Stepper(box, "", () => { _botLevel = (BotLevel)(((int)_botLevel + 2) % 3); RefreshSingle(); }, () => { _botLevel = (BotLevel)(((int)_botLevel + 1) % 3); RefreshSingle(); });
            UiKit.Button(box, "PLAY", UiKit.Green, () => GameSession.GetOrCreate().StartSingleMatch(_bots, config.maxPlayers, _botLevel), 30f).Size(62f);
            UiKit.Button(box, "BACK", UiKit.Grey, () => Show(Screen.Main), 24f).Size(50f);
            RefreshSingle();
        }

        private int MaxBots => Mathf.Min(3, config != null ? config.maxPlayers - 1 : 3);

        private void RefreshSingle()
        {
            _botsText.text = $"BOTS: {_bots}";
            _levelText.text = $"BOT LEVEL: {_botLevel.ToString().ToUpperInvariant()}";
        }

        /// <summary>Строка «‹  текст  ›».</summary>
        private static TextMeshProUGUI Stepper(RectTransform parent, string text, System.Action minus, System.Action plus)
        {
            var row = UiKit.Rect(parent, "Stepper");
            row.Row(10f, TextAnchor.MiddleCenter);
            row.Size(52f);
            UiKit.Button(row, "<", UiKit.Grey, minus, 26f).Size(52f, 56f);
            var t = UiKit.Text(row, text, 24, UiKit.Ink, TextAlignmentOptions.Center);
            t.Size(52f).flexibleWidth = 1f;
            UiKit.Button(row, ">", UiKit.Grey, plus, 26f).Size(52f, 56f);
            return t;
        }

        private void BuildMulti(Transform canvas)
        {
            var box = UiKit.Panel(canvas, "Multiplayer", UiKit.Cream);
            _multi = (RectTransform)box.parent;
            _multi.At(new Vector2(0f, 1f), new Vector2(56, -206), new Vector2(500, 500));
            box.Column(10f, 22, TextAnchor.UpperCenter);
            UiKit.Text(box, "MULTIPLAYER", 34, UiKit.Gold, TextAlignmentOptions.Center, 0.25f).Size(44f);
            UiKit.Text(box, "UP TO 4 PLAYERS", 16, new Color(0.45f, 0.42f, 0.46f), TextAlignmentOptions.Center).Size(20f);

            UiKit.Text(box, "YOUR NAME", 18, UiKit.Ink, TextAlignmentOptions.Left).Size(22f);
            _nameInput = UiKit.Input(box, "PLAYER", _name, PlayerProfile.MaxNameLength, v => _name = v);
            _nameInput.Size(44f);
            _hostButton = UiKit.Button(box, "HOST GAME", UiKit.Blue, Host, 26f);
            _hostButton.Size(54f);

            UiKit.Text(box, "ROOM CODE", 18, UiKit.Ink, TextAlignmentOptions.Left).Size(26f);
            var row = UiKit.Rect(box, "JoinRow");
            row.Row(10f);
            row.Size(50f);
            _codeInput = UiKit.Input(row, "CODE", _code, 10, v => _code = (v ?? "").ToUpperInvariant().Trim());
            _codeInput.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            _codeInput.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            _codeInput.Size(50f).flexibleWidth = 1f;
            _joinButton = UiKit.Button(row, "JOIN", UiKit.Green, Join, 24f);
            _joinButton.Size(50f, 130f);

            _status = UiKit.Text(box, " ", 18, UiKit.Ink, TextAlignmentOptions.Center);
            _status.Size(46f);
            _backButton = UiKit.Button(box, "BACK", UiKit.Grey, BackFromMulti, 24f);
            _backButton.Size(50f);
        }

        // ------------------------------------------------------------------ экраны

        private void Show(Screen screen)
        {
            _screen = screen;
            bool main = screen == Screen.Main || screen == Screen.Settings || screen == Screen.Rules;
            _mainColumn.gameObject.SetActive(main);
            _single.gameObject.SetActive(screen == Screen.Single);
            _multi.gameObject.SetActive(screen == Screen.Multi);
            if (screen == Screen.Settings) SettingsPanel.Open(() => Show(Screen.Main));
            if (screen == Screen.Rules) RulesPanel.Open(() => Show(Screen.Main));
        }

        private void Host()
        {
            SaveName();
            GameSession.GetOrCreate().HostOnline();
        }

        private void Join()
        {
            if (_code.Length < 4) return;
            SaveName();
            GameSession.GetOrCreate().JoinOnline(_code);
        }

        private void BackFromMulti()
        {
            var net = NetSession.Instance;
            if (Connecting)
            {
                net.Leave();
                return;
            }

            if (net != null) net.LastError = null;
            Show(Screen.Main);
        }

        private static bool Connecting => NetSession.Instance != null && NetSession.Instance.State != NetSession.Status.Offline;

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !SettingsPanel.IsOpen && !RulesPanel.IsOpen)
            {
                if (_screen == Screen.Multi) BackFromMulti();
                else if (_screen == Screen.Single) Show(Screen.Main);
            }

            if (_screen != Screen.Multi || _status == null) return;
            bool busy = Connecting;
            var net = NetSession.Instance;
            _hostButton.interactable = !busy;
            _joinButton.interactable = !busy && _code.Length >= 4;
            _nameInput.interactable = _codeInput.interactable = !busy;
            _backButton.SetLabel(busy ? "CANCEL" : "BACK");
            if (busy)
            {
                _status.text = "CONNECTING…";
                _status.color = UiKit.Blue;
            }
            else if (net != null && !string.IsNullOrEmpty(net.LastError))
            {
                _status.text = net.LastError.ToUpperInvariant();
                _status.color = UiKit.Red;
            }
            else _status.text = " ";
        }

        // ------------------------------------------------------------------ ник и командная строка

        private void SaveName()
        {
            _name = PlayerProfile.CleanName(_name);
            if (_nameInput != null) _nameInput.SetTextWithoutNotify(_name);
            if (ProfileStore.Current.nickname == _name) return;
            ProfileStore.Current.nickname = _name;
            ProfileStore.Save();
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
            Show(Screen.Multi);
            SaveName();
            if (host) GameSession.GetOrCreate().HostOnline();
            else GameSession.GetOrCreate().JoinOnline(join);
        }

        // в редакторе статические поля живут между запусками Play — ключи командной строки снова «новые»
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => _commandLineHandled = false;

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

        /// <summary>Открыть экран меню: Main, Single, Multi, Settings, Rules.</summary>
        public static string DebugScreen(string screen)
        {
            var menu = FindAnyObjectByType<MainMenu>();
            if (menu == null) return "нет меню";
            foreach (var p in FindObjectsByType<SettingsPanel>()) p.Close();
            foreach (var p in FindObjectsByType<RulesPanel>()) p.Close();
            menu.Show((Screen)System.Enum.Parse(typeof(Screen), screen));
            return "экран " + menu._screen;
        }

        public static string DebugJoin(string code)
        {
            GameSession.GetOrCreate().JoinOnline(code);
            return "входим " + code;
        }
    }
}
