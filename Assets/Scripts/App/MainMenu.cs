using PocketHex.Core;
using PocketHex.Net;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Main menu (uGUI) over the room: on the left the big BILLIARDLY title and the buttons
    /// MULTIPLAYER, SINGLEPLAYER, TUTORIAL, SETTINGS, GAME RULES, QUIT THE GAME; on the right the player's character sits on the pool table.
    ///  • Singleplayer — the player and 1–3 bots, bot level;
    ///  • Multiplayer — nickname, «Host game» (a room with a code) or join by code (up to 4 people, no bots);
    ///  • Settings and Game rules — separate windows.
    /// To test the network, a copy of the game can be started with: -bl-host, -bl-join CODE, -bl-name NICK.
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

        private PocketHex.Gameplay.PocketFx _tableFx;
        private GameMode _tableMode;

        private void LateUpdate()
        {
            if (_tableFx == null || GameSettings.Mode == _tableMode) return;
            _tableMode = GameSettings.Mode;
            _tableFx.SetPocketScale(GameModes.PocketScale(_tableMode)); // a short growing animation, like the cards
        }

        private void Start()
        {
            _name = GameSession.PlayerName;
            PocketHex.Audio.Music.Where = PocketHex.Audio.Music.Place.Menu;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            // the menu's table: the wood, irons, leather and holes of the pockets are built in code (the model has the rail cut out there)
            var table = FindAnyObjectByType<PocketHex.Simulation.TablePhysics>();
            if (table != null)
            {
                PocketHex.Gameplay.PocketTrim.For(table);
                // the pockets show the chosen game mode (and follow it when it's changed in the settings)
                _tableFx = gameObject.AddComponent<PocketHex.Gameplay.PocketFx>();
                _tableFx.Init(table);
                _tableMode = GameSettings.Mode;
                _tableFx.SetPocketScaleNow(GameModes.PocketScale(_tableMode));
            }
            Build();
            // back in the menu because the connection dropped — show the reason on the multiplayer screen
            if (NetSession.Instance != null && !string.IsNullOrEmpty(NetSession.Instance.LastError)) Show(Screen.Multi);
            else Show(Screen.Main);
            HandleCommandLine();
        }

        // ------------------------------------------------------------------ building the UI

        private GameObject _canvas;

        private void OnEnable() => Loc.Changed += Rebuild;
        private void OnDisable() => Loc.Changed -= Rebuild;

        /// <summary>A new language: the menu is built again with its words (the screen that was open stays open).</summary>
        private void Rebuild()
        {
            if (_canvas == null) return;
            Destroy(_canvas);
            Build();
            bool main = _screen == Screen.Main || _screen == Screen.Settings || _screen == Screen.Rules;
            _mainColumn.gameObject.SetActive(main);
            _single.gameObject.SetActive(_screen == Screen.Single);
            _multi.gameObject.SetActive(_screen == Screen.Multi);
        }

        private void Build()
        {
            var canvas = UiKit.CreateCanvas("MainMenuCanvas", 10).transform;
            _canvas = canvas.gameObject;

            var title = UiKit.Text(canvas, "BILLIARDLY", 110, UiKit.Gold, TextAlignmentOptions.Left, 0.28f, UiTheme.LogoFont);
            title.rectTransform.At(new Vector2(0f, 1f), new Vector2(56, -40), new Vector2(760, 130));
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.characterSpacing = 4f;
            UiKit.Shadow(title, new Vector2(1.2f, -1.2f));

            _mainColumn = UiKit.Rect(canvas, "Buttons").At(new Vector2(0f, 1f), new Vector2(62, -200), new Vector2(380, 456));
            _mainColumn.Column(16f, 0, TextAnchor.UpperLeft);
            UiKit.Button(_mainColumn, Loc.T("MULTIPLAYER"), UiKit.Blue, () => Show(Screen.Multi), 28f).Size(60f);
            UiKit.Button(_mainColumn, Loc.T("SINGLEPLAYER"), UiKit.Green, () => Show(Screen.Single), 28f).Size(60f);
            UiKit.Button(_mainColumn, Loc.T("TUTORIAL"), UiKit.Lilac, () => GameSession.GetOrCreate().StartTutorial(), 28f).Size(60f);
            UiKit.Button(_mainColumn, Loc.T("SETTINGS"), UiKit.Orange, () => Show(Screen.Settings), 28f).Size(60f);
            UiKit.Button(_mainColumn, Loc.T("GAME RULES"), UiKit.Orange, () => Show(Screen.Rules), 28f).Size(60f);
            UiKit.Button(_mainColumn, Loc.T("QUIT THE GAME"), UiKit.Red, GameSession.Quit, 28f).Size(60f);

            BuildSingle(canvas);
            BuildMulti(canvas);
        }

        private void BuildSingle(Transform canvas)
        {
            var box = UiKit.Panel(canvas, "Singleplayer", UiKit.Cream);
            _single = (RectTransform)box.parent;
            _single.At(new Vector2(0f, 1f), new Vector2(56, -192), new Vector2(460, 380));
            box.Column(14f, 22, TextAnchor.UpperCenter);
            UiKit.Text(box, Loc.T("SINGLEPLAYER"), 34, UiKit.Gold, TextAlignmentOptions.Center, 0.25f).Size(44f);

            _botsText = Stepper(box, "", () => { _bots = Mathf.Max(1, _bots - 1); RefreshSingle(); }, () => { _bots = Mathf.Min(MaxBots, _bots + 1); RefreshSingle(); });
            _levelText = Stepper(box, "", () => { _botLevel = (BotLevel)(((int)_botLevel + 2) % 3); RefreshSingle(); }, () => { _botLevel = (BotLevel)(((int)_botLevel + 1) % 3); RefreshSingle(); });
            UiKit.Button(box, Loc.T("PLAY"), UiKit.Green, () => GameSession.GetOrCreate().StartSingleMatch(_bots, config.maxPlayers, _botLevel), 30f).Size(62f);
            UiKit.Button(box, Loc.T("BACK"), UiKit.Grey, () => Show(Screen.Main), 24f).Size(50f);
            RefreshSingle();
        }

        private int MaxBots => Mathf.Min(3, config != null ? config.maxPlayers - 1 : 3);

        private void RefreshSingle()
        {
            _botsText.text = Loc.F("BOTS: {0}", _bots);
            _levelText.text = Loc.F("BOT LEVEL: {0}", Loc.Upper(Loc.Ctx("bot", _botLevel.ToString())));
        }

        /// <summary>A «‹  text  ›» row.</summary>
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
            UiKit.Text(box, Loc.T("MULTIPLAYER"), 34, UiKit.Gold, TextAlignmentOptions.Center, 0.25f).Size(44f);
            UiKit.Text(box, Loc.T("UP TO 4 PLAYERS"), 16, new Color(0.45f, 0.42f, 0.46f), TextAlignmentOptions.Center).Size(20f);

            UiKit.Text(box, Loc.T("YOUR NAME"), 18, UiKit.Ink, TextAlignmentOptions.Left).Size(22f);
            _nameInput = UiKit.Input(box, Loc.T("PLAYER"), _name, PlayerProfile.MaxNameLength, v => _name = v);
            _nameInput.Size(44f);

            // two sections side by side: create a room / join by code
            var sections = UiKit.Rect(box, "Sections");
            var sectionsRow = sections.Row(14f, TextAnchor.UpperCenter);
            sectionsRow.childControlHeight = true;
            sectionsRow.childForceExpandHeight = true;
            sections.Size(206f);

            var create = Section(sections, Loc.T("CREATE GAME"), Loc.T("Make a room and send the code to your friends"), new Color(0.88f, 0.92f, 0.98f));
            UiKit.Rect(create, "Space").Size(46f).flexibleHeight = 1f;
            _hostButton = UiKit.Button(create, Loc.T("CREATE"), UiKit.Blue, Host, 24f);
            _hostButton.Size(48f);

            var join = Section(sections, Loc.T("JOIN GAME"), Loc.T("Type the code your friend sent you"), new Color(0.88f, 0.96f, 0.89f));
            _codeInput = UiKit.Input(join, Loc.T("CODE"), _code, 10, v => _code = (v ?? "").ToUpperInvariant().Trim());
            _codeInput.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            _codeInput.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            _codeInput.Size(44f);
            _joinButton = UiKit.Button(join, Loc.T("JOIN"), UiKit.Green, Join, 24f);
            _joinButton.Size(48f);

            _status = UiKit.Text(box, " ", 18, UiKit.Ink, TextAlignmentOptions.Center);
            _status.Size(44f); // two lines: the longer online errors ("wait until others finish") must fit
            _status.enableAutoSizing = true;
            _status.fontSizeMin = 12f;
            _status.fontSizeMax = 18f;
            _backButton = UiKit.Button(box, Loc.T("BACK"), UiKit.Grey, BackFromMulti, 24f);
            _backButton.Size(48f);
        }

        /// <summary>A window section: title, hint and room for buttons (returns where to put them).</summary>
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

        // ------------------------------------------------------------------ screens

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
            _backButton.SetLabel(busy ? Loc.T("CANCEL") : Loc.T("BACK"));
            if (busy)
            {
                _status.text = Loc.T("CONNECTING…");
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

        // ------------------------------------------------------------------ nickname and command line

        private void SaveName()
        {
            _name = PlayerProfile.CleanName(_name);
            if (_nameInput != null) _nameInput.SetTextWithoutNotify(_name);
            if (ProfileStore.Current.nickname == _name) return;
            ProfileStore.Current.nickname = _name;
            ProfileStore.Save();
        }

        private static bool _commandLineHandled; // the flags fire once per launch, not on every return to the menu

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

        // in the Editor static fields survive between Play runs — command-line flags are "new" again
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => _commandLineHandled = false;

        // ------------------------------------------------------------------ debug (DevBridge)

        public static string DebugHost()
        {
            GameSession.GetOrCreate().HostOnline();
            return "creating room";
        }

        /// <summary>Singleplayer with n bots.</summary>
        public static string DebugSingle(string bots)
        {
            GameSession.GetOrCreate().StartSingleMatch(int.Parse(bots), PlayerRoster.AbsoluteMaxPlayers);
            return "singleplayer, bots: " + bots;
        }

        /// <summary>Open a menu screen: Main, Single, Multi, Settings, Rules.</summary>
        public static string DebugScreen(string screen)
        {
            var menu = FindAnyObjectByType<MainMenu>();
            if (menu == null) return "no menu";
            foreach (var p in FindObjectsByType<SettingsPanel>()) p.Close();
            foreach (var p in FindObjectsByType<RulesPanel>()) p.Close();
            menu.Show((Screen)System.Enum.Parse(typeof(Screen), screen));
            return "screen " + menu._screen;
        }

        public static string DebugJoin(string code)
        {
            GameSession.GetOrCreate().JoinOnline(code);
            return "joining " + code;
        }
    }
}
