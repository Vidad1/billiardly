using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The tutorial (main menu → TUTORIAL): a singleplayer game against a friendly coach, step by step.
    ///  Room: make your character at the mirror first (the pool table unlocks after the customization is closed), then join the table.
    ///  Match: the draft explained, a buff on your turn, then the controls one at a time — walk around the table, camera height,
    ///  the top view, the cards in play, the shot. On the coach's turn you play a debuff on them (Brick Wall gets its own hint).
    ///  The coach never pots; the pockets are wider; there are no timers. Pot a ball (after the debuff lesson) and it's done.
    /// Each hint is a panel at the bottom of the screen ending with the keys that do the step; the other actions stay locked
    /// until their step comes.
    /// </summary>
    public sealed class Tutorial : MonoBehaviour
    {
        /// <summary>The tutorial running in this scene, or null (a normal game).</summary>
        public static Tutorial Active { get; private set; }

        /// <summary>The pockets are this much wider in the tutorial (an easier first pot).</summary>
        public const float PocketScale = 1.23f; // Normal is 1.1, Easy 1.32: a little easier than Normal, whatever the mode

        private enum Step
        {
            Welcome, GoToMirror, Customizing, GoToTable,
            Draft, Walk, Height, View, BuffWindow, CardsInfo, Shoot, Rolling,
            OpponentDebuff, OpponentShot, FreePlay, Done,
        }

        private Step _step = Step.Welcome;
        private GameManager _game;
        private float _stepStarted;

        // what the steps watch
        private float _seatAtStart, _heightAtStart, _heightHeld, _infoHeld;
        private bool _sawOverview, _sawWindow, _potted, _debuffLesson;
        private int _pottedRound;
        // the last shot: once the lessons are done the player takes one more shot and sees how it ends, then the end screen
        private bool _finalShot, _finalFired;
        private float _finalStoppedAt = -1f;
        private int _scoreBefore;

        public void Init(GameManager game)
        {
            _game = game;
            Active = this;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            CandleFlame.Highlight = 0f;
            foreach (var b in _beams) if (b != null) Destroy(b);
        }

        // ------------------------------------------------------------------ what is allowed now

        /// <summary>The pool table can be joined only after the character is made.</summary>
        public bool TableUnlocked => _step >= Step.GoToTable;

        public bool AllowWalk => _step >= Step.Walk && _step != Step.Done; // the end screen: the view stays put
        public bool AllowHeight => _step >= Step.Height && _step != Step.Done;
        public bool AllowView => _step >= Step.View && _step != Step.Done;
        public bool AllowCardsInfo => _step >= Step.CardsInfo;
        public bool AllowShot => _step >= Step.Shoot && _step != Step.Done; // the end screen: no more shots

        /// <summary>The first card window waits until the controls lessons (walk, height, top view) are done.</summary>
        public bool ReadyForCards => _step >= Step.BuffWindow;

        // The tutorial's card pools: cards that are easy to understand and useful against a coach with no clock.
        // Left out: the timer cards (Extra Time, Hurry Up — there is no turn timer here), Steal and Skip Turn (they'd cut the lesson short).
        private static readonly CardId[] TutorialBuffs =
            { CardId.Trajectory, CardId.LongSight, CardId.SafetyNet, CardId.DoublePoints, CardId.BigPockets, CardId.MagnetPockets, CardId.BallInHand };

        private static readonly CardId[] TutorialDebuffs =
            { CardId.WeakArm, CardId.BrickWall, CardId.BlindAim, CardId.ShakyHands, CardId.Fog, CardId.TinyPockets, CardId.MouseInverse };

        private readonly System.Random _offerRng = new System.Random();

        /// <summary>
        /// The cards the player is offered in the draft: one buff and one debuff (two of the missing kind when the hand holds two
        /// of the same kind), picked at random from the tutorial pools
        /// (not already in the hand, not just offered), so both kinds get tried and every draft looks different.
        /// </summary>
        public List<CardId> ScriptedOffer(PlayerId player)
        {
            if (_game.LocalPlayer == null || player != _game.LocalPlayer.Id) return null;
            var hand = _game.Cards.Cards.Hand(player);
            CardId Pick(CardId[] pool)
            {
                var fresh = pool.Where(c => !hand.Contains(c) && !_lastOffer.Contains(c)).ToList();
                if (fresh.Count == 0) fresh = pool.Where(c => !hand.Contains(c)).ToList();
                if (fresh.Count == 0) fresh = pool.ToList();
                return fresh[_offerRng.Next(fresh.Count)];
            }

            // the hand gets both kinds: two buffs already — the last pick is two debuffs, and the other way round
            int buffs = hand.Count(c => CardCatalog.Get(c).Kind == CardKind.Buff), debuffs = hand.Count - buffs;
            List<CardId> offer;
            if (buffs >= 2 && debuffs == 0) { var a = Pick(TutorialDebuffs); _lastOffer = new List<CardId> { a }; offer = new List<CardId> { a, Pick(TutorialDebuffs) }; }
            else if (debuffs >= 2 && buffs == 0) { var a = Pick(TutorialBuffs); _lastOffer = new List<CardId> { a }; offer = new List<CardId> { a, Pick(TutorialBuffs) }; }
            else offer = new List<CardId> { Pick(TutorialBuffs), Pick(TutorialDebuffs) };
            if (_offerRng.Next(2) == 1) offer.Reverse(); // the buff isn't always on the left
            _lastOffer = offer;
            return offer;
        }

        private List<CardId> _lastOffer = new List<CardId>();

        private static readonly System.Random CoachRng = new System.Random();

        /// <summary>
        /// The coach's shot: a real shot at a ball (like an easy bot), but most of the time pushed a few degrees off —
        /// it plays the game properly, it just rarely pots.
        /// </summary>
        public static BotShot CoachShot(TablePhysics table)
        {
            var shot = BotBrain.ChooseQuick(table, BotLevel.Easy, CoachRng);
            if (CoachRng.NextDouble() < 0.8)
            {
                float off = (float)(2.5 + CoachRng.NextDouble() * 3.0) * (CoachRng.Next(2) == 0 ? -1f : 1f);
                shot.Angle += off * Mathf.Deg2Rad;
            }

            return shot;
        }

        // ------------------------------------------------------------------ the steps

        private void Go(Step next)
        {
            if (_step == next) return;
            _step = next;
            _stepStarted = Time.unscaledTime;
            switch (next)
            {
                case Step.Walk:
                    _seatAtStart = _game.Input.SeatPosition;
                    if (_game.TableCam != null && _game.TableCam.IsOverview) _game.TableCam.SetMode(TableCamera.Mode.Seat); // walking is seen from the player's spot
                    break;
                case Step.Height: _heightAtStart = TableCamera.HeightOffset; _heightHeld = 0f; break;
                case Step.View: _sawOverview = false; break;
                case Step.BuffWindow: _sawWindow = false; break;
                case Step.CardsInfo: _infoHeld = 0f; break;
                case Step.Done:
                    StartConfetti();
                    PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.TutorialComplete);
                    break;
            }

            if (next != Step.Rolling && next != Step.OpponentShot && next != Step.Done) PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            bool space = (kb != null && kb.spaceKey.wasPressedThisFrame || _debugSpace) && !GameManager.Paused && !SettingsPanel.IsOpen;
            if (_step != Step.Done) _debugSpace = false; // the end screen reads it in LateUpdate
            else UpdateConfetti(Mathf.Min(0.05f, Time.unscaledDeltaTime));
            var hub = _game.Hub;
            var match = _game.Match;
            var me = _game.LocalPlayer;
            UpdateGlow();

            switch (_step)
            {
                case Step.Welcome:
                    if (space && Time.unscaledTime - _stepStarted > 0.3f) Go(Step.GoToMirror);
                    break;
                case Step.GoToMirror:
                    if (hub != null && hub.CustomizationOpen) Go(Step.Customizing);
                    break;
                case Step.Customizing:
                    if (hub != null && !hub.CustomizationOpen) Go(Step.GoToTable);
                    break;
                case Step.GoToTable:
                    if (match != null) Go(Step.Draft);
                    break;
            }

            if (match == null || me == null || _step < Step.Draft || _step == Step.Done) return;
            var cards = _game.Cards;
            bool myTurn = match.Current == me;
            bool myWindowStep = cards.WindowOpen && cards.ChoosingCard;
            if (_game.Table.ShotInProgress == false && me.Score > _scoreBefore && _scoreBefore >= 0 && !_potted)
            {
                _potted = true;
                _pottedRound = match.RoundNumber;
            }

            switch (_step)
            {
                case Step.Draft:
                    if (myTurn && _game.AimingNow) Go(Step.Walk); // the draft is over, the turn is ours: the controls first
                    break;
                case Step.BuffWindow:
                    // the card window opens now (GameManager waited for this step); it may also be empty — no buff in the hand
                    if (_game.CardWindowNow) _sawWindow = true;
                    else if (_sawWindow && myTurn && _game.AimingNow) Go(Step.CardsInfo);
                    break;
                case Step.Walk:
                    float walked = Mathf.Abs(Mathf.DeltaAngle(_seatAtStart / Mathf.Max(1, _game.Seats.Count) * 360f,
                        _game.Input.SeatPosition / Mathf.Max(1, _game.Seats.Count) * 360f)) / 360f * _game.Seats.Count;
                    if (walked > 0.7f) Go(Step.Height);
                    break;
                case Step.Height:
                    // the view moved — or the keys were held a moment (the height may already be at its limit)
                    if (Controls.Held(Control.CameraUp) || Controls.Held(Control.CameraDown)) _heightHeld += Time.unscaledDeltaTime;
                    if (Mathf.Abs(TableCamera.HeightOffset - _heightAtStart) > 0.1f || _heightHeld > 0.4f) Go(Step.View);
                    break;
                case Step.View:
                    bool over = _game.TableCam != null && _game.TableCam.IsOverview;
                    if (over) _sawOverview = true;
                    else if (_sawOverview) Go(Step.BuffWindow);
                    break;
                case Step.CardsInfo:
                    _infoHeld = CardController.InfoOpen ? _infoHeld + Time.unscaledDeltaTime : _infoHeld;
                    if (_infoHeld > 0.6f && !CardController.InfoOpen) Go(Step.Shoot);
                    break;
                case Step.Shoot:
                    _scoreBefore = me.Score;
                    if (_game.Table.ShotInProgress) Go(Step.Rolling);
                    break;
                case Step.Rolling:
                case Step.OpponentShot:
                case Step.FreePlay:
                    if (!myTurn && myWindowStep && cards.WindowStep == CardKind.Debuff && !_debuffLesson) Go(Step.OpponentDebuff);
                    else if (!myTurn && !cards.WindowOpen && _game.AimingNow) { _debuffLesson = true; if (_step == Step.Rolling) Go(Step.OpponentShot); }
                    else if (myTurn && _game.AimingNow) { _scoreBefore = me.Score; Go(Step.FreePlay); }
                    break;
                case Step.OpponentDebuff:
                    if (!cards.WindowOpen) { _debuffLesson = true; Go(Step.OpponentShot); }
                    break;
            }

            // done: a ball potted and the debuff lesson seen — when the turn comes back to the player (the coach's shot is over)
            // …and one more full round after the round of the first pot (the player's turn and Coach's), so it's a real game
            // …then one last shot of the player's own (after the cards of that turn), and the end screen once the balls stop
            if (!_finalShot && _potted && _debuffLesson && myTurn && _game.AimingNow && match.RoundNumber >= _pottedRound + 2 && _step >= Step.Rolling)
                _finalShot = true;
            if (_finalShot && _step != Step.Done)
            {
                if (_game.Table.ShotInProgress) { _finalFired = true; _finalStoppedAt = -1f; }
                else if (_finalFired)
                {
                    if (_finalStoppedAt < 0f) _finalStoppedAt = Time.unscaledTime;
                    else if (Time.unscaledTime - _finalStoppedAt > 1.2f) Go(Step.Done); // a moment to see the result
                }
            }
        }

        private void LateUpdate()
        {
            if (_step != Step.Done) return;
            var kb = Keyboard.current;
            if ((kb != null && kb.spaceKey.wasPressedThisFrame || _debugSpace) && Time.unscaledTime - _stepStarted > 0.5f)
            {
                _debugSpace = false;
                Finish();
            }
        }

        /// <summary>The end screen is up (the tutorial is complete).</summary>
        public bool Finished => _step == Step.Done;

        /// <summary>The tutorial is over: remember it and go back to the main menu (there's no reason to play it again from the room).</summary>
        public static void Finish()
        {
            PlayerPrefs.SetInt("BL_TutorialDone", 1);
            PlayerPrefs.Save();
            GameSession.GoToMenu();
        }

        // ------------------------------------------------------------------ the hint panel

        private readonly struct Hint
        {
            public readonly string Text;
            public readonly (string keys, string what)[] Keys;
            public readonly string Note;

            public Hint(string text, string note, params (string, string)[] keys)
            {
                Text = text;
                Note = note;
                Keys = keys;
            }
        }

        private static string K(Control c) => Controls.Name(c);

        private Hint? Current()
        {
            var cards = _game.Cards;
            string selected = SelectedCardLine();
            // later drafts (every 2 rounds): a short reminder
            if (_step >= Step.Rolling && _step != Step.Done && cards != null && cards.DraftOpen)
                return new Hint("New cards! Every two rounds your empty slots are filled.", selected,
                    ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Take"));

            // later turns: any card window the player is in gets a short reminder of the keys
            if ((_step == Step.Rolling || _step == Step.OpponentShot || _step == Step.FreePlay) && cards != null && cards.WindowOpen && cards.ChoosingCard)
            {
                if (cards.PickingPocket)
                    return new Hint("Pick the pocket to wall off.", null, ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Pocket"), (K(Control.CardPlay), "Build"));
                return new Hint(cards.WindowStep == CardKind.Buff ? "Card time! Play a buff on yourself — or skip." : "Card time! Play a debuff on Coach — or skip.", selected,
                    ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Play"), (K(Control.CardsDone), "Skip"));
            }

            switch (_step)
            {
                case Step.Welcome:
                    return new Hint("Welcome to the club! This is the lobby — walk around and use anything you like.", null,
                        ($"{K(Control.MoveForward)}{K(Control.MoveLeft)}{K(Control.MoveBack)}{K(Control.MoveRight)}", "Walk"), (K(Control.Interact), "Use"), ("SPACE", "Continue"));
                case Step.GoToMirror:
                    return new Hint("Before your first game, make your character. The glowing candle marks the mirror.", null,
                        ($"{K(Control.MoveForward)}{K(Control.MoveLeft)}{K(Control.MoveBack)}{K(Control.MoveRight)}", "Walk"), (K(Control.Interact), "Customize"));
                case Step.Customizing:
                    return null; // the customization window has its own keys at the bottom
                case Step.GoToTable:
                    return new Hint("Looking sharp! Now walk to the pool table under the glowing lamps to start a game.", null, (K(Control.Interact), "Join the game"));
                case Step.Draft:
                    if (cards == null || !cards.DraftOpen) return null;
                    return new Hint("Pick your cards. BUFFS (green) help you, DEBUFFS (red) slow down your opponent.", selected,
                        ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Take"));
                case Step.BuffWindow:
                    if (cards == null || !cards.WindowOpen || !cards.ChoosingCard) return null;
                    return new Hint("Each turn starts with a card window. Play a buff on yourself — or skip it.", selected,
                        ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Play"), (K(Control.CardsDone), "Skip"));
                case Step.Walk:
                    return new Hint("Walk around the table to find a good angle on the balls.", null, ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Walk"));
                case Step.Height:
                    return new Hint("Raise or lower your view.", null, ($"{K(Control.CameraUp)} / {K(Control.CameraDown)}", "Camera height"));
                case Step.View:
                    return new Hint(_game.TableCam != null && _game.TableCam.IsOverview
                            ? "That's the top view. Press it again to come back."
                            : "Look at the whole table from above. Some cards, like Bad Angle, lock this view.", null,
                        (K(Control.CameraView), "Top view"));
                case Step.CardsInfo:
                    return new Hint("Press to see the cards in play on every player, press again to close.", null, (K(Control.CardsInfo), "Cards in play"));
                case Step.Shoot:
                    return new Hint("Aim with the mouse. Hold the button to charge the shot, release to strike. Pot a ball!", null,
                        ("MOUSE", "Aim"), ("HOLD LMB", "Power"));
                case Step.OpponentDebuff:
                    if (cards.PickingPocket)
                        return new Hint("Brick Wall blocks one pocket for a turn. Pick the one Coach needs most.", null,
                            ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Pocket"), (K(Control.CardPlay), "Build"));
                    return new Hint("Coach's turn. Slow them down with a debuff before they shoot.", selected,
                        ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Play"), (K(Control.CardsDone), "Skip"));
                case Step.OpponentShot:
                    return _game.Match != null && _game.Match.Current != _game.LocalPlayer ? new Hint("Watch Coach take a shot.", null) : (Hint?)null;
                case Step.FreePlay:
                    if (_game.Match == null || _game.Match.Current != _game.LocalPlayer || !_game.AimingNow) return null;
                    if (_finalShot && !_finalFired) return new Hint("Last shot of the tutorial — let's see if you pot it!", null, ("HOLD LMB", "Power"));
                    return _potted
                        ? (_game.Match.RoundNumber == _pottedRound
                            ? new Hint("Nice shot! While you keep potting, you keep shooting.", null)
                            : new Hint("One more round — play it out to finish the tutorial.", null, ("HOLD LMB", "Power")))
                        : new Hint("Pot a ball to finish the tutorial. The pockets are a little wider here.", null, ("HOLD LMB", "Power"));
                case Step.Done:
                    return null; // the end screen is drawn by DrawFinale
            }

            return null;
        }

        /// <summary>The card under the selection (draft or card window): «Name: what it does».</summary>
        private string SelectedCardLine()
        {
            var id = _game.Cards != null ? _game.Cards.SelectedCard : null;
            if (id == null) return null;
            var c = CardCatalog.Get(id.Value);
            return $"{c.Name.ToUpperInvariant()} — {c.Description}";
        }

        private void OnGUI()
        {
            if (GameManager.Paused || SettingsPanel.IsOpen) return;
            if (_step == Step.Done)
            {
                DrawFinale();
                return;
            }

            var hint = Current();
            if (hint == null) return;
            Gui.Begin();
            GUI.depth = -40;
            var h = hint.Value;

            bool inMatch = _game.Match != null;
            bool draft = _game.Cards != null && _game.Cards.DraftOpen;
            // a card window (and Brick Wall's pocket choice, seen from above): a slim strip in the gap between the banner and the table
            bool strip = inMatch && !draft && _game.Cards != null && _game.Cards.WindowOpen;
            // aiming at the table: a small panel in the bottom left corner (the hand of cards is bottom right)
            bool corner = inMatch && !draft && !strip;
            int textSize = strip || corner ? 16 : 18, noteSize = 15;
            if (strip) h = new Hint(h.Text, null, h.Keys); // the card's own text is on the card — no extra line
            float keysW = h.Keys.Sum(k => Mathf.Max(34f, Gui.MeasureText(k.keys, 15) + 20f) + 8f + Gui.MeasureText(k.what, 15) + 22f);
            float width = Mathf.Max(Mathf.Max(Gui.MeasureText(h.Text, textSize), h.Note != null ? Gui.MeasureText(h.Note, noteSize) : 0f), keysW) + 70f;
            // the strip is one row — the text and then its keys — so it stays thin above the table
            bool oneRow = strip && Gui.MeasureText(h.Text, textSize) + keysW + 90f <= Gui.Width - 40f;
            if (oneRow) width = Gui.MeasureText(h.Text, textSize) + keysW + 90f;
            else width = strip ? Mathf.Clamp(width, 420f, 900f) : corner ? Mathf.Clamp(width, 300f, 430f) : Mathf.Clamp(width, 520f, 880f);
            var lines = Wrap(h.Text, textSize, width - 60f);
            var noteLines = h.Note != null ? Wrap(h.Note, noteSize, width - 60f) : new List<string>();
            float lineH = textSize + 8f;
            float textH = lines.Count * lineH, noteH = noteLines.Count * 21f + (noteLines.Count > 0 ? 4f : 0f), keysH = h.Keys.Length > 0 ? 38f : 0f;
            float height = oneRow ? 46f : 12f + textH + noteH + keysH + 10f;
            float rx = corner ? 28f : (Gui.Width - width) / 2f; // a little air from the screen edges
            float ry = strip ? 94f : Gui.Height - height - 24f; // the strip sits under «Card time!»
            var r = new Rect(rx, ry, width, height);
            Gui.Card(r, new Color(0.13f, 0.11f, 0.16f, 0.9f), 16f, 3f);
            // a small yellow badge: it's the tutorial talking
            Gui.Round(new Rect(r.x + 16, oneRow ? r.y + 12 : r.y + 16, 8, 22), new Color(1f, 0.82f, 0.3f), 4f);
            float y = r.y + 10f;
            foreach (var line in lines)
            {
                Gui.Text(new Rect(r.x + 34, y, r.width - 50, lineH), line, textSize, Color.white);
                y += lineH;
            }

            if (noteLines.Count > 0)
            {
                y += 4f;
                foreach (var line in noteLines)
                {
                    Gui.Text(new Rect(r.x + 34, y, r.width - 50, 21f), line, noteSize, new Color(1f, 0.85f, 0.45f));
                    y += 21f;
                }
            }

            if (h.Keys.Length == 0) return;
            // the keys at the end: a key chip, then what it does
            float x = r.x + 34, ky = y + 5f;
            if (oneRow)
            {
                x = r.x + 34 + Gui.MeasureText(h.Text, textSize) + 22f; // the keys follow the text on the same row
                ky = r.y + 9f;
            }
            foreach (var (keys, what) in h.Keys)
            {
                float kw = Mathf.Max(34f, Gui.MeasureText(keys, 15) + 20f);
                Gui.Round(new Rect(x, ky, kw, 28), new Color(0.98f, 0.94f, 0.86f), 7f);
                Gui.Text(new Rect(x, ky, kw, 28), keys, 15, Gui.Ink, TextAnchor.MiddleCenter);
                x += kw + 8f;
                float ww = Gui.MeasureText(what, 15) + 22f;
                Gui.Text(new Rect(x, ky, ww, 28), what, 15, new Color(0.85f, 0.85f, 0.9f), TextAnchor.MiddleLeft);
                x += ww;
            }
        }

        // ------------------------------------------------------------------ the end screen: congratulations and confetti

        // Confetti with depth: every piece has a distance — near ones are bigger, fall faster and fly in front of the window,
        // far ones are small and slow and pass behind it. Each one tumbles (spins in the plane and flips over, darker on the back).
        // It all falls from the top, gently: a first handful already spread above the screen at different heights,
        // then a rain over the whole width that thins out over several seconds (no burst, no hard last line).
        private struct Confetto
        {
            public Vector2 Pos, Vel;
            public float Depth, Size, Angle, Spin, Flip, FlipSpeed, Phase, Sway, Fall;
            public Color Color;
        }

        private readonly List<Confetto> _confetti = new List<Confetto>();
        private float _confettiStart, _rainCarry;
        private readonly System.Random _confettiRng = new System.Random();
        private const float RainSeconds = 7f, RainRate = 22f; // pieces per second at the start of the rain

        private static readonly Color[] ConfettiColors =
        {
            new Color(1f, 0.82f, 0.3f), new Color(0.95f, 0.42f, 0.38f), new Color(0.45f, 0.78f, 0.45f),
            new Color(0.4f, 0.62f, 0.95f), new Color(0.72f, 0.55f, 0.9f), new Color(1f, 0.6f, 0.8f),
        };

        private float Rand(float a, float b) => a + (float)_confettiRng.NextDouble() * (b - a);

        private void StartConfetti()
        {
            _confetti.Clear();
            _confettiStart = Time.unscaledTime;
            _rainCarry = 0f;
            for (int i = 0; i < 50; i++) // the first ones are spread up to most of a screen above the top edge
                AddConfetto(new Vector2(Rand(0f, Gui.Width), -Rand(10f, Gui.Height * 0.7f)), Vector2.zero);
        }

        private void AddConfetto(Vector2 pos, Vector2 vel)
        {
            float depth = Rand(0.45f, 1.6f); // < 1 — far (behind the window), > 1 — near
            _confetti.Add(new Confetto
            {
                Pos = pos, Vel = vel * Mathf.Sqrt(depth), Depth = depth, Size = Rand(8f, 13f) * depth,
                Angle = Rand(0f, 360f), Spin = Rand(-260f, 260f), Flip = Rand(0f, 6.3f), FlipSpeed = Rand(3f, 9f),
                Phase = Rand(0f, 6.3f), Sway = Rand(15f, 45f) * depth, Fall = Rand(55f, 95f) * Mathf.Sqrt(depth) * Gui.Height / 1080f,
                Color = ConfettiColors[_confettiRng.Next(ConfettiColors.Length)],
            });
        }

        private void UpdateConfetti(float dt)
        {
            float age = Time.unscaledTime - _confettiStart;
            // the rain thins out smoothly, and pieces start at random heights above the screen — no hard last line
            float left = Mathf.Clamp01(1f - age / RainSeconds);
            float rate = RainRate * left * left; // eases out: dense at first, a few stragglers at the end
            _rainCarry += rate * dt;
            while (_rainCarry >= 1f)
            {
                _rainCarry -= 1f;
                AddConfetto(new Vector2(Rand(0f, Gui.Width), -Rand(15f, 120f)), new Vector2(Rand(-20f, 20f), 0f));
            }

            float now = Time.unscaledTime;
            for (int i = _confetti.Count - 1; i >= 0; i--)
            {
                var c = _confetti[i];
                c.Vel.y += 160f * c.Depth * dt;                 // a soft start…
                c.Vel.x *= Mathf.Pow(0.5f, dt);
                c.Vel.y = Mathf.Min(c.Vel.y, c.Fall);           // …then each piece flutters down at its own, slow speed
                c.Pos += c.Vel * dt + Vector2.right * Mathf.Sin(now * 2.2f + c.Phase) * c.Sway * dt;
                c.Angle += c.Spin * dt;
                c.Flip += c.FlipSpeed * dt;
                if (c.Pos.y > Gui.Height + 40f) _confetti.RemoveAt(i);
                else _confetti[i] = c;
            }
        }

        /// <summary>Draw the far (behind = true) or the near pieces.</summary>
        private void DrawConfetti(bool behind)
        {
            if (Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix;
            foreach (var c in _confetti)
            {
                if (behind != c.Depth < 1f) continue;
                float flip = Mathf.Cos(c.Flip);                       // the paper turning over: thin when edge-on
                float w = c.Size * Mathf.Max(0.12f, Mathf.Abs(flip)), h = c.Size * 0.62f;
                var col = flip >= 0f ? c.Color : c.Color * 0.62f;      // the back side is in shadow
                col = Color.Lerp(col, new Color(0.5f, 0.5f, 0.55f), Mathf.Clamp01((1f - c.Depth) * 0.6f)); // far ones are a bit hazy
                col.a = 1f;
                GUI.matrix = matrix;
                GUIUtility.RotateAroundPivot(c.Angle, c.Pos);
                Gui.Round(new Rect(c.Pos.x - w / 2f, c.Pos.y - h / 2f, w, h), col, Mathf.Min(2f, h / 3f));
            }

            GUI.matrix = matrix;
        }

        /// <summary>The end screen: a congratulation, the «Back to main menu» button (Space too) and confetti around it.</summary>
        private void DrawFinale()
        {
            Gui.Begin();
            GUI.depth = -40;
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.35f), 0f);
            DrawConfetti(behind: true);
            var r = Gui.Centered(660, 290);
            Gui.Card(r, Gui.Panel, 20f, 4f); // light, like the other windows
            Gui.OutlinedTitle(new Rect(r.x, r.y + 22, r.width, 56), "Congratulations!", 44, new Color(1f, 0.8f, 0.25f), Color.black, 2.5f);
            var ink = Gui.Ink;
            Gui.Text(new Rect(r.x + 40, r.y + 92, r.width - 80, 30), "You've finished the tutorial.", 20, ink, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(r.x + 40, r.y + 124, r.width - 80, 30), "Now you're ready to take on stronger opponents!", 20, ink, TextAnchor.MiddleCenter);
            if (Gui.CartoonButton(new Rect(r.center.x - 130, r.yMax - 84, 260, 52), "Back to main menu", new Color(0.3f, 0.5f, 0.8f))) Finish();
            DrawConfetti(behind: false);
        }

        /// <summary>Split a text into lines no wider than width.</summary>
        private static List<string> Wrap(string text, int size, float width)
        {
            var lines = new List<string>();
            string cur = "";
            foreach (var word in text.Split(' '))
            {
                string next = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && Gui.MeasureText(next, size) > width)
                {
                    lines.Add(cur);
                    cur = word;
                }
                else cur = next;
            }

            if (cur.Length > 0) lines.Add(cur);
            return lines;
        }

        // ------------------------------------------------------------------ debug (script eval)

        private bool _debugSpace;

        public static string DebugState() => Active == null ? "no tutorial" : $"step={Active._step} potted={Active._potted} debuff={Active._debuffLesson}";

        /// <summary>Debug: hold a key («UpArrow», «A», «LeftCtrl»…) for some seconds, as if the player pressed it.</summary>
        public static string DebugHold(string key, string seconds)
        {
            if (Active == null || Keyboard.current == null) return "no tutorial";
            var k = (Key)System.Enum.Parse(typeof(Key), key);
            Active.StartCoroutine(Active.Hold(k, float.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture)));
            return $"holding {k}";
        }

        private System.Collections.IEnumerator Hold(Key key, float seconds)
        {
            var kb = Keyboard.current;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
                yield return null;
            }

            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
        }

        /// <summary>Press Space for the tutorial (the «Continue» / «Main menu» steps).</summary>
        public static string DebugSpace()
        {
            if (Active == null) return "no tutorial";
            Active._debugSpace = true;
            return DebugState();
        }

        // ------------------------------------------------------------------ a soft glow over the next goal

        private float _candleGlow, _lampGlow;
        private readonly List<(Light light, float baseIntensity)> _lamps = new List<(Light, float)>();

        /// <summary>
        /// The candle by the mirror (customization) and the lamps over the pool table (join the game) breathe softly —
        /// a slow, warm swell, not a flicker.
        /// </summary>
        private void UpdateGlow()
        {
            bool candle = _step == Step.Welcome || _step == Step.GoToMirror;
            bool lamps = _step == Step.GoToTable && _game.Hub != null && _game.Hub.Active;
            _candleGlow = Mathf.MoveTowards(_candleGlow, candle ? 1f : 0f, Time.unscaledDeltaTime);
            _lampGlow = Mathf.MoveTowards(_lampGlow, lamps ? 1f : 0f, Time.unscaledDeltaTime);
            CandleFlame.Highlight = _candleGlow;

            if (_lampGlow > 0f && _lamps.Count == 0)
                foreach (var l in Object.FindObjectsByType<Light>())
                    if (l.name == "PoolLampSpot") _lamps.Add((l, l.intensity));
            if (_lamps.Count == 0) return;
            float breath = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f);
            foreach (var (l, b) in _lamps)
                if (l != null) l.intensity = b * (1f + 0.45f * (0.25f + 0.75f * breath) * _lampGlow); // never quite off: a weak glow at the low point
            UpdateBeams(_lampGlow * (0.25f + 0.75f * breath));
            if (_lampGlow <= 0f) _lamps.Clear(); // back to their own brightness
        }

        // ------------------------------------------------------------------ light beams under the table lamps

        private readonly List<GameObject> _beams = new List<GameObject>();
        private Material _beamMat;

        /// <summary>
        /// Soft warm beams from each shade down to the cloth (two nested cones, fading toward the table) — they make the
        /// lamps over the table read as "go here" from anywhere in the room. strength 0 hides them.
        /// </summary>
        private void UpdateBeams(float strength)
        {
            if (strength <= 0.001f)
            {
                foreach (var b in _beams) if (b != null) Destroy(b);
                _beams.Clear();
                return;
            }

            if (_beams.Count == 0)
            {
                _beamMat ??= BeamMaterial();
                foreach (var (l, _) in _lamps)
                {
                    if (l == null) continue;
                    var top = l.transform.position;
                    float height = Mathf.Max(0.3f, top.y - 0.02f); // down to the cloth (table top ≈ 0)
                    foreach (var (r0, r1) in new[] { (0.15f, 0.45f) }) // one beam per lamp
                    {
                        var go = new GameObject("TutorialBeam");
                        go.transform.position = top;
                        go.AddComponent<MeshFilter>().sharedMesh = Cone(r0, r1, height);
                        var mr = go.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = _beamMat;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        _beams.Add(go);
                    }
                }
            }

            _beamMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.62f, 0.14f * strength));
        }

        /// <summary>An open cone hanging down from the origin: radius r0 at the top, r1 at the bottom; UV v — 1 at the top, 0 at the bottom.</summary>
        private static Mesh Cone(float r0, float r1, float height)
        {
            const int n = 24;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(dir * r0);
                v.Add(dir * r1 + Vector3.down * height);
                uv.Add(new Vector2(i / (float)n, 1f));
                uv.Add(new Vector2(i / (float)n, 0f));
            }

            for (int i = 0; i < n; i++)
            {
                int a = i * 2;
                t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }

            var m = new Mesh { name = "TutorialBeam" };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            return m;
        }

        /// <summary>Additive, double-sided, no depth write; a texture that fades from the shade down to nothing.</summary>
        private static Material BeamMaterial()
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "TutorialBeam" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 2f); // additive
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "BeamFade" };
            var px = new Color[4 * 64];
            for (int y = 0; y < 64; y++)
            {
                float k = y / 63f; // 0 bottom … 1 top
                float a = Mathf.SmoothStep(0f, 1f, k) * (1f - Mathf.SmoothStep(0.92f, 1f, k) * 0.6f);
                for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color(1f, 1f, 1f, a);
            }

            tex.SetPixels(px);
            tex.Apply();
            m.SetTexture("_BaseMap", tex);
            return m;
        }
    }
}
