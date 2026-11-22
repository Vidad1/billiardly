using PocketHex.Audio;
using PocketHex.App;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.Core;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Карты в матче (добавляется к GameManager): раздача, окно розыгрыша в начале хода, решения ботов
    /// и временный интерфейс. Управление: ← / → — выбрать карту (выбранная чуть больше), пробел — взять / сыграть,
    /// Enter — закончить розыгрыш. Состояние меняется только командами PickCardCommand / PlayCardCommand.
    /// </summary>
    public sealed class CardController : MonoBehaviour
    {
        private const float CardW = 120f, CardH = 164f;
        private const string Hint = "use A / D or ← / →, press Space to choose";

        /// <summary>Порядок луз при выборе стрелками — по кругу вокруг стола.</summary>
        private static readonly int[] PocketOrder = { 0, 4, 1, 2, 5, 3 };

        private GameManager _game;
        private GameRules _rules;
        private System.Random _rng;
        private MatchCards _cards;
        private PocketFx _fx;

        private int _sel;                 // выбранная стрелками карта
        private PlayerInfo _selOwner;     // чья рука/выбор сейчас под стрелками
        private bool _choosingPocket;     // Brick Wall: выбор лузы
        private int _pocketSel;

        private PlayerInfo _drafting;
        private PlayerInfo _shooter;
        private bool _windowOpen;
        private float _windowLeft;
        private readonly HashSet<PlayerId> _done = new HashSet<PlayerId>();

        private CardDefinition _skipCard;
        private string _skipText;
        private float _skipUntil;

        public MatchCards Cards => _cards;
        public bool WindowOpen => _windowOpen;
        public float WindowLeft => _windowLeft;
        public bool DraftOpen => _cards != null && _cards.DraftInProgress;

        /// <summary>Чей сейчас ход (для плашек действующих эффектов).</summary>
        public PlayerInfo CurrentShooter { get; set; }

        /// <param name="seed">Зерно раздачи: в сети одно на всех — у всех выпадают одинаковые карты.</param>
        public void Init(GameManager game, GameRules rules, System.Random rng, PocketFx fx, int seed)
        {
            _game = game;
            _rules = rules;
            _rng = rng;
            _draftRng = new System.Random(seed);
            _fx = fx;
            _cards = new MatchCards(rules, game.Roster.Players.Select(p => p.Id));
            game.Commands.Register<PickCardCommand>(HandlePick);
            game.Commands.Register<PlayCardCommand>(HandlePlay);
            game.Commands.Register<EndCardsCommand>(HandleEndCards);
        }

        private System.Random _draftRng;   // только для раздачи (в сети — одинаковое у всех)
        private int _windowTurn = -1;       // ход, для которого открыто окно
        private int _hostClosedTurn = -1;   // клиент сети: хост закрыл окно этого хода
        private int _pickWait = -1;         // клиент сети: выбор отправлен — ждём, пока хост его разошлёт
        private float _pickWaitUntil;

        private IReadOnlyList<PlayerInfo> Players => _game.Roster.Players;
        private IEnumerable<PlayerInfo> Humans => Players.Where(p => !p.IsBot);

        /// <summary>Чьи карты показывать и кем управлять с этой клавиатуры: в сети — только свой игрок.</summary>
        private IEnumerable<PlayerInfo> LocalHumans => _game.Online
            ? (_game.LocalPlayer != null ? new[] { _game.LocalPlayer } : System.Array.Empty<PlayerInfo>())
            : Humans;

        public bool IsDone(PlayerId id) => _done.Contains(id);

        /// <summary>Клиент сети: хост закрыл окно карт хода turn.</summary>
        public bool HostClosedWindow(int turn)
        {
            _hostClosedTurn = turn;
            return true;
        }

        /// <summary>Матч закончился досрочно — закрыть раздачу и окно.</summary>
        public void Abort()
        {
            _drafting = null;
            _windowOpen = false;
            _choosingPocket = false;
            _fx.Preview(-1);
        }

        private bool HandleEndCards(EndCardsCommand cmd)
        {
            if (!_windowOpen) return false;
            _done.Add(cmd.Issuer);
            return true;
        }

        // ------------------------------------------------------------------ команды

        private bool HandlePick(PickCardCommand cmd)
        {
            if (!_cards.DraftInProgress || !_cards.Pick(cmd.Issuer, cmd.OfferIndex)) return false;
            if (LocalHumans.Any(h => h.Id == cmd.Issuer)) Sfx.Play(SoundId.CardFlip); // свою карту взял — шорох карты
            _pickClock[cmd.Issuer] = Time.unscaledTime; // следующий выбор — снова полное время
            return true;
        }

        // сеть: когда у игрока пошло время на текущий выбор карты
        private readonly Dictionary<PlayerId, float> _pickClock = new Dictionary<PlayerId, float>();

        /// <summary>Сколько секунд осталось игроку на текущий выбор карты (только в сети).</summary>
        public float PickTimeLeft(PlayerId id)
        {
            if (!_game.Online || !_pickClock.TryGetValue(id, out float since)) return float.PositiveInfinity;
            return (float)_rules.DraftPickSeconds - (Time.unscaledTime - since);
        }

        private bool HandlePlay(PlayCardCommand cmd)
        {
            if (!_windowOpen || _shooter == null) return false;
            if (!_cards.Play(cmd.Issuer, cmd.Card, _shooter.Id, cmd.Pocket)) return false;

            var player = _game.Roster.Find(cmd.Issuer);
            var card = CardCatalog.Get(cmd.Card);
            Sfx.Play(cmd.Card == CardId.BrickWall ? SoundId.BrickWall : card.Kind == CardKind.Buff ? SoundId.CardBuff : SoundId.CardDebuff);
            string text = card.Kind == CardKind.Buff
                ? $"{player.DisplayName}: {card.Name}!"
                : $"{player.DisplayName} → {_shooter.DisplayName}: {card.Name}!";
            _game.ShowToast(text, Color.white);
            _game.RefreshEffects(_shooter);

            if (cmd.Card == CardId.SkipTurn) _windowLeft = 0f; // ход всё равно пропускается — остальные карты не тратим
            if (!_cards.HasPlayable(cmd.Issuer, _shooter.Id)) _done.Add(cmd.Issuer);
            return true;
        }

        // ------------------------------------------------------------------ раздача

        /// <summary>Раздача: на каждый пустой слот — выбор 1 из 2. Боты выбирают сразу, люди — по очереди.</summary>
        public IEnumerator RunDraft()
        {
            _cards.StartDraft(_draftRng);
            _pickClock.Clear();
            foreach (var p in Players) _pickClock[p.Id] = Time.unscaledTime;
            foreach (var bot in Players.Where(p => p.IsBot))
                while (_cards.PendingDraft.Contains(bot.Id))
                    if (!_game.Commands.Submit(new PickCardCommand(bot.Id, BotPick(bot)))) break;

            // в сети все выбирают одновременно, каждый — своё; раздача кончается, когда выбрали все
            while (_cards.DraftInProgress)
            {
                _drafting = LocalHumans.FirstOrDefault(h => _cards.PendingDraft.Contains(h.Id));
                if (_drafting == null && !_game.Online) break;
                yield return null;
            }

            _drafting = null;
        }

        /// <summary>Какую из предложенных карт возьмёт бот.</summary>
        private int BotPick(PlayerInfo bot)
        {
            var offer = _cards.Offer(bot.Id);
            if (bot.BotLevel == BotLevel.Easy || offer.Count < 2) return _rng.Next(offer.Count);
            return Enumerable.Range(0, offer.Count).OrderByDescending(i => BotValue(offer[i])).First();
        }

        private static float BotValue(CardId card) => card switch
        {
            CardId.SkipTurn => 5f,
            CardId.DoublePoints => 4f,
            CardId.SafetyNet => 4f,
            CardId.ExtraTime => 3f,
            CardId.WeakArm => 3f,
            CardId.BrickWall => 3f,
            CardId.MagnetPockets => 3f,
            CardId.HurryUp => 2.5f,
            CardId.ShakyHands => 2f,
            CardId.BlindAim => 1.5f,
            _ => 0.5f, // Long Sight боту почти не нужен
        };

        // ------------------------------------------------------------------ окно розыгрыша

        /// <summary>
        /// Окно в начале хода: тот, чей ход, играет баффы, соперники — дебаффы. Нет подходящих карт ни у кого — окна нет.
        /// Закрывается по времени или когда все закончили (Enter; боты решают сами).
        /// </summary>
        public IEnumerator RunWindow(PlayerInfo shooter, float seconds)
        {
            _shooter = shooter;
            _hurryBots = false;
            // Новый ход: каждый снова может сыграть одну карту. Сбрасываем ДО проверки «есть ли что играть» —
            // иначе отметка с прошлого хода не давала окну открыться, и карту можно было сыграть только раз за игру.
            _cards.StartTurn();
            _cards.BreakShot = _game.IsBreakShot; // на разбое магнит не играется
            if (seconds <= 0f || !Players.Any(p => _cards.HasPlayable(p.Id, shooter.Id))) yield break;

            _windowTurn = _game.Match.TurnNumber;
            _windowOpen = true;
            _windowLeft = seconds;
            _done.Clear();
            _selOwner = null;
            foreach (var p in Players)
            {
                if (!_cards.HasPlayable(p.Id, shooter.Id)) _done.Add(p.Id);
                else if (p.IsBot) StartCoroutine(BotWindow(p, Random.Range(0.8f, Mathf.Min(3f, seconds * 0.6f))));
            }

            while (true)
            {
                // клиент сети: окно закрывает хост (у него точное время и все решения)
                if (_game.Replica)
                {
                    if (_hostClosedTurn == _windowTurn) break;
                }
                else if (!(_windowLeft > 0f && (_hold || !Players.All(p => _done.Contains(p.Id))))) break;

                // все люди уже сыграли или закончили — боты решают сразу, игра не ждёт таймер
                if (Humans.Any() && Humans.All(h => _done.Contains(h.Id))) _hurryBots = true;
                if (!_hold) _windowLeft = Mathf.Max(0f, _windowLeft - Time.deltaTime);
                yield return null;
            }

            if (_choosingPocket) ConfirmPocket(); // время вышло во время выбора лузы — ставим туда, где стоит выбор
            _windowOpen = false;
            if (_game.Online && !_game.Replica) _game.Net.SendWindowClosed(_windowTurn);
            _fx.Preview(-1);
            if (_cards.EffectsOn(shooter.Id).Any() || _cards.SkipPending(shooter.Id)) yield return new WaitForSeconds(0.4f);
        }

        /// <summary>Закончить окно досрочно (отладка).</summary>
        public void CloseWindow() => _windowLeft = 0f;

        /// <summary>Большая карта «Skip Turn» на экране того, кто пропускает ход.</summary>
        public IEnumerator ShowSkip(PlayerInfo target)
        {
            _skipCard = CardCatalog.Get(CardId.SkipTurn);
            _skipText = $"{target.DisplayName} skips this turn!";
            _skipUntil = Time.unscaledTime + 2f;
            yield return new WaitForSeconds(2f);
        }

        private bool _hurryBots;

        private IEnumerator BotWindow(PlayerInfo bot, float delay)
        {
            for (float t = 0f; t < delay && !_hurryBots; t += Time.deltaTime) yield return null;
            int played = 0;
            foreach (var card in BotChooseCards(bot))
            {
                if (!_windowOpen || played >= 1) break; // не больше одной карты за ход
                int pocket = card == CardId.BrickWall ? BestPocketForShooter() : -1;
                if (_game.Commands.Submit(new PlayCardCommand(bot.Id, card, pocket))) played++;
            }

            _done.Add(bot.Id);
        }

        /// <summary>Какие карты бот хочет сыграть сейчас (простые правила + немного случайности).</summary>
        private List<CardId> BotChooseCards(PlayerInfo bot)
        {
            var result = new List<CardId>();
            float p = bot.BotLevel switch { BotLevel.Easy => 0.35f, BotLevel.Hard => 0.65f, _ => 0.5f };
            float shotQuality = BotBrain.PositionQuality(_game.Table); // насколько удобный удар у того, чей ход
            bool threat = _rules.TargetScore > 0 && _shooter.Score >= _rules.TargetScore - 2;
            bool Roll(float chance) => _rng.NextDouble() < chance;

            foreach (var card in _cards.Hand(bot.Id).ToList())
            {
                if (!_cards.CanPlay(bot.Id, card, _shooter.Id)) continue;
                bool play = card switch
                {
                    CardId.LongSight => Roll(0.1f),                       // боту линия прицела не нужна
                    CardId.ExtraTime => Roll(p),                          // действует всю игру — чем раньше, тем лучше
                    CardId.SafetyNet => Roll(p),
                    CardId.DoublePoints => shotQuality > 0.6f || Roll(p * 0.3f),
                    CardId.MagnetPockets => shotQuality > 0.3f ? Roll(p) : Roll(p * 0.3f),
                    CardId.BlindAim => !_shooter.IsBot && Roll(p),         // боту линия не нужна — против бота бесполезно
                    CardId.SkipTurn => threat || shotQuality > 0.8f || Roll(p * 0.4f),
                    CardId.BrickWall => shotQuality > 0.6f || threat ? Roll(0.8f) : Roll(p * 0.3f),
                    _ => threat ? Roll(0.9f) : Roll(p),
                };
                if (play) result.Add(card);
            }

            // Skip Turn — первым: остальные дебаффы на пропущенный ход тратить незачем
            return result.OrderByDescending(c => c == CardId.SkipTurn).ToList();
        }

        /// <summary>Луза, в которую тот, чей ход, скорее всего будет бить (для стенки).</summary>
        private int BestPocketForShooter()
        {
            var candidates = BotBrain.Candidates(_game.Table);
            return candidates.Count > 0 ? candidates[0].Pocket : _rng.Next(6);
        }

        // ------------------------------------------------------------------ клавиатура

        /// <summary>Чья рука сейчас под стрелками: в окне — тот, чей ход (если человек), затем соперники-люди по очереди.</summary>
        private PlayerInfo WindowFocus()
        {
            if (!_windowOpen || _shooter == null) return null;
            var order = LocalHumans.OrderBy(h => h == _shooter ? 0 : 1);
            return order.FirstOrDefault(h => !_done.Contains(h.Id) && _cards.HasPlayable(h.Id, _shooter.Id));
        }

        // ------------------------------------------------------------------ серый экран во время выбора

        private ColorAdjustments _color;
        private float _baseSaturation;
        private bool _colorSearched;
        private float _grey; // 0..1

        /// <summary>Человек выбирает карту — всё, кроме слотов, становится серым, чтобы он не забыл про карты.</summary>
        private bool GreyOut => _windowOpen && WindowFocus() != null && !_choosingPocket; // при выборе лузы стол в цвете — видна стенка

        private float _handZoom = 1f; // размер руки того, кто выбирает: 1.5 — выбор карты, 0.8 — выбор лузы

        private void UpdateGrey()
        {
            _grey = Mathf.MoveTowards(_grey, GreyOut ? 1f : 0f, Time.unscaledDeltaTime * 5f);
            float zoomTarget = _windowOpen && WindowFocus() != null ? (_choosingPocket ? 0.8f : 1.5f) : 1f;
            _handZoom = Mathf.MoveTowards(_handZoom, zoomTarget, Time.unscaledDeltaTime * 3.5f);
            if (!_colorSearched)
            {
                _colorSearched = true;
                var volume = FindAnyObjectByType<Volume>();
                if (volume != null)
                {
                    var profile = volume.profile; // копия профиля: ассет не меняется
                    if (!profile.TryGet(out _color)) _color = profile.Add<ColorAdjustments>(true);
                    _baseSaturation = _color.saturation.overrideState ? _color.saturation.value : 0f;
                    _color.saturation.overrideState = true;
                }
            }

            if (_color != null) _color.saturation.value = Mathf.Lerp(_baseSaturation, -100f, _grey);
        }

        /// <summary>Клавиатура занята картами (A / D выбирают карту, а не ходят вокруг стола).</summary>
        public bool KeyboardBusy => _cards != null && (_drafting != null || WindowFocus() != null);

        /// <summary>Окно карт: человек за этим компьютером сейчас выбирает карту (не раздача).</summary>
        public bool ChoosingCard => _cards != null && _drafting == null && _windowOpen && WindowFocus() != null;

        /// <summary>Игрок сейчас выбирает лузу для стенки (Esc тогда не открывает выход из партии).</summary>
        public bool PickingPocket => _choosingPocket;

        /// <summary>
        /// Зажат Tab (Control.CardsInfo): справа — окно с картами, действующими на тебя, слева — окна соперников;
        /// появляется курсор, наведение на значок раскрывает полную карту. Пока окно открыто, прицел не крутится.
        /// </summary>
        public static bool InfoOpen { get; private set; }

        private void Update()
        {
            if (_cards == null) return;
            InfoOpen = _game.Match != null && !_game.Match.IsOver && _drafting == null && !GameManager.Paused
                       && !ChatBox.Captures && !SettingsPanel.IsOpen && Controls.Held(Control.CardsInfo);
            UpdateGrey();
            if (GameManager.Paused || ChatBox.Captures) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            // выбор карты: стрелки или A / D
            // карты выбираются стрелками и клавишами обхода стола (пока идёт выбор, обход стоит)
            int dir = (Controls.Pressed(Control.CardRight) || Controls.Pressed(Control.WalkRight) ? 1 : 0)
                      - (Controls.Pressed(Control.CardLeft) || Controls.Pressed(Control.WalkLeft) ? 1 : 0);
            bool space = Controls.Pressed(Control.CardPlay);

            if (_drafting != null)
            {
                var offer = _cards.Offer(_drafting.Id);
                if (_selOwner != _drafting) { _selOwner = _drafting; _sel = 0; }
                if (offer.Count == 0) return;
                if (dir != 0) Sfx.Play(SoundId.UiTick);
                _sel = ((_sel + dir) % offer.Count + offer.Count) % offer.Count;
                // клиент сети: выбор уже отправлен — ждём ответа хоста, чтобы не взять две карты одним нажатием
                int left = _cards.PicksLeft(_drafting.Id);
                if (_pickWait >= 0 && (left != _pickWait || Time.unscaledTime > _pickWaitUntil)) _pickWait = -1;
                if (space && _pickWait < 0 && _game.Submit(new PickCardCommand(_drafting.Id, _sel)))
                {
                    _sel = 0;
                    if (_game.Replica)
                    {
                        _pickWait = left;
                        _pickWaitUntil = Time.unscaledTime + 3f;
                    }
                }

                return;
            }

            var focus = WindowFocus();
            if (focus == null) return;

            if (_choosingPocket)
            {
                if (dir != 0) Sfx.Play(SoundId.UiTick);
                _pocketSel = ((_pocketSel + dir) % PocketOrder.Length + PocketOrder.Length) % PocketOrder.Length;
                _fx.Preview(PocketOrder[_pocketSel]);
                if (space) ConfirmPocket();
                else if (Controls.Pressed(Control.PocketBack)) { _choosingPocket = false; _fx.Preview(-1); _game.SetOverview(false); }
                return;
            }

            var playable = PlayableIndices(focus);
            if (_selOwner != focus || !playable.Contains(_sel)) { _selOwner = focus; _sel = playable.Count > 0 ? playable[0] : 0; }
            if (dir != 0 && playable.Count > 0)
            {
                Sfx.Play(SoundId.UiTick);
                int k = (playable.IndexOf(_sel) + dir + playable.Count) % playable.Count;
                _sel = playable[k];
            }

            if (Controls.Pressed(Control.CardsDone)) _game.Submit(new EndCardsCommand(focus.Id));
            else if (space && playable.Contains(_sel)) Use(focus, _cards.Hand(focus.Id)[_sel]);
        }

        private List<int> PlayableIndices(PlayerInfo player)
        {
            var hand = _cards.Hand(player.Id);
            return Enumerable.Range(0, hand.Count).Where(i => _cards.CanPlay(player.Id, hand[i], _shooter.Id)).ToList();
        }

        private void Use(PlayerInfo player, CardId card)
        {
            if (card == CardId.BrickWall)
            {
                _choosingPocket = true;
                _game.SetOverview(true); // сверху видно все лузы
                int best = BestPocketForShooter();
                _pocketSel = System.Array.IndexOf(PocketOrder, best);
                if (_pocketSel < 0) _pocketSel = 0;
                _fx.Preview(PocketOrder[_pocketSel]);
                return;
            }

            _game.Submit(new PlayCardCommand(player.Id, card));
        }

        private void ConfirmPocket()
        {
            var focus = _selOwner;
            _choosingPocket = false;
            _fx.Preview(-1);
            _game.SetOverview(false);
            if (focus != null) _game.Submit(new PlayCardCommand(focus.Id, CardId.BrickWall, PocketOrder[_pocketSel]));
        }

        // ------------------------------------------------------------------ интерфейс (временный IMGUI)

        private void OnGUI()
        {
            if (_cards == null || _game.Match == null) return;
            Gui.Begin();
            GUI.depth = -5; // поверх экрана хода

            DrawEffects();
            // всё, кроме слотов, — серое (3D-картинку обесцвечивает пост-обработка, интерфейс — полупрозрачная плашка)
            if (_grey > 0.01f) Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.32f, 0.32f, 0.34f, 0.5f * _grey), 0f);
            if (!_game.Match.IsOver) DrawHands();
            if (_drafting != null) DrawDraft();
            else if (_game.Online && DraftOpen) DrawDraftWaiting();
            if (_skipCard != null && Time.unscaledTime < _skipUntil) DrawSkip();
            if (InfoOpen) DrawCardsInfo();
            if (_gallery) DrawGallery();
        }

        private void OnDisable() => InfoOpen = false;

        // ------------------------------------------------------------------ Tab: действующие карты на всех игроках

        private float _handsTop = float.MaxValue; // верх руки внизу справа (окно справа не залезает на неё)
        private const float InfoWidth = 330f, InfoIcon = 40f, InfoGap = 12f, InfoPad = 14f, InfoTitle = 30f;

        private void DrawCardsInfo()
        {
            var me = _game.LocalPlayer ?? CurrentShooter;
            if (me == null) return;

            // справа: что действует на меня — между плашкой Round и картами в руке
            var round = GameManager.RoundRect;
            InfoWindow(new Rect(Gui.Width - 16f - InfoWidth, round.yMax + 12f, InfoWidth, 0f), me, "Active on you", Mathf.Min(_handsTop, Gui.Height - 50f) - 8f);

            // слева: соперники (1–3) — под таблицей счёта, друг под другом
            float y = 16f + _game.Roster.Count * 42f + 8f;
            foreach (var p in _game.Roster.Players)
            {
                if (p == me) continue;
                y = InfoWindow(new Rect(16f, y, InfoWidth, 0f), p, p.DisplayName, Gui.Height - 50f) + 10f;
            }
        }

        /// <summary>Окно одного игрока: значки действующих карт (×2 — сложились); наведённая карта — целиком ниже. Возвращает низ окна.</summary>
        private float InfoWindow(Rect r, PlayerInfo player, string title, float maxBottom)
        {
            var groups = _cards.EffectsOn(player.Id).GroupBy(e => e.Card).Select(g =>
            {
                var list = g.ToList();
                var shown = list.FirstOrDefault(e => e.Permanent) ?? list.OrderByDescending(e => e.TurnsLeft).First();
                return (effect: shown, count: list.Count);
            }).ToList();

            int perRow = Mathf.Max(1, Mathf.FloorToInt((r.width - 2f * InfoPad + InfoGap) / (InfoIcon + InfoGap)));
            int rows = Mathf.Max(1, Mathf.CeilToInt(groups.Count / (float)perRow));
            float iconsTop = r.y + InfoPad + InfoTitle;
            float iconsH = groups.Count == 0 ? 26f : rows * (InfoIcon + 18f);

            // какой значок под курсором
            var mouse = Event.current.mousePosition;
            int hover = -1;
            var rects = new Rect[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                rects[i] = new Rect(r.x + InfoPad + col * (InfoIcon + InfoGap), iconsTop + 6f + row * (InfoIcon + 18f), InfoIcon, InfoIcon);
                if (rects[i].Contains(mouse) || (_debugHover == i && player == (_game.LocalPlayer ?? CurrentShooter))) hover = i;
            }

            // полная карта — 1.15 размера, но не ниже maxBottom (справа под окном — рука, при выборе карты она крупнее)
            float room = maxBottom - (iconsTop + iconsH + 4f) - 30f - InfoPad;
            float cardScale = Mathf.Clamp(room / CardH, 0.7f, 1.15f);
            float cw = CardW * cardScale, ch = CardH * cardScale;
            float extra = hover >= 0 ? ch + 40f : 0f; // окно удлиняется под полную карту
            r.height = InfoPad + InfoTitle + iconsH + InfoPad + extra;

            Gui.Card(r, Gui.Panel, 14f, 3f);
            Gui.Round(new Rect(r.x + 10f, r.y + 12f, 8f, InfoTitle - 6f), _game.ColorOf(player), 4f);
            Gui.Text(new Rect(r.x + 26f, r.y + 8f, r.width - 36f, InfoTitle), title, 18, Gui.Ink);

            if (groups.Count == 0)
                Gui.Text(new Rect(r.x + InfoPad, iconsTop, r.width - 2f * InfoPad, 26f), "No active cards", 15, new Color(0.45f, 0.42f, 0.46f));
            for (int i = 0; i < groups.Count; i++)
            {
                if (i == hover) Gui.Round(new Rect(rects[i].x - 5f, rects[i].y - 5f, rects[i].width + 10f, rects[i].height + 10f), new Color(1f, 0.85f, 0.3f), (rects[i].width + 10f) / 2f);
                CardView.BadgeIcon(rects[i], groups[i].effect, ByColor(groups[i].effect), groups[i].count);
            }

            if (hover >= 0)
            {
                var e = groups[hover].effect;
                var cardRect = new Rect(r.x + (r.width - cw) / 2f, iconsTop + iconsH + 4f, cw, ch);
                CardView.Draw(cardRect, e.Definition, selected: false);
                string left = e.Permanent ? "Whole game" : e.Definition.OneShot ? "This shot" : e.TurnsLeft == 1 ? "1 turn left" : $"{e.TurnsLeft} turns left";
                if (groups[hover].count > 1) left += $"  •  x{groups[hover].count}";
                var by = _game.Roster.Find(e.By);
                if (by != null && by != player) left += $"  •  from {by.DisplayName}";
                Gui.Text(new Rect(r.x, cardRect.yMax + 4f, r.width, 26f), left, 15, Gui.Ink, TextAnchor.MiddleCenter);
            }

            return r.yMax;
        }

        private static int _debugHover = -1;

        /// <summary>Отладка: «навести» курсор на значок i в окне Tab справа (−1 — убрать).</summary>
        public static string DebugInfoHover(string i)
        {
            _debugHover = int.Parse(i);
            return $"наведение на значок {_debugHover}";
        }

        private static bool _gallery;
        private static bool _hold;

        /// <summary>Отладка: остановить/запустить таймер окна карт (чтобы успеть проверить командами).</summary>
        public static string DebugHold()
        {
            _hold = !_hold;
            return _hold ? "окно держится" : "окно идёт";
        }

        /// <summary>Отладка: показать все карты разом (проверить иконки).</summary>
        public static string DebugGallery()
        {
            _gallery = !_gallery;
            return _gallery ? "галерея включена" : "галерея выключена";
        }

        private void DrawGallery()
        {
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.1f, 0.1f, 0.12f, 0.9f), 0f);
            var all = CardCatalog.All;
            const float w = 150, h = 205, gap = 18;
            for (int i = 0; i < all.Count; i++)
            {
                int row = i < 6 ? 0 : 1, col = i < 6 ? i : i - 6;
                float rowW = (row == 0 ? 6 : all.Count - 6) * (w + gap) - gap;
                CardView.Draw(new Rect((Gui.Width - rowW) / 2f + col * (w + gap), 60 + row * (h + 70), w, h), all[i], selected: i == 1, dim: i == 3);
            }
        }

        /// <summary>Руки людей внизу справа. Над рукой того, кто выбирает, — таймер и «Choose a buff / debuff».</summary>
        private void DrawHands()
        {
            var humans = LocalHumans.ToList();
            _handsTop = float.MaxValue;
            if (humans.Count == 0) return;
            var focus = WindowFocus();
            float scale = humans.Count > 1 ? 0.62f : 0.82f;
            float rowBottom = Gui.Height - 52;

            for (int k = 0; k < humans.Count; k++)
            {
                var player = humans[k];
                bool focused = player == focus;
                // окно карт: рука того, кто выбирает, плавно становится в 1.5 раза больше (вместе с серым экраном),
                // после выбора — обратно
                float z = focused ? _handZoom : 1f;
                float w = CardW * scale * z, h = CardH * scale * z, gap = 14f * z;
                float rowW = _rules.HandSize * (w + gap) - gap;
                float x = Gui.Width - 22 - rowW;
                float y = rowBottom - h;
                rowBottom = y - 60 * z;
                _handsTop = Mathf.Min(_handsTop, y - 50f * z);

                if (focused)
                {
                    bool buff = player == _shooter;
                    float c = 40f * z;
                    var circle = new Rect(x, y - c - 12 * z, c, c);
                    Gui.Round(new Rect(circle.x - 3, circle.y - 3, c + 6, c + 6), Gui.Ink, c / 2 + 3);
                    Gui.Round(circle, new Color(1f, 0.85f, 0.3f), c / 2);
                    Gui.OutlinedLabel(circle, Mathf.CeilToInt(Mathf.Max(0f, _windowLeft)).ToString(), Mathf.RoundToInt(20 * z), Color.white);
                    string title = _choosingPocket ? "Pick a pocket" : buff ? "Choose a buff" : "Choose a debuff";
                    Gui.OutlinedLabel(new Rect(circle.xMax + 10, circle.y, rowW - c - 10, c), title, Mathf.RoundToInt(22 * z),
                        buff ? CardView.BuffFill : CardView.DebuffFill, TextAnchor.MiddleLeft);
                }
                else
                {
                    string caption = humans.Count > 1 ? $"{player.DisplayName}'s cards" : "Your cards";
                    Gui.OutlinedLabel(new Rect(x, y - 30, rowW, 22), caption, 15, Color.white, TextAnchor.MiddleLeft);
                }

                var hand = _cards.Hand(player.Id);
                for (int i = 0; i < _rules.HandSize; i++)
                {
                    var r = new Rect(x + i * (w + gap), y, w, h);
                    if (i >= hand.Count)
                    {
                        Gui.Round(r, new Color(0f, 0f, 0f, 0.18f), 12f * scale * z);
                        continue;
                    }

                    bool playable = _windowOpen && _shooter != null && _cards.CanPlay(player.Id, hand[i], _shooter.Id);
                    bool selected = focused && !_choosingPocket && i == _sel;
                    CardView.Draw(r, CardCatalog.Get(hand[i]), selected, dim: _windowOpen && !playable);
                }

            }
        }

        /// <summary>Действующие эффекты того, чей ход, — плашками под баннером хода (цифра — сколько ходов осталось).</summary>
        private void DrawEffects()
        {
            var shooter = CurrentShooter;
            if (shooter == null || _game.Match.IsOver) return;
            // одинаковые карты складываются: «Weak Arm ×2» вместо двух одинаковых плашек
            var groups = _cards.EffectsOn(shooter.Id).GroupBy(e => e.Card).Select(g =>
            {
                var list = g.ToList();
                var shown = list.FirstOrDefault(e => e.Permanent) ?? list.OrderByDescending(e => e.TurnsLeft).First();
                return (effect: shown, count: list.Count);
            }).ToList();
            if (groups.Count == 0) return;

            // только значки, без надписей — между баннером хода и плашкой «Round», слева направо;
            // не помещаются в ряд — следующий ряд ниже (цифра сверху — сколько ходов осталось, «×2» — сложились)
            var banner = GameManager.TurnBannerRect;
            float left = banner.xMax + 18f, right = GameManager.RoundRect.x - 12f;
            const float icon = 32, igap = 12, rowH = icon + 18;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((right - left + igap) / (icon + igap)));
            for (int i = 0; i < groups.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                var r = new Rect(left + col * (icon + igap), banner.y + 6f + row * rowH, icon, icon);
                CardView.BadgeIcon(r, groups[i].effect, ByColor(groups[i].effect), groups[i].count);
            }
        }

        private Color ByColor(CardEffect e)
        {
            var by = _game.Roster.Find(e.By);
            return by != null ? _game.ColorOf(by) : Color.white;
        }

        /// <summary>Экран раздачи: 2 карты, выбор стрелками, пробел — взять. Пропустить нельзя.</summary>
        private void DrawDraft()
        {
            var player = _drafting;
            var offer = _cards.Offer(player.Id);
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.55f), 0f);

            int total = _cards.PicksTotal(player.Id), left = _cards.PicksLeft(player.Id);
            Gui.OutlinedLabel(new Rect(0, 74, Gui.Width, 50), $"{player.DisplayName}, pick a card", 32, Color.white);
            Gui.OutlinedLabel(new Rect(0, 120, Gui.Width, 28), $"Card {total - left + 1} of {total}", 18, new Color(1f, 0.9f, 0.6f));
            float timeLeft = PickTimeLeft(player.Id);
            if (!float.IsInfinity(timeLeft))
            {
                // в сети на выбор есть время — потом возьмётся первая карта
                var circle = new Rect(Gui.Width / 2f - 22, 150, 44, 44);
                Gui.Round(new Rect(circle.x - 3, circle.y - 3, 50, 50), Gui.Ink, 25f);
                Gui.Round(circle, timeLeft < 5f ? new Color(1f, 0.45f, 0.35f) : new Color(1f, 0.85f, 0.3f), 22f);
                Gui.OutlinedLabel(circle, Mathf.CeilToInt(Mathf.Max(0f, timeLeft)).ToString(), 20, Color.white);
            }

            const float scale = 1.5f, gap = 60f;
            float w = CardW * scale, h = CardH * scale;
            float rowW = offer.Count * (w + gap) - gap;
            float x = (Gui.Width - rowW) / 2f, y = 200;
            for (int i = 0; i < offer.Count; i++)
                if (CardView.Draw(new Rect(x + i * (w + gap), y, w, h), CardCatalog.Get(offer[i]), selected: i == _sel, clickable: true))
                    _sel = i;

            // слоты руки: что уже взято
            var hand = _cards.Hand(player.Id);
            const float hs = 0.5f;
            float sw = CardW * hs, sh = CardH * hs, sgap = 10f;
            float slotsW = _rules.HandSize * (sw + sgap) - sgap;
            float sx = (Gui.Width - slotsW) / 2f, sy = y + h + 30;
            for (int i = 0; i < _rules.HandSize; i++)
            {
                var r = new Rect(sx + i * (sw + sgap), sy, sw, sh);
                if (i < hand.Count) CardView.Draw(r, CardCatalog.Get(hand[i]));
                else Gui.Round(r, new Color(1f, 1f, 1f, 0.15f), 8f);
            }

            Gui.OutlinedLabel(new Rect(0, sy + sh + 10, Gui.Width, 20), Hint, 14, Color.white);
        }

        /// <summary>Сеть: свои карты взяты — ждём остальных.</summary>
        private void DrawDraftWaiting()
        {
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.35f), 0f);
            var waiting = Players.Where(p => _cards.PendingDraft.Contains(p.Id)).Select(p => p.DisplayName);
            Gui.OutlinedLabel(new Rect(0, 90, Gui.Width, 44), "Waiting for the others to pick cards…", 28, Color.white);
            Gui.OutlinedLabel(new Rect(0, 136, Gui.Width, 28), string.Join(", ", waiting), 18, new Color(1f, 0.9f, 0.6f));
        }

        private void DrawSkip()
        {
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.45f), 0f);
            const float scale = 1.7f;
            float w = CardW * scale, h = CardH * scale;
            float pop = Mathf.Clamp01((2f - (_skipUntil - Time.unscaledTime)) * 6f);
            var r = new Rect((Gui.Width - w * pop) / 2f, (Gui.Height - h * pop) / 2f - 30, w * pop, h * pop);
            if (pop > 0.2f) CardView.Draw(r, _skipCard);
            Gui.OutlinedLabel(new Rect(0, Gui.Height / 2f + h / 2f - 10, Gui.Width, 50), _skipText, 30, CardView.DebuffFill);
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        public static string DebugState()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._cards == null) return "нет карт";
            var hands = string.Join(" | ", c.Players.Select(p => $"{p.DisplayName}: {string.Join(",", c._cards.Hand(p.Id))}"));
            var effects = string.Join(",", c._cards.Effects.Select(e => $"{e.Card}→{e.Target}({(e.Permanent ? "∞" : e.TurnsLeft.ToString())})"));
            var focus = c.WindowFocus();
            return $"раздача={c.DraftOpen} окно={c._windowOpen} ({c._windowLeft:0.0}) фокус={focus?.DisplayName} выбор={c._sel} руки [{hands}] эффекты [{effects}]";
        }

        /// <summary>Человек берёт выбранную карту раздачи.</summary>
        public static string DebugPick()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._drafting == null) return "сейчас не раздача";
            var p = c._drafting;
            return c._game.Commands.Submit(new PickCardCommand(p.Id, c._sel)) ? $"{p.DisplayName} взял карту" : "отклонено";
        }

        /// <summary>Сдвинуть выбор стрелкой (dir = 1 — вправо).</summary>
        public static string DebugArrow()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "нет карт";
            if (c._drafting != null) c._sel = (c._sel + 1) % Mathf.Max(1, c._cards.Offer(c._drafting.Id).Count);
            else if (c._choosingPocket) { c._pocketSel = (c._pocketSel + 1) % PocketOrder.Length; c._fx.Preview(PocketOrder[c._pocketSel]); }
            else
            {
                var focus = c.WindowFocus();
                if (focus != null)
                {
                    var playable = c.PlayableIndices(focus);
                    if (playable.Count > 0) c._sel = playable[(playable.IndexOf(c._sel) + 1 + playable.Count) % playable.Count];
                }
            }

            return DebugState();
        }

        /// <summary>«Пробел» в окне: сыграть выбранную карту (или подтвердить лузу).</summary>
        public static string DebugSpace()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "нет карт";
            if (c._drafting != null) return DebugPick();
            if (c._choosingPocket) { c.ConfirmPocket(); return DebugState(); }
            var focus = c.WindowFocus();
            if (focus == null) return "окно закрыто";
            var playable = c.PlayableIndices(focus);
            if (!playable.Contains(c._sel)) return "нечего играть";
            c.Use(focus, c._cards.Hand(focus.Id)[c._sel]);
            return DebugState();
        }

        /// <summary>Дать карты людям (проверка окна), через запятую.</summary>
        public static string DebugGive(string cards)
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "нет карт";
            foreach (var name in cards.Split(','))
            {
                if (!System.Enum.TryParse<CardId>(name.Trim(), out var id)) return $"нет карты {name}";
                foreach (var p in c.Players.Where(p => !p.IsBot)) c._cards.Give(p.Id, id);
            }

            return DebugState();
        }
    }
}
