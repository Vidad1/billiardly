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
        public const float PocketScale = 1.3f;

        private enum Step
        {
            Welcome, GoToMirror, Customizing, GoToTable,
            Draft, BuffWindow, Walk, Height, View, CardsInfo, Shoot, Rolling,
            OpponentDebuff, OpponentShot, FreePlay, Done,
        }

        private Step _step = Step.Welcome;
        private GameManager _game;
        private float _stepStarted;

        // what the steps watch
        private float _seatAtStart, _heightAtStart, _heightHeld, _infoHeld;
        private bool _sawOverview, _potted, _debuffLesson;
        private int _scoreBefore;
        private GameObject _arrow;

        public void Init(GameManager game)
        {
            _game = game;
            Active = this;
            BuildArrow();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        // ------------------------------------------------------------------ what is allowed now

        /// <summary>The pool table can be joined only after the character is made.</summary>
        public bool TableUnlocked => _step >= Step.GoToTable;

        public bool AllowWalk => _step >= Step.Walk;
        public bool AllowHeight => _step >= Step.Height;
        public bool AllowView => _step >= Step.View;
        public bool AllowCardsInfo => _step >= Step.CardsInfo;
        public bool AllowShot => _step >= Step.Shoot && _step != Step.Done; // the end screen: no more shots

        /// <summary>The cards the player is offered in the draft: one buff and one debuff each time, so both kinds get tried.</summary>
        public List<CardId> ScriptedOffer(PlayerId player)
        {
            if (_game.LocalPlayer == null || player != _game.LocalPlayer.Id) return null;
            var hand = _game.Cards.Cards.Hand(player);
            bool hasDebuff = hand.Any(c => CardCatalog.Get(c).Kind == CardKind.Debuff);
            bool hasBuff = hand.Any(c => CardCatalog.Get(c).Kind == CardKind.Buff);
            switch (hand.Count)
            {
                case 0: return new List<CardId> { CardId.Trajectory, CardId.WeakArm };
                case 1: return new List<CardId> { CardId.LongSight, CardId.BrickWall };
                default:
                    if (!hasDebuff) return new List<CardId> { CardId.WeakArm, CardId.BrickWall };       // the debuff lesson needs one
                    if (!hasBuff) return new List<CardId> { CardId.Trajectory, CardId.LongSight };       // (no clocks here: Extra Time is useless)
                    return new List<CardId> { CardId.SafetyNet, CardId.Fog };
            }
        }

        /// <summary>The coach's shot: a soft tap into open space — it never pots (the tutorial is about the player).</summary>
        public static BotShot MissShot(TablePhysics table)
        {
            var cue = table.ToTable(table.CueBall.transform.position);
            float r = table.Table.ballRadius;
            float bestAngle = 0f, bestClear = float.MinValue;
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float clear = 10f;
                foreach (var b in table.Balls)
                {
                    if (b.IsCueBall || b.Pocketed) continue;
                    var p = table.ToTable(b.transform.position) - cue;
                    float along = Vector2.Dot(p, dir);
                    if (along < 0f || along > 0.7f) continue;
                    clear = Mathf.Min(clear, Mathf.Abs(p.x * dir.y - p.y * dir.x) - 2f * r);
                }

                if (clear > bestClear) { bestClear = clear; bestAngle = a; }
            }

            return new BotShot { Angle = bestAngle, Power = 0.14f };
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
                case Step.CardsInfo: _infoHeld = 0f; break;
            }

            if (next != Step.Rolling && next != Step.OpponentShot) PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            bool space = (kb != null && kb.spaceKey.wasPressedThisFrame || _debugSpace) && !GameManager.Paused && !SettingsPanel.IsOpen;
            if (_step != Step.Done) _debugSpace = false; // the end screen reads it in LateUpdate
            var hub = _game.Hub;
            var match = _game.Match;
            var me = _game.LocalPlayer;
            UpdateArrow();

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
            if (_game.Table.ShotInProgress == false && me.Score > _scoreBefore && _scoreBefore >= 0) _potted = true;

            switch (_step)
            {
                case Step.Draft:
                case Step.BuffWindow:
                    if (myTurn && myWindowStep && cards.WindowStep == CardKind.Buff) Go(Step.BuffWindow);
                    else if (myTurn && _game.AimingNow) Go(Step.Walk);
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
                    else if (_sawOverview) Go(Step.CardsInfo);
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
            if (_potted && _debuffLesson && myTurn && _game.AimingNow && _step >= Step.Rolling) Go(Step.Done);
        }

        private void LateUpdate()
        {
            if (_step != Step.Done) return;
            var kb = Keyboard.current;
            if ((kb != null && kb.spaceKey.wasPressedThisFrame || _debugSpace) && Time.unscaledTime - _stepStarted > 0.5f)
            {
                _debugSpace = false;
                PlayerPrefs.SetInt("BL_TutorialDone", 1);
                GameSession.GoToMenu();
            }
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
                    return new Hint("Welcome to the club! Before your first game, let's make your character.", null, ("SPACE", "Continue"));
                case Step.GoToMirror:
                    return new Hint("Walk up to the mirror and customize your look.", null,
                        ($"{K(Control.MoveForward)}{K(Control.MoveLeft)}{K(Control.MoveBack)}{K(Control.MoveRight)}", "Walk"), (K(Control.Interact), "Customize"));
                case Step.Customizing:
                    return null; // the customization window has its own keys at the bottom
                case Step.GoToTable:
                    return new Hint("Looking sharp! Now walk to the pool table to start a game.", null, (K(Control.Interact), "Join the game"));
                case Step.Draft:
                    if (cards == null || !cards.DraftOpen) return null;
                    return new Hint("Pick your cards. BUFFS (green) help you, DEBUFFS (red) slow down your opponent.", selected,
                        ($"{K(Control.WalkLeft)} / {K(Control.WalkRight)}", "Choose"), (K(Control.CardPlay), "Take"));
                case Step.BuffWindow:
                    return new Hint("Your turn starts with a card window. Play a buff on yourself — or skip it.", selected,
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
                    return new Hint("Hold to see the cards active on every player.", null, (K(Control.CardsInfo), "Hold — cards in play"));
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
                    return _potted
                        ? new Hint("Nice shot! While you keep potting, you keep shooting.", null)
                        : new Hint("Pot a ball to finish the tutorial. The pockets are a little wider here.", null, ("HOLD LMB", "Power"));
                case Step.Done:
                    return new Hint("Tutorial complete! You know the basics — now go and win some matches.", null, ("SPACE", "Main menu"));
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
            var hint = Current();
            if (hint == null) return;
            Gui.Begin();
            GUI.depth = -40;
            var h = hint.Value;

            const int textSize = 18, noteSize = 15;
            // as wide as it needs (one line where it fits), 520…880
            float keysW = h.Keys.Sum(k => Mathf.Max(34f, Gui.MeasureText(k.keys, 15) + 20f) + 8f + Gui.MeasureText(k.what, 15) + 22f);
            float width = Mathf.Clamp(Mathf.Max(Mathf.Max(Gui.MeasureText(h.Text, textSize), h.Note != null ? Gui.MeasureText(h.Note, noteSize) : 0f), keysW) + 70f, 520f, 880f);
            bool done = _step == Step.Done;
            // at the bottom, over the controls line (hidden in the tutorial); while a card window is open the hand is down there — at the top then
            bool top = _game.Cards != null && _game.Cards.WindowOpen;
            // at the table the hand of cards is at the bottom right — the hint keeps to the left then
            bool atTable = _game.Match != null && !done && !top && !(_game.Cards != null && _game.Cards.DraftOpen);
            if (atTable) width = Mathf.Min(width, Gui.Width - 600f);
            var lines = Wrap(h.Text, textSize, width - 60f);
            var noteLines = h.Note != null ? Wrap(h.Note, noteSize, width - 60f) : new List<string>();
            float textH = lines.Count * 26f, noteH = noteLines.Count * 21f + (noteLines.Count > 0 ? 4f : 0f), keysH = h.Keys.Length > 0 ? 40f : 0f;
            float height = 16f + textH + noteH + keysH + 14f;
            float ry = done ? (Gui.Height - height) / 2f : top ? 150f : Gui.Height - height - 10f;
            float rx = atTable ? 16f : (Gui.Width - width) / 2f;
            var r = new Rect(rx, ry, width, height);
            if (done) Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.45f), 0f);
            Gui.Card(r, new Color(0.13f, 0.11f, 0.16f, 0.9f), 16f, 3f);
            // a small yellow badge: it's the tutorial talking
            Gui.Round(new Rect(r.x + 16, r.y + 16, 8, 22), new Color(1f, 0.82f, 0.3f), 4f);
            float y = r.y + 14f;
            foreach (var line in lines)
            {
                Gui.Text(new Rect(r.x + 34, y, r.width - 50, 26f), line, textSize, Color.white);
                y += 26f;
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
            float x = r.x + 34, ky = y + 8f;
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

        // ------------------------------------------------------------------ the arrow over the next goal

        private void BuildArrow()
        {
            _arrow = new GameObject("TutorialArrow");
            var mesh = new Mesh { name = "TutorialArrow" };
            const int n = 8;
            var v = new List<Vector3> { new Vector3(0f, -0.14f, 0f) }; // the tip, pointing down
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                v.Add(new Vector3(Mathf.Cos(a) * 0.09f, 0f, Mathf.Sin(a) * 0.09f));
            }

            v.Add(Vector3.zero);
            var t = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % n;
                t.AddRange(new[] { 0, a, b, n + 1, b, a });
            }

            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            _arrow.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = _arrow.AddComponent<MeshRenderer>();
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", new Color(1f, 0.8f, 0.2f));
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // a stick above the cone
            var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(stick.GetComponent<Collider>());
            stick.transform.SetParent(_arrow.transform, false);
            stick.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            stick.transform.localScale = new Vector3(0.07f, 0.09f, 0.07f);
            stick.GetComponent<Renderer>().sharedMaterial = m;
            stick.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void UpdateArrow()
        {
            if (_arrow == null) return;
            Vector3? target = _step switch
            {
                Step.Welcome or Step.GoToMirror => HubLayout.Mirror + HubLayout.MirrorFacing * 0.2f + Vector3.up * 0.62f,
                Step.GoToTable => _game.Hub != null && _game.Hub.Active ? new Vector3(0f, 0.85f, 0f) : (Vector3?)null,
                _ => null,
            };
            // it hides when you are close to the goal (otherwise it fills the screen)
            var cam = Camera.main;
            if (target.HasValue && cam != null && (cam.transform.position - target.Value).sqrMagnitude < 2.4f * 2.4f) target = null;
            _arrow.SetActive(target.HasValue);
            if (!target.HasValue) return;
            _arrow.transform.position = target.Value + Vector3.up * (Mathf.Sin(Time.time * 3f) * 0.05f);
            _arrow.transform.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
        }
    }
}
