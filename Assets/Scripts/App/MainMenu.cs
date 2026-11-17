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
            PocketHex.Audio.Music.Where = PocketHex.Audio.Music.Place.Menu;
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

            var title = UiKit.Text(canvas, "BILLIARDLY", 110, UiKit.Gold, TextAlignmentOptions.Left, 0.28f);
            title.rectTransform.At(new Vector2(0f, 1f), new Vector2(56, -40), new Vector2(760, 130));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.characterSpacing = 4f;
            UiKit.Shadow(title, new Vector2(1.2f, -1.2f));

            _mainColumn = UiKit.Rect(canvas, "Buttons").At(new Vector2(0f, 1f), new Vector2(62, -200), new Vector2(380, 380));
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
            _single.At(new Vector2(0f, 1f), new Vector2(56, -192), new Vector2(460, 380));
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
            _multi.At(new Vector2(0f, 1f), new Vector2(56, -172), new Vector2(640, 532));
            box.Column(10f, 22, TextAnchor.UpperCenter);
            UiKit.Text(box, "MULTIPLAYER", 34, UiKit.Gold, TextAlignmentOptions.Center, 0.25f).Size(44f);
            UiKit.Text(box, "UP TO 4 PLAYERS", 16, new Color(0.45f, 0.42f, 0.46f), TextAlignmentOptions.Center).Size(20f);

            UiKit.Text(box, "YOUR NAME", 18, UiKit.Ink, TextAlignmentOptions.Left).Size(22f);
            _nameInput = UiKit.Input(box, "PLAYER", _name, PlayerProfile.MaxNameLength, v => _name = v);
            _nameInput.Size(44f);

            // две секции рядом: создать комнату / войти по коду
            var sections = UiKit.Rect(box, "Sections");
            var sectionsRow = sections.Row(14f, TextAnchor.UpperCenter);
            sectionsRow.childControlHeight = true;
            sectionsRow.childForceExpandHeight = true;
            sections.Size(206f);

            var create = Section(sections, "CREATE GAME", "Make a room and send the code to your friends", new Color(0.88f, 0.92f, 0.98f));
            UiKit.Rect(create, "Space").Size(46f).flexibleHeight = 1f;
            _hostButton = UiKit.Button(create, "CREATE", UiKit.Blue, Host, 24f);
            _hostButton.Size(48f);

            var join = Section(sections, "JOIN GAME", "Type the code your friend sent you", new Color(0.88f, 0.96f, 0.89f));
            _codeInput = UiKit.Input(join, "CODE", _code, 10, v => _code = (v ?? "").ToUpperInvariant().Trim());
            _codeInput.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            _codeInput.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            _codeInput.Size(44f);
            _joinButton = UiKit.Button(join, "JOIN", UiKit.Green, Join, 24f);
            _joinButton.Size(48f);

            _status = UiKit.Text(box, " ", 18, UiKit.Ink, TextAlignmentOptions.Center);
            _status.Size(30f);
            _backButton = UiKit.Button(box, "BACK", UiKit.Grey, BackFromMulti, 24f);
            _backButton.Size(48f);
        }

        /// <summary>Секция окна: заголовок, пояснение и место под кнопки (возвращает, куда их класть).</summary>
        private static RectTransform Section(RectTransform parent, string title, string hint, Color fill)
        {
            var content = UiKit.Panel(parent, title, fill, 3f, 14f);
            content.parent.Size(206f).flexibleWidth = 1f;
            content.Column(6f, 14, TextAnchor.UpperCenter);
            UiKit.Text(content, title, 22, UiKit.Ink, TextAlignmentOptions.Left).Size(26f);
            var t = UiKit.Text(content, hint, 15, new Color(0.4f, 0.38f, 0.42f), TextAlignmentOptions.TopLeft);
            t.Size(40f);
            return content;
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

        private string _shownError;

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
                if (_shownError != net.LastError) PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.Denied);
                _shownError = net.LastError;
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
