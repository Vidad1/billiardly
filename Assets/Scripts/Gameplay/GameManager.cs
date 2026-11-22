using PocketHex.Audio;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Net;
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
        private bool _breakPending = true; // первый удар матча (разбой) ещё не сделан
        /// <summary>Следующий удар — разбой пирамиды (первый удар матча).</summary>
        public bool IsBreakShot => _breakPending;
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

        /// <summary>Игрок за этим компьютером — его профиль, деньги и внешний вид. В сети — по месту в комнате.</summary>
        public PlayerInfo LocalPlayer => _localId.IsValid ? _roster?.Find(_localId) : _roster?.Players.FirstOrDefault(p => !p.IsBot);

        // сеть
        private NetMatch _net;
        private PlayerId _localId = PlayerId.None;
        private int _seed = System.Environment.TickCount;

        /// <summary>Игра по сети (хост или клиент).</summary>
        public bool Online => _net != null;

        /// <summary>Сейчас фаза прицела (можно бить).</summary>
        public bool AimingNow => _phase == Phase.Aiming;

        /// <summary>Клиент сетевой игры: матч ведёт хост, здесь — его копия.</summary>
        public bool Replica => _net != null && !_net.IsHost;

        public NetMatch Net => _net;

        /// <summary>Отправить команду своего игрока: локально — исполнить, клиент сети — отправить хосту.</summary>
        public bool Submit(IGameCommand cmd)
        {
            if (!Replica) return Commands.Submit(cmd);
            _net.SendCommand(cmd);
            return true;
        }

        private HubController _hub;
        private string _reward;

        private void Start()
        {
            _roster = GameSession.Instance != null && GameSession.Instance.Roster.Count > 0
                ? GameSession.Instance.Roster
                : DefaultRoster();
            _rules = config.ToRules();
            PocketHex.Balance.BalanceSettings.Reapply(); // в сети — только баланс из ассетов (правки Developer mode — офлайн)

            Commands = new CommandBus();
            Commands.Register<ShotCommand>(HandleShot);
            Commands.Register<ChangeSeatCommand>(HandleChangeSeat);
            Commands.Rejected += (cmd, reason) => Debug.Log($"[Матч] команда {cmd} отклонена: {reason}");

            table.Rack();
            table.ShotFinished += OnShotFinished;
            _seats = SeatLayout.Build(table.Table, config.seatCount, config.seatMargin);
            SpawnCues();

            if (tableCamera == null) tableCamera = FindAnyObjectByType<TableCamera>();
            RoomLighting.SetupScene(); // потолок — на слой Overhead, лампы — если сцена собрана без них
            _input = gameObject.AddComponent<ShotInput>();
            _input.Init(this, tableCamera);
            gameObject.AddComponent<TableSounds>().Init(table);

            if (GameSession.Instance != null && GameSession.Instance.Online && NetSession.IsOnline)
            {
                _localId = _roster.Players[0].Id; // в составе пока только этот игрок (место в комнате)
                _net = gameObject.AddComponent<NetMatch>();
                _net.Init(this, NetSession.Instance);
            }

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
            Music.Where = Music.Place.Match; // за бильярдом музыка стихает
            // каждый начинает у стола там, где стоял в комнате при Ready
            if (_hub != null)
                foreach (var kv in _hub.StartSeats)
                {
                    _seatPositions[kv.Key] = kv.Value;
                    var p = _roster.Find(kv.Key);
                    if (p != null) p.SeatIndex = Mathf.RoundToInt(kv.Value) % _seats.Count;
                }

            _match = new MatchState(_roster, _rules);
            if (Online && !Replica)
                NetSession.Instance.SetMatchInfo(_roster.Players.Select(p => (p.Id.Value, 0)), 1, _match.Current.Id.Value);
            _fx = gameObject.AddComponent<PocketFx>();
            _fx.Init(table);
            _cards = gameObject.AddComponent<CardController>();
            _cards.Init(this, _rules, _rng, _fx, _seed);
            DressCues();
            gameObject.AddComponent<AutoPilot>().Init(this);
            if (LocalPlayer != null) _input.SetViewer(LocalPlayer, _seatPositions[LocalPlayer.Id]);
            BeginTurn(newTurn: true);
        }

        /// <summary>Сеть: хост начал матч — полный состав (места = PlayerId) и общее зерно раздачи.</summary>
        public void SetOnlineRoster(PlayerRoster roster, int seed)
        {
            foreach (var cue in _cues.Values)
                if (cue != null) Destroy(cue.gameObject);
            _cues.Clear();
            _seatPositions.Clear();
            _roster = roster;
            _seed = seed;
            SpawnCues();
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
            // разбой: встаём за битком на линии «треугольник — биток», камера сразу смотрит на шары
            if (_breakPending) _seatPositions[player.Id] = BreakSeat();
            PlaceIdleCues(player);
            _input.AimLocked = true;
            bool human = Online ? player == LocalPlayer : !player.IsBot; // в сети управляет только свой игрок
            _input.BeginTurn(player, _cues[player.Id], human, _seatPositions[player.Id], instantCamera: _firstTurn);
            _firstTurn = false;
            RefreshEffects(player);

            if (newTurn)
            {
                bool mine = Online ? player == LocalPlayer : !player.IsBot;
                ShowToast(mine ? $"Your turn, {player.DisplayName}!" : $"{player.DisplayName}'s turn", Color.white);
                if (mine) Sfx.Play(SoundId.YourTurn);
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
            effects.PocketPull = _mods.MagnetPockets ? _mods.MagnetPull : 0f; // сила — из баланса карт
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

        /// <summary>Место у стола для разбоя: за битком на продолжении линии от треугольника (центр — FootSpot).</summary>
        private float BreakSeat()
        {
            var cue = table.CueBall != null ? table.ToTable(table.CueBall.transform.position) : table.Table.HeadSpot;
            var dir = cue - table.Table.FootSpot;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector2.left;
            var edge = SeatLayout.RayToPerimeter(table.Table, config.seatMargin, cue, dir.normalized);
            return SeatLayout.SeatAt(table.Table, _seats.Count, config.seatMargin, edge);
        }

        private bool HandleShot(ShotCommand cmd)
        {
            if (_phase != Phase.Aiming || cmd.Issuer != _match.Current.Id) return false;
            // у клиента сети физику не считаем: шары покажет хост, итог удара придёт от него
            if (!Replica && !table.Strike((float)cmd.Angle, (float)cmd.Power, (float)cmd.TopSpin)) return false;
            _seatPositions[cmd.Issuer] = _input.SeatPosition;
            _breakPending = false;
            _input.EndTurn();
            _phase = Phase.Rolling;
            // удар кия: чем сильнее, тем громче
            var cueBall = table.CueBall;
            Sfx.Play(SoundId.CueHit, cueBall != null ? cueBall.transform.position : (Vector3?)null, 0.3f + 0.7f * (float)cmd.Power);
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
            if (Online && !Replica) _net.SendShotResult(_match.TurnNumber, outcome); // вместе с положением шаров
            _phase = Phase.Resolving;
            int left = table.Balls.Count(b => !b.IsCueBall && !b.Pocketed);
            var result = MatchRules.EvaluateShot(_rules, _match.Current.Id,
                outcome.PocketedBalls, outcome.CueBallPocketed, left, _mods);
            ApplyResult(result);
        }

        private void ApplyResult(TurnResult result)
        {
            _match.Apply(result);
            if (result.Shielded) Sfx.Play(SoundId.CardBuff);                         // Safety Net спас
            else if (result.Foul == FoulKind.CueBallPocketed) Sfx.Play(SoundId.Foul);
            else if (result.Foul == FoulKind.TimeOut) Sfx.Play(SoundId.Denied);
            if (result.PointsGained > 0) Sfx.Play(SoundId.Score);
            if (Online && !Replica)
                NetSession.Instance.SetMatchInfo(_roster.Players.Select(p => (p.Id.Value, p.Score)), _match.RoundNumber, _match.IsOver ? -1 : _match.Current.Id.Value);
            _cards.Cards.EndShot(result.Player); // эффекты «на один удар» (магнит) закончились
            if (result.ExtraTurn) RefreshEffects(_match.Current);
            else
            {
                // ход закончился: у временных эффектов на ход меньше, стол — обычный
                _cards.Cards.EndTurn(result.Player);
                RefreshEffects(null);
            }

            // текст белый; очки получил — зелёный, потерял — красный
            ShowToast(result.Describe(), result.Penalty > 0 ? Gui.BadText : result.PointsGained > 0 ? Gui.GoodText : Color.white);
            StartCoroutine(AfterTurn(result));
        }

        private IEnumerator AfterTurn(TurnResult result)
        {
            yield return new WaitForSeconds(pauseBetweenTurns);
            if (result.RespotCueBall || table.CueBall.Pocketed) table.Respot(0, table.Table.HeadSpot);

            if (_match.IsOver)
            {
                FinishMatch();
                yield break;
            }

            BeginTurn(newTurn: !result.ExtraTurn);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            // Esc в окне настроек закрывает только его (паузу не трогает)
            bool settingsBusy = SettingsPanel.IsOpen || Time.frameCount - _settingsClosedFrame <= 1;
            if (_match != null && kb != null && kb.escapeKey.wasPressedThisFrame && _phase != Phase.Over && !_cards.PickingPocket && !ChatBox.Captures && !settingsBusy)
                SetPaused(!Paused);

            if (Online && !Replica && _match != null && !_match.IsOver) ActForLeftPlayers();

            // в сети пауза только у себя на экране — время матча идёт
            if (_phase != Phase.Aiming || (Paused && !Online)) return;
            float before = _turnTimeLeft;
            _turnTimeLeft -= Time.unscaledDeltaTime;
            // последние 5 секунд своего удара — тиканье
            if (_match.Current == LocalPlayer && before <= 5.5f && Mathf.Ceil(before) != Mathf.Ceil(_turnTimeLeft) && _turnTimeLeft > 0f)
                Sfx.Play(SoundId.TimerTick);
            if (Replica)
            {
                _turnTimeLeft = Mathf.Max(0f, _turnTimeLeft); // «время вышло» решает хост
                return;
            }

            if (Online && _match.Current.Left) _turnTimeLeft = 0f; // вышедший не бьёт — ход сразу переходит
            if (_turnTimeLeft > 0f) return;
            if (Online) _net.SendTimeOut(_match.TurnNumber);
            DoTimeOut();
        }

        /// <summary>Время вышло: удар не сделан — ход переходит без штрафа.</summary>
        private void DoTimeOut()
        {
            if (_botRoutine != null) StopCoroutine(_botRoutine);
            _botRoutine = null;
            _seatPositions[_match.Current.Id] = _input.SeatPosition;
            _input.CancelCharge();
            _input.EndTurn();
            _phase = Phase.Resolving;
            ApplyResult(MatchRules.TimeOut(_match.Current.Id));
        }

        // ------------------------------------------------------------------ сеть: то, что решает хост

        /// <summary>Клиент: хост сказал «время вышло» (true — применено; false — игра ещё не дошла до этого хода).</summary>
        public bool ReplicaTimeOut(int turn)
        {
            if (_match == null || _phase != Phase.Aiming || _match.TurnNumber != turn) return false;
            DoTimeOut();
            return true;
        }

        /// <summary>Клиент: итог удара от хоста — поставить шары как у хоста и посчитать ход.</summary>
        public bool ReplicaShotResult(int turn, ShotOutcome outcome, System.Action applyBalls)
        {
            if (_match == null || _match.TurnNumber != turn) return false;
            if (_phase == Phase.Aiming)
            {
                // удар до нас не дошёл (или хост закончил ход сам) — итог хоста всё равно главный
                if (_botRoutine != null) StopCoroutine(_botRoutine);
                _botRoutine = null;
                _input.CancelCharge();
                _input.EndTurn();
                _phase = Phase.Rolling;
            }

            if (_phase != Phase.Rolling) return false;
            applyBalls();
            OnShotFinished(outcome);
            return true;
        }

        /// <summary>Игрок вышел из сетевого матча: его ходы пропускаются.</summary>
        public bool MarkLeft(int slot)
        {
            var p = _roster.Find(new PlayerId(slot));
            if (p == null || p.Left) return true;
            p.Left = true;
            ShowToast($"{p.DisplayName} left the match", Color.white);
            return true;
        }

        /// <summary>
        /// Хост: за вышедших — взять первую карту раздачи и закончить с картами в окне;
        /// кто слишком долго выбирает карту при раздаче (дольше DraftPickSeconds) — за него берётся первая.
        /// </summary>
        private void ActForLeftPlayers()
        {
            foreach (var p in _roster.Players)
            {
                bool pending = _cards.Cards.DraftInProgress && _cards.Cards.PendingDraft.Contains(p.Id);
                if (pending && (p.Left || _cards.PickTimeLeft(p.Id) <= 0f)) Commands.Submit(new PickCardCommand(p.Id, 0));
                if (p.Left && _cards.WindowOpen && !_cards.IsDone(p.Id)) Commands.Submit(new EndCardsCommand(p.Id));
            }
        }

        /// <summary>Закончить матч досрочно (в сети за столом остался один игрок).</summary>
        public bool ForceEnd()
        {
            if (_match == null) return false;
            if (_phase == Phase.Over) return true;
            StopAllCoroutines();
            _botRoutine = null;
            _match.End();
            _input.EndTurn();
            _cards.Abort();
            RefreshEffects(null);
            FinishMatch();
            return true;
        }

        private void FinishMatch()
        {
            _phase = Phase.Over;
            var me = LocalPlayer;
            Sfx.Play(me != null && _match.Winners.Contains(me) && _match.Winners.Count == 1 ? SoundId.Win : SoundId.MatchOver);
            foreach (var cue in _cues.Values) cue.SetVisible(false);
            tableCamera?.SetMode(TableCamera.Mode.Overview);
            GiveReward();
            if (Online && !Replica) NetSession.Instance.SetMatchRunning(false); // все снова в комнате
        }

        /// <summary>Прицел того, кто сейчас бьёт (пришёл по сети).</summary>
        public void RemoteAim(int slot, float seat, float angle, float power)
        {
            if (_match == null || _phase == Phase.Over) return;
            var current = _match.Current;
            if (current.Id.Value != slot || current == LocalPlayer) return;
            _input.SetRemoteAim(seat, angle, power);
        }

        /// <summary>Свой прицел (если сейчас бьёт этот игрок) — для отправки остальным.</summary>
        public bool TryGetLocalAim(out float seat, out float angle, out float power)
        {
            seat = angle = power = 0f;
            if (_match == null || _match.Current != LocalPlayer || (_phase != Phase.Aiming && _phase != Phase.CardWindow)) return false;
            return _input.TryGetLocalAim(out seat, out angle, out power);
        }

        /// <summary>Пауза (окно «выйти из партии?»): время стоит, ввод отключён.</summary>
        public static bool Paused { get; private set; }

        private void SetPaused(bool paused)
        {
            Paused = paused;
            if (!paused) _confirmLeave = false;
            Time.timeScale = paused && !Online ? 0f : 1f; // в сети время не останавливаем — матч идёт у всех
            if (paused) _input.CancelCharge();
        }

        private void OnDisable()
        {
            Paused = false;
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private int _settingsClosedFrame = -10;

        /// <summary>
        /// Курсор мыши в матче не виден (прицел — по линии удара, мышь поворачивает кий); появляется только там,
        /// где нужно нажать кнопку: пауза, настройки, итоги матча, чат.
        /// </summary>
        private void LateUpdate()
        {
            if (_match == null) return;
            bool show = Paused || SettingsPanel.IsOpen || _phase == Phase.Over || ChatBox.Captures || CardController.InfoOpen; // Tab — курсор для наведения на карты
            if (Cursor.visible != show) Cursor.visible = show;
            // курсор захвачен: мышь крутит кий вокруг битка (ShotInput.TurnAim) и не упирается в края экрана
            var mode = show ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
        }

        /// <summary>Камера: обзор всего стола (выбор лузы для стенки) или обратно к виду от игрока.</summary>
        /// <summary>Временно показать стол сверху (выбор лузы для Brick Wall); false — вернуть вид, выбранный игроком.</summary>
        public void SetOverview(bool on)
        {
            if (on) tableCamera?.SetMode(TableCamera.Mode.Overview);
            else tableCamera?.ApplyPreferred();
        }

        public void ShowToast(string text, Color color)
        {
            _toast = text;
            _toastColor = color;
            _toastUntil = Time.unscaledTime + 2.2f;
        }

        private void RestartMatch() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);

        /// <summary>«Back to room»: снова комната-хаб (в сети — та же комната, все остаются в ней).</summary>
        public void BackToRoom() => RestartMatch();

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
            // клавиши — из настроек управления (их можно переназначить)
            string walk = $"{Controls.Name(Control.WalkLeft)}/{Controls.Name(Control.WalkRight)}";
            string view = $"{Controls.Name(Control.CameraView)} — view  •  hold {Controls.Name(Control.CardsInfo)} — cards";
            string controls = Cards != null && Cards.ChoosingCard
                ? Cards.PickingPocket
                    ? $"{walk} — pick a pocket  •  {Controls.Name(Control.CardPlay)} — build the wall  •  {Controls.Name(Control.PocketBack)} — back  •  {view}"
                    : $"{walk} — choose a card  •  {Controls.Name(Control.CardPlay)} — play it  •  {Controls.Name(Control.CardsDone)} — skip  •  {view}"
                : myTurn
                    ? $"{walk} — walk around  •  Mouse — aim  •  LMB — shoot  •  {Controls.Name(Control.CancelShot)} — cancel  •  {view}" + SpeedUpHint
                    : $"{walk} — walk around the table  •  {view}" + SpeedUpHint;
            Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30), controls, 17, Color.white);

            DrawRound();
            if (_phase == Phase.Over) DrawResults();
            else if (Paused) DrawLeaveDialog();
        }

        /// <summary>Shift (переназначается) ускоряет катящиеся шары — только не в сети: там время у всех одно.</summary>
        private string SpeedUpHint => Online ? "" : $"  •  hold {Controls.Name(Control.SpeedUp)} — speed up";

        /// <summary>Esc в партии: пауза — Continue, Settings (громкость, музыка…), Leave match (с подтверждением).</summary>
        private bool _confirmLeave;

        private void DrawLeaveDialog()
        {
            if (SettingsPanel.IsOpen) return; // открыто окно настроек (uGUI)
            GUI.depth = -20;
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.5f), 0f);
            if (_confirmLeave)
            {
                var c = Gui.Centered(440, 200);
                Gui.Card(c, Gui.Panel, 20f, 4f);
                Gui.OutlinedLabel(new Rect(c.x, c.y + 20, c.width, 44), "Leave this match?", 30, Color.white);
                string note = !Online ? "The game will end and you'll go back to the room."
                    : Replica ? "You'll leave the room and go back to the menu." : "The room will close for everyone.";
                Gui.Text(new Rect(c.x, c.y + 64, c.width, 30), note, 16, Gui.Ink, TextAnchor.MiddleCenter);
                if (Gui.CartoonButton(new Rect(c.x + 40, c.yMax - 70, 160, 46), "Yes", new Color(0.85f, 0.35f, 0.3f)))
                {
                    _confirmLeave = false;
                    SetPaused(false);
                    if (Online) GameSession.Instance.LeaveOnline();
                    else RestartMatch();
                }

                if (Gui.CartoonButton(new Rect(c.xMax - 200, c.yMax - 70, 160, 46), "No", new Color(0.36f, 0.72f, 0.4f))) _confirmLeave = false;
                return;
            }

            var r = Gui.Centered(320, 230);
            Gui.Card(r, Gui.Panel, 18f);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 12, r.width, 40), "Paused", 28, Color.white);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 64, r.width - 60, 40), "Continue", new Color(0.36f, 0.72f, 0.4f))) SetPaused(false);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 114, r.width - 60, 40), "Settings", new Color(0.85f, 0.6f, 0.25f)))
                SettingsPanel.Open(() => _settingsClosedFrame = Time.frameCount);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 164, r.width - 60, 40), "Leave match", new Color(0.85f, 0.35f, 0.3f))) _confirmLeave = true;
        }

        /// <summary>Баннер «чей ход» сверху посередине (тонкий: имя и секунды в одну строку).</summary>
        public static Rect TurnBannerRect => new Rect((Gui.Width - 300f) / 2f, 14f, 300f, 40f);

        /// <summary>Плашка номера круга в правом верхнем углу.</summary>
        public static Rect RoundRect => new Rect(Gui.Width - 130f - 16f, 16f, 130f, 40f);

        /// <summary>Номер круга в правом верхнем углу.</summary>
        private void DrawRound()
        {
            var r = RoundRect;
            Gui.Card(r, Gui.Panel, 12f, 2f);
            Gui.Text(r, $"Round {_match.RoundNumber}", 20, Gui.Ink, TextAnchor.MiddleCenter);
        }

        private void DrawScoreboard()
        {
            var players = _roster.Players;
            float x = 16, y = 16, w = 320, rowH = 34;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                bool current = _phase != Phase.Over && p == _match.Current;
                var r = new Rect(x + (current ? 10 : 0), y + i * (rowH + 8), w, rowH);
                Gui.Card(r, current ? Color.Lerp(Gui.Panel, ColorOf(p), 0.25f) : Gui.Panel, 10f, current ? 3f : 2f);
                Gui.Round(new Rect(r.x + 6, r.y + 6, 10, rowH - 12), ColorOf(p), 5f);
                string label = p.DisplayName + (p.IsBot ? $" ({p.BotLevel.ToString().ToLowerInvariant()} bot)" : "")
                               + (p.Left ? " (left)" : "");
                Gui.Text(new Rect(r.x + 24, r.y, w - 96, rowH), label, 17, p.Left ? new Color(0.55f, 0.52f, 0.5f) : Gui.Ink);
                string score = _rules.TargetScore > 0 ? $"{p.Score}/{_rules.TargetScore}" : p.Score.ToString();
                Gui.Text(new Rect(r.x, r.y, w - 12, rowH), score, 22, Gui.Ink, TextAnchor.MiddleRight);
            }
        }

        private void DrawTurnBanner()
        {
            var p = _match.Current;
            var r = TurnBannerRect;
            float w = r.width, h = r.height;
            Gui.Card(r, ColorOf(p), 14f);
            string who = p.DisplayName;
            int size = who.Length <= 12 ? 20 : 16; // длинный ник — мельче, чтобы влез до таймера
            Gui.OutlinedLabel(new Rect(r.x + 14, r.y, w - 76, h), who, size, Color.white, TextAnchor.MiddleLeft);

            // таймер: круглая плашка с секундами и полоска под баннером
            float t = Mathf.Max(0f, _turnTimeLeft);
            var circle = new Rect(r.xMax - 54, r.y + 4, 46, h - 8);
            Gui.Round(circle, Gui.Ink, (h - 8) / 2f);
            Color tc = _phase == Phase.Aiming && t < 5f ? new Color(1f, 0.4f, 0.35f) : Color.white;
            string circleText = _phase switch
            {
                Phase.Aiming => Mathf.CeilToInt(t).ToString(),
                Phase.CardWindow when _cards.WindowOpen => Mathf.CeilToInt(_cards.WindowLeft).ToString(),
                _ => "…",
            };
            if (_phase == Phase.CardWindow) tc = new Color(1f, 0.85f, 0.3f);
            Gui.OutlinedLabel(circle, circleText, 21, tc);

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
            // ниже баннера хода и плашек эффектов (y 104–134; два ряда значков — до ~180)
            Gui.OutlinedLabel(new Rect(0, 186, Gui.Width, 60), _toast, size, _toastColor);
        }

        private void DrawStandingRows(Rect r)
        {
            int place = 1;
            float y = r.y + 70;
            foreach (var p in _match.Standings)
            {
                Gui.Round(new Rect(r.x + 24, y + 4, 12, 26), ColorOf(p), 6f);
                Gui.Text(new Rect(r.x + 46, y, r.width - 140, 34), $"{place}. {p.DisplayName}{(p.Left ? " (left)" : "")}", 20, p.Left ? new Color(0.55f, 0.52f, 0.5f) : Gui.Ink);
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
            Gui.OutlinedLabel(new Rect(r.x, r.y + 10, r.width, 56), title, 32, Color.white);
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
            string net = gm._net != null ? $" сеть: {gm._net.DebugState()}" : "";
            return $"фаза={gm._phase} ход={gm._match.Current.DisplayName} №{gm._match.TurnNumber} круг={gm._match.RoundNumber} шаров={left} [{scores}] «{gm._toast}»{net}";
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

        /// <summary>Отладка: «Back to room» на экране итогов.</summary>
        public static string DebugBackToRoom()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._phase != Phase.Over) return "матч не окончен";
            gm.RestartMatch();
            return "в комнату";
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
