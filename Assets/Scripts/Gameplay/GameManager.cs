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
    /// Перед каждым кругом — выбор карт. Ход: окно карт (5 с, баффы бьющего и дебаффы соперников) →
    /// «прицел» (идёт таймер) → удар → «шары катятся» → подсчёт по MatchRules → следующий ход
    /// (или ещё удар тому же игроку, если он забил). Матч до TargetScore очков или пока не забиты все шары.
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
        private bool _showStandings;
        private string _toast;
        private float _toastUntil;
        private Color _toastColor = Color.white;
        private readonly System.Random _rng = new System.Random();
        private bool _firstTurn = true;
        private ShotSimulator _simulator;
        private Coroutine _botRoutine;
        private CardController _cards;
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

        private void Start()
        {
            _roster = GameSession.Instance != null && GameSession.Instance.Roster.Count > 0
                ? GameSession.Instance.Roster
                : DefaultRoster();
            _rules = config.ToRules();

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

            _match = new MatchState(_roster, _rules);
            _cards = gameObject.AddComponent<CardController>();
            _cards.Init(this, _rules, _rng);
            BeginTurn();
        }

        private PlayerRoster DefaultRoster()
        {
            var roster = new PlayerRoster(config.maxPlayers);
            roster.Add("Player 1");
            roster.Add("Bot 1", isBot: true).BotLevel = BotLevel.Hard;
            return roster;
        }

        public Color ColorOf(PlayerInfo player) => playerColors[player.ColorIndex % playerColors.Length];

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

        private void BeginTurn() => StartCoroutine(TurnRoutine());

        /// <summary>Выбор карт (если начался новый круг) → окно карт → прицел.</summary>
        private IEnumerator TurnRoutine()
        {
            if (_match.RoundNumber != _draftedRound)
            {
                _draftedRound = _match.RoundNumber;
                _phase = Phase.Draft;
                yield return _cards.RunDraft();
            }

            var player = _match.Current;
            foreach (var cue in _cues.Values) cue.SetVisible(false);
            _input.AimLocked = true;
            _input.SetModifiers(1f, 0f);
            _input.BeginTurn(player, _cues[player.Id], !player.IsBot, _seatPositions[player.Id], instantCamera: _firstTurn);
            _firstTurn = false;
            ShowToast(player.IsBot ? $"{player.DisplayName}'s turn" : $"Your turn, {player.DisplayName}!", ColorOf(player));

            _phase = Phase.CardWindow;
            yield return _cards.RunWindow(player, (float)_rules.CardWindowSeconds);

            // Эффекты сыгранных карт — на этот удар.
            _mods = _cards.Cards.Modifiers;
            var effects = TableEffects.None;
            effects.RollingScale = _mods.RollingScale;
            effects.PocketPull = _mods.PocketPull;
            effects.PowerScale = _mods.PowerScale;
            table.Effects = effects;
            _input.SetModifiers(_mods.AimLineScale, _mods.AimWobbleDegrees);
            _input.AimLocked = false;

            _turnTimeTotal = _turnTimeLeft = Mathf.Max(3f, (float)_rules.TurnTimeSeconds + _mods.TimeBonusSeconds);
            _phase = Phase.Aiming;
            if (player.IsBot) _botRoutine = StartCoroutine(BotTurn(player));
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
            _cards.EndShot();
            _mods = ShotModifiers.None;
            table.Effects = TableEffects.None;
            _input.SetModifiers(1f, 0f);
            ShowToast(result.Describe(), result.Foul != FoulKind.None ? new Color(0.95f, 0.35f, 0.3f) :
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
                yield break;
            }

            BeginTurn();
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _phase != Phase.Over) _showStandings = !_showStandings;

            if (_phase != Phase.Aiming) return;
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

        public void ShowToast(string text, Color color)
        {
            _toast = text;
            _toastColor = color;
            _toastUntil = Time.unscaledTime + 2.2f;
        }

        private void RestartMatch() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);

        // ------------------------------------------------------------------ экран хода (временный IMGUI)

        private void OnGUI()
        {
            if (_match == null) return; // OnGUI может прийти раньше Start
            Gui.Begin();
            DrawScoreboard();
            if (_phase != Phase.Over) DrawTurnBanner();
            DrawToast();
            Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30),
                "A/D — walk around  •  Mouse — aim  •  LMB — shoot  •  E — cancel  •  Tab — overview  •  Esc — scores", 17, Color.white);

            if (_phase == Phase.Over) DrawResults();
            else if (_showStandings) DrawStandingsPanel();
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
            string who = $"Turn: {p.DisplayName}";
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
            {
                string hint = p.IsBot ? "Cards! Debuff the shooter" : "Cards! Buff yourself";
                if (_roster.Players.Count(x => !x.IsBot) > 1) hint = "Cards! Buffs for the shooter, debuffs for rivals";
                Gui.OutlinedLabel(new Rect(0, r.yMax + 4, Gui.Width, 26), hint, 17, new Color(1f, 0.88f, 0.4f));
            }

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

        private void DrawStandingsPanel()
        {
            var r = Gui.Centered(420, 120 + _roster.Count * 40);
            Gui.Card(r, Gui.Panel, 18f);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 10, r.width, 50), "Scores", 30, Color.white);
            DrawStandingRows(r);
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
            var r = Gui.Centered(460, 210 + _roster.Count * 40);
            Gui.Card(r, Gui.Panel, 20f, 4f);
            var winners = _match.Winners;
            string title = winners.Count > 1 ? "Draw!" : $"{winners[0].DisplayName} wins!";
            Gui.OutlinedLabel(new Rect(r.x, r.y + 10, r.width, 56), title, 32, winners.Count > 1 ? Color.white : ColorOf(winners[0]));
            DrawStandingRows(r);

            float by = r.yMax - 66;
            if (Gui.CartoonButton(new Rect(r.x + 30, by, 180, 46), "Play again", new Color(0.36f, 0.72f, 0.4f))) RestartMatch();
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
