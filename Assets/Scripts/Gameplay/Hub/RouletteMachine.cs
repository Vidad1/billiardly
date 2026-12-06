using PocketHex.Audio;
using System;
using System.Collections;
using System.Collections.Generic;
using PocketHex.App;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Roulette in the room. On the near edge of the table — a console: a screen with the bet, «−» on the left, «+» on the right (step $10).
    /// On the betting fields — red, black and green buttons: press one — the bet is taken, the wheel spins,
    /// the ball runs around and drops into a sector. Payout: red/black ×2, green ×36.
    /// The wheel and the ball are the RouletteWheel / RouletteBall objects from the room model.
    /// Online, with someone else by the roulette, the first bet opens a round: the wheel waits <see cref="BetWindowSeconds"/> so friends can bet on the same spin,
    /// then one spin, one number for everyone, each paid for their own bet. One bet per player per spin (one color).
    /// </summary>
    public sealed class RouletteMachine : MonoBehaviour
    {
        // the ball always stays above the colored sectors (the sector ring is at radius 0.17…0.26 from the wheel axis)
        private const float TrackRadius = 0.245f, PocketRadius = 0.215f;
        private const float TrackHeight = 0.042f, PocketHeight = 0.037f;

        private Transform _wheel, _ball;
        private TextMesh _screen;
        private int _bet = RouletteRules.MinBet;
        private bool _spinning;
        private float _messageUntil;
        private string _message;
        private readonly System.Random _rng = new System.Random();
        private int _forced = -1;

        /// <summary>Online: how long after the first bet the others can still join the same spin.</summary>
        public const float BetWindowSeconds = 2f;

        /// <summary>Online room (set by HubController): a bet opens a round with a countdown instead of spinning at once.</summary>
        public Func<bool> IsOnline { get; set; } = () => false;

        /// <summary>How many other players stand by the roulette (set by HubController): nobody — no point waiting, the wheel spins at once.</summary>
        public Func<int> OthersNear { get; set; } = () => 0;

        /// <summary>The player at this computer stands by the roulette (set by HubController).</summary>
        public Func<bool> MeNear { get; set; } = () => true;

        /// <summary>Players closer than this to the betting fields count as «by the roulette».</summary>
        public const float NearDistance = 2f;

        /// <summary>The three bet buttons (with their stands) sit a bit to the right of the betting fields (for the player — −X).</summary>
        private static readonly Vector3 ButtonShift = new Vector3(-0.06f, 0f, 0f);

        // a bet button stays pressed down from our bet until the spin ends
        private const float PressDepth = 0.022f;
        private readonly Dictionary<RouletteColor, Transform> _buttons = new Dictionary<RouletteColor, Transform>();
        private Transform _pressed;

        private sealed class RoundBet
        {
            public string Who; // null — the player at this computer
            public RouletteColor Color;
            public int Amount;
        }

        // the open round (online): bets taken, the number, when the wheel starts
        private bool _roundOpen;
        private float _roundStart;
        private int _roundNumber;
        private readonly List<RoundBet> _roundBets = new List<RoundBet>();

        /// <summary>A message for the player (not enough money, a friend's bet).</summary>
        public event Action<string, Color> Announce;

        /// <summary>The spin's results, one line per player (ours first): won — green, lost — red.</summary>
        public event Action<(string text, Color color)[]> AnnounceLines;

        /// <summary>
        /// The player at this computer bet: color, bet, number drawn, joins (true — into a round already open, the number is
        /// just the round's; false — opens a round, the number counts). Online — broadcast to the others.
        /// </summary>
        public event Action<RouletteColor, int, int, bool> Spun;

        /// <summary>The player at this computer changed the bet (sent at most twice a second — online the others see it on their screen).</summary>
        public event Action<int> BetChanged;

        private bool _betDirty;
        private float _nextBetSend;
        private string _remoteBet;
        private float _remoteBetUntil;

        /// <summary>Someone else in the room changed their bet: their name and amount on the screen for a few seconds.</summary>
        public void ShowRemoteBet(string who, int amount)
        {
            if (_spinning) return;
            _remoteBet = $"{who}: ${amount:N0}";
            _remoteBetUntil = Time.time + 3f;
            UpdateScreen();
        }

        /// <summary>The wheel is spinning now (our own or someone else's spin).</summary>
        public bool Busy => _spinning;

        /// <summary>The biggest bet the network carries.</summary>
        public const int MaxNetBet = 0x7FFFFF;

        /// <summary>
        /// Pack a bet into one number for the network: 2 bits of color, 6 bits of number, 23 bits of the bet (up to 8 388 607),
        /// the top bit — «joins a round already open».
        /// </summary>
        public static int PackSpin(RouletteColor color, int number, int amount, bool joins = false) =>
            ((int)color & 3) | ((number & 63) << 2) | (Mathf.Clamp(amount, 0, MaxNetBet) << 8) | (joins ? int.MinValue : 0);

        public static (RouletteColor color, int number, int amount) UnpackSpin(int packed) =>
            ((RouletteColor)(packed & 3), (packed >> 2) & 63, (packed >> 8) & MaxNetBet);

        public static bool Joins(int packed) => packed < 0;

        /// <summary>
        /// Someone else's bet (online room). A round is open — their bet joins it; none — theirs opens one (with their number).
        /// The wheel already spinning — too late for this spin: only a "who won how much" message on their number.
        /// Money doesn't change here — only messages about them.
        /// </summary>
        public void PlayRemote(string who, RouletteColor color, int amount, int number, bool joins = false)
        {
            if (_spinning || _wheel == null)
            {
                int win = RouletteRules.Payout(color, amount, number);
                AnnounceLines?.Invoke(new[] { (ResultText(who, color, amount, win), ResultColor(win)) });
                return;
            }

            if (!_roundOpen) OpenRound(number, MeNear() ? BetWindowSeconds : 0f); // nobody here to join — the wheel goes at once
            else if (!joins) _roundNumber = RouletteRules.Combine(_roundNumber, number);
            _roundBets.Add(new RoundBet { Who = who, Color = color, Amount = amount });
            Announce?.Invoke(Loc.F("{0} bets ${1:N0} on {2}", who, amount, RouletteRules.ColorName(color)), new Color(1f, 0.85f, 0.35f));
        }

        /// <summary>Has the player at this computer (who = null) already bet in the open round?</summary>
        private bool HasBet(string who)
        {
            foreach (var b in _roundBets)
                if (b.Who == who) return true;
            return false;
        }

        private float SecondsLeft => Mathf.Max(0f, _roundStart - Time.time);

        private void OpenRound(int number, float window = BetWindowSeconds)
        {
            _roundOpen = true;
            _roundStart = Time.time + window;
            _roundNumber = number;
            _roundBets.Clear();
        }

        private static Color ResultColor(int win) => win > 0 ? PocketHex.UI.Gui.GoodText : PocketHex.UI.Gui.BadText;

        /// <summary>Someone else's result: «Bob won $40 on RED!» / «Alex lost $30 on BLACK».</summary>
        private static string ResultText(string who, RouletteColor color, int amount, int win)
        {
            string c = RouletteRules.ColorName(color);
            return win > 0 ? Loc.F("{0} won ${1:N0} on {2}!", who, win, c) : Loc.F("{0} lost ${1:N0} on {2}", who, amount, c);
        }

        public bool Spinning => _spinning;
        public int Bet => _bet;

        public void Build(Transform wheel, Transform ball)
        {
            _wheel = wheel;
            _ball = ball;
            foreach (var c in new Component[] { wheel != null ? wheel.GetComponent<Collider>() : null, ball != null ? ball.GetComponent<Collider>() : null })
                if (c != null) Destroy(c);

            // console: body, a screen on top, «−», «+»; under the screen — quick +$100 / +$300 / +$500
            var baseConsole = HubLayout.RouletteConsole;
            Box("RouletteConsole", baseConsole + new Vector3(0f, 0.045f, 0f), new Vector3(0.62f, 0.22f, 0.06f), new Color(0.23f, 0.15f, 0.11f), null);
            var console = baseConsole + new Vector3(0f, 0.09f, 0f); // top row
            var quickRow = baseConsole + new Vector3(0f, -0.015f, 0f);
            for (int i = 0; i < RouletteRules.QuickAdds.Count; i++)
            {
                int add = RouletteRules.QuickAdds[i];
                float x = 0.19f - i * 0.19f; // left to right for the player (who looks toward −Z): +X is on the left
                // the same light keys as «−» and «+»
                var quick = Box($"RouletteAdd{add}", quickRow + new Vector3(x, 0f, 0.035f), new Vector3(0.15f, 0.07f, 0.03f), new Color(0.8f, 0.78f, 0.72f), Loc.F("Bet +${0}", add));
                Label(quickRow + new Vector3(x, 0.003f, 0.052f), add.ToString(), 0.0105f, new Color(0.15f, 0.12f, 0.12f));
                quick.OnUse = () => AddToBet(add);
            }
            Box("RouletteScreen", console + new Vector3(0f, 0.005f, 0.031f), new Vector3(0.26f, 0.085f, 0.004f), new Color(0.06f, 0.08f, 0.07f), null);
            _screen = Label(console + new Vector3(0f, 0.005f, 0.035f), "$10", 0.011f, new Color(0.45f, 1f, 0.55f));

            // the player looks toward −Z, so "left" for them is +X
            var minus = Box("RouletteMinus", console + new Vector3(0.225f, 0.005f, 0.035f), new Vector3(0.09f, 0.08f, 0.03f), new Color(0.8f, 0.78f, 0.72f), Loc.T("Bet −$10"));
            Label(console + new Vector3(0.225f, 0.008f, 0.052f), "−", 0.016f, new Color(0.15f, 0.12f, 0.12f));
            minus.OnUse = () => ChangeBet(-1);
            // red dome button on the table, right of the console (for the player — −X): reset the bet to the minimum ($10)
            DomeButton(HubLayout.BetRed + new Vector3(-0.36f, 0.004f, 0f)); // in the free felt strip next to the red field
            var plus = Box("RoulettePlus", console + new Vector3(-0.225f, 0.005f, 0.035f), new Vector3(0.09f, 0.08f, 0.03f), new Color(0.8f, 0.78f, 0.72f), Loc.T("Bet +$10"));
            Label(console + new Vector3(-0.225f, 0.008f, 0.052f), "+", 0.016f, new Color(0.15f, 0.12f, 0.12f));
            plus.OnUse = () => ChangeBet(+1);

            // color buttons on the betting fields
            ColorButton(HubLayout.BetRed, new Color(0.85f, 0.2f, 0.18f), RouletteColor.Red);
            ColorButton(HubLayout.BetBlack, new Color(0.16f, 0.15f, 0.18f), RouletteColor.Black);
            ColorButton(HubLayout.BetGreen, new Color(0.2f, 0.62f, 0.36f), RouletteColor.Green);
            UpdateScreen();
        }

        /// <summary>A big round red dome with a white cross on a dark base, lying on the table: resets the bet to the minimum.</summary>
        private void DomeButton(Vector3 tableSpot)
        {
            Box("RouletteResetBase", tableSpot + new Vector3(0f, 0.007f, 0f), new Vector3(0.125f, 0.007f, 0.125f), new Color(0.12f, 0.1f, 0.1f), null, PrimitiveType.Cylinder);
            var dome = Box("RouletteReset", tableSpot + new Vector3(0f, 0.014f, 0f), new Vector3(0.105f, 0.07f, 0.105f), new Color(0.88f, 0.16f, 0.14f),
                Loc.F("Reset bet to ${0}", RouletteRules.MinBet), PrimitiveType.Sphere);
            dome.OnUse = ResetBet;
            // the white cross is painted on the dome: the sphere's UVs are projected from above, the texture has a red field with a white X
            var filter = dome.GetComponent<MeshFilter>();
            var mesh = Instantiate(filter.sharedMesh);
            var verts = mesh.vertices;
            var uv = new Vector2[verts.Length];
            for (int i = 0; i < verts.Length; i++) uv[i] = new Vector2(verts[i].x + 0.5f, verts[i].z + 0.5f);
            mesh.uv = uv;
            filter.sharedMesh = mesh;
            var mat = dome.GetComponent<MeshRenderer>().material;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", CrossTexture(new Color(0.88f, 0.16f, 0.14f)));
        }

        /// <summary>Red with a white X in the middle (seen from above the dome), soft edges.</summary>
        private static Texture2D CrossTexture(Color red)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "ResetCross" };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Min(Mathf.Abs(u - v), Mathf.Abs(u + v)) / 1.41421f; // distance to the diagonals
                float len = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                float k = Mathf.Clamp01((0.05f - d) / 0.01f) * Mathf.Clamp01((0.27f - len) / 0.015f);
                tex.SetPixel(x, y, Color.Lerp(red, Color.white, k));
            }

            tex.Apply();
            return tex;
        }

        private void ColorButton(Vector3 field, Color color, RouletteColor bet)
        {
            field += ButtonShift;
            var b = Box($"RouletteBet{bet}", field + new Vector3(0f, 0.02f, 0f), new Vector3(0.13f, 0.035f, 0.13f), color, Loc.F("Bet on {0}", RouletteRules.ColorName(bet)));
            Box($"RouletteBet{bet}Rim", field + new Vector3(0f, 0.004f, 0f), new Vector3(0.16f, 0.008f, 0.16f), new Color(0.85f, 0.7f, 0.35f), null);
            b.OnUse = () => Spin(bet);
            b.Enabled = () => !_spinning && _pressed == null;
            _buttons[bet] = b.transform;
        }

        /// <summary>Our bet is taken: its button goes down and stays there until the spin ends.</summary>
        private void Press(RouletteColor bet)
        {
            Release();
            if (!_buttons.TryGetValue(bet, out var t) || t == null) return;
            t.position += Vector3.down * PressDepth;
            _pressed = t;
        }

        private void Release()
        {
            if (_pressed != null) _pressed.position += Vector3.up * PressDepth;
            _pressed = null;
        }

        private Interactable Box(string name, Vector3 center, Vector3 size, Color color, string prompt, PrimitiveType shape = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            r.material.SetColor("_BaseColor", color);
            r.material.SetFloat("_Smoothness", 0.5f);
            if (prompt == null)
            {
                // the console body and screen: solid only for thrown bottles (they break on it), not for players or the crosshair
                go.layer = BarBottles.BottleOnlyLayer;
                BarBottles.SetupLayers();
                return null;
            }

            // button: the trigger is a bit bigger than the button itself — easier to aim at
            var col = go.GetComponent<Collider>();
            col.isTrigger = true;
            if (col is BoxCollider box) box.size = Vector3.one * 1.3f;
            else if (col is SphereCollider sphere) sphere.radius = 0.65f;
            var it = go.AddComponent<Interactable>();
            it.Prompt = prompt;
            it.MaxDistance = 2.2f;
            it.Highlight = new Renderer[] { r };
            return it;
        }

        /// <summary>A label on the console (TextMesh), turned toward the player (+Z).</summary>
        private TextMesh Label(Vector3 pos, string text, float size, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            go.GetComponent<MeshRenderer>().sharedMaterial = LabelMaterial(tm.font);
            return tm;
        }

        private static Material _labelMat;

        /// <summary>
        /// Our own world-text shader (Resources/Shaders/WorldText): a real depth test (the GUI text shader's one is a global
        /// the UI changes — the digits showed through players), the scene fog (the Fog card) and correct colors.
        /// The font's atlas is rebuilt when it needs new characters (another texture!) — then the material takes the new one,
        /// otherwise the labels went blank.
        /// </summary>
        private static Material LabelMaterial(Font font)
        {
            if (_labelMat != null) return _labelMat;
            var shader = Shader.Find("PocketHex/WorldText");
            _labelMat = shader != null ? new Material(shader) : new Material(font.material);
            _labelMat.name = "RouletteLabel";
            _labelMat.mainTexture = font.material.mainTexture;
            _labelFont = font;
            Font.textureRebuilt -= OnFontRebuilt;
            Font.textureRebuilt += OnFontRebuilt;
            return _labelMat;
        }

        private static Font _labelFont;

        private static void OnFontRebuilt(Font font)
        {
            if (font == _labelFont && _labelMat != null) _labelMat.mainTexture = font.material.mainTexture;
        }

        /// <summary>Any bet button: the result (or a friend's bet) on the screen gives way to our bet at once; the others get the new amount.</summary>
        private void ClearMessage()
        {
            _messageUntil = 0f;
            _remoteBetUntil = 0f;
            _betDirty = true;
        }

        private void ChangeBet(int dir)
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            ClearMessage();
            _bet = RouletteRules.StepBet(_bet, dir, ProfileStore.Current.money);
            UpdateScreen();
        }

        private void ResetBet()
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            ClearMessage();
            _bet = RouletteRules.MinBet;
            UpdateScreen();
        }

        private void AddToBet(int amount)
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            ClearMessage();
            _bet = RouletteRules.AddBet(_bet, amount, ProfileStore.Current.money);
            UpdateScreen();
        }

        private void UpdateScreen()
        {
            if (_screen == null) return;
            if (_roundOpen)
            {
                // the round is open: the countdown (just the seconds), everyone can still bet
                SetScreen(Mathf.CeilToInt(SecondsLeft).ToString());
                _screen.color = new Color(1f, 0.85f, 0.35f);
                return;
            }
            bool result = Time.time < _messageUntil;
            bool remote = !result && Time.time < _remoteBetUntil;
            SetScreen(result ? _message : remote ? _remoteBet : $"${_bet:N0}");
            _screen.color = remote ? new Color(1f, 0.85f, 0.35f) // a friend's bet — yellow
                : result && _message.StartsWith("-") ? new Color(1f, 0.45f, 0.4f) : new Color(0.45f, 1f, 0.55f);
        }

        /// <summary>Text on the console screen: a long one is smaller so it fits.</summary>
        private void SetScreen(string text)
        {
            if (_screen.text == text) return;
            _screen.text = text;
            _screen.characterSize = 0.011f * Mathf.Min(1f, 4.5f / Mathf.Max(1, text.Length));
        }

        private void Update()
        {
            if (_roundOpen && !_spinning && Time.time >= _roundStart)
            {
                _roundOpen = false;
                StartCoroutine(SpinRoutine(_roundNumber, new List<RoundBet>(_roundBets)));
                _roundBets.Clear();
            }
            if (!_spinning) UpdateScreen();
            if (_betDirty && Time.time >= _nextBetSend)
            {
                _betDirty = false;
                _nextBetSend = Time.time + 0.5f;
                BetChanged?.Invoke(_bet);
            }
        }

        private void Spin(RouletteColor bet)
        {
            if (_spinning) return;
            if (_roundOpen && HasBet(null))
            {
                // one bet per spin: not a second one, and not on another color
                Announce?.Invoke(Loc.T("One bet per spin — wait for the wheel"), new Color(1f, 0.5f, 0.4f));
                Sfx.Play(SoundId.Denied);
                return;
            }

            var profile = ProfileStore.Current;
            if (!profile.TrySpend(_bet))
            {
                Announce?.Invoke(Loc.T("Not enough money"), new Color(1f, 0.5f, 0.4f));
                Sfx.Play(SoundId.Denied);
                return;
            }

            ProfileStore.Save();
            Press(bet);
            int amount = Mathf.Min(_bet, MaxNetBet);
            var mine = new RoundBet { Who = null, Color = bet, Amount = _bet };
            if (_roundOpen)
            {
                // a round is open (a friend's bet or our own): this bet joins the same spin
                _roundBets.Add(mine);
                Spun?.Invoke(bet, amount, _roundNumber, true);
                return;
            }

            int number = _forced >= 0 ? _forced : RouletteRules.Spin(_rng);
            _forced = -1;
            Spun?.Invoke(bet, amount, number, false); // online — the others see the bet and can join the same spin
            if (IsOnline() && OthersNear() > 0)
            {
                // someone else is by the roulette: a short countdown so they can bet on the same spin
                OpenRound(number);
                _roundBets.Add(mine);
                UpdateScreen();
                return;
            }
            StartCoroutine(SpinRoutine(number, new List<RoundBet> { mine }));
        }

        /// <summary>One spin for all the bets of the round: ours change money, the others' — only messages.</summary>
        private IEnumerator SpinRoutine(int number, List<RoundBet> bets)
        {
            _spinning = true;
            if (bets.Count == 1 && bets[0].Who != null)
            {
                // only someone else's bet: their bet and color on the screen while the wheel turns
                SetScreen($"${bets[0].Amount:N0} {RouletteRules.ColorName(bets[0].Color)}");
                _screen.color = new Color(1f, 0.85f, 0.35f);
            }
            else SetScreen("...");
            int sector = RouletteRules.SectorOf(number);
            var center = _wheel.position;
            const float total = 6.5f, freeTime = 3.2f, dropTime = 1.8f;
            Sfx.Play(SoundId.RouletteRoll, _wheel != null ? _wheel.position : (Vector3?)null);
            bool settleSound = false;
            float wheelSpeed = 260f + (float)_rng.NextDouble() * 100f;  // deg/s, the wheel turns clockwise (top view)
            float ballSpeed = 520f + (float)_rng.NextDouble() * 100f;   // deg/s, the ball turns the other way
            float wheel = 0f;                                          // how far the wheel has turned
            float ball = (float)_rng.NextDouble() * 360f;               // ball angle (as in Quaternion.Euler(0, angle, 0))
            float rel0 = 0f, relTarget = 0f;
            bool dropping = false;

            // sector angle in wheel axes (in Blender sector i is at angle 2π(i+½)/37 from the X axis; on import x → −x, y → −z)
            float a = 2f * Mathf.PI * (sector + 0.5f) / RouletteRules.WheelOrder.Count;
            var sectorLocal = new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a));

            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                float k = 1f - t / total;
                float dw = wheelSpeed * k * k * Time.deltaTime;
                _wheel.Rotate(Vector3.up, dw, Space.World);
                wheel += dw;
                if (_ball == null) { yield return null; continue; }

                float radius, height;
                if (t < freeTime)
                {
                    // the ball runs around above the sectors, slowing down gradually
                    ball -= ballSpeed * (1f - 0.55f * t / freeTime) * Time.deltaTime;
                    radius = TrackRadius;
                    height = TrackHeight;
                }
                else
                {
                    var targetWorld = _wheel.TransformDirection(sectorLocal);
                    float targetAngle = Mathf.Atan2(targetWorld.x, targetWorld.z) * Mathf.Rad2Deg; // where the target sector is now
                    if (!dropping)
                    {
                        // from here the ball angle is relative to the wheel: the target is fixed, the ball catches up with it "backwards"
                        dropping = true;
                        rel0 = ball - wheel;
                        float relSector = targetAngle - wheel;
                        relTarget = rel0 - Mathf.Repeat(rel0 - relSector, 360f);
                        if (rel0 - relTarget < 120f) relTarget -= 360f; // one more lap if the sector is very close
                    }

                    if (!settleSound)
                    {
                        settleSound = true; // the ball leaves the track and bounces over the pockets
                        Sfx.Play(SoundId.RouletteSettle, _wheel != null ? _wheel.position : (Vector3?)null);
                    }

                    float s = Mathf.Clamp01((t - freeTime) / dropTime);
                    float ease = 1f - Mathf.Pow(1f - s, 3f);
                    ball = wheel + Mathf.Lerp(rel0, relTarget, ease);
                    float bounce = Mathf.Abs(Mathf.Sin(s * Mathf.PI * 3f)) * (1f - s) * 0.012f;
                    radius = Mathf.Lerp(TrackRadius, PocketRadius, ease);
                    height = Mathf.Lerp(TrackHeight, PocketHeight, ease) + bounce;
                }

                _ball.position = center + Quaternion.Euler(0f, ball, 0f) * Vector3.forward * radius + Vector3.up * height;
                yield return null;
            }

            // no pocket number: only how much was won or lost; our own bets first (the screen shows our total)
            int myWin = 0, myBet = 0, myCount = 0;
            bool mine = false;
            var lines = new List<(string, Color)>();
            foreach (var b in bets)
            {
                int win = RouletteRules.Payout(b.Color, b.Amount, number);
                if (b.Who == null) { mine = true; myWin += win; myBet += b.Amount; myCount++; }
                else lines.Add((ResultText(b.Who, b.Color, b.Amount, win), ResultColor(win)));
            }

            string screen;
            if (mine)
            {
                if (myWin > 0)
                {
                    ProfileStore.Current.Add(myWin);
                    ProfileStore.Save();
                }
                int net = myWin - myBet; // several bets on one spin: the net result
                bool up = myWin > 0;
                lines.Insert(0, (up ? Loc.F("You won ${0:N0}!", myWin) : Loc.F("You lost ${0:N0}", myBet), ResultColor(myWin)));
                Sfx.Play(up ? SoundId.Coins : SoundId.Lose);
                screen = up ? $"+${myWin:N0}" : $"-${myBet:N0}";
                if (myCount > 1) screen = net >= 0 ? $"+${net:N0}" : $"-${-net:N0}";
            }
            else
            {
                var b = bets[0];
                int win = RouletteRules.Payout(b.Color, b.Amount, number);
                Sfx.Play(win > 0 ? SoundId.Coins : SoundId.Lose, _wheel != null ? _wheel.position : (Vector3?)null);
                screen = win > 0 ? $"+${win:N0}" : $"-${b.Amount:N0}";
            }

            if (lines.Count > 0) AnnounceLines?.Invoke(lines.ToArray());
            _message = screen;
            _messageUntil = Time.time + 2f;
            _bet = Mathf.Min(_bet, Mathf.Max(RouletteRules.MinBet, ProfileStore.Current.money - ProfileStore.Current.money % RouletteRules.BetStep));
            _spinning = false;
            Release();
            UpdateScreen();
        }

        // ------------------------------------------------------------------ debug

        public static string DebugSpin(string color)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "no roulette";
            if (!Enum.TryParse<RouletteColor>(color, true, out var c)) return "color: Red / Black / Green";
            int before = ProfileStore.Current.money;
            m.Spin(c);
            return $"bet ${m._bet} on {c}, was ${before}, now ${ProfileStore.Current.money}";
        }

        /// <summary>Debug: the next spin will land on this number.</summary>
        public static string DebugForce(string number)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "no roulette";
            m._forced = int.Parse(number);
            return $"next number {m._forced}";
        }

        public static string DebugBet(string dir)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "no roulette";
            if (dir == "c") m.ResetBet(); // red «C» button
            else m.ChangeBet(dir == "-" ? -1 : 1);
            return $"bet ${m._bet}";
        }
    }
}
