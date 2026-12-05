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
    /// Match manager (the GameManager object in the Game scene): players, turn order, timer, rules, turn screen.
    ///
    /// A turn is a series of shots by one player until a miss. At the start of a turn — the card window (the shooter's buffs
    /// and the opponents' debuffs), then shots: "aiming" (timer) → shot → "balls rolling" → scoring by MatchRules.
    /// Potted — another shot in the same turn (card effects last the whole turn). Card draft — before the game and every 3 rounds.
    /// The match goes to TargetScore points or until all balls are potted.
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

        [Header("Scene references")]
        [SerializeField] private GameConfig config;
        [SerializeField] private TablePhysics table;
        [SerializeField] private Transform cuesRoot;
        [SerializeField] private PlayerCue cuePrefab;
        [Tooltip("Character for the hub room and the heads above the cues (if not set, the match starts right away)")]
        [SerializeField] private CharacterAvatar characterPrefab;
        [Tooltip("Table camera (if not set, it is found in the scene)")]
        [SerializeField] private TableCamera tableCamera;

        [Header("Player colors")]
        [SerializeField] private Color[] playerColors =
        {
            new Color(0.93f, 0.42f, 0.2f),
            new Color(0.25f, 0.5f, 0.85f),
            new Color(0.4f, 0.75f, 0.35f),
            new Color(0.95f, 0.78f, 0.25f),
        };

        [Header("Pace")]
        [Tooltip("Pause after the balls stop before the next turn, seconds")]
        [Min(0f)] [SerializeField] private float pauseBetweenTurns = 1.2f;

        private readonly Dictionary<PlayerId, PlayerCue> _cues = new Dictionary<PlayerId, PlayerCue>();
        private readonly Dictionary<PlayerId, CueHead> _heads = new Dictionary<PlayerId, CueHead>(); // the others' heads above their cues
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
        private bool _breakPending = true; // the first shot of the match (the break) hasn't been made yet
        /// <summary>The next shot is the break (the first shot of the match).</summary>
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

        /// <summary>The player at this computer — their profile, money and look. Online — by the room slot.</summary>
        public PlayerInfo LocalPlayer => _localId.IsValid ? _roster?.Find(_localId) : _roster?.Players.FirstOrDefault(p => !p.IsBot);

        // network
        private NetMatch _net;
        private PlayerId _localId = PlayerId.None;
        private int _seed = System.Environment.TickCount;

        /// <summary>Online game (host or client).</summary>
        public bool Online => _net != null;

        /// <summary>The aiming phase now (you can shoot).</summary>
        public bool AimingNow => _phase == Phase.Aiming;
        public bool CardWindowNow => _phase == Phase.CardWindow;

        /// <summary>The room (null — no hub in this scene).</summary>
        public HubController Hub => _hub;

        /// <summary>The shot input (the player's spot around the table).</summary>
        public ShotInput Input => _input;

        public TableCamera TableCam => tableCamera;

        private Tutorial _tutorial;

        /// <summary>Online game client: the host runs the match, this is its copy.</summary>
        public bool Replica => _net != null && !_net.IsHost;

        public NetMatch Net => _net;

        /// <summary>Send a command for our player: locally — run it, online client — send it to the host.</summary>
        public bool Submit(IGameCommand cmd)
        {
            if (!Replica) return Commands.Submit(cmd);
            _net.SendCommand(cmd);
            return true;
        }

        private HubController _hub;
        private string _reward;
        private string _orderText;
        private float _orderUntil;

        private void Start()
        {
            PocketTrim.For(table); // the wood, irons and leather around the pockets (also in the room, before any match)
            // the pockets are the game mode's size already in the room, not only once the match starts
            _fx = gameObject.AddComponent<PocketFx>();
            _fx.Init(table);
            _roster = GameSession.Instance != null && GameSession.Instance.Roster.Count > 0
                ? GameSession.Instance.Roster
                : DefaultRoster();
            _rules = config.ToRules();
            PocketHex.Balance.BalanceSettings.Reapply(); // the balance from the Resources/Balance assets

            Commands = new CommandBus();
            Commands.Register<ShotCommand>(HandleShot);
            Commands.Register<ChangeSeatCommand>(HandleChangeSeat);
            Commands.Register<PlaceCueBallCommand>(HandlePlaceCueBall);
            Commands.Rejected += (cmd, reason) => Debug.Log($"[Match] command {cmd} rejected: {reason}");

            table.Rack();
            table.ShotFinished += OnShotFinished;
            table.EventRaised += OnTableEvent;
            _seats = SeatLayout.Build(table.Table, config.seatCount, config.seatMargin);
            SpawnCues();

            if (tableCamera == null) tableCamera = FindAnyObjectByType<TableCamera>();
            RoomLighting.SetupScene(); // ceiling to the Overhead layer, lamps — if the scene was built without them
            _input = gameObject.AddComponent<ShotInput>();
            _input.Init(this, tableCamera);
            gameObject.AddComponent<TableSounds>().Init(table);

            if (GameSession.Instance != null && GameSession.Instance.Online && NetSession.IsOnline)
            {
                _localId = _roster.Players[0].Id; // for now the roster has only this player (the room slot)
                _net = gameObject.AddComponent<NetMatch>();
                _net.Init(this, NetSession.Instance);
            }

            // the tutorial: a guided game (it must exist before the room is built — the room asks it what's unlocked)
            if (GameSession.Instance != null && GameSession.Instance.Tutorial && !Online)
            {
                _tutorial = gameObject.AddComponent<Tutorial>();
                _tutorial.Init(this);
            }

            _fx.SetPocketScaleNow(PocketScale(1f)); // the game mode (the tutorial: its own size) — before anyone walks to the table

            if (characterPrefab != null)
            {
                // the room first: walk around, customize, play roulette; the match starts after Ready at the table
                _hub = gameObject.AddComponent<HubController>();
                _hub.Init(this, characterPrefab, cuePrefab);
            }
            else BeginMatch();
        }

        /// <summary>Start billiards (from the hub, when everyone is at the table, or right away).</summary>
        public void BeginMatch()
        {
            if (_match != null) return;
            Music.Where = Music.Place.Match; // at the pool table the music fades out
            // everyone starts at the table where they stood in the room at Ready
            if (_hub != null)
                foreach (var kv in _hub.StartSeats)
                {
                    _seatPositions[kv.Key] = kv.Value;
                    var p = _roster.Find(kv.Key);
                    if (p != null) p.SeatIndex = Mathf.RoundToInt(kv.Value) % _seats.Count;
                }

            // the turn order is random, decided once (online the seed is shared — everyone gets the same order);
            // team mode — the teams alternate
            // the tutorial: the player goes first
            var order = _tutorial != null
                ? Enumerable.Range(0, _roster.Count).OrderBy(i => _roster.Players[i].IsBot ? 1 : 0).ToList()
                : TurnOrder.Make(_roster, _seed);
            _match = new MatchState(_roster, _rules, order: order);
            if (Online && !Replica)
                NetSession.Instance.SetMatchInfo(_roster.Players.Select(p => (p.Id.Value, 0)), 1, _match.Current.Id.Value);
            if (_fx == null)
            {
                _fx = gameObject.AddComponent<PocketFx>();
                _fx.Init(table);
            }

            _cards = gameObject.AddComponent<CardController>();
            _cards.Init(this, _rules, _rng, _fx, _seed);
            if (_roster.TeamMode) _cards.Cards.TeamOf = id => _roster.Find(id)?.Team ?? -1; // allies: buffs yes, debuffs no
            _cards.Cards.ScoreOf = id => _roster.Find(id)?.Score ?? 0; // far behind the leader — Double Points comes up more often
            if (_tutorial != null) _cards.Cards.ScriptedOffer = _tutorial.ScriptedOffer; // one buff and one debuff per pick
            DressCues();
            gameObject.AddComponent<AutoPilot>().Init(this);
            if (LocalPlayer != null) _input.SetViewer(LocalPlayer, _seatPositions[LocalPlayer.Id]);
            _orderText = Loc.T("Turn order: ") + string.Join(" → ", _match.Order.Select(p => p.DisplayName));
            _orderUntil = Time.unscaledTime + 6f;
            BeginTurn(newTurn: true);
        }

        /// <summary>Network: the host started the match — the full roster (slots = PlayerId) and the shared draft seed.</summary>
        public void SetOnlineRoster(PlayerRoster roster, int seed, GameMode mode)
        {
            _mode = mode; // the host's pocket size, the same on every copy
            foreach (var cue in _cues.Values)
                if (cue != null) Destroy(cue.gameObject);
            _cues.Clear();
            _seatPositions.Clear();
            _roster = roster;
            _seed = seed;
            SpawnCues();
        }

        /// <summary>Cue skin and the player's head above the butt (look — from the profile, or random for bots).</summary>
        private void DressCues()
        {
            foreach (var h in _heads.Values)
                if (h != null) Destroy(h.gameObject);
            _heads.Clear();
            foreach (var p in _roster.Players)
            {
                var cue = _cues[p.Id];
                var look = _hub != null ? _hub.AppearanceOf(p) : (p == LocalPlayer ? ProfileStore.Current.look : new Appearance());
                cue.ApplySkin(look.Item(CosmeticSlot.Cue), ColorOf(p));
                // players don't see their own head — only the others'
                if (characterPrefab != null && p != LocalPlayer) _heads[p.Id] = CueHead.Create(characterPrefab, cue, look);
            }

            // Bad Angle: the shooter's head stays at their spot behind the ropes facing the table (the cue still turns freely)
            CueHead.PinTo = cue => BadAngleSpot(cue);
        }

        private const float IdleCueBack = 0.55f;

        /// <summary>Cues of those waiting stand upright at their spots (butt up — the head beside the top).</summary>
        private void PlaceIdleCues(PlayerInfo current)
        {
            foreach (var p in _roster.Players)
            {
                var cue = _cues[p.Id];
                // our own cue isn't shown while an opponent shoots: the player holds it and watches from their spot
                if (p == current || p == LocalPlayer || _phase == Phase.Over)
                {
                    cue.SetVisible(false);
                    continue;
                }

                var seat = SeatLayout.Evaluate(table.Table, _seats.Count, config.seatMargin, _seatPositions[p.Id]);
                // half a metre back from the table edge: the waiting cue and head don't block the shooter's view
                var flat = seat.Position + seat.Position.normalized * IdleCueBack;
                var tip = table.ToWorld(flat, -0.76f);
                bool shown = cue.gameObject.activeSelf;
                cue.SetVisible(true);
                cue.SetElevation(0f);
                var rot = Quaternion.LookRotation(Vector3.down, (new Vector3(-flat.x, 0f, -flat.y)).normalized);
                if (shown) cue.GlideTo(tip, rot, 0.8f); // the last shooter's cue walks back to its spot
                else
                {
                    cue.Teleport(tip, rot);
                    cue.GlideTo(tip, rot, 0.01f); // standing: the next aim glides down from here
                }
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

        /// <summary>Color by slot number (online slot = PlayerId).</summary>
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

        // ------------------------------------------------------------------ turn

        /// <param name="newTurn">true — a new turn starts (draft, card window); false — another shot in the same turn.</param>
        private void BeginTurn(bool newTurn) => StartCoroutine(TurnRoutine(newTurn));

        /// <summary>Draft (in the right round) → card window → aiming. For another shot in the same turn — straight to aiming.</summary>
        private IEnumerator TurnRoutine(bool newTurn)
        {
            // the tutorial's end screen is up: nothing more happens behind it (no draft, no Coach's shot)
            if (_tutorial != null && _tutorial.Finished) { _input.AimLocked = true; yield break; }
            // the banner shows the new shooter from the start — the effect icons next to it too, also while the draft is up
            _cards.CurrentShooter = _match.Current;
            if (newTurn && _cards.Cards.IsDraftRound(_match.RoundNumber) && _match.RoundNumber != _draftedRound)
            {
                _draftedRound = _match.RoundNumber;
                _phase = Phase.Draft;
                yield return _cards.RunDraft();
            }

            var player = _match.Current;
            _cards.CurrentShooter = player;
            // you start your turn where you walked to around the table while the opponent was shooting
            if (player == LocalPlayer && _input.HasViewer) _seatPositions[player.Id] = _input.ViewSeat;
            // break: stand behind the cue ball on the "rack — cue ball" line, the camera looks at the balls right away
            if (_breakPending) _seatPositions[player.Id] = BreakSeat();
            PlaceIdleCues(player);
            _input.AimLocked = true;
            _cuePlaced = false; // Ball in Hand: a new shot — the cue ball can be placed again
            bool human = Online ? player == LocalPlayer : !player.IsBot; // online only our own player is controlled
            _input.BeginTurn(player, _cues[player.Id], human, _seatPositions[player.Id], instantCamera: _firstTurn);
            _firstTurn = false;
            RefreshEffects(player);

            if (newTurn)
            {
                bool mine = Online ? player == LocalPlayer : !player.IsBot;
                ShowToast(mine ? Loc.F("Your turn, {0}!", player.DisplayName) : Loc.F("{0}'s turn", player.DisplayName), Color.white);
                if (mine) Sfx.Play(SoundId.YourTurn);
                if (_tutorial != null && mine && !_tutorial.ReadyForCards)
                {
                    // the tutorial's first turn: the controls lessons come first (walk, height, top view) — the card window waits for them,
                    // so a card (Ball in Hand, say) is played only when the player can already move the view
                    _input.AimLocked = false;
                    _phase = Phase.Aiming;
                    while (!_tutorial.ReadyForCards) yield return null;
                    _input.AimLocked = true;
                }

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
            else if (_tutorial == null)
            {
                // a pot: the shooter's side may play one more buff before this shot (debuffs stay once per turn)
                _phase = Phase.CardWindow;
                yield return _cards.RunShotWindow(player, ShotWindowSeconds);
            }

            RefreshEffects(player);
            _input.AimLocked = false;
            _turnTimeTotal = _turnTimeLeft = Mathf.Max(3f, (float)_rules.TurnTimeSeconds + _mods.TimeBonusSeconds);
            _phase = Phase.Aiming;
            if (player.IsBot) _botRoutine = StartCoroutine(BotTurn(player));
        }

        /// <summary>How long the buff window after a pot stays open.</summary>
        private const float ShotWindowSeconds = 6f;

        // the game mode (pocket size): offline — the player's setting, online — the host's (SetOnlineRoster)
        private GameMode _mode = GameModes.Default;

        /// <summary>
        /// The narrowest pocket any mix of mode and cards can make (Hard + Tiny Pockets): a mouth still 1.15 balls wide,
        /// so a ball always fits through (corner and side mouths are the same width).
        /// </summary>
        private float MinPocketScale => 1.15f * 2f * table.Table.ballRadius / (table.Table.cornerPocketCut * Mathf.Sqrt(2f));

        /// <summary>
        /// The pocket width for a shot: the game mode × the cards (Big / Tiny Pockets), never narrower than a ball can pass.
        /// The tutorial has its own fixed size (a little wider than Normal) whatever the mode.
        /// </summary>
        private float PocketScale(float cards)
        {
            float mode = _tutorial != null ? Tutorial.PocketScale : GameModes.PocketScale(Online ? _mode : GameSettings.Mode);
            return Mathf.Max(MinPocketScale, mode * cards);
        }

        /// <summary>
        /// Apply the card effects active on the player's turn: table physics (power, magnet, walls),
        /// aim (line length, wobble) and the picture at the pockets. Also called right after a card is played.
        /// </summary>
        public void RefreshEffects(PlayerInfo shooter)
        {
            _mods = shooter != null ? _cards.Cards.ModifiersFor(shooter.Id) : ShotModifiers.None;
            var effects = TableEffects.None;
            effects.PowerScale = _mods.PowerScale;
            effects.PocketPull = _mods.MagnetPockets ? _mods.MagnetPull : 0f; // strength comes from the card balance
            effects.WallMask = _mods.WallMask;
            float pockets = PocketScale(_mods.PocketScale);
            effects.PocketScale = pockets;
            table.Effects = effects;
            _input.SetModifiers(_mods.AimLineScale, _mods.AimWobbleDegrees);
            _input.SetCardEffects(_mods.Trajectory, _mods.InvertAim, _mods.AllowedSide);
            _fx.SetPocketScale(pockets); // before the walls: a wall is as wide as the (widened) mouth
            _fx.SetWalls(_mods.WallMask);
            _fx.SetMagnet(_mods.MagnetPockets);
            // fog and the Bad Angle walls: on the shooter's screen only — the others (and whoever cast them on a bot) watch the table as usual
            bool shooterHere = shooter != null && (Online ? shooter == LocalPlayer : !shooter.IsBot);
            _fx.SetFog(_mods.Fog && shooterHere);
            _fx.SetSideWalls(_mods.AllowedSide, config.seatMargin, shooterHere);
            if (tableCamera != null) tableCamera.OverviewLocked = _mods.AllowedSide >= 0 && shooterHere && !shooter.IsBot; // Bad Angle: no top view for the shooter
            PocketHex.Gameplay.BotBrain.AllowedSide = _mods.AllowedSide;
            ShowCardsOnPlayers(shooter);
        }

        /// <summary>
        /// The cards on everyone, as the others see them: on the heads (fog, blindfold, sunglasses…), Mouse Inverse turns
        /// the shooter's cue round, Double Points makes it shine.
        /// </summary>
        private void ShowCardsOnPlayers(PlayerInfo shooter)
        {
            if (_cards?.Cards == null) return;
            foreach (var p in _roster.Players)
            {
                var on = _cards.Cards.EffectsOn(p.Id).Select(e => e.Card).ToList();
                if (_heads.TryGetValue(p.Id, out var head) && head != null) head.Cards.Set(on);
                if (!_cues.TryGetValue(p.Id, out var cue) || cue == null) continue;
                bool shooting = shooter != null && p.Id == shooter.Id;
                cue.SetFlipped(shooting && on.Contains(CardId.MouseInverse));
                cue.SetGoldGlow(shooting && on.Contains(CardId.DoublePoints));
            }
        }

        // ------------------------------------------------------------------ Ball in Hand

        private bool _cuePlaced;

        /// <summary>Ball in Hand: the shooter still has to put the cue ball down before aiming.</summary>
        public bool BallInHandPending => _phase == Phase.Aiming && _mods.BallInHand && !_cuePlaced && table.CueBall != null && !table.CueBall.Pocketed;

        private bool HandlePlaceCueBall(PlaceCueBallCommand cmd)
        {
            if (_match == null || cmd.Issuer != _match.Current.Id || !BallInHandPending) return false;
            if (!PocketHex.Net.NetGuard.Finite(cmd.X) || !PocketHex.Net.NetGuard.Finite(cmd.Y)) return false;
            var cue = table.CueBall;
            var spot = new Vector2(cmd.X, cmd.Y);
            if (!table.IsSpotFree(spot, cue)) return false;
            table.Respot(0, spot);
            _cuePlaced = true;
            _turnTimeLeft = _turnTimeTotal; // placing doesn't eat the time for the shot
            Sfx.Play(SoundId.CardBuff, cue.transform.position, 0.5f);
            _input.AfterCuePlaced();
            return true;
        }

        /// <summary>Where the bot puts the cue ball: behind the easiest straight shot (tries spots and keeps the best position).</summary>
        private Vector2 BotCueSpot()
        {
            var cue = table.CueBall;
            var spec = table.Table;
            float r = spec.ballRadius;
            var keep = table.ToTable(cue.transform.position);
            var best = keep;
            float bestQuality = float.MinValue;
            var mouths = TableColliders.PocketMouths(spec);
            foreach (var ball in table.Balls)
            {
                if (ball.IsCueBall || ball.Pocketed) continue;
                var b = table.ToTable(ball.transform.position);
                foreach (var m in mouths)
                foreach (float back in new[] { 0.22f, 0.4f })
                {
                    var dir = (m.Target - b).normalized;
                    var spot = b - dir * (2f * r + back);
                    if (!table.IsSpotFree(spot, cue)) continue;
                    table.Respot(0, spot);
                    float q = BotBrain.PositionQuality(table);
                    if (q <= bestQuality) continue;
                    bestQuality = q;
                    best = spot;
                }
            }

            table.Respot(0, keep);
            return best;
        }

        /// <summary>Bot turn: think (hard — play out options on a copy of the table), walk around the table, shoot.</summary>
        private IEnumerator BotTurn(PlayerInfo bot)
        {
            BotShot shot = default;
            if (BallInHandPending)
            {
                yield return new WaitForSeconds(0.5f);
                var spot = BotCueSpot();
                _input.ShowPlacementGhost(spot); // the others see where the bot moves the ball
                yield return new WaitForSeconds(1.2f);
                Commands.Submit(new PlaceCueBallCommand(bot.Id, spot.x, spot.y));
                yield return new WaitForSeconds(0.5f);
            }

            if (_tutorial != null)
            {
                yield return new WaitForSeconds(1.2f); // the coach shoots at the balls, but usually a little off
                shot = Tutorial.CoachShot(table);
            }
            else if (bot.BotLevel == BotLevel.Hard)
            {
                _simulator ??= ShotSimulator.CreateFor(table);
                float budget = Mathf.Max(1.5f, _turnTimeLeft - 6f); // time to walk around the table and shoot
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

        /// <summary>Table spot for the break: behind the cue ball on the extension of the line from the rack (center — FootSpot).</summary>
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
            if (_phase != Phase.Aiming || cmd.Issuer != _match.Current.Id || BallInHandPending) return false;
            if (!PocketHex.Net.NetGuard.Finite(cmd.Angle) || !PocketHex.Net.NetGuard.Finite(cmd.Power) || !PocketHex.Net.NetGuard.Finite(cmd.TopSpin)) return false;
            // an online client doesn't compute physics: the host shows the balls, the shot result comes from it
            if (!Replica && !table.Strike((float)cmd.Angle, (float)cmd.Power, (float)cmd.TopSpin)) return false;
            _seatPositions[cmd.Issuer] = _input.SeatPosition;
            _breakPending = false;
            _input.EndTurn();
            _phase = Phase.Rolling;
            // cue strike: the harder, the louder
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
            if (Online && !Replica) _net.SendShotResult(_match.TurnNumber, outcome); // together with the ball positions
            _phase = Phase.Resolving;
            int left = table.Balls.Count(b => !b.IsCueBall && !b.Pocketed);
            var result = MatchRules.EvaluateShot(_rules, _match.Current.Id,
                outcome.PocketedBalls, outcome.CueBallPocketed, left, _mods, touchedBall: outcome.FirstContactBall > 0);
            ApplyResult(result);
        }

        private void ApplyResult(TurnResult result)
        {
            _lastShooter = result.Player;
            _match.Apply(result);
            if (result.Shielded) Sfx.Play(SoundId.CardBuff);                         // Safety Net saved
            else if (result.Foul == FoulKind.CueBallPocketed) Sfx.Play(SoundId.Foul);
            else if (result.Foul == FoulKind.TimeOut) Sfx.Play(SoundId.Denied);
            if (result.PointsGained > 0) Sfx.Play(SoundId.Score);
            if (Online && !Replica)
                NetSession.Instance.SetMatchInfo(_roster.Players.Select(p => (p.Id.Value, p.Score)), _match.RoundNumber, _match.IsOver ? -1 : _match.Current.Id.Value);
            _cards.Cards.EndShot(result.Player); // "one shot" effects (magnet) are over
            if (result.ExtraTurn) RefreshEffects(_match.Current);
            else
            {
                // the turn ended: temporary effects lose a turn, the table is normal again
                _cards.Cards.EndTurn(result.Player);
                RefreshEffects(null);
            }

            // white text; gained points — green, lost — red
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
            // Esc in the settings window closes only it (the pause isn't touched)
            bool settingsBusy = SettingsPanel.IsOpen || Time.frameCount - _settingsClosedFrame <= 1;
            if (_match != null && kb != null && kb.escapeKey.wasPressedThisFrame && _phase != Phase.Over && !_cards.PickingPocket && !ChatBox.Captures && !settingsBusy)
                SetPaused(!Paused);

            if (Online && !Replica && _match != null && !_match.IsOver) ActForLeftPlayers();

            // online the pause is only on our screen — match time keeps running
            if (_phase != Phase.Aiming || (Paused && !Online)) return;
            if (_tutorial != null) return; // no time limit in the tutorial
            float before = _turnTimeLeft;
            _turnTimeLeft -= Time.unscaledDeltaTime;
            // the last 5 seconds of your shot — ticking
            if (_match.Current == LocalPlayer && before <= 5.5f && Mathf.Ceil(before) != Mathf.Ceil(_turnTimeLeft) && _turnTimeLeft > 0f)
                Sfx.Play(SoundId.TimerTick);
            if (Replica)
            {
                _turnTimeLeft = Mathf.Max(0f, _turnTimeLeft); // the host decides "time's up"
                return;
            }

            if (Online && _match.Current.Left) _turnTimeLeft = 0f; // a player who left doesn't shoot — the turn passes at once
            if (_turnTimeLeft > 0f) return;
            if (BallInHandPending && !_match.Current.Left)
            {
                // Ball in Hand, time's up while placing: the cue ball stays where it is and the player still shoots
                var here = table.ToTable(table.CueBall.transform.position);
                if (Commands.Submit(new PlaceCueBallCommand(_match.Current.Id, here.x, here.y))) return;
                _cuePlaced = true;
                _turnTimeLeft = _turnTimeTotal;
                _input.AfterCuePlaced();
                return;
            }

            if (Online) _net.SendTimeOut(_match.TurnNumber);
            DoTimeOut();
        }

        /// <summary>Time's up: no shot was made — the turn passes without a penalty.</summary>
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

        // ------------------------------------------------------------------ network: what the host decides

        /// <summary>Client: the host said "time's up" (true — applied; false — the game hasn't reached this turn yet).</summary>
        public bool ReplicaTimeOut(int turn)
        {
            if (_match == null || _phase != Phase.Aiming || _match.TurnNumber != turn) return false;
            DoTimeOut();
            return true;
        }

        /// <summary>Client: the shot result from the host — place the balls like the host's and score the turn.</summary>
        public bool ReplicaShotResult(int turn, ShotOutcome outcome, System.Action applyBalls)
        {
            if (_match == null || _match.TurnNumber != turn) return false;
            if (_phase == Phase.Aiming)
            {
                // the shot didn't reach us (or the host ended the turn itself) — the host's result wins anyway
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

        /// <summary>A player left the online match: their turns are skipped.</summary>
        public bool MarkLeft(int slot)
        {
            var p = _roster.Find(new PlayerId(slot));
            if (p == null || p.Left) return true;
            p.Left = true;
            ShowToast(Loc.F("{0} left the match", p.DisplayName), Color.white);
            return true;
        }

        /// <summary>
        /// Host: for players who left — take the first draft card and finish with cards in the window;
        /// for anyone picking a draft card too long (longer than DraftPickSeconds) — the first card is taken for them.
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

        // ------------------------------------------------------------------ a ball dropping between shots

        private PlayerId? _lastShooter; // whose shot (turn result) came last

        /// <summary>
        /// A ball dropped while nobody was shooting: it stopped on a pocket's lip and the pockets grew under it (Big Pockets,
        /// or Tiny Pockets ending). The host decides it (the replicas hear it from the host).
        /// </summary>
        private void OnTableEvent(ShotEvent e)
        {
            if (e.Type != ShotEventType.Pocketed || table.ShotInProgress || _phase == Phase.Rolling || _phase == Phase.Resolving) return;
            if (_match == null || _match.IsOver || Replica) return;
            int shooter = _lastShooter?.Value ?? -1;
            if (Online) _net.SendLateDrop(_match.TurnNumber, shooter, e.BallA, e.Pocket);
            LateDrop(shooter, e.BallA, e.Pocket);
        }

        /// <summary>
        /// The ball's point goes to the player whose shot left it on the lip (whoever plays now keeps their turn); the cue ball
        /// just goes back on its spot.
        /// </summary>
        public bool LateDrop(int shooterSlot, int ball, int pocket)
        {
            if (_match == null || _phase == Phase.Over) return true;
            if (Replica && pocket >= 0 && pocket < 6) // nothing steps the table here: the ball drops as on the host
            {
                var b = table.Balls.FirstOrDefault(x => x.Number == ball);
                if (b != null && !b.Pocketed)
                    b.SendToPocket(pocket, table.ToWorld(TableColliders.PocketCenters(table.Table)[pocket], -table.Table.ballRadius * 3f));
            }
            if (ball == 0)
            {
                StartCoroutine(RespotLater());
                ShowToast(Loc.T("The cue ball dropped — back on its spot"), Color.white);
                return true;
            }

            var shooter = _roster.Find(new PlayerId(shooterSlot));
            if (shooter == null) return true;
            bool over = _match.AwardLate(shooter.Id, 1);
            Sfx.Play(SoundId.Score);
            ShowToast(Loc.F("The ball dropped: +1 for {0}", shooter.DisplayName), Gui.GoodText);
            if (Online && !Replica)
                NetSession.Instance.SetMatchInfo(_roster.Players.Select(p => (p.Id.Value, p.Score)), _match.RoundNumber, _match.IsOver ? -1 : _match.Current.Id.Value);
            bool empty = !table.Balls.Any(b => !b.IsCueBall && !b.Pocketed);
            if ((over || empty) && !Replica) ForceEnd(); // the target is reached, or that was the last ball (online the host's end reaches everyone)
            if ((over || empty) && Online && !Replica) _net.SendEndMatch();
            return true;
        }

        private IEnumerator RespotLater()
        {
            yield return new WaitForSeconds(0.8f); // let it drop first
            if (table.CueBall != null && table.CueBall.Pocketed) table.Respot(0, table.Table.HeadSpot);
        }

        /// <summary>End the match early (online, only one player is left at the table).</summary>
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
            if (Online && !Replica) NetSession.Instance.SetMatchRunning(false); // everyone back in the room
        }

        /// <summary>The aim of whoever is shooting now (received over the network).</summary>
        public void RemoteAim(int slot, float seat, float angle, float power, Vector2? placing = null)
        {
            if (_match == null || _phase == Phase.Over) return;
            var current = _match.Current;
            if (current.Id.Value != slot || current == LocalPlayer) return;
            _input.SetRemoteAim(seat, angle, power);
            if (placing.HasValue && BallInHandPending) _input.ShowPlacementGhost(placing.Value); // Ball in Hand: where they move the ball
        }

        /// <summary>Our Ball in Hand spot while we move the cue ball (sent with the aim).</summary>
        public bool TryGetLocalPlacement(out Vector2 spot) => _input.TryGetLocalPlacement(out spot);

        /// <summary>Our own aim (if this player is shooting now) — to send to the others.</summary>
        public bool TryGetLocalAim(out float seat, out float angle, out float power)
        {
            seat = angle = power = 0f;
            if (_match == null || _match.Current != LocalPlayer || (_phase != Phase.Aiming && _phase != Phase.CardWindow)) return false;
            return _input.TryGetLocalAim(out seat, out angle, out power);
        }

        /// <summary>Pause (the "leave the match?" window): time stands still, input is off.</summary>
        public static bool Paused { get; private set; }

        private void SetPaused(bool paused)
        {
            Paused = paused;
            if (!paused) _confirmLeave = false;
            Time.timeScale = paused && !Online ? 0f : 1f; // online time isn't stopped — the match goes on for everyone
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
        /// The mouse cursor isn't visible in the match (aiming follows the shot line, the mouse turns the cue); it appears only where
        /// a button needs to be pressed: pause, settings, match results, chat.
        /// </summary>
        private void LateUpdate()
        {
            if (_match == null) return;
            bool show = Paused || SettingsPanel.IsOpen || _phase == Phase.Over || ChatBox.Captures || CardController.InfoOpen // Tab — the cursor for hovering the cards
                        || (_input.PlacingCueBall) // Ball in Hand — the cursor moves the cue ball
                        || (_tutorial != null && _tutorial.Finished); // the tutorial's end screen: its «Back to main menu» button
            if (Cursor.visible != show) Cursor.visible = show;
            // the cursor is locked: the mouse turns the cue around the cue ball (ShotInput.TurnAim) and doesn't hit the screen edges
            var mode = show ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
        }

        /// <summary>
        /// Where the shooter's head must stay while Bad Angle holds them (their spot on the side) and which way it faces
        /// (straight across the table from that side — it doesn't turn with the cue), or null.
        /// </summary>
        private (Vector3 spot, Vector3 facing)? BadAngleSpot(PlayerCue cue)
        {
            if (_match == null || _phase == Phase.Over || _mods.AllowedSide < 0) return null;
            if (!_cues.TryGetValue(_match.Current.Id, out var shooterCue) || shooterCue != cue) return null;
            var seat = SeatLayout.Evaluate(table.Table, _seats.Count, config.seatMargin, _input.SeatPosition);
            var inward = _mods.AllowedSide switch { 0 => Vector2.right, 1 => Vector2.up, 2 => Vector2.left, _ => Vector2.down };
            var spot = table.ToWorld(seat.Position, 0f);
            return (spot, table.ToWorld(seat.Position + inward, 0f) - spot);
        }

        /// <summary>Bad Angle: which table side the shooter is on now (0..3) — the side they'll be kept to.</summary>
        public int ShooterSide()
        {
            var seat = SeatLayout.Evaluate(table.Table, _seats.Count, config.seatMargin, _input.SeatPosition);
            return SeatLayout.SideOf(table.Table, config.seatMargin, seat.Position);
        }

        /// <summary>Temporarily show the table from above (choosing a pocket for Brick Wall); false — back to the view the player chose.</summary>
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

        /// <summary>«Back to room»: back to the hub room (online — the same room, everyone stays in it).</summary>
        public void BackToRoom() => RestartMatch();

        /// <summary>The winner at this computer gets the win reward (economy balance) in their profile.</summary>
        private void GiveReward()
        {
            var local = LocalPlayer;
            if (local == null || !_match.Winners.Contains(local) || _tutorial != null) return; // no money from the tutorial
            // the reward depends on the hardest bot on the other side: easy $100, medium $300, hard $1000 (online — the base reward)
            var bots = _roster.Players.Where(p => p.IsBot && (local.Team < 0 || p.Team != local.Team)).Select(p => p.BotLevel).ToList();
            int reward = EconomyRules.WinRewardAgainst(bots.Count > 0 ? bots.Max() : (BotLevel?)null);
            var profile = ProfileStore.Current;
            profile.Add(reward);
            profile.wins++;
            ProfileStore.Save();
            _reward = Loc.F("+${0} for the win!", reward);
        }

        // ------------------------------------------------------------------ turn screen (temporary IMGUI)

        private void OnGUI()
        {
            if (_match == null) return; // OnGUI may arrive before Start
            Gui.Begin();
            DrawScoreboard();
            if (_phase != Phase.Over) DrawTurnBanner();
            DrawToast();
            if (_orderText != null && Time.unscaledTime < _orderUntil && _phase != Phase.Over)
                Gui.OutlinedLabel(new Rect(0, 148, Gui.Width, 30), _orderText, 19, new Color(1f, 0.92f, 0.65f)); // under «Card time!», above the toasts
            bool myTurn = _match.Current == LocalPlayer || LocalPlayer == null;
            // keys come from the control settings (they can be rebound)
            string walk = $"{Controls.Name(Control.WalkLeft)}/{Controls.Name(Control.WalkRight)}";
            string view = Loc.F("{0} — view  •  {1} — cards", Controls.Name(Control.CameraView), Controls.Name(Control.CardsInfo));
            string controls = _input.PlacingCueBall
                ? Loc.F("Mouse or {0} / arrows — move the cue ball  •  LMB or {1} — put it down", walk, Controls.Name(Control.CardPlay))
                : Cards != null && Cards.ChoosingCard
                ? Cards.PickingPocket
                    ? Loc.F("{0} — pick a pocket  •  {1} — build the wall  •  {2} — back  •  {3}", walk, Controls.Name(Control.CardPlay), Controls.Name(Control.PocketBack), view)
                    : Loc.F("{0} — choose a card  •  {1} — play it  •  {2} — skip  •  {3}", walk, Controls.Name(Control.CardPlay), Controls.Name(Control.CardsDone), view)
                : myTurn && _input.IsCharging
                    ? "" // the shot itself: no aiming hints under the cue
                : myTurn && _phase != Phase.Aiming
                    ? $"{view}" + SpeedUpHint // the balls are rolling
                : myTurn
                    ? Loc.F("{0} — walk around  •  Mouse — aim  •  LMB — shoot  •  {1} — cancel  •  {2}", walk, Controls.Name(Control.CancelShot), view) + SpeedUpHint
                    : Loc.F("{0} — walk around the table  •  {1}", walk, view) + SpeedUpHint;
            if (_tutorial == null) Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30), controls, 17, Color.white); // the tutorial shows its own keys

            DrawRound();
            if (_phase == Phase.Over) DrawResults();
            else if (Paused) DrawLeaveDialog();
        }

        /// <summary>Shift (rebindable) speeds up rolling balls — but not online: everyone shares one time there.</summary>
        private string SpeedUpHint => Online ? "" : Loc.F("  •  hold {0} — speed up", Controls.Name(Control.SpeedUp));

        /// <summary>Esc in the match: pause — Continue, Settings (volume, music…), Leave match (with a confirmation).</summary>
        private bool _confirmLeave;

        private void DrawLeaveDialog()
        {
            if (SettingsPanel.IsOpen) return; // the settings window (uGUI) is open
            GUI.depth = -20;
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.5f), 0f);
            if (_confirmLeave)
            {
                var c = Gui.Centered(540, 200);
                Gui.Card(c, Gui.Panel, 20f, 4f);
                Gui.OutlinedLabel(new Rect(c.x, c.y + 20, c.width, 44), Loc.T("Leave this match?"), 30, Color.white);
                string note = _tutorial != null ? Loc.T("The tutorial will end and you'll go back to the menu.")
                    : !Online ? Loc.T("The game will end and you'll go back to the room.")
                    : Replica ? Loc.T("You'll leave the room and go back to the menu.") : Loc.T("The room will close for everyone.");
                Gui.Text(new Rect(c.x, c.y + 64, c.width, 30), note, 16, Gui.Ink, TextAnchor.MiddleCenter);
                if (Gui.CartoonButton(new Rect(c.x + 40, c.yMax - 70, 160, 46), Loc.T("Yes"), new Color(0.85f, 0.35f, 0.3f)))
                {
                    _confirmLeave = false;
                    SetPaused(false);
                    if (Online) GameSession.Instance.LeaveOnline();
                    else if (_tutorial != null) GameSession.GoToMenu();
                    else RestartMatch();
                }

                if (Gui.CartoonButton(new Rect(c.xMax - 200, c.yMax - 70, 160, 46), Loc.T("No"), new Color(0.36f, 0.72f, 0.4f))) _confirmLeave = false;
                return;
            }

            var r = Gui.Centered(320, 230);
            Gui.Card(r, Gui.Panel, 18f);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 12, r.width, 40), Loc.T("Paused"), 28, Color.white);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 64, r.width - 60, 40), Loc.T("Continue"), new Color(0.36f, 0.72f, 0.4f))) SetPaused(false);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 114, r.width - 60, 40), Loc.T("Settings"), new Color(0.85f, 0.6f, 0.25f)))
                SettingsPanel.Open(() => _settingsClosedFrame = Time.frameCount);
            if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 164, r.width - 60, 40), Loc.T("Leave match"), new Color(0.85f, 0.35f, 0.3f))) _confirmLeave = true;
        }

        /// <summary>The "whose turn" banner at the top center (thin: name and seconds in one line).</summary>
        public static Rect TurnBannerRect => new Rect((Gui.Width - 300f) / 2f, 14f, 300f, 40f);

        /// <summary>The round number plate in the top right corner.</summary>
        public static Rect RoundRect => new Rect(Gui.Width - 130f - 16f, 16f, 130f, 40f);

        /// <summary>Round number in the top right corner.</summary>
        private void DrawRound()
        {
            var r = RoundRect;
            Gui.Card(r, Gui.Panel, 12f, 2f);
            Gui.Text(r, Loc.F("Round {0}", _match.RoundNumber), 20, Gui.Ink, TextAnchor.MiddleCenter);
        }

        /// <summary>How many rows the scoreboard at the top left has (team mode — 2, the team names).</summary>
        public int ScoreboardRows => _roster.TeamMode ? 2 : _roster.Count;

        private void DrawScoreboard()
        {
            if (_roster.TeamMode)
            {
                DrawTeamScoreboard();
                return;
            }

            var players = _roster.Players;
            float x = 16, y = 16, w = 320, rowH = 34;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                bool current = _phase != Phase.Over && p == _match.Current;
                var r = new Rect(x + (current ? 10 : 0), y + i * (rowH + 8), w, rowH);
                Gui.Card(r, current ? Color.Lerp(Gui.Panel, ColorOf(p), 0.25f) : Gui.Panel, 10f, current ? 3f : 2f);
                Gui.Round(new Rect(r.x + 6, r.y + 6, 10, rowH - 12), ColorOf(p), 5f);
                string label = p.DisplayName + (p.IsBot ? Loc.F(" ({0} bot)", Loc.Ctx("bot", p.BotLevel.ToString()).ToLowerInvariant()) : "")
                               + (p.Left ? Loc.T(" (left)") : "");
                Gui.Text(new Rect(r.x + 24, r.y, w - 96, rowH), label, 17, p.Left ? new Color(0.55f, 0.52f, 0.5f) : Gui.Ink);
                string score = _rules.TargetScore > 0 ? $"{p.Score}/{_rules.TargetScore}" : p.Score.ToString();
                Gui.Text(new Rect(r.x, r.y, w - 12, rowH), score, 22, Gui.Ink, TextAnchor.MiddleRight);
            }
        }

        /// <summary>Team mode: only the team names and their shared points; the current team is highlighted.</summary>
        private void DrawTeamScoreboard()
        {
            float x = 16, y = 16, w = 320, rowH = 34;
            for (int t = 0; t < 2; t++)
            {
                bool current = _phase != Phase.Over && _match.Current.Team == t;
                var members = _roster.Players.Where(p => p.Team == t).ToList();
                var color = members.Count > 0 ? ColorOf(members[0]) : Color.white;
                var r = new Rect(x + (current ? 10 : 0), y + t * (rowH + 8), w, rowH);
                Gui.Card(r, current ? Color.Lerp(Gui.Panel, color, 0.25f) : Gui.Panel, 10f, current ? 3f : 2f);
                for (int k = 0; k < members.Count; k++)
                    Gui.Round(new Rect(r.x + 6 + k * 8, r.y + 6, 6, rowH - 12), ColorOf(members[k]), 3f);
                Gui.Text(new Rect(r.x + 30, r.y, w - 100, rowH), Loc.T(_roster.TeamNames[t]), 17, Gui.Ink);
                int score = _match.TeamScore(t);
                Gui.Text(new Rect(r.x, r.y, w - 12, rowH), _rules.TargetScore > 0 ? $"{score}/{_rules.TargetScore}" : score.ToString(), 22, Gui.Ink, TextAnchor.MiddleRight);
            }
        }

        private void DrawTurnBanner()
        {
            var p = _match.Current;
            var r = TurnBannerRect;
            float w = r.width, h = r.height;
            Gui.Card(r, ColorOf(p), 14f);
            string who = p.DisplayName;
            int size = who.Length <= 12 ? 20 : 16; // a long nickname — smaller, so it fits before the timer
            Gui.OutlinedLabel(new Rect(r.x + 14, r.y, w - 76, h), who, size, Color.white, TextAnchor.MiddleLeft);

            // timer: a round plate with the seconds and a bar under the banner (the tutorial has no clock — no plate either)
            float t = Mathf.Max(0f, _turnTimeLeft);
            if (_tutorial == null)
            {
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
            }

            if (_phase == Phase.CardWindow && _cards.WindowOpen)
                Gui.OutlinedLabel(new Rect(0, r.yMax + 4, Gui.Width, 26), Loc.T("Card time!"), 17, new Color(1f, 0.88f, 0.4f));

            if (_phase == Phase.Aiming && _tutorial == null)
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
            float pop = Mathf.Clamp01((2.2f - left) * 8f); // a quick "pop"
            int size = Mathf.RoundToInt(Mathf.Lerp(20, 34, Mathf.SmoothStep(0, 1, pop)));
            // below the turn banner and the «Card time!» label (effect icons are to the right of the banner)
            Gui.OutlinedLabel(new Rect(0, 186, Gui.Width, 60), _toast, size, _toastColor);
        }

        /// <summary>The standings; returns where the last row ends (y).</summary>
        private float DrawStandingRows(Rect r)
        {
            int place = 1;
            float y = r.y + 70;
            if (_roster.TeamMode)
            {
                // teams by points, under each — its players and how much each brought
                foreach (int t in new[] { 0, 1 }.OrderByDescending(t => _match.TeamScore(t)))
                {
                    Gui.Text(new Rect(r.x + 24, y, r.width - 120, 34), $"{place}. {Loc.T(_roster.TeamNames[t])}", 21, Gui.Ink);
                    Gui.Text(new Rect(r.x, y, r.width - 28, 34), _match.TeamScore(t).ToString(), 24, Gui.Ink, TextAnchor.MiddleRight);
                    y += 34;
                    foreach (var p in _roster.Players.Where(p => p.Team == t).OrderByDescending(p => p.Score))
                    {
                        Gui.Round(new Rect(r.x + 44, y + 6, 10, 20), ColorOf(p), 5f);
                        Gui.Text(new Rect(r.x + 62, y, r.width - 160, 30), p.DisplayName + (p.Left ? Loc.T(" (left)") : ""), 17, new Color(0.35f, 0.32f, 0.36f));
                        Gui.Text(new Rect(r.x, y, r.width - 30, 30), $"+{p.Score}", 17, new Color(0.35f, 0.32f, 0.36f), TextAnchor.MiddleRight);
                        y += 28;
                    }

                    y += 6;
                    place++;
                }

                return y - 6;
            }

            foreach (var p in _match.Standings)
            {
                Gui.Round(new Rect(r.x + 24, y + 4, 12, 26), ColorOf(p), 6f);
                Gui.Text(new Rect(r.x + 46, y, r.width - 140, 34), $"{place}. {p.DisplayName}{(p.Left ? Loc.T(" (left)") : "")}", 20, p.Left ? new Color(0.55f, 0.52f, 0.5f) : Gui.Ink);
                Gui.Text(new Rect(r.x, y, r.width - 28, 34), p.Score.ToString(), 24, Gui.Ink, TextAnchor.MiddleRight);
                y += 40;
                place++;
            }

            return y - 6;
        }

        private void DrawResults()
        {
            var r = Gui.Centered(460, _roster.TeamMode ? 240 + 2 * 40 + _roster.Count * 28 + 12 : 240 + _roster.Count * 40);
            Gui.Card(r, Gui.Panel, 20f, 4f);
            var winners = _match.Winners;
            string title = _roster.TeamMode
                ? winners.Count == _roster.Count ? Loc.T("Draw!") : Loc.F("{0} wins!", Loc.T(_roster.TeamNames[winners[0].Team]))
                : winners.Count > 1 ? Loc.T("Draw!") : Loc.F("{0} wins!", winners[0].DisplayName);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 10, r.width, 56), title, 32, Color.white);
            float rowsBottom = DrawStandingRows(r);
            float by = r.yMax - 66;
            // the reward — centered, exactly halfway between the last player and the top of the buttons
            if (_reward != null) Gui.OutlinedLabel(new Rect(r.x, (rowsBottom + by) / 2f - 15f, r.width, 30), _reward, 22, new Color(0.5f, 1f, 0.5f), TextAnchor.MiddleCenter);

            if (_tutorial != null)
            {
                // the tutorial is over — no reason to go round again: straight back to the main menu
                if (Gui.CartoonButton(new Rect(r.center.x - 110, by, 220, 46), Loc.T("Back to main menu"), new Color(0.3f, 0.5f, 0.8f))) Tutorial.Finish();
                return;
            }

            if (Gui.CartoonButton(new Rect(r.x + 30, by, 180, 46), Loc.T("Back to room"), new Color(0.36f, 0.72f, 0.4f))) RestartMatch();
            if (Gui.CartoonButton(new Rect(r.xMax - 210, by, 180, 46), Loc.T("Menu"), new Color(0.3f, 0.5f, 0.8f))) GameSession.GoToMenu();
        }

        // ------------------------------------------------------------------ debug (DevBridge)

        /// <summary>Match state in one line.</summary>
        public static string DebugState()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._match == null) return "no match";
            string scores = string.Join(", ", gm._roster.Players.Select(p => $"{p.DisplayName}={p.Score}"));
            int left = gm.table.Balls.Count(b => !b.IsCueBall && !b.Pocketed);
            string net = gm._net != null ? $" net: {gm._net.DebugState()}" : "";
            return $"phase={gm._phase} turn={gm._match.Current.DisplayName} №{gm._match.TurnNumber} round={gm._match.RoundNumber} balls={left} [{scores}] «{gm._toast}»{net}";
        }

        /// <summary>Debug: the current player "pots" all remaining balls — to check the match end and results.</summary>
        public static string DebugEndMatch()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._phase != Phase.Aiming) return "needs the aiming phase";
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
            return $"potted {rest.Count}";
        }

        /// <summary>Debug: show walls at the pockets (comma-separated mask: «0,3»), an empty string — remove.</summary>
        public static string DebugWalls(string pockets)
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null) return "no match";
            int mask = 0;
            foreach (var p in (pockets ?? "").Split(','))
                if (int.TryParse(p.Trim(), out int i) && i >= 0 && i < 6) mask |= 1 << i;
            gm._fx.SetWalls(mask);
            return $"walls {mask}";
        }

        /// <summary>Debug: put cards on the current shooter («Fog,BlindAim»; empty — clear them all) and show them.</summary>
        public static string DebugEffects(string cards)
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._match == null) return "no match";
            var shooter = gm._match.Current;
            var mc = gm._cards.Cards;
            foreach (var e in mc.EffectsOn(shooter.Id).ToList()) ((List<CardEffect>)typeof(MatchCards)
                .GetField("_effects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(mc)).Remove(e);
            foreach (var name in (cards ?? "").Split(','))
                if (System.Enum.TryParse<CardId>(name.Trim(), out var id))
                    mc.AddEffect(new CardEffect { Card = id, Target = shooter.Id, TurnsLeft = 3, Pocket = 1 });
            gm.RefreshEffects(shooter);
            return $"{shooter.DisplayName}: {string.Join(", ", mc.EffectsOn(shooter.Id).Select(e => e.Card))}";
        }

        /// <summary>Debug: «Back to room» on the results screen.</summary>
        public static string DebugBackToRoom()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._phase != Phase.Over) return "the match isn't over";
            gm.RestartMatch();
            return "to the room";
        }

        /// <summary>Debug: like pressing Esc in the match.</summary>
        public static string DebugEsc()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null || gm._match == null) return "no match";
            gm.SetPaused(!Paused);
            return Paused ? "paused: leave window" : "continue";
        }

        /// <summary>Debug: pot all balls but one (to check the match end).</summary>
        public static string DebugLeaveOneBall()
        {
            var gm = FindAnyObjectByType<GameManager>();
            if (gm == null) return "no match";
            foreach (var b in gm.table.Balls.Where(b => !b.IsCueBall && !b.Pocketed).Skip(1))
                b.SendToPocket(0, gm.table.ToWorld(Vector2.zero, -1f));
            return "one ball left";
        }
    }
}
