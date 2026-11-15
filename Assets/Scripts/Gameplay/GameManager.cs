using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Менеджер матча (объект GameManager в сцене Game): игроки, очередь ходов, таймер, правила, экран хода.
    ///
    /// Ход — серия ударов одного игрока до промаха. В начале хода — окно карт (5 с: баффы того, чей ход,
    /// и дебаффы соперников), затем удары: «прицел» (таймер) → удар → «шары катятся» → подсчёт по MatchRules.
    /// Забил — ещё удар в том же ходе (эффекты карт держатся весь ход). Раздача карт — перед игрой и каждые 3 круга.
    /// Матч до TargetScore очков или пока не забиты все шары.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        private enum Phase
        {
            Starting,
            Draft,
            CardWindow,
            Aiming,
            Rolling,
            Resolving,
            Over,
        }

        [Header("Ссылки на сцену")]
        [SerializeField] private GameConfig config;
        [SerializeField] private TablePhysics table;
        [SerializeField] private Transform cuesRoot;
        [SerializeField] private PlayerCue cuePrefab;
        [Tooltip("Персонаж для комнаты-хаба и голов над киями (если не задан — матч начинается сразу)")]
        [SerializeField] private CharacterAvatar characterPrefab;
        [Tooltip("Камера стола (если не задана — найдётся в сцене)")]
        [SerializeField] private TableCamera tableCamera;

        [Header("Цвета игроков")]
        [SerializeField] private Color[] playerColors =
        {
            new Color(0.93f, 0.42f, 0.2f),
            new Color(0.25f, 0.5f, 0.85f),
            new Color(0.4f, 0.75f, 0.35f),
            new Color(0.95f, 0.78f, 0.25f),
        };

        [Header("Темп")]
        [Tooltip("Пауза после остановки шаров перед следующим ходом, секунды")]
        [Min(0f)] [SerializeField] private float pauseBetweenTurns = 1.2f;

        private readonly Dictionary<PlayerId, PlayerCue> _cues = new Dictionary<PlayerId, PlayerCue>();
        private readonly Dictionary<PlayerId, float> _seatPositions = new Dictionary<PlayerId, float>();
        private List<Seat> _seats;
        private PlayerRoster _roster;
        private GameRules _rules;
        private MatchState _match;
        private ShotInput _input;
        private Phase _phase = Phase.Starting;
        private float _turnTimeLeft;
        private string _toast;
        private float _toastUntil;
        private Color _toastColor = Color.white;
        private readonly System.Random _rng = new System.Random();
        private bool _firstTurn = true;
        private ShotSimulator _simulator;
        private Coroutine _botRoutine;
        private CardController _cards;
        private PocketFx _fx;
        private ShotModifiers _mods = ShotModifiers.None;
        private int _draftedRound;
        private float _turnTimeTotal = 15f;

        public CommandBus Commands { get; private set; }
        public TablePhysics Table => table;
        public IReadOnlyList<Seat> Seats => _seats;
        public PlayerRoster Roster => _roster;
        public GameConfig Config => config;
        public MatchState Match => _match;
        public GameRules Rules => _rules;
        public CardController Cards => _cards;

        /// <summary>Игрок за этим компьютером (первый человек в составе) — его профиль, деньги и внешний вид.</summary>
        public PlayerInfo LocalPlayer => _roster?.Players.FirstOrDefault(p => !p.IsBot);

        private HubController _hub;
        public const float FogStart = 12f, FogEnd = 60f;
        private string _reward;

        private void Start()
        {
            _roster = GameSession.Instance != null && GameSession.Instance.Roster.Count > 0
                ? GameSession.Instance.Roster
                : DefaultRoster();
            _rules = config.ToRules();
            // туман вдвое слабее, чем был при сборке сцены
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;

            Commands = new CommandBus();
            Commands.Register<ShotCommand>(HandleShot);
            Commands.Register<ChangeSeatCommand>(HandleChangeSeat);
            Commands.Rejected += (cmd, reason) => Debug.Log($"[Матч] команда {cmd} отклонена: {reason}");

            table.Rack();
            table.ShotFinished += OnShotFinished;
            _seats = SeatLayout.Build(table.Table, config.seatCount, config.seatMargin);
            SpawnCues();

            if (tableCamera == null) tableCamera = FindAnyObjectByType<TableCamera>();
            _input = gameObject.AddComponent<ShotInput>();
            _input.Init(this, tableCamera);

            if (characterPrefab != null)
            {
                // сначала комната: ходим, настраиваем внешний вид, играем в рулетку; матч — после Ready у стола
                _hub = gameObject.AddComponent<HubController>();
                _hub.Init(this, characterPrefab, cuePrefab);
            }
            else BeginMatch();
        }

        /// <summary>Начать бильярд (из хаба, когда все у стола, или сразу).</summary>
        public void BeginMatch()
        {
            if (_match != null) return;
            // каждый начинает у стола там, где стоял в комнате при Ready
            if (_hub != null)
                foreach (var kv in _hub.StartSeats)
                {
                    _seatPositions[kv.Key] = kv.Value;
                    var p = _roster.Find(kv.Key);
                    if (p != null) p.SeatIndex = Mathf.RoundToInt(kv.Value) % _seats.Count;
                }

            _match = new MatchState(_roster, _rules);
            _fx = gameObject.AddComponent<PocketFx>();
            _fx.Init(table);
            _cards = gameObject.AddComponent<CardController>();
            _cards.Init(this, _rules, _rng, _fx);
            DressCues();
            if (LocalPlayer != null) _input.SetViewer(LocalPlayer, _seatPositions[LocalPlayer.Id]);
            BeginTurn(newTurn: true);
        }

        /// <summary>Скин кия и голова игрока над турняком (вид — из профиля или случайный у ботов).</summary>
        private void DressCues()
        {
            foreach (var p in _roster.Players)
            {
                var cue = _cues[p.Id];
                var look = _hub != null ? _hub.AppearanceOf(p) : (p == LocalPlayer ? ProfileStore.Current.look : new Appearance());
                cue.ApplySkin(look.Item(CosmeticSlot.Cue), ColorOf(p));
                // свою голову игрок не видит — только головы остальных
                if (characterPrefab != null && p != LocalPlayer) CueHead.Create(characterPrefab, cue, look);
            }
        }

        /// <summary>Кии тех, кто ждёт, стоят у своих точек вертикально (турняком вверх — голова сверху).</summary>
        private void PlaceIdleCues(PlayerInfo current)
        {
            foreach (var p in _roster.Players)
            {
                var cue = _cues[p.Id];
                // свой кий, пока бьёт соперник, не показываем: игрок держит его сам и смотрит со своей точки
                if (p == current || p == LocalPlayer || _phase == Phase.Over)
                {
                    cue.SetVisible(false);
                    continue;
                }

                var seat = SeatLayout.Evaluate(table.Table, _seats.Count, config.seatMargin, _seatPositions[p.Id]);
                var flat = seat.Position + seat.Position.normalized * 0.2f;
                var tip = table.ToWorld(flat, -0.76f);
                cue.SetVisible(true);
                cue.SetElevation(0f);
                cue.PlaceAt(tip, Quaternion.LookRotation(Vector3.down, (new Vector3(-flat.x, 0f, -flat.y)).normalized));
            }
        }

        private PlayerRoster DefaultRoster()
        {
            var roster = new PlayerRoster(config.maxPlayers);
            roster.Add("Player 1");
            roster.Add("Bot 1", isBot: true).BotLevel = BotLevel.Hard;
            return roster;
        }

        public Color ColorOf(PlayerInfo player) => playerColors[player.ColorIndex % playerColors.Length];

        /// <summary>Цвет по номеру места (в сети место = PlayerId).</summary>
        public Color ColorOfSlot(int slot) => playerColors[Mathf.Abs(slot) % playerColors.Length];

        private void SpawnCues()
        {
            var players = _roster.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                player.SeatIndex = _seats.Count * i / players.Count;
                _seatPositions[player.Id] = player.SeatIndex;
                var cue = Instantiate(cuePrefab, cuesRoot);
                cue.Init(player, ColorOf(player));
                cue.SetVisible(false);
                _cues[player.Id] = cue;
            }
        }

        public PlayerCue CueOf(PlayerId id) => _cues.TryGetValue(id, out var cue) ? cue : null;

        // ------------------------------------------------------------------ ход

        /// <param name="newTurn">true — начинается новый ход (раздача, окно карт); false — ещё удар в том же ходе.</param>
        private void BeginTurn(bool newTurn) => StartCoroutine(TurnRoutine(newTurn));

        /// <summary>Раздача (в нужном круге) → окно карт → прицел. Для следующего удара в том же ходе — сразу прицел.</summary>
        private IEnumerator TurnRoutine(bool newTurn)
        {
            if (newTurn && _cards.Cards.IsDraftRound(_match.RoundNumber) && _match.RoundNumber != _draftedRound)
            {
                _draftedRound = _match.RoundNumber;
                _phase = Phase.Draft;
                yield return _cards.RunDraft();
            }

            var player = _match.Current;
            _cards.CurrentShooter = player;
            // свой ход начинаешь там, куда дошёл вокруг стола, пока бил соперник
            if (player == LocalPlayer && _input.HasViewer) _seatPositions[player.Id] = _input.ViewSeat;
            PlaceIdleCues(player);
            _input.AimLocked = true;
            _input.BeginTurn(player, _cues[player.Id], !player.IsBot, _seatPositions[player.Id], instantCamera: _firstTurn);
            _firstTurn = false;
            RefreshEffects(player);

            if (newTurn)
            {
                ShowToast(player.IsBot ? $"{player.DisplayName}'s turn" : $"Your turn, {player.DisplayName}!", ColorOf(player));
                _phase = Phase.CardWindow;
                yield return _cards.RunWindow(player, (float)_rules.CardWindowSeconds);

                if (_cards.Cards.SkipPending(player.Id))
                {
                    _phase = Phase.Resolving;
                    _input.EndTurn();
                    yield return _cards.ShowSkip(player);
                    ApplyResult(MatchRules.SkipTurn(player.Id));
                    yield break;
                }
            }

            RefreshEffects(player);
            _input.AimLocked = false;
            _turnTimeTotal = _turnTimeLeft = Mathf.Max(3f, (float)_rules.TurnTimeSeconds + _mods.TimeBonusSeconds);
            _phase = Phase.Aiming;
            if (player.IsBot) _botRoutine = StartCoroutine(BotTurn(player));
        }

        /// <summary>
        /// Применить эффекты карт, действующие на ход игрока: физика стола (сила, магнит, стенки),
        /// прицел (длина линии, дрожь) и картинка у луз. Вызывается и сразу после розыгрыша карты.
        /// </summary>
        public void RefreshEffects(PlayerInfo shooter)
        {
            _mods = shooter != null ? _cards.Cards.ModifiersFor(shooter.Id) : ShotModifiers.None;
            var effects = TableEffects.None;
            effects.PowerScale = _mods.PowerScale;
            effects.PocketPull = _mods.MagnetPockets ? TablePhysics.MagnetPull : 0f;
            effects.WallMask = _mods.WallMask;
            table.Effects = effects;
            _input.SetModifiers(_mods.AimLineScale, _mods.AimWobbleDegrees);
            _fx.SetWalls(_mods.WallMask);
            _fx.SetMagnet(_mods.MagnetPockets);
        }

        /// <summary>Ход бота: подумать (сложный — проиграть варианты на копии стола), обойти стол, ударить.</summary>
        private IEnumerator BotTurn(PlayerInfo bot)
        {
            BotShot shot = default;
            if (bot.BotLevel == BotLevel.Hard)
            {
                _simulator ??= ShotSimulator.CreateFor(table);
                float budget = Mathf.Max(1.5f, _turnTimeLeft - 6f); // успеть обойти стол и ударить
                float started = Time.realtimeSinceStartup;
                yield return BotBrain.ChooseHard(table, _simulator, _rng, s => shot = s, maxSeconds: budget);
                _lastBotThink = Time.realtimeSinceStartup - started;
            }
            else
            {
                yield return new WaitForSeconds(0.4f);
                shot = BotBrain.ChooseQuick(table, bot.BotLevel, _rng);
            }

            _botRoutine = null;
            if (_phase != Phase.Aiming || _match.Current != bot) yield break;
            _lastBotShot = shot;
            _input.PlayBotShot(shot.Angle, shot.Power);
        }

        private BotShot _lastBotShot;
        private float _lastBotThink;

        private void OnDestroy() => _simulator?.Dispose();

        private bool HandleShot(ShotCommand cmd)
        {
            if (_phase != Phase.Aiming || cmd.Issuer != _match.Current.Id) return false;
            if (!table.Strike((float)cmd.Angle, (float)cmd.Power, (float)cmd.TopSpin)) return false;
            _seatPositions[cmd.Issuer] = _input.SeatPosition;
            _input.EndTurn();
            _phase = Phase.Rolling;
            return true;
        }

        private bool HandleChangeSeat(ChangeSeatCommand cmd)
        {
            var player = _roster.Find(cmd.Issuer);
            if (player == null || cmd.SeatIndex < 0 || cmd.SeatIndex >= _seats.Count) return false;
            player.SeatIndex = cmd.SeatIndex;
            return true;
        }

        private void OnShotFinished(ShotOutcome outcome)
        {
            if (_phase != Phase.Rolling) return;
            _phase = Phase.Resolving;
            int left = table.Balls.Count(b => !b.IsCueBall && !b.Pocketed);
            var result = MatchRules.EvaluateShot(_rules, _match.Current.Id,
                outcome.PocketedBalls, outcome.CueBallPocketed, left, _mods);
            ApplyResult(result);
        }

        private void ApplyResult(TurnResult result)
        {
            _match.Apply(result);
            _cards.Cards.EndShot(result.Player); // эффекты «на один удар» (магнит) закончились
            if (result.ExtraTurn) RefreshEffects(_match.Current);
            else
            {
                // ход закончился: у временных эффектов на ход меньше, стол — обычный
                _cards.Cards.EndTurn(result.Player);
                RefreshEffects(null);
            }

            ShowToast(result.Describe(), result.Shielded ? new Color(1f, 0.85f, 0.3f) : result.Foul != FoulKind.None ? new Color(0.95f, 0.35f, 0.3f) :
                result.PointsGained > 0 ? new Color(0.45f, 0.9f, 0.45f) : Color.white);
            StartCoroutine(AfterTurn(result));
        }

        private IEnumerator AfterTurn(TurnResult result)
        {
            yield return new WaitForSeconds(pauseBetweenTurns);
            if (result.RespotCueBall || table.CueBall.Pocketed) table.Respot(0, table.Table.HeadSpot);

            if (_match.IsOver)
            {
                _phase = Phase.Over;
                foreach (var cue in _cues.Values) cue.SetVisible(false);
                tableCamera?.SetMode(TableCamera.Mode.Overview);
                GiveReward();
                yield break;
            }

            BeginTurn(newTurn: !result.ExtraTurn);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (_match != null && kb != null && kb.escapeKey.wasPressedThisFrame && _phase != Phase.Over && !_cards.PickingPocket)
                SetPaused(!Paused);

            if (_phase != Phase.Aiming || Paused) return;
            _turnTimeLeft -= Time.unscaledDeltaTime;
            if (_turnTimeLeft > 0f) return;

            // Время вышло: удар не сделан — ход переходит без штрафа.
            if (_botRoutine != null) StopCoroutine(_botRoutine);
            _botRoutine = null;
            _seatPositions[_match.Current.Id] = _input.SeatPosition;
            _input.CancelCharge();
            _input.EndTurn();
            _phase = Phase.Resolving;
            ApplyResult(MatchRules.TimeOut(_match.Current.Id));
        }

        /// <summary>Пауза (окно «выйти из партии?»): время стоит, ввод отключён.</summary>
        public static bool Paused { get; private set; }

        private void SetPaused(bool paused)
        {
            Paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (paused) _input.CancelCharge();
        }

        private void OnDisable()
        {
            Paused = false;
            Time.timeScale = 1f;
        }

        /// <summary>Камера: обзор всего стола (выбор лузы для стенки) или обратно к виду от игрока.</summary>
        public void SetOverview(bool on) => tableCamera?.SetMode(on ? TableCamera.Mode.Overview : TableCamera.Mode.Seat);

        public void ShowToast(string text, Color color)
        {
            _toast = text;
            _toastColor = color;
            _toastUntil = Time.unscaledTime + 2.2f;
        }

        private void RestartMatch() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);

        /// <summary>Победителю за этим компьютером — $30 в профиль.</summary>
        private void GiveReward()
        {
            var local = LocalPlayer;
            if (local == null || !_match.Winners.Contains(local)) return;
            var profile = ProfileStore.Current;
            profile.Add(PlayerProfile.WinReward);
            profile.wins++;
            ProfileStore.Save();
            _reward = $"+${PlayerProfile.WinReward} for the win!";
        }

        // ------------------------------------------------------------------ экран хода (временный IMGUI)

        private void OnGUI()
        {
            if (_match == null) return; // OnGUI может прийти раньше Start
            Gui.Begin();
            DrawScoreboard();
            if (_phase != Phase.Over) DrawTurnBanner();
            DrawToast();
            bool myTurn = _match.Current == LocalPlayer || LocalPlayer == null;
            Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30), myTurn
                ? "A/D — walk around  •  Mouse — aim  •  LMB — shoot  •  E — cancel  •  Tab — overview  •  Esc — leave"
                : "A/D — walk around the table  •  Tab — overview  •  Esc — leave", 17, Color.white);

            DrawRound();
            if (_phase == Phase.Over) DrawResults();
            else if (Paused) DrawLeaveDialog();
        }

        /// <summary>Esc в партии: «Leave this match?» — Yes (в комнату) / No.</summary>
        private void DrawLeaveDialog()
        {
            GUI.depth = -20;
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.5f), 0f);
            var r = Gui.Centered(440, 200);
            Gui.Card(r, Gui.Panel, 20f, 4f);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 20, r.width, 44), "Leave this match?", 30, Color.white);
            Gui.Text(new Rect(r.x, r.y + 64, r.width, 30), "The game will end and you'll go back to the room.", 16, Gui.Ink, TextAnchor.MiddleCenter);
            if (Gui.CartoonButton(new Rect(r.x + 40, r.yMax - 70, 160, 46), "Yes", new Color(0.85f, 0.35f, 0.3f)))
            {
                SetPaused(false);
                RestartMatch();
            }

            if (Gui.CartoonButton(new Rect(r.xMax - 200, r.yMax - 70, 160, 46), "No", new Color(0.36f, 0.72f, 0.4f))) SetPaused(false);
        }

        /// <summary>Номер круга в правом верхнем углу.</summary>
        private void DrawRound()
        {
            const float w = 130, h = 40;
            var r = new Rect(Gui.Width - w - 16, 16, w, h);
            Gui.Card(r, Gui.Panel, 12f, 2f);
            Gui.Text(r, $"Round {_match.RoundNumber}", 20, Gui.Ink, TextAnchor.MiddleCenter);
        }

        private void DrawScoreboard()
        {
            var players = _roster.Players;
            float x = 16, y = 16, w = 250, rowH = 34;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                bool current = _phase != Phase.Over && p == _match.Current;
                var r = new Rect(x + (current ? 10 : 0), y + i * (rowH + 8), w, rowH);
                Gui.Card(r, current ? Color.Lerp(Gui.Panel, ColorOf(p), 0.25f) : Gui.Panel, 10f, current ? 3f : 2f);
                Gui.Round(new Rect(r.x + 6, r.y + 6, 10, rowH - 12), ColorOf(p), 5f);
                Gui.Text(new Rect(r.x + 24, r.y, w - 80, rowH), p.DisplayName + (p.IsBot ? $" ({p.BotLevel.ToString().ToLowerInvariant()} bot)" : ""), 18, Gui.Ink);
                string score = _rules.TargetScore > 0 ? $"{p.Score}/{_rules.TargetScore}" : p.Score.ToString();
                Gui.Text(new Rect(r.x, r.y, w - 12, rowH), score, 22, Gui.Ink, TextAnchor.MiddleRight);
            }
        }

        private void DrawTurnBanner()
        {
            var p = _match.Current;
            const float w = 300, h = 54;
            var r = new Rect((Gui.Width - w) / 2, 14, w, h);
            Gui.Card(r, ColorOf(p), 18f);
            string who = p.DisplayName;
            Gui.OutlinedLabel(new Rect(r.x + 14, r.y, w - 90, h), who, 22, Color.white, TextAnchor.MiddleLeft);

            // таймер: круглая плашка с секундами и полоска под баннером
            float t = Mathf.Max(0f, _turnTimeLeft);
            var circle = new Rect(r.xMax - 64, r.y + 5, 52, 44);
            Gui.Round(circle, Gui.Ink, 22f);
            Color tc = _phase == Phase.Aiming && t < 5f ? new Color(1f, 0.4f, 0.35f) : Color.white;
            string circleText = _phase switch
            {
                Phase.Aiming => Mathf.CeilToInt(t).ToString(),
                Phase.CardWindow when _cards.WindowOpen => Mathf.CeilToInt(_cards.WindowLeft).ToString(),
                _ => "…",
            };
            if (_phase == Phase.CardWindow) tc = new Color(1f, 0.85f, 0.3f);
            Gui.OutlinedLabel(circle, circleText, 24, tc);

            if (_phase == Phase.CardWindow && _cards.WindowOpen)
                Gui.OutlinedLabel(new Rect(0, r.yMax + 4, Gui.Width, 26), "Card time!", 17, new Color(1f, 0.88f, 0.4f));

            if (_phase == Phase.Aiming)
            {
                float k = Mathf.Clamp01(t / _turnTimeTotal);
                var track = new Rect(r.x + 16, r.yMax + 8, w - 32, 10);
                Gui.Round(new Rect(track.x - 3, track.y - 3, track.width + 6, track.height + 6), Gui.Ink, 8f);
                Gui.Round(new Rect(track.x, track.y, Mathf.Max(10, track.width * k), track.height), ShotInput.PowerColor(1f - k), 5f);
            }
        }

        private void DrawToast()
        {
            if (string.IsNullOrEmpty(_toast) || Time.unscaledTime > _toastUntil) return;
            float left = _toastUntil - Time.unscaledTime;
            float pop = Mathf.Clamp01((2.2f - left) * 8f); // быстрое «выпрыгивание»
            int size = Mathf.RoundToInt(Mathf.Lerp(20, 34, Mathf.SmoothStep(0, 1, pop)));
            Gui.OutlinedLabel(new Rect(0, 120, Gui.Width, 60), _toast, size, _toastColor);
        }

        private void DrawStandingRows(Rect r)
        {
            int place = 1;
            float y = r.y + 70;
            foreach (var p in _match.Standings)
            {
                Gui.Round(new Rect(r.x + 24, y + 4, 12, 26), ColorOf(p), 6f);
                Gui.Text(new Rect(r.x + 46, y, r.width - 140, 34), $"{place}. {p.DisplayName}", 20, Gui.Ink);
                Gui.Text(new Rect(r.x, y, r.width - 28, 34), p.Score.ToString(), 24, Gui.Ink, TextAnchor.MiddleRight);
                y += 40;
                place++;
            }
        }

        private void DrawResults()
        {
            var r = Gui.Centered(460, 240 + _roster.Count * 40);
            Gui.Card(r, Gui.Panel, 20f, 4f);
            var winners = _match.Winners;
            string title = winners.Count > 1 ? "Draw!" : $"{winners[0].DisplayName} wins!";
            Gui.OutlinedLabel(new Rect(r.x, r.y + 10, r.width, 56), title, 32, winners.Count > 1 ? Color.white : ColorOf(winners[0]));
            DrawStandingRows(r);
            if (_reward != null) Gui.OutlinedLabel(new Rect(r.x, r.yMax - 100, r.width, 30), _reward, 22, new Color(0.5f, 1f, 0.5f));

            float by = r.yMax - 66;
            if (Gui.CartoonButton(new Rect(r.x + 30, by, 180, 46), "Back to room", new Color(0.36f, 0.72f, 0.4f))) RestartMatch();
            if (Gui.CartoonButton(new Rect(r.xMax - 210, by, 180, 46), "Menu", new Color(0.3f, 0.5f, 0.8f))) GameSession.GoToMenu();
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        /// <summary>Состояние матча одной строкой.</summary>
        public static string DebugState()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._match == null) return "нет матча";
            string scores = string.Join(", ", gm._roster.Players.Select(p => $"{p.DisplayName}={p.Score}"));
            int left = gm.table.Balls.Count(b => !b.IsCueBall && !b.Pocketed);
            return $"фаза={gm._phase} ход={gm._match.Current.DisplayName} №{gm._match.TurnNumber} шаров={left} [{scores}] «{gm._toast}» бот ({gm._lastBotThink:0.0} с): {gm._lastBotShot}";
        }

        /// <summary>Отладка: текущий игрок «забивает» все оставшиеся шары — проверка конца матча и итогов.</summary>
        public static string DebugEndMatch()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._phase != Phase.Aiming) return "нужна фаза прицела";
            var rest = gm.table.Balls.Where(b => !b.IsCueBall && !b.Pocketed).ToList();
            var outcome = new ShotOutcome { FirstContactBall = rest[0].Number };
            gm._mods = ShotModifiers.None;
            gm._cards.CloseWindow();
            foreach (var b in rest)
            {
                b.SendToPocket(0, gm.table.ToWorld(Vector2.zero, -1f));
                outcome.PocketedBalls.Add(b.Number);
            }

            gm._input.EndTurn();
            gm._phase = Phase.Rolling;
            gm.OnShotFinished(outcome);
            return $"забито {rest.Count}";
        }

        /// <summary>Отладка: показать стенки у луз (маска через запятую: «0,3»), пустая строка — убрать.</summary>
        public static string DebugWalls(string pockets)
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null) return "нет матча";
            int mask = 0;
            foreach (var p in (pockets ?? "").Split(','))
                if (int.TryParse(p.Trim(), out int i) && i >= 0 && i < 6) mask |= 1 << i;
            gm._fx.SetWalls(mask);
            return $"стенки {mask}";
        }

        /// <summary>Отладка: как нажать Esc в партии.</summary>
        public static string DebugEsc()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._match == null) return "нет матча";
            gm.SetPaused(!Paused);
            return Paused ? "пауза: окно выхода" : "продолжаем";
        }

        /// <summary>Отладка: забить все шары, кроме одного (проверить конец матча).</summary>
        public static string DebugLeaveOneBall()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null) return "нет матча";
            foreach (var b in gm.table.Balls.Where(b => !b.IsCueBall && !b.Pocketed).Skip(1))
                b.SendToPocket(0, gm.table.ToWorld(Vector2.zero, -1f));
            return "остался один шар";
        }
    }
}
