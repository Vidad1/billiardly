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
    /// Cards in the match (added to GameManager): the draft, the card window at the start of a turn, bot decisions
    /// and the temporary UI. Keys (rebindable): ← / → — choose a card (the chosen one is a bit bigger), Space — take / play,
    /// Enter — done with cards. The state changes only through the PickCardCommand / PlayCardCommand commands.
    /// </summary>
    public sealed class CardController : MonoBehaviour
    {
        private const float CardW = 120f, CardH = 164f;
        private const string Hint = "use A / D or ← / →, press Space to choose";

        /// <summary>Pocket order when choosing with the arrows — in a circle around the table.</summary>
        private static readonly int[] PocketOrder = { 0, 4, 1, 2, 5, 3 };

        private GameManager _game;
        private GameRules _rules;
        private System.Random _rng;
        private MatchCards _cards;
        private PocketFx _fx;

        private int _sel;                 // the card chosen with the arrows
        private PlayerInfo _selOwner;     // whose hand/choice the arrows control now
        private bool _choosingPocket;     // Brick Wall: choosing a pocket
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

        /// <summary>Whose turn it is now (for the active effect plates).</summary>
        public PlayerInfo CurrentShooter { get; set; }

        /// <param name="seed">Draft seed: online it's the same for everyone — everyone gets the same cards.</param>
        public void Init(GameManager game, GameRules rules, System.Random rng, PocketFx fx, int seed)
        {
            _game = game;
            _rules = rules;
            _rng = rng;
            _draftRng = new System.Random(seed);
            _fx = fx;
            _cards = new MatchCards(rules, game.Roster.Players.Select(p => p.Id)) { StealSeed = seed };
            _hostClosedTurn = -1; // a new match counts turns from the start again
            game.Commands.Register<PickCardCommand>(HandlePick);
            game.Commands.Register<PlayCardCommand>(HandlePlay);
            game.Commands.Register<EndCardsCommand>(HandleEndCards);
        }

        private System.Random _draftRng;   // only for the draft (online — the same for everyone)
        private int _windowTurn = -1;       // the turn the window is open for
        private int _hostClosedTurn = -1;   // online client: the host closed this turn's window
        private int _pickWait = -1;         // online client: the choice was sent — waiting for the host to broadcast it
        private float _pickWaitUntil;

        private IReadOnlyList<PlayerInfo> Players => _game.Roster.Players;
        private IEnumerable<PlayerInfo> Humans => Players.Where(p => !p.IsBot);

        /// <summary>Whose cards to show and who is controlled from this keyboard: online — only our own player.</summary>
        private IEnumerable<PlayerInfo> LocalHumans => _game.Online
            ? (_game.LocalPlayer != null ? new[] { _game.LocalPlayer } : System.Array.Empty<PlayerInfo>())
            : Humans;

        public bool IsDone(PlayerId id) => _done.Contains(id);

        /// <summary>Online client: the host closed the card window of turn turn.</summary>
        public bool HostClosedWindow(int turn)
        {
            _hostClosedTurn = turn;
            return true;
        }

        /// <summary>The match ended early — close the draft and the window.</summary>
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

        // ------------------------------------------------------------------ commands

        private bool HandlePick(PickCardCommand cmd)
        {
            if (!_cards.DraftInProgress || !_cards.Pick(cmd.Issuer, cmd.OfferIndex)) return false;
            if (LocalHumans.Any(h => h.Id == cmd.Issuer)) Sfx.Play(SoundId.CardFlip); // took our own card — a card rustle
            _pickClock[cmd.Issuer] = Time.unscaledTime; // the next pick gets the full time again
            return true;
        }

        // network: when the player's time for the current card pick started
        private readonly Dictionary<PlayerId, float> _pickClock = new Dictionary<PlayerId, float>();

        /// <summary>How many seconds the player has left for the current card pick (online only).</summary>
        public float PickTimeLeft(PlayerId id)
        {
            if (!_game.Online || !_pickClock.TryGetValue(id, out float since)) return float.PositiveInfinity;
            return (float)_rules.DraftPickSeconds - (Time.unscaledTime - since);
        }

        private bool HandlePlay(PlayCardCommand cmd)
        {
            if (!_windowOpen || _shooter == null) return false;
            var kind = _cards.WindowKind;
            if (cmd.Card == CardId.BrickWall && !_game.Replica && _game.Table.WallBlocked(cmd.Pocket)) return false; // a ball is in the way
            if (_game.Replica) _cards.WindowKind = null; // the host already checked it (its window may be a step ahead)
            bool played = _cards.Play(cmd.Issuer, cmd.Card, _shooter.Id, cmd.Pocket);
            _cards.WindowKind = kind;
            if (!played) return false;

            var player = _game.Roster.Find(cmd.Issuer);
            var card = CardCatalog.Get(cmd.Card);
            Sfx.Play(cmd.Card == CardId.BrickWall ? SoundId.BrickWall : card.Kind == CardKind.Buff ? SoundId.CardBuff : SoundId.CardDebuff);
            string text;
            if (cmd.Card == CardId.Steal)
            {
                var victim = _game.Roster.Find(_cards.LastPlayed.Target);
                text = Loc.F("{0} stole {1} from {2}!", player.DisplayName, CardCatalog.Get(_cards.LastStolen).Name, (victim?.DisplayName));
            }
            else if (card.Kind == CardKind.Buff)
                text = cmd.Issuer == _shooter.Id ? $"{player.DisplayName}: {card.Name}!" : $"{player.DisplayName} → {_shooter.DisplayName}: {card.Name}!";
            else text = $"{player.DisplayName} → {_shooter.DisplayName}: {card.Name}!";
            _game.ShowToast(text, Color.white);
            _game.RefreshEffects(_shooter);

            if (cmd.Card == CardId.SkipTurn) _windowLeft = 0f; // the turn is skipped anyway — don't spend the other cards
            if (!_cards.HasPlayable(cmd.Issuer, _shooter.Id)) _done.Add(cmd.Issuer);
            return true;
        }

        // ------------------------------------------------------------------ draft

        /// <summary>Draft: for each empty slot — choose 1 of 2. Bots choose at once, humans in turn.</summary>
        public IEnumerator RunDraft()
        {
            _cards.StartDraft(_draftRng);
            _pickClock.Clear();
            foreach (var p in Players) _pickClock[p.Id] = Time.unscaledTime;
            foreach (var bot in Players.Where(p => p.IsBot))
                while (_cards.PendingDraft.Contains(bot.Id))
                    if (!_game.Commands.Submit(new PickCardCommand(bot.Id, BotPick(bot)))) break;

            // online everyone picks at the same time, each their own; the draft ends when everyone has picked
            while (_cards.DraftInProgress)
            {
                _drafting = LocalHumans.FirstOrDefault(h => _cards.PendingDraft.Contains(h.Id));
                if (_drafting == null && !_game.Online) break;
                yield return null;
            }

            _drafting = null;
        }

        /// <summary>Which of the offered cards the bot takes.</summary>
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
            CardId.BallInHand => 4.5f,
            CardId.Steal => 3.5f,
            CardId.BigPockets => 3.5f,
            CardId.TinyPockets => 3f,
            CardId.BadAngle => 3f,
            CardId.SteadyHands => 2f,
            CardId.Fog => 1.5f,
            CardId.MouseInverse => 1.5f,
            CardId.Trajectory => 0.5f,
            _ => 0.5f, // the bot hardly needs Long Sight
        };

        // ------------------------------------------------------------------ card window

        /// <summary>
        /// The window at the start of a turn, in two steps: first the opponents play debuffs, then the shooter (and teammates)
        /// answer with buffs — knowing what was played on them. A step nobody has a card for is skipped.
        /// Each step closes on time or when everyone is done (Enter; bots decide by themselves).
        /// </summary>
        public IEnumerator RunWindow(PlayerInfo shooter, float seconds)
        {
            _shooter = shooter;
            _shotWindows = 0;
            _shotWindow = false;
            // New turn: everyone may play one card again. Reset BEFORE checking "is there anything to play" —
            // otherwise last turn's mark kept the window from opening, and a card could be played only once per game.
            _cards.StartTurn();
            _cards.BreakShot = _game.IsBreakShot; // no magnet on the break
            if (seconds > 0f)
            {
                yield return RunStep(shooter, seconds, CardKind.Debuff, 0);
                yield return RunStep(shooter, seconds, CardKind.Buff, 1);
            }

            _cards.WindowKind = null;
            _fx.Preview(-1);
            if (_cards.EffectsOn(shooter.Id).Any() || _cards.SkipPending(shooter.Id)) yield return new WaitForSeconds(0.4f);
        }

        /// <summary>
        /// After a pot, before the next shot of the same turn: a short window for the shooter's side to play one more buff
        /// (no debuffs). Doesn't open at all when nobody has a buff to play.
        /// </summary>
        public IEnumerator RunShotWindow(PlayerInfo shooter, float seconds)
        {
            _shooter = shooter;
            _cards.StartShot(shooter.Id);
            _cards.BreakShot = false;
            _shotWindows = Mathf.Min(_shotWindows + 1, 60);
            _shotWindow = true;
            yield return RunStep(shooter, seconds, CardKind.Buff, 1 + _shotWindows);
            _shotWindow = false;
            _cards.WindowKind = null;
            _fx.Preview(-1);
        }

        private int _shotWindows;  // windows opened after pots this turn (each gets its own number online)
        private bool _shotWindow;  // the open window is one of those (its title says so)

        /// <summary>The kind of cards the window takes now (null — the window is closed).</summary>
        public CardKind? WindowStep => _windowOpen ? _cards.WindowKind : null;

        private IEnumerator RunStep(PlayerInfo shooter, float seconds, CardKind kind, int step)
        {
            _cards.WindowKind = kind;
            _hurryBots = false;
            if (_cards.SkipPending(shooter.Id) && kind == CardKind.Buff) yield break; // the turn is skipped anyway
            if (!Players.Any(p => _cards.HasPlayable(p.Id, shooter.Id))) yield break;

            _windowTurn = _game.Match.TurnNumber * 64 + step; // online: the host closes each window by this number (it only grows)
            _windowOpen = true;
            _windowLeft = seconds;
            _done.Clear();
            _selOwner = null;
            foreach (var p in Players)
            {
                if (!_cards.HasPlayable(p.Id, shooter.Id) || (p.IsBot && Tutorial.Active != null)) _done.Add(p.Id); // the coach plays no cards
                else if (p.IsBot) StartCoroutine(BotWindow(p, Random.Range(0.8f, Mathf.Min(3f, seconds * 0.6f))));
            }

            while (true)
            {
                // online client: the host closes the window (it has the exact time and all the decisions)
                if (_game.Replica)
                {
                    if (_hostClosedTurn >= _windowTurn) break;
                }
                else if (!(_windowLeft > 0f && (_hold || !Players.All(p => _done.Contains(p.Id))))) break;

                // all humans have played or are done — bots decide at once, the game doesn't wait for the timer
                if (Humans.Any() && Humans.All(h => _done.Contains(h.Id))) _hurryBots = true;
                if (!_hold && Tutorial.Active == null) _windowLeft = Mathf.Max(0f, _windowLeft - Time.deltaTime); // no timer in the tutorial
                yield return null;
            }

            if (_choosingPocket) ConfirmPocket(); // time ran out while choosing a pocket — put it where the choice is
            _windowOpen = false;
            if (_game.Online && !_game.Replica) _game.Net.SendWindowClosed(_windowTurn);
            _fx.Preview(-1);
        }

        /// <summary>End the window early (debug).</summary>
        public void CloseWindow() => _windowLeft = 0f;

        /// <summary>A big "Skip Turn" card on the screen of the player who skips the turn.</summary>
        public IEnumerator ShowSkip(PlayerInfo target)
        {
            _skipCard = CardCatalog.Get(CardId.SkipTurn);
            _skipText = Loc.F("{0} skips this turn!", target.DisplayName);
            _skipUntil = Time.unscaledTime + 2f;
            yield return new WaitForSeconds(2f);
        }

        private bool _hurryBots;

        private IEnumerator BotWindow(PlayerInfo bot, float delay)
        {
            for (float t = 0f; t < delay && !_hurryBots; t += Time.deltaTime) yield return null;
            for (int round = 0; round < 2; round++) // a second look only after Steal (it doesn't use up the turn's card)
            {
                CardId? played = null;
                foreach (var card in BotChooseCards(bot))
                {
                    if (!_windowOpen) break;
                    int pocket = card == CardId.BrickWall ? BestPocketForShooter() : card == CardId.BadAngle ? _game.ShooterSide() : -1;
                    if (card == CardId.BrickWall && pocket < 0) continue; // a ball in every mouth
                    if (_game.Commands.Submit(new PlayCardCommand(bot.Id, card, pocket))) { played = card; break; } // at most one card per turn
                }

                if (played != CardId.Steal) break;
            }

            _done.Add(bot.Id);
        }

        /// <summary>Which cards the bot wants to play now (simple rules + a little randomness).</summary>
        private List<CardId> BotChooseCards(PlayerInfo bot)
        {
            var result = new List<CardId>();
            float p = bot.BotLevel switch { BotLevel.Easy => 0.35f, BotLevel.Hard => 0.65f, _ => 0.5f };
            float shotQuality = BotBrain.PositionQuality(_game.Table); // how good the shooter's shot is
            bool threat = _rules.TargetScore > 0 && _shooter.Score >= _rules.TargetScore - 2;
            bool Roll(float chance) => _rng.NextDouble() < chance;

            foreach (var card in _cards.Hand(bot.Id).ToList())
            {
                if (!_cards.CanPlay(bot.Id, card, _shooter.Id)) continue;
                bool play = card switch
                {
                    CardId.LongSight => Roll(0.1f),                       // the bot doesn't need the aim line
                    CardId.ExtraTime => Roll(p),                          // lasts the whole game — the sooner, the better
                    CardId.SafetyNet => Roll(p),
                    CardId.DoublePoints => shotQuality > 0.6f || Roll(p * 0.3f),
                    CardId.MagnetPockets => shotQuality > 0.3f ? Roll(p) : Roll(p * 0.3f),
                    CardId.BlindAim => !_shooter.IsBot && Roll(p),         // bots don't need the line — useless against a bot
                    CardId.SkipTurn => threat || shotQuality > 0.8f || Roll(p * 0.4f),
                    CardId.BrickWall => shotQuality > 0.6f || threat ? Roll(0.8f) : Roll(p * 0.3f),
                    CardId.Trajectory => Roll(0.1f),                      // the bot doesn't need lines
                    CardId.BigPockets => shotQuality > 0.2f ? Roll(p + 0.2f) : Roll(p * 0.5f),
                    CardId.BallInHand => shotQuality < 0.4f ? Roll(0.9f) : Roll(p * 0.3f), // a bad position — put the cue ball where it's easy
                    CardId.Steal => Roll(p),
                    CardId.SteadyHands => _cards.EffectsOn(_shooter.Id).Any(e => ShotModifiers.Steadied(e.Card)) ? Roll(0.9f) : Roll(p * 0.15f),
                    CardId.Fog => !_shooter.IsBot && Roll(p),               // fog and the mouse don't bother a bot
                    CardId.MouseInverse => !_shooter.IsBot && Roll(p),
                    CardId.TinyPockets => shotQuality > 0.5f || threat ? Roll(0.7f) : Roll(p * 0.5f),
                    CardId.BadAngle => shotQuality > 0.6f || threat ? Roll(0.7f) : Roll(p * 0.4f),
                    _ => threat ? Roll(0.9f) : Roll(p),
                };
                if (play) result.Add(card);
            }

            // Skip Turn first: no point spending other debuffs on a skipped turn
            return result.OrderByDescending(c => c == CardId.SkipTurn).ToList();
        }

        /// <summary>The pocket the shooter will most likely aim at (for the wall).</summary>
        /// <summary>The pocket the shooter most likely goes for, among those a wall can be built at (−1 — none: balls in every mouth).</summary>
        private int BestPocketForShooter()
        {
            var table = _game.Table;
            foreach (var c in BotBrain.Candidates(table))
                if (!table.WallBlocked(c.Pocket)) return c.Pocket;
            var free = Enumerable.Range(0, 6).Where(p => !table.WallBlocked(p)).ToList();
            return free.Count > 0 ? free[_rng.Next(free.Count)] : -1;
        }

        /// <summary>Show the wall projection at the selected pocket: red when a ball is in the way.</summary>
        private void PreviewSelected() => _fx.Preview(PocketOrder[_pocketSel], _game.Table.WallBlocked(PocketOrder[_pocketSel]));

        // ------------------------------------------------------------------ keyboard

        /// <summary>Whose hand the arrows control now: in the window — the shooter (if human), then the human opponents in turn.</summary>
        private PlayerInfo WindowFocus()
        {
            if (!_windowOpen || _shooter == null) return null;
            var order = LocalHumans.OrderBy(h => h == _shooter ? 0 : _cards.IsTeammate(h.Id, _shooter.Id) ? 1 : 2);
            return order.FirstOrDefault(h => !_done.Contains(h.Id) && _cards.HasPlayable(h.Id, _shooter.Id));
        }

        // ------------------------------------------------------------------ grey screen while choosing

        private ColorAdjustments _color;
        private float _baseSaturation;
        private bool _colorSearched;
        private float _grey; // 0..1

        /// <summary>A human is choosing a card — everything except the slots turns grey, so they don't forget about the cards.</summary>
        private bool GreyOut => _windowOpen && WindowFocus() != null && !_choosingPocket; // while choosing a pocket the table is in color — the wall is visible

        private float _handZoom = 1f; // hand size of whoever is choosing: 1.5 — choosing a card, 0.8 — choosing a pocket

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
                    var profile = volume.profile; // a copy of the profile: the asset isn't changed
                    if (!profile.TryGet(out _color)) _color = profile.Add<ColorAdjustments>(true);
                    _baseSaturation = _color.saturation.overrideState ? _color.saturation.value : 0f;
                    _color.saturation.overrideState = true;
                }
            }

            if (_color != null) _color.saturation.value = Mathf.Lerp(_baseSaturation, -100f, _grey);
        }

        /// <summary>The keyboard belongs to the cards (the walk keys choose a card instead of walking around the table).</summary>
        public bool KeyboardBusy => _cards != null && (_drafting != null || WindowFocus() != null);

        /// <summary>Card window: the human at this computer is choosing a card now (not the draft).</summary>
        public bool ChoosingCard => _cards != null && _drafting == null && _windowOpen && WindowFocus() != null;

        /// <summary>The player is choosing a pocket for the wall (Esc doesn't open "leave the match" then).</summary>
        public bool PickingPocket => _choosingPocket;

        /// <summary>The card under the local selection: in the draft offer or in the hand during the card window (null — none).</summary>
        public CardId? SelectedCard
        {
            get
            {
                if (_cards == null) return null;
                if (_drafting != null)
                {
                    var offer = _cards.Offer(_drafting.Id);
                    return _sel >= 0 && _sel < offer.Count ? offer[_sel] : (CardId?)null;
                }

                var focus = WindowFocus();
                if (focus == null) return null;
                var hand = _cards.Hand(focus.Id);
                return _sel >= 0 && _sel < hand.Count && PlayableIndices(focus).Contains(_sel) ? hand[_sel] : (CardId?)null;
            }
        }

        /// <summary>
        /// Tab (Control.CardsInfo) is pressed once to open, once more to close: on the right — a window with the cards active on you, on the left — the opponents' windows;
        /// the cursor appears, hovering an icon opens the full card. While the window is open the aim doesn't turn.
        /// </summary>
        public static bool InfoOpen { get; private set; }

        private bool _infoToggled;

        private void Update()
        {
            if (_cards == null) return;
            bool canInfo = _game.Match != null && !_game.Match.IsOver && !GameManager.Paused // also during the draft
                           && (Tutorial.Active == null || Tutorial.Active.AllowCardsInfo) && !ChatBox.Captures && !SettingsPanel.IsOpen;
            // a toggle, not a hold: holding Tab while moving the mouse was tiring, and a dropped key closed the card under the cursor;
            // it closes by itself when it can't be shown (pause, the end of the match)
            if (!canInfo) _infoToggled = false;
            else if (Controls.Pressed(Control.CardsInfo)) _infoToggled = !_infoToggled;
            InfoOpen = canInfo && _infoToggled;
            if (!InfoOpen) _hoverOwner = null; // closed — the next Tab opens with no card unfolded
            UpdateGrey();
            if (GameManager.Paused || ChatBox.Captures) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            // choosing a card
            // cards are chosen with the arrows and the walk keys (walking is paused while choosing)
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
                // online client: the choice is already sent — wait for the host's answer so one press doesn't take two cards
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
                PreviewSelected();
                if (space)
                {
                    if (_game.Table.WallBlocked(PocketOrder[_pocketSel])) Sfx.Play(SoundId.Denied); // a ball is in the way
                    else ConfirmPocket();
                }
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

        /// <summary>In an open window — playable now; otherwise — playable at some step of this turn's window.</summary>
        private bool PlayableThisTurn(PlayerId player, CardId card)
        {
            if (_windowOpen) return _cards.CanPlay(player, card, _shooter.Id);
            var kind = _cards.WindowKind;
            _cards.WindowKind = null;
            bool ok = _cards.CanPlay(player, card, _shooter.Id);
            _cards.WindowKind = kind;
            return ok;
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
                _game.SetOverview(true); // from above all pockets are visible
                int best = BestPocketForShooter();
                _pocketSel = System.Array.IndexOf(PocketOrder, best);
                if (_pocketSel < 0) _pocketSel = 0;
                PreviewSelected();
                return;
            }

            _game.Submit(new PlayCardCommand(player.Id, card, card == CardId.BadAngle ? _game.ShooterSide() : -1));
        }

        private void ConfirmPocket()
        {
            var focus = _selOwner;
            // time ran out on a blocked pocket: the shooter's likeliest free one instead (none free — the card isn't played)
            if (_game.Table.WallBlocked(PocketOrder[_pocketSel]))
            {
                int free = BestPocketForShooter();
                if (free < 0) focus = null;
                else _pocketSel = System.Array.IndexOf(PocketOrder, free);
            }

            _choosingPocket = false;
            _fx.Preview(-1);
            _game.SetOverview(false);
            if (focus != null) _game.Submit(new PlayCardCommand(focus.Id, CardId.BrickWall, PocketOrder[_pocketSel]));
        }

        // ------------------------------------------------------------------ UI (temporary IMGUI)

        private void OnGUI()
        {
            if (_cards == null || _game.Match == null) return;
            Gui.Begin();
            GUI.depth = -5; // above the turn screen

            DrawEffects();
            // everything except the slots is grey (post-processing desaturates the 3D image, the UI gets a semi-transparent plate)
            if (_grey > 0.01f) Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.32f, 0.32f, 0.34f, 0.5f * _grey), 0f);
            if (!_game.Match.IsOver) DrawHands();
            if (_drafting != null) DrawDraft();
            else if (_game.Online && DraftOpen) DrawDraftWaiting();
            if (_skipCard != null && Time.unscaledTime < _skipUntil) DrawSkip();
            if (InfoOpen) DrawCardsInfo();
            if (_gallery) DrawGallery();
        }

        private void OnDisable() => InfoOpen = false;

        // ------------------------------------------------------------------ Tab: active cards on all players

        private float _handsTop = float.MaxValue; // top of the hand at the bottom right (the right window doesn't go over it)
        private const float InfoWidth = 280f, InfoIcon = 34f, InfoGap = 10f, InfoPad = 12f, InfoTitle = 26f, InfoDrop = 40f;

        // sticky hover: which window/card is open; it closes only after the cursor has been out of that window for HoverGrace seconds
        private PlayerId? _hoverOwner;
        private CardId _hoverCard;
        private float _hoverLostAt = -1f;
        private const float HoverGrace = 0.3f;

        private void DrawCardsInfo()
        {
            var me = _game.LocalPlayer ?? CurrentShooter;
            if (me == null) return;

            // right: what is active on me — between the Round plate and the cards in hand
            var round = GameManager.RoundRect;
            bool teams = _game.Roster.TeamMode; // team mode: next to the nickname — how many points they brought the team
            string Title(PlayerInfo p, string name) => teams ? Loc.F("{0}  +{1} pts", name, p.Score) : name;
            InfoWindow(new Rect(Gui.Width - 16f - InfoWidth, round.yMax + 12f + InfoDrop, InfoWidth, 0f), me, Title(me, Loc.T("Active on you")), Mathf.Min(_handsTop, Gui.Height - 50f) - 8f);

            // left: opponents (1–3) — under the scoreboard, one below another
            float y = 16f + _game.ScoreboardRows * 42f + 8f + InfoDrop;
            foreach (var p in _game.Roster.Players)
            {
                if (p == me) continue;
                y = InfoWindow(new Rect(16f, y, InfoWidth, 0f), p, Title(p, p.DisplayName + (teams && p.Team == me.Team ? Loc.T(" (ally)") : "")), Gui.Height - 50f) + 10f;
            }
        }

        /// <summary>One player's window: icons of active cards (×2 — stacked); the hovered card in full below. Returns the window bottom.</summary>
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

            var rects = new Rect[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                rects[i] = new Rect(r.x + InfoPad + col * (InfoIcon + InfoGap), iconsTop + 6f + row * (InfoIcon + 18f), InfoIcon, InfoIcon);
            }

            // the full card is 1.0 size, but not below maxBottom (the hand is under the right window, bigger while choosing a card)
            float room = maxBottom - (iconsTop + iconsH + 4f) - 30f - InfoPad;
            float cardScale = Mathf.Clamp(room / CardH, 0.7f, 1f);
            float cw = CardW * cardScale, ch = CardH * cardScale;

            // which icon is under the cursor — decided only on Repaint and with a margin, so tiny cursor moves don't flicker the card
            if (Event.current.type == EventType.Repaint)
            {
                var mouse = Event.current.mousePosition;
                int under = -1;
                for (int i = 0; i < groups.Count; i++)
                {
                    var grown = new Rect(rects[i].x - 6f, rects[i].y - 6f, rects[i].width + 12f, rects[i].height + 12f);
                    if (grown.Contains(mouse) || (_debugHover == i && player == (_game.LocalPlayer ?? CurrentShooter))) under = i;
                }
                bool mine = _hoverOwner.HasValue && _hoverOwner.Value == player.Id;
                if (under >= 0)
                {
                    _hoverOwner = player.Id;
                    _hoverCard = groups[under].effect.Card;
                    _hoverLostAt = -1f;
                }
                else if (mine && !new Rect(r.x, r.y, r.width, InfoPad + InfoTitle + iconsH + InfoPad + ch + 40f).Contains(mouse))
                {
                    if (_hoverLostAt < 0f) _hoverLostAt = Time.unscaledTime;
                    else if (Time.unscaledTime - _hoverLostAt > HoverGrace) _hoverOwner = null;
                }
                else if (mine) _hoverLostAt = -1f; // over the open card — keep it
            }
            int hover = -1;
            if (_hoverOwner.HasValue && _hoverOwner.Value == player.Id)
                hover = groups.FindIndex(g => g.effect.Card == _hoverCard);
            float extra = hover >= 0 ? ch + 40f : 0f; // the window grows to fit the full card
            r.height = InfoPad + InfoTitle + iconsH + InfoPad + extra;

            Gui.Card(r, Gui.Panel, 14f, 3f);
            Gui.Round(new Rect(r.x + 10f, r.y + 11f, 7f, InfoTitle - 6f), _game.ColorOf(player), 3.5f);
            Gui.Text(new Rect(r.x + 26f, r.y + 7f, r.width - 36f, InfoTitle), title, 16, Gui.Ink);

            if (groups.Count == 0)
                Gui.Text(new Rect(r.x + InfoPad, iconsTop, r.width - 2f * InfoPad, 26f), Loc.T("No active cards"), 15, new Color(0.45f, 0.42f, 0.46f));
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
                string left = e.Permanent ? Loc.T("Whole game") : e.Definition.OneShot ? Loc.T("This shot") : e.TurnsLeft == 1 ? Loc.T("1 turn left") : Loc.F("{0} turns left", e.TurnsLeft);
                if (groups[hover].count > 1) left += $"  •  x{groups[hover].count}";
                var by = _game.Roster.Find(e.By);
                if (by != null && by != player) left += Loc.F("  •  from {0}", by.DisplayName);
                Gui.Text(new Rect(r.x, cardRect.yMax + 4f, r.width, 26f), left, 15, Gui.Ink, TextAnchor.MiddleCenter);
            }

            return r.yMax;
        }

        private static int _debugHover = -1;

        /// <summary>Debug: "hover" icon i in the right Tab window (−1 — remove).</summary>
        public static string DebugInfoHover(string i)
        {
            _debugHover = int.Parse(i);
            return $"hover icon {_debugHover}";
        }

        private static bool _gallery;
        private static bool _hold;

        /// <summary>Debug: stop/start the card window timer (to have time to check things with commands).</summary>
        public static string DebugHold()
        {
            _hold = !_hold;
            return _hold ? "window held" : "window running";
        }

        /// <summary>Debug: show all cards at once (to check the icons).</summary>
        public static string DebugGallery()
        {
            _gallery = !_gallery;
            return _gallery ? "gallery on" : "gallery off";
        }

        private void DrawGallery()
        {
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.1f, 0.1f, 0.12f, 0.9f), 0f);
            var all = CardCatalog.All;
            const int perRow = 7;
            const float w = 120, h = 164, gap = 14;
            for (int i = 0; i < all.Count; i++)
            {
                int row = i / perRow, col = i % perRow;
                int inRow = Mathf.Min(perRow, all.Count - row * perRow);
                float rowW = inRow * (w + gap) - gap;
                CardView.Draw(new Rect((Gui.Width - rowW) / 2f + col * (w + gap), 30 + row * (h + 24), w, h), all[i]);
            }
        }

        /// <summary>Humans' hands at the bottom right. Above the hand of whoever is choosing — a timer and «Choose a buff / debuff».</summary>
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
                // card window: the hand of whoever is choosing smoothly grows 1.5 times (together with the grey screen),
                // and back after the choice
                float z = focused ? _handZoom : 1f;
                float w = CardW * scale * z, h = CardH * scale * z, gap = 14f * z;
                float rowW = _rules.HandSize * (w + gap) - gap;
                float x = Gui.Width - 22 - rowW;
                float y = rowBottom - h;
                rowBottom = y - 60 * z;
                _handsTop = Mathf.Min(_handsTop, y - 50f * z);

                if (focused)
                {
                    bool buff = player == _shooter || _cards.IsTeammate(player.Id, _shooter.Id);
                    float c = 40f * z;
                    var circle = new Rect(x, y - c - 12 * z, c, c);
                    if (Tutorial.Active != null) circle.width = -10f; // no clock in the tutorial — the title moves left
                    else
                    {
                        Gui.Round(new Rect(circle.x - 3, circle.y - 3, c + 6, c + 6), Gui.Ink, c / 2 + 3);
                        Gui.Round(circle, new Color(1f, 0.85f, 0.3f), c / 2);
                    }

                    Gui.OutlinedLabel(circle, Tutorial.Active != null ? "" : Mathf.CeilToInt(Mathf.Max(0f, _windowLeft)).ToString(), Mathf.RoundToInt(20 * z), Color.white);
                    string title = _choosingPocket ? Loc.T("Pick a pocket") : _shotWindow ? Loc.T("Pot! Another buff?") : buff ? Loc.T("Choose a buff") : Loc.T("Choose a debuff");
                    Gui.OutlinedLabel(new Rect(circle.xMax + 10, circle.y, rowW - c - 10, c), title, Mathf.RoundToInt(22 * z),
                        buff ? CardView.BuffFill : CardView.DebuffFill, TextAnchor.MiddleLeft);
                }
                else
                {
                    string caption = humans.Count > 1 ? Loc.F("{0}'s cards", player.DisplayName) : Loc.T("Your cards");
                    var color = Color.white;
                    if (_windowOpen && _shooter != null)
                    {
                        bool mySide = player == _shooter || _cards.IsTeammate(player.Id, _shooter.Id);
                        // two steps: debuffs first, then the shooter's buffs — say who is choosing now
                        if (WindowStep == CardKind.Debuff && mySide) { caption = Loc.T("Opponents are choosing debuffs…"); color = CardView.DebuffFill; }
                        else if (WindowStep == CardKind.Buff && !mySide) { caption = Loc.F("{0} is choosing a buff…", _shooter.DisplayName); color = CardView.BuffFill; }
                    }

                    Gui.OutlinedLabel(new Rect(x, y - 30, rowW, 22), caption, 15, color, TextAnchor.MiddleLeft);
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

                    // grey whenever it can't be played on this turn — also when no window opens (nobody has a playable card,
                    // e.g. a Steal with nothing to take): then the hand used to look as if it could be played
                    bool playable = _shooter != null && PlayableThisTurn(player.Id, hand[i]);
                    bool selected = focused && !_choosingPocket && i == _sel;
                    CardView.Draw(r, CardCatalog.Get(hand[i]), selected, dim: _shooter != null && !playable);
                }

            }
        }

        /// <summary>The shooter's active effects — icons next to the turn banner (the number — how many turns are left).</summary>
        private void DrawEffects()
        {
            var shooter = CurrentShooter;
            if (shooter == null || _game.Match.IsOver) return;
            // identical cards stack: «Weak Arm ×2» instead of two identical plates
            var groups = _cards.EffectsOn(shooter.Id).GroupBy(e => e.Card).Select(g =>
            {
                var list = g.ToList();
                var shown = list.FirstOrDefault(e => e.Permanent) ?? list.OrderByDescending(e => e.TurnsLeft).First();
                return (effect: shown, count: list.Count);
            }).ToList();
            if (groups.Count == 0) return;

            // icons only, no labels — between the turn banner and the «Round» plate, left to right;
            // if they don't fit in a row — the next row below (the number on top — turns left, «×2» — stacked)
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

        /// <summary>Draft screen: 2 cards, choose with the arrows, Space — take. Can't skip.</summary>
        private void DrawDraft()
        {
            var player = _drafting;
            var offer = _cards.Offer(player.Id);
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.55f), 0f);

            int total = _cards.PicksTotal(player.Id), left = _cards.PicksLeft(player.Id);
            Gui.OutlinedLabel(new Rect(0, 74, Gui.Width, 50), Loc.F("{0}, pick a card", player.DisplayName), 32, Color.white);
            Gui.OutlinedLabel(new Rect(0, 120, Gui.Width, 28), Loc.F("Card {0} of {1}", total - left + 1, total), 18, new Color(1f, 0.9f, 0.6f));
            float timeLeft = PickTimeLeft(player.Id);
            if (!float.IsInfinity(timeLeft))
            {
                // online the pick is timed — then the first card is taken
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

            // hand slots: what's already taken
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

            Gui.OutlinedLabel(new Rect(0, sy + sh + 10, Gui.Width, 20), Loc.T(Hint), 14, Color.white);
        }

        /// <summary>Network: our cards are taken — waiting for the others.</summary>
        private void DrawDraftWaiting()
        {
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.35f), 0f);
            var waiting = Players.Where(p => _cards.PendingDraft.Contains(p.Id)).Select(p => p.DisplayName);
            Gui.OutlinedLabel(new Rect(0, 90, Gui.Width, 44), Loc.T("Waiting for the others to pick cards…"), 28, Color.white);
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

        // ------------------------------------------------------------------ debug (DevBridge)

        public static string DebugState()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._cards == null) return "no cards";
            var hands = string.Join(" | ", c.Players.Select(p => $"{p.DisplayName}: {string.Join(",", c._cards.Hand(p.Id))}"));
            var effects = string.Join(",", c._cards.Effects.Select(e => $"{e.Card}→{e.Target}({(e.Permanent ? "∞" : e.TurnsLeft.ToString())})"));
            var focus = c.WindowFocus();
            return $"draft={c.DraftOpen} window={c._windowOpen} ({c._windowLeft:0.0}) focus={focus?.DisplayName} choice={c._sel} hands [{hands}] effects [{effects}]";
        }

        /// <summary>The human takes the chosen draft card.</summary>
        public static string DebugPick()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._drafting == null) return "not drafting now";
            var p = c._drafting;
            return c._game.Commands.Submit(new PickCardCommand(p.Id, c._sel)) ? $"{p.DisplayName} took a card" : "rejected";
        }

        /// <summary>Move the choice with an arrow (dir = 1 — right).</summary>
        public static string DebugArrow()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "no cards";
            if (c._drafting != null) c._sel = (c._sel + 1) % Mathf.Max(1, c._cards.Offer(c._drafting.Id).Count);
            else if (c._choosingPocket) { c._pocketSel = (c._pocketSel + 1) % PocketOrder.Length; c.PreviewSelected(); }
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

        /// <summary>"Space" in the window: play the chosen card (or confirm the pocket).</summary>
        public static string DebugSpace()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "no cards";
            if (c._drafting != null) return DebugPick();
            if (c._choosingPocket) { c.ConfirmPocket(); return DebugState(); }
            var focus = c.WindowFocus();
            if (focus == null) return "the window is closed";
            var playable = c.PlayableIndices(focus);
            if (!playable.Contains(c._sel)) return "nothing to play";
            c.Use(focus, c._cards.Hand(focus.Id)[c._sel]);
            return DebugState();
        }

        /// <summary>Give cards to the humans (to check the window), comma-separated.</summary>
        public static string DebugGive(string cards)
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "no cards";
            foreach (var name in cards.Split(','))
            {
                if (!System.Enum.TryParse<CardId>(name.Trim(), out var id)) return $"no card {name}";
                foreach (var p in c.Players.Where(p => !p.IsBot)) c._cards.Give(p.Id, id);
            }

            return DebugState();
        }
    }
}
