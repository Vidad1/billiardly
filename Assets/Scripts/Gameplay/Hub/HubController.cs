using PocketHex.Audio;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Net;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The room before the match (hub). The player walks in first person (WASD + mouse), points the crosshair and presses E:
    ///  • the mirror by the coat stand — character and cue customization (bought with $);
    ///  • the roulette — «−» / «+» change the bet, the color buttons spin the wheel;
    ///  • the pool table — Ready: the bots walk up to the table, and the match starts.
    /// The bots walk around the room and sit on chairs meanwhile. Esc — release the cursor (menu).
    ///
    /// Online game: no bots, other people are shown as <see cref="RemotePlayer"/> (position, sitting, eating and beer),
    /// each with their own look from the profile. Top left — the room code and who is ready.
    /// </summary>
    public sealed class HubController : MonoBehaviour
    {
        private GameManager _game;
        private CharacterAvatar _prefab;
        private Camera _cam;
        private FirstPersonController _fp;
        private CustomizationPanel _panel;
        private RouletteMachine _roulette;
        private BarBottles _bottles;
        private readonly HashSet<Interactable> _chairs = new HashSet<Interactable>(); // with a bottle in the hand only these work
        private const string MsgBottle = "bl.bottle";
        private readonly Dictionary<PlayerId, Appearance> _looks = new Dictionary<PlayerId, Appearance>();
        private readonly List<(PlayerInfo player, CharacterAvatar avatar, BotWalker walker)> _bots = new List<(PlayerInfo, CharacterAvatar, BotWalker)>();
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private bool[] _seatTaken;
        private Interactable _hover;
        private bool _ready, _starting;
        private CharacterAvatar _self;        // the player's body — visible only in the mirror
        private Interactable _tableJoin;
        private Vector2 _tableHalf;
        private DiningTable _dining;
        private int _mySeat = -1;             // which dining chair the player sits on
        private bool _busyEating;
        private bool _settingsOpen;
        private int _settingsClosedFrame = -10;
        private readonly Dictionary<PlayerId, float> _startSeats = new Dictionary<PlayerId, float>();
        private float _readyTime;
        private bool _teamMode;          // offline: team mode is on (online it's in the lobby)
        private bool _lastLobbyTeamMode; // online: to notice the host switching it
        private (string text, Color color)[] _toast = System.Array.Empty<(string, Color)>();
        private float _toastUntil;

        // online room
        private NetSession _net;
        private readonly Dictionary<int, RemotePlayer> _remotes = new Dictionary<int, RemotePlayer>();
        private bool _remotesSynced;
        private bool Online => _net != null;

        public bool Active { get; private set; }

        /// <summary>A player's appearance (ours — from the profile, the others' — random).</summary>
        public Appearance AppearanceOf(PlayerInfo p) => _looks.TryGetValue(p.Id, out var a) ? a : new Appearance();

        public void Init(GameManager game, CharacterAvatar prefab, PlayerCue cuePrefab)
        {
            _game = game;
            _prefab = prefab;
            _net = GameSession.Instance != null && GameSession.Instance.Online && NetSession.IsOnline ? NetSession.Instance : null;
            _cam = Camera.main;
            Active = true;
            PocketHex.Audio.Music.Where = PocketHex.Audio.Music.Place.Room; // music in the room is quieter than in the menu
            _seatTaken = new bool[HubLayout.Seats.Length];

            var rng = new System.Random();
            var local = game.LocalPlayer;
            foreach (var p in game.Roster.Players)
                _looks[p.Id] = p == local ? ProfileStore.Current.look.Clone() : Appearance.Random(rng);

            // camera: in the hub the player drives it, TableCamera turns on for the match
            var tableCamera = _cam != null ? _cam.GetComponent<TableCamera>() : null;
            if (tableCamera != null) tableCamera.enabled = false;
            _cam.fieldOfView = GameSettings.FieldOfView;
            _cam.cullingMask &= ~(1 << MirrorReflection.SelfLayer);
            // the ceiling is always visible: the table camera may have hidden it (top view) before it was turned off
            _cam.cullingMask |= 1 << RoomLighting.OverheadLayer;

            var me = new GameObject("LocalPlayer");
            me.transform.position = HubLayout.Spawn;
            me.AddComponent<CharacterController>();
            _fp = me.AddComponent<FirstPersonController>();
            _fp.Init(_cam, HubLayout.SpawnYaw);
            _spawned.Add(me);

            // our own body: the camera doesn't render it (first-person view), the mirror does
            if (local != null)
            {
                _self = Instantiate(_prefab, me.transform);
                _self.name = "SelfBody";
                _self.transform.localPosition = Vector3.zero;
                _self.Apply(_looks[local.Id]);
                _self.SetLayer(MirrorReflection.SelfLayer);
            }

            // bots walk around; other people (hot-seat on one computer) just stand at the table
            int k = 0;
            foreach (var p in game.Roster.Players)
            {
                if (p == local) continue;
                var avatar = Instantiate(_prefab);
                avatar.name = "Character_" + p.DisplayName;
                avatar.Apply(_looks[p.Id]);
                _spawned.Add(avatar.gameObject);
                if (p.IsBot)
                {
                    var spot = HubLayout.Spots[(k * 3 + 1) % HubLayout.Spots.Length];
                    avatar.transform.SetPositionAndRotation(spot.pos, Quaternion.LookRotation(spot.look));
                    var walker = avatar.gameObject.AddComponent<BotWalker>();
                    walker.Init(this, avatar, 100 + k);
                    _bots.Add((p, avatar, walker));
                }
                else
                {
                    var (feet, look) = TableSpot(p);
                    avatar.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(look - feet));
                }

                var capsule = avatar.gameObject.AddComponent<CapsuleCollider>(); // so you can't walk through the bots
                capsule.center = new Vector3(0f, 0.9f, 0f);
                capsule.height = 1.8f;
                capsule.radius = 0.22f;
                k++;
            }

            if (!Online) _game.Roster.ClearTeams(); // back in the room — everyone for themselves until the host presses Z
            BuildInteractables(cuePrefab);
            // grid for the bots: the room with furniture and the table rails (bots walk around barrels, chairs, the counter…)
            HubNav.Build(new Vector2(-HubLayout.HalfX, -HubLayout.HalfY), new Vector2(HubLayout.HalfX, HubLayout.HalfY), HubLayout.FloorY);
            LockCursor(true);
            if (Tutorial.Active == null) Toast(Loc.T("Walk up to the pool table and look at it to join the game"), Color.white, 4f);

            if (Online)
            {
                _net.SetReady(false, -1f); // back in the room after a match — not ready again
                _lastLobbyTeamMode = _net.Lobby.teamMode;
                _net.LobbyChanged += SyncRemotes;
                _net.ActReceived += OnRemoteAct;
                _net.RegisterMessage(MsgBottle, OnBottleMessage);
                if (_game.Net != null) _game.Net.MatchStarting += OnOnlineMatchStart;
                SyncRemotes();
                if (_net.IsHost) Toast(Loc.T("Room created — press Esc to see the code for your friends"), new Color(1f, 0.85f, 0.35f), 6f);
                else if (_net.Me != null && _net.Me.spectator) Toast(Loc.T("A match is in progress — you'll play in the next one"), new Color(1f, 0.85f, 0.35f), 6f);
            }
        }

        /// <summary>The host started an online match: the full roster, looks and table spots — from the host.</summary>
        private void OnOnlineMatchStart(OnlineMatchStart start)
        {
            if (_starting || !Active) return;
            var roster = start.BuildRoster();
            _game.SetOnlineRoster(roster, start.seed, GameModes.FromInt(start.gameMode));
            foreach (var m in start.players)
            {
                var id = new PlayerId(m.slot);
                bool me = m.clientId == _net.LocalClientId;
                _looks[id] = me ? ProfileStore.Current.look.Clone() : m.look.Clone();
                if (me && _startSeats.ContainsKey(id)) continue; // our own spot — where Ready was pressed
                _startSeats[id] = m.startSeat >= 0f ? m.startSeat : SeatNear(_fp.transform.position, _startSeats.Values.ToList());
            }

            if (_mySeat >= 0) StandUp();
            StartCoroutine(StartMatch());
        }

        private void OnDestroy()
        {
            Music.Paused = false;
            HubNav.Clear();
            if (_net == null) return;
            _net.LobbyChanged -= SyncRemotes;
            _net.ActReceived -= OnRemoteAct;
            _net.UnregisterMessage(MsgBottle);
            if (_game != null && _game.Net != null) _game.Net.MatchStarting -= OnOnlineMatchStart;
        }

        // ------------------------------------------------------------------ other people (network)

        /// <summary>The room roster changed: create characters for newcomers, update looks, remove those who left.</summary>
        private void SyncRemotes()
        {
            if (!Online) return;
            var present = new HashSet<int>();
            foreach (var m in _net.Lobby.members)
            {
                if (m.clientId == _net.LocalClientId) continue;
                present.Add(m.slot);
                string lookJson = JsonUtility.ToJson(m.look);
                if (!_remotes.TryGetValue(m.slot, out var r))
                {
                    var avatar = Instantiate(_prefab);
                    avatar.name = "Remote_" + m.name;
                    avatar.Apply(m.look);
                    var capsule = avatar.gameObject.AddComponent<CapsuleCollider>(); // you can't walk through people
                    capsule.center = new Vector3(0f, 0.9f, 0f);
                    capsule.height = 1.8f;
                    capsule.radius = 0.22f;
                    r = avatar.gameObject.AddComponent<RemotePlayer>();
                    r.Init(avatar, m.slot);
                    r.LookJson = lookJson;
                    _remotes[m.slot] = r;
                    _spawned.Add(avatar.gameObject);
                    if (_remotesSynced) Toast(Loc.F("{0} joined the room", m.name), Color.white, 3f);
                }
                else if (r.LookJson != lookJson)
                {
                    r.LookJson = lookJson;
                    r.Avatar.Apply(m.look);
                    r.ResetBounds();
                }

                r.Name = m.name;
            }

            foreach (var slot in _remotes.Keys.Where(k => !present.Contains(k)).ToList())
            {
                var r = _remotes[slot];
                Toast(Loc.F("{0} left the room", r.Name), new Color(1f, 0.6f, 0.5f), 3f);
                _bottles?.RemoteDrop(slot);
                _spawned.Remove(r.gameObject);
                Destroy(r.gameObject);
                _remotes.Remove(slot);
            }

            _remotesSynced = true;
        }

        /// <summary>Within <see cref="RouletteMachine.NearDistance"/> of the betting fields (on the floor plane).</summary>
        private static bool NearRoulette(Vector3 pos)
        {
            var d = pos - HubLayout.BetBlack;
            d.y = 0f;
            return d.magnitude <= RouletteMachine.NearDistance;
        }

        private bool RemoteOn(int seat) => _remotes.Values.Any(r => r.Seat == seat);

        // ------------------------------------------------------------------ bottles over the network
        // bytes: kind (1 take, 2 drink, 3 throw), slot, bottle; a throw adds position, velocity and spin (3 floats each).
        // A client sends to the host; the host checks it (the sender's own slot, finite numbers, a sane speed), plays it and passes it on.

        private void SendBottle(byte kind, int bottle, Vector3 pos = default, Vector3 vel = default, Vector3 spin = default)
        {
            if (!Online || _net.Me == null) return;
            var data = PackBottle(kind, _net.Me.slot, bottle, pos, vel, spin);
            if (_net.IsHost) _net.SendToClients(MsgBottle, data);
            else _net.SendToHost(MsgBottle, data);
        }

        private static byte[] PackBottle(byte kind, int slot, int bottle, Vector3 pos, Vector3 vel, Vector3 spin)
        {
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms))
            {
                w.Write(kind);
                w.Write((byte)slot);
                w.Write((byte)bottle);
                if (kind == 3)
                    foreach (var v in new[] { pos, vel, spin }) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
            }

            return ms.ToArray();
        }

        private void OnBottleMessage(ulong sender, byte[] data)
        {
            if (_bottles == null) return;
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(data));
            byte kind = r.ReadByte();
            int slot = r.ReadByte(), bottle = r.ReadByte();
            Vector3 pos = default, vel = default, spin = default;
            if (kind == 3)
            {
                pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                vel = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                spin = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (!Finite(pos) || !Finite(vel) || !Finite(spin) || (pos - _fp.transform.position).sqrMagnitude > 400f) return;
                vel = Vector3.ClampMagnitude(vel, BarBottles.MaxThrowSpeed);
                spin = Vector3.ClampMagnitude(spin, 50f);
            }

            if (kind < 1 || kind > 3 || bottle >= _bottles.Count) return;
            if (_net.IsHost)
            {
                if (slot != _net.SlotOf(sender)) return; // only about yourself
                _net.SendToClients(MsgBottle, data, except: sender);
            }

            if (_net.Me != null && slot == _net.Me.slot) return;
            _remotes.TryGetValue(slot, out var who);
            switch (kind)
            {
                case 1: BarBottles.Trace($"slot {slot} took bottle {bottle}"); _bottles.RemoteTake(slot, bottle, who != null ? who.transform : null); break;
                case 2: if (who != null) { who.Avatar.HandToMouth(1.8f); _bottles.RemoteDrink(slot, who.Avatar.MouthPosition); } break;
                default: BarBottles.Trace($"slot {slot} threw bottle {bottle}"); _bottles.RemoteThrow(slot, bottle, pos, vel, spin, who != null ? who.GetComponent<Collider>() : null); break;
            }
        }

        private static bool Finite(Vector3 v) => PocketHex.Net.NetGuard.Finite(v.x) && PocketHex.Net.NetGuard.Finite(v.y) && PocketHex.Net.NetGuard.Finite(v.z);

        /// <summary>Another player drank beer, ate a crab or spun the roulette — show it here.</summary>
        private void OnRemoteAct(int slot, HubAct act, int seat)
        {
            if (act == HubAct.Bet)
            {
                string bettor = _remotes.TryGetValue(slot, out var b) && !string.IsNullOrEmpty(b.Name) ? b.Name : Loc.T("Someone");
                _roulette?.ShowRemoteBet(bettor, seat); // "seat" here is the amount
                return;
            }

            if (act == HubAct.Dice)
            {
                _dice?.PlayRemote(seat); // "seat" here is the packed push
                return;
            }

            if (act == HubAct.Roulette)
            {
                // "seat" here is the packed spin (color, number, bet)
                var (color, number, amount) = RouletteMachine.UnpackSpin(seat);
                string who = _remotes.TryGetValue(slot, out var spinner) && !string.IsNullOrEmpty(spinner.Name) ? spinner.Name : Loc.T("Someone");
                _roulette?.PlayRemote(who, color, amount, number, RouletteMachine.Joins(seat));
                return;
            }
            if (!_remotes.TryGetValue(slot, out var r) || !r.HasPose || _dining == null) return;
            if (act == HubAct.Drink && seat >= 0 && _dining.MugFree(seat))
            {
                r.Avatar.HandToMouth(1.9f);
                StartCoroutine(_dining.Drink(seat, () => r.Avatar.MouthPosition, r.transform.forward));
            }
            else if (act == HubAct.Eat && _dining.HasCrab)
            {
                r.Avatar.HandToMouth(1.1f);
                StartCoroutine(_dining.Eat(() => r.Avatar.MouthPosition));
            }
        }

        // ------------------------------------------------------------------ room

        private void BuildInteractables(PlayerCue cuePrefab)
        {
            // table: you can't walk through it (rails around, the balls don't reach them) + «Ready»
            var spec = _game.Table.Table;
            float hx = spec.HalfLength + spec.railWidth + 0.06f, hz = spec.HalfWidth + spec.railWidth + 0.06f;
            var blockers = new GameObject("TableBlockers").transform;
            _spawned.Add(blockers.gameObject);
            void Wall(Vector3 c, Vector3 s)
            {
                var go = new GameObject("Blocker");
                go.transform.SetParent(blockers, false);
                go.transform.position = c;
                go.AddComponent<BoxCollider>().size = s;
                go.AddComponent<TableBlocker>(); // thrown bottles bounce off the table, they don't break on it
            }

            float y = (HubLayout.FloorY + 0.12f) / 2f, h = 0.12f - HubLayout.FloorY;
            Wall(new Vector3(0f, y, hz + 0.05f), new Vector3(hx * 2f + 0.2f, h, 0.1f));
            Wall(new Vector3(0f, y, -hz - 0.05f), new Vector3(hx * 2f + 0.2f, h, 0.1f));
            Wall(new Vector3(hx + 0.05f, y, 0f), new Vector3(0.1f, h, hz * 2f + 0.2f));
            Wall(new Vector3(-hx - 0.05f, y, 0f), new Vector3(0.1f, h, hz * 2f + 0.2f));
            // the table's top and rails, solid for thrown bottles only (its own layer — the balls and the players don't feel it)
            BarBottles.SetupLayers();
            var top = new GameObject("TableTopForBottles") { layer = BarBottles.TableTopLayer };
            top.transform.SetParent(blockers, false);
            top.transform.position = new Vector3(0f, -0.13f, 0f);
            top.AddComponent<BoxCollider>().size = new Vector3(hx * 2f, 0.26f, hz * 2f);
            top.AddComponent<TableBlocker>();

            _tableJoin = Interactable.Create("JoinTable", new Vector3(0f, -0.2f, 0f), new Vector3(hx * 2f + 0.3f, 0.9f, hz * 2f + 0.3f), "Join the game", OnReady);
            _tableJoin.MaxDistance = 1.8f;
            _tableJoin.Enabled = () => !_ready && (Tutorial.Active == null || Tutorial.Active.TableUnlocked); // the tutorial: make the character first
            _tableHalf = new Vector2(hx, hz);
            _spawned.Add(_tableJoin.gameObject);

            // the mirror by the coat stand — customization
            var mirror = Interactable.Create("Mirror", HubLayout.Mirror + HubLayout.MirrorFacing * 0.12f, new Vector3(0.25f, 0.8f, 0.8f), "Customize", OpenCustomization);
            mirror.MaxDistance = 2.6f;
            _spawned.Add(mirror.gameObject);

            _panel = new GameObject("Customization").AddComponent<CustomizationPanel>();
            _panel.Init(_prefab, cuePrefab, _game.LocalPlayer != null ? _game.ColorOf(_game.LocalPlayer) : Color.white);
            _panel.Changed += () =>
            {
                if (_game.LocalPlayer == null) return;
                _looks[_game.LocalPlayer.Id] = ProfileStore.Current.look.Clone();
                if (_self != null) _self.Apply(_looks[_game.LocalPlayer.Id]);
                _net?.SetLook(ProfileStore.Current.look);
            };
            _spawned.Add(_panel.gameObject);

            // the room has no reflection probe, so metal reflects the bluish default sky: at grazing angles the brass mirror frame
            // got a white rim (most visible on Low). Indoors the sky reflection is kept faint.
            RenderSettings.reflectionIntensity = 0.3f;

            // mirror: a real reflection of the room and of the player
            var mirrorFx = new GameObject("Mirror").AddComponent<MirrorReflection>();
            mirrorFx.Init(_cam, HubLayout.Mirror + HubLayout.MirrorFacing * 0.025f, // 3 mm above the glass, deep inside the frame (its edge was flickering on Low)
                 HubLayout.MirrorFacing, 0.335f, 1 << 31);
            _spawned.Add(mirrorFx.gameObject);

            // dining table: sit down, eat a crab, drink beer
            _dining = new GameObject("DiningTable").AddComponent<DiningTable>();
            _dining.Init(FindByName);
            _spawned.Add(_dining.gameObject);
            // you can sit on any dining chair and on a bar stool
            for (int seat = 0; seat < HubLayout.Seats.Length; seat++)
            {
                int k = seat;
                var s = HubLayout.Seats[k];
                var chair = Interactable.Create($"Seat_{k}", s.seat + Vector3.up * (s.height * 0.5f + 0.25f), new Vector3(0.5f, s.height + 0.5f, 0.5f), "Sit", () => SitDown(k));
                chair.MaxDistance = 2.2f;
                chair.Enabled = () => _mySeat < 0 && !_seatTaken[k] && !RemoteOn(k);
                _chairs.Add(chair);
                _spawned.Add(chair.gameObject);
            }

            // bottles on the bar: take (E), drink (LMB), throw (Q)
            _bottles = new GameObject("BarBottles").AddComponent<BarBottles>();
            _bottles.Init(FindByName, _cam, _fp.GetComponent<CharacterController>());
            _spawned.Add(_bottles.gameObject);
            for (int b = 0; b < _bottles.Count; b++)
            {
                int k = b;
                float bh = _bottles.SpotHeight(k);
                var take = Interactable.Create($"Bottle_{k}", _bottles.SpotPosition(k), new Vector3(0.12f, bh + 0.04f, 0.12f), "Take the bottle", () => _bottles.Take(k));
                take.MaxDistance = 2.2f;
                take.Enabled = () => _bottles.Available(k) && !_bottles.Holding;
                _spawned.Add(take.gameObject);
            }

            _bottles.Taken += k => SendBottle(1, k);
            _bottles.Drunk += () => SendBottle(2, 0);
            _bottles.Thrown += (k, pos, vel, spin) => SendBottle(3, k, pos, vel, spin);

            // roulette
            var wheel = FindByName("RouletteWheel");
            var ball = FindByName("RouletteBall");
            if (wheel != null)
            {
                _roulette = new GameObject("Roulette").AddComponent<RouletteMachine>();
                _roulette.Build(wheel, ball);
                _roulette.Announce += (text, color) => Toast(text, color, 3f);
                _roulette.AnnounceLines += lines => Toast(lines, 3.5f); // the results of a spin: one line per player
                // network: everyone in the room sees our spin
                _roulette.IsOnline = () => Online; // online the first bet opens a short window for the others to join the spin
                _roulette.OthersNear = () => _remotes.Values.Count(r => NearRoulette(r.transform.position)); // the window only when someone can join
                _roulette.MeNear = () => _fp != null && NearRoulette(_fp.transform.position);
                _roulette.Spun += (color, amount, number, joins) => _net?.SendAct(HubAct.Roulette, RouletteMachine.PackSpin(color, number, amount, joins));
                _roulette.BetChanged += amount => { if (Online) _net.SendAct(HubAct.Bet, amount); }; // the others see our bet on their screen
            }

            // the dice on the wall: E shakes them (a push away from you; the others see the same push)
            _dice = new GameObject("WallDice").AddComponent<WallDice>();
            _dice.Init(FindByName);
            _spawned.Add(_dice.gameObject);
            if (_dice.Ready)
            {
                var shake = Interactable.Create("ShakeDice", _dice.Center, new Vector3(0.75f, 0.55f, 0.75f), "Shake the dice", () => _dice.ShakeFrom(_cam.transform.position));
                shake.MaxDistance = 2.2f;
                _spawned.Add(shake.gameObject);
                _dice.Shaken += packed => { if (Online) _net.SendAct(HubAct.Dice, packed); };
            }
        }

        private WallDice _dice;

        private static Transform FindByName(string n)
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == n) return t;
            return null;
        }

        /// <summary>A spot at the pool table for a player (their SeatLayout spot, slightly farther from the table) and where to look.</summary>
        public (Vector3 feet, Vector3 look) TableSpot(PlayerInfo p)
        {
            var spec = _game.Table.Table;
            var seat = SeatLayout.Evaluate(spec, _game.Seats.Count, _game.Config.seatMargin, p.SeatIndex);
            var flat = seat.Position + seat.Position.normalized * 0.25f;
            var feet = _game.Table.ToWorld(flat, 0f);
            feet.y = HubLayout.FloorY;
            return (feet, new Vector3(0f, HubLayout.FloorY, 0f));
        }

        public DiningTable Dining => _dining;

        /// <summary>Where the human player stands (bots walk around them), or null.</summary>
        public Vector3? PlayerPosition => _fp != null ? _fp.transform.position : (Vector3?)null;

        public bool TryTakeSeat(BotWalker who, System.Random rng, out int seat)
        {
            var free = Enumerable.Range(0, _seatTaken.Length).Where(i => !_seatTaken[i]).ToList();
            seat = free.Count > 0 ? free[rng.Next(free.Count)] : -1;
            if (seat < 0) return false;
            _seatTaken[seat] = true;
            return true;
        }

        public void FreeSeat(int seat)
        {
            if (seat >= 0 && seat < _seatTaken.Length) _seatTaken[seat] = false;
        }

        // ------------------------------------------------------------------ actions

        private void OnReady()
        {
            if (_ready || (Tutorial.Active != null && !Tutorial.Active.TableUnlocked)) return; // the tutorial: the character first
            int team = -1;
            if (TeamModeOn)
            {
                // team mode: the side is picked by standing at a short end of the table
                if (!AtShortEnd(out team))
                {
                    Toast(Loc.T("Team mode: walk to a short end of the table to pick a team"), new Color(1f, 0.85f, 0.35f), 3f);
                    return;
                }
            }

            if (_mySeat >= 0) StandUp();
            _ready = true;
            _readyTime = Time.time;
            Sfx.Play(SoundId.Ready);
            Toast(Loc.T("Ready! Waiting for the others…"), new Color(0.5f, 1f, 0.5f), 3f);

            if (Online)
            {
                // online everyone picks their own table spot; spots taken by others (already ready) are avoided
                var others = _net.Lobby.members.Where(m => m.clientId != _net.LocalClientId && m.ready && m.startSeat >= 0f).Select(m => m.startSeat).ToList();
                float seat = SeatNear(_fp.transform.position, others);
                if (_game.LocalPlayer != null) _startSeats[_game.LocalPlayer.Id] = seat;
                _net.SetReady(true, seat, team);
                if (team >= 0) Toast(Loc.F("You joined {0}!", _net.Lobby.TeamName(team)), new Color(0.5f, 1f, 0.5f), 3f);
                return;
            }

            if (team >= 0) AssignOfflineTeams(team);

            // the player starts the match from the spot where Ready was pressed; bots go to the free table spot nearest to them
            var taken = new List<float>();
            if (_game.LocalPlayer != null)
            {
                float mine = SeatNear(_fp.transform.position, taken);
                _startSeats[_game.LocalPlayer.Id] = mine;
                taken.Add(mine);
            }

            foreach (var p in _game.Roster.Players)
                if (!p.IsBot && p != _game.LocalPlayer) taken.Add(p.SeatIndex);

            foreach (var b in _bots)
            {
                // team mode: the bots go to their team's end of the table
                var from = b.player.Team >= 0 ? TeamEnd(b.player.Team) : b.avatar.transform.position;
                float seat = SeatNear(from, taken);
                taken.Add(seat);
                _startSeats[b.player.Id] = seat;
                var (feet, look) = SeatSpot(seat);
                b.walker.GoToTable(feet, look);
            }
        }

        // ------------------------------------------------------------------ team mode

        /// <summary>Team mode is on (offline — Z by the player; online — the host's Z, kept in the lobby).</summary>
        private bool TeamModeOn => Online ? _net.Lobby.teamMode : _teamMode;

        private bool IsHost => !Online || _net.IsHost;

        /// <summary>Closer than a meter to the table rails (where Z works and the hint shows).</summary>
        private bool CloseToTable()
        {
            var p = _fp.transform.position;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - _tableHalf.x), dz = Mathf.Max(0f, Mathf.Abs(p.z) - _tableHalf.y);
            return dx * dx + dz * dz < 1f;
        }

        /// <summary>Is the player at a short end of the table (beyond the table's length)? team — 0 at the −X end, 1 at the +X end.</summary>
        private bool AtShortEnd(out int team)
        {
            var p = _fp.transform.position;
            team = p.x < 0f ? 0 : 1;
            return Mathf.Abs(p.x) > _tableHalf.x - 0.05f && Mathf.Abs(p.x) - _tableHalf.x >= Mathf.Abs(p.z) - _tableHalf.y;
        }

        /// <summary>A point by the team's short end of the table (where its players start).</summary>
        private Vector3 TeamEnd(int team) => new Vector3((team == 0 ? -1f : 1f) * (_tableHalf.x + 0.6f), HubLayout.FloorY, 0f);

        private string TeamLabel(int team) => Loc.T(Online ? _net.Lobby.TeamName(team) : _game.Roster.TeamNames[team]); // "Team 1" from an online host, in our language

        /// <summary>Offline team mode: the player's side, one bot joins them, the other two make the other team.</summary>
        private void AssignOfflineTeams(int team)
        {
            var roster = _game.Roster;
            var me = _game.LocalPlayer;
            if (me == null || roster.Count != 4) return;
            me.Team = team;
            roster.TeamNames[team] = Loc.F("{0}'s team", me.DisplayName);
            var bots = _bots.Select(b => b.player).ToList();
            for (int i = 0; i < bots.Count; i++) bots[i].Team = i == 0 ? team : 1 - team;
            var other = bots.FirstOrDefault(b => b.Team == 1 - team);
            roster.TeamNames[1 - team] = other != null ? Loc.F("{0}'s team", other.DisplayName) : Loc.F("Team {0}", 2 - team);
            Toast(Loc.F("You joined {0}! {1} plays with you.", roster.TeamNames[team], bots[0].DisplayName), new Color(0.5f, 1f, 0.5f), 4f);
        }

        /// <summary>The host presses Z by the table: team mode on / off (needs exactly 4 players).</summary>
        private void ToggleTeamMode()
        {
            if (!IsHost || _ready) return;
            if (Online)
            {
                bool on = !_net.Lobby.teamMode;
                _net.SetTeamMode(on);
                Toast(on ? Loc.T("Team mode! Pick a side: E at a short end of the table") : Loc.T("Everyone plays for themselves"), new Color(1f, 0.85f, 0.35f), 3f);
                return;
            }

            if (!_teamMode && _game.Roster.Count != 4)
            {
                Toast(Loc.T("Team mode needs 4 players: you and 3 bots"), new Color(1f, 0.5f, 0.4f), 3f);
                return;
            }

            _teamMode = !_teamMode;
            if (!_teamMode) _game.Roster.ClearTeams();
            Sfx.Play(SoundId.UiClick);
            Toast(_teamMode ? Loc.T("Team mode! Pick a side: E at a short end of the table") : Loc.T("Everyone plays for themselves"), new Color(1f, 0.85f, 0.35f), 3f);
        }

        /// <summary>Ready is taken back (the player walked away from the table): E at the table makes them ready again.</summary>
        private void CancelReady()
        {
            _ready = false;
            if (_game.LocalPlayer != null) _startSeats.Remove(_game.LocalPlayer.Id);
            if (Online) _net.SetReady(false, -1f);
            Sfx.Play(SoundId.UiClick);
            Toast(Loc.T("Not ready — you walked away from the table"), new Color(1f, 0.75f, 0.4f), 2.5f);
        }

        /// <summary>Online: the host switched team mode — readiness is picked again (and teams with it).</summary>
        private void WatchLobbyTeamMode()
        {
            if (!Online || _net.Lobby.teamMode == _lastLobbyTeamMode) return;
            _lastLobbyTeamMode = _net.Lobby.teamMode;
            if (_ready && !_starting)
            {
                _ready = false;
                _net.SetReady(false, -1f);
            }

            if (!_net.IsHost)
                Toast(_lastLobbyTeamMode ? Loc.T("The host turned on team mode: E at a short end of the table to pick a side") : Loc.T("Everyone plays for themselves"),
                    new Color(1f, 0.85f, 0.35f), 4f);
        }

        /// <summary>The table position nearest to a point (fractional, as in SeatLayout), no closer than 1.5 spots to taken ones.</summary>
        private float SeatNear(Vector3 world, List<float> taken)
        {
            var spec = _game.Table.Table;
            int count = _game.Seats.Count;
            float margin = _game.Config.seatMargin;
            var flat = _game.Table.ToTable(world);
            float best = SeatLayout.SeatAt(spec, count, margin, SeatLayout.RayToPerimeter(spec, margin, Vector2.zero, flat.normalized));
            for (int tries = 0; tries < 16; tries++)
            {
                bool free = true;
                foreach (float t in taken)
                    if (Mathf.Abs(Mathf.DeltaAngle(best / count * 360f, t / count * 360f)) / 360f * count < 1.5f) free = false;
                if (free) break;
                best = Mathf.Repeat(best + 0.75f * (tries % 2 == 0 ? tries + 1 : -(tries + 1)), count);
            }

            return best;
        }

        /// <summary>Where to stand at the table for a fractional seat position, and where to look.</summary>
        private (Vector3 feet, Vector3 look) SeatSpot(float seat)
        {
            var spec = _game.Table.Table;
            var s = SeatLayout.Evaluate(spec, _game.Seats.Count, _game.Config.seatMargin, seat);
            var flat = s.Position + s.Position.normalized * 0.25f;
            var feet = _game.Table.ToWorld(flat, 0f);
            feet.y = HubLayout.FloorY;
            return (feet, new Vector3(0f, HubLayout.FloorY, 0f));
        }

        /// <summary>Where everyone starts the match (the table spots where they stood at Ready).</summary>
        public IReadOnlyDictionary<PlayerId, float> StartSeats => _startSeats;

        // ------------------------------------------------------------------ dining table

        private void SitDown(int seat)
        {
            if (_seatTaken[seat] || RemoteOn(seat)) return;
            _seatTaken[seat] = true;
            _mySeat = seat;
            var s = HubLayout.Seats[seat];
            Sfx.Play(SoundId.Chair, s.seat);
            float yaw = Mathf.Atan2(s.look.x, s.look.z) * Mathf.Rad2Deg;
            _fp.SitAt(s.seat, s.height + 0.65f, yaw);
            if (_self != null)
            {
                _self.transform.localPosition = Vector3.down * CharacterAvatar.SitDrop(s.height);
                _self.Sit(s.legs);
            }
        }

        private void StandUp()
        {
            if (_mySeat < 0) return;
            var s = HubLayout.Seats[_mySeat];
            Sfx.Play(SoundId.Chair, s.seat, 0.7f);
            _seatTaken[_mySeat] = false;
            _mySeat = -1;
            _fp.StandUp(s.approach);
            if (_self != null)
            {
                _self.transform.localPosition = Vector3.zero;
                _self.Stand();
            }
        }

        /// <summary>A bit below the eyes and a bit forward (horizontally) — where the crab and the mug are brought.</summary>
        private Vector3 MyMouth()
        {
            var flat = _cam.transform.forward;
            flat.y = 0f;
            return _cam.transform.position + flat.normalized * 0.2f - Vector3.up * 0.12f;
        }

        private enum SeatedAction { None, Eat, Drink }

        /// <summary>
        /// While seated you don't need to aim precisely: E does whatever the player looks at more closely — the crab plate or their own mug.
        /// </summary>
        private SeatedAction CurrentSeatedAction()
        {
            if (_mySeat < 0 || _busyEating) return SeatedAction.None;
            var eye = _cam.transform.position;
            var look = _cam.transform.forward;
            float Angle(Vector3 p) => Vector3.Angle(look, p - eye);
            float drink = _dining.HasMug(_mySeat) && _dining.MugFree(_mySeat) ? Angle(_dining.MugPosition(_mySeat) + Vector3.up * 0.05f) : 999f;
            float eat = _mySeat < HubLayout.DiningSeats && _dining.HasCrab ? Angle(_dining.PlateCenter) : 999f;
            float best = Mathf.Min(drink, eat);
            if (best > 40f) return SeatedAction.None;
            return drink <= eat ? SeatedAction.Drink : SeatedAction.Eat;
        }

        private void Eat()
        {
            if (_busyEating) return;
            StartCoroutine(EatRoutine());
        }

        private IEnumerator EatRoutine()
        {
            _busyEating = true;
            _net?.SendAct(HubAct.Eat, _mySeat);
            yield return _dining.Eat(MyMouth, () => { });
            _busyEating = false;
        }

        private void Drink()
        {
            if (_busyEating || _mySeat < 0) return;
            StartCoroutine(DrinkRoutine(_mySeat));
        }

        private IEnumerator DrinkRoutine(int seat)
        {
            _busyEating = true;
            _net?.SendAct(HubAct.Drink, seat);
            yield return _dining.Drink(seat, MyMouth, _cam.transform.forward);
            _busyEating = false;
        }

        /// <summary>The customization window at the mirror is open.</summary>
        public bool CustomizationOpen => _panel != null && _panel.IsOpen;

        private void OpenCustomization()
        {
            _panel.Open();
            _fp.ControlEnabled = false;
            LockCursor(false); // the mouse can click SAVE
        }

        private void CloseCustomization()
        {
            _panel.Close();
            _fp.ControlEnabled = true;
            LockCursor(true);
        }

        private void Update()
        {
            // the music stops while the pause is open (it plays in the settings window — to hear the volume sliders)
            Music.Paused = Active && Cursor.lockState != CursorLockMode.Locked && (_panel == null || !_panel.IsOpen); // quieter in the pause and the settings
            if (!Active) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (Online)
            {
                _net.SetLocalPose(_fp.transform.position, _fp.Yaw, _fp.PlanarSpeed, _mySeat);
                foreach (var r in _remotes.Values)
                    if (_net.TryGetPose(r.Slot, out var pose)) r.SetTarget(pose);

                // debug: the autopilot (-bl-autoplay) presses Ready by itself a couple of seconds into the room
                if (AutoPilot.Enabled && !_ready && !_starting && Time.timeSinceLevelLoad > 3f) OnReady();

                // host: everyone is at the table — start the match for all
                if (_net.IsHost && _net.Lobby.AllReady && !_starting && _game.Net != null) _game.Net.HostStartMatch();
            }

            if (_panel.IsOpen)
            {
                if (kb != null && Controls.Pressed(Control.Interact)) _panel.SaveIfUnsaved(); // E — save (and close)
                if (_panel.SaveClicked || (kb != null && (Controls.Pressed(Control.Interact) || kb.escapeKey.wasPressedThisFrame))) CloseCustomization();
                return;
            }

            if (ChatBox.Captures)
            {
                SetHover(null);
                return; // the keyboard belongs to the chat
            }

            // Esc closes the settings window — the same press doesn't touch the pause
            if (_settingsOpen || Time.frameCount - _settingsClosedFrame <= 1) return;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                LockCursor(Cursor.lockState != CursorLockMode.Locked);
            }

            if (_mySeat >= 0 && Controls.Pressed(Control.StandUp) && !_busyEating) StandUp();

            // C — copy the room code (to send to friends)
            if (Online && Controls.Pressed(Control.CopyCode)) CopyCode();

            // the body in the mirror follows the player: turning and steps
            if (_self != null)
            {
                _self.transform.rotation = Quaternion.Euler(0f, _fp.Yaw, 0f);
                _self.Walk = _fp.PlanarSpeed;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                SetHover(null);
                return;
            }

            WatchLobbyTeamMode();
            if (_mySeat < 0 && CloseToTable() && Controls.Pressed(Control.TeamMode)) ToggleTeamMode();
            if (_tableJoin != null)
                _tableJoin.Prompt = !TeamModeOn ? "Join the game"
                    : AtShortEnd(out int side) ? Loc.F("Join {0}", TeamLabel(side)) : Loc.T("Pick a team at a short end of the table");

            bool holding = _bottles != null && _bottles.Holding;
            // with a bottle the left button drinks from it, so only E uses things (and only chairs)
            bool use = Controls.Pressed(Control.Interact) || (!holding && mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (holding) _bottles.UpdateInput();
            if (_mySeat >= 0)
            {
                // seated: E — eat a crab or drink beer (whichever is closer to the gaze); not with a bottle in the hand
                SetHover(null);
                if (use && !holding)
                {
                    var action = CurrentSeatedAction();
                    if (action == SeatedAction.Drink) Drink();
                    else if (action == SeatedAction.Eat) Eat();
                }
            }
            else
            {
                SetHover(FindTarget()); // the table — only when you look at it (and stand close)
                if (use && _hover != null) _hover.OnUse?.Invoke();
            }

            // walked more than a meter away from the rails — no longer ready (the match doesn't start without you)
            if (_ready && !_starting && !AutoPilot.Enabled && !CloseToTable()) CancelReady();

            // everyone is at the table — start (online the host starts the match — the next step)
            if (!Online && _ready && !_starting && (_bots.All(b => b.walker.ArrivedAtTable) || Time.time - _readyTime > 25f))
                StartCoroutine(StartMatch());
        }

        /// <summary>«Join the game» — only when the player stands next to the pool table (closer than a meter to the rails).</summary>
        private Interactable NearTable()
        {
            if (_ready || _tableJoin == null || !_tableJoin.IsEnabled) return null;
            var p = _fp.transform.position;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - _tableHalf.x), dz = Mathf.Max(0f, Mathf.Abs(p.z) - _tableHalf.y);
            return dx * dx + dz * dz < 1f ? _tableJoin : null;
        }

        /// <summary>What's under the crosshair: the first Interactable on the ray from the eyes (walls and furniture block it).</summary>
        private Interactable FindTarget()
        {
            var ray = new Ray(_cam.transform.position, _cam.transform.forward);
            var hits = Physics.RaycastAll(ray, 4f, BarBottles.InteractMask, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(_fp.transform)) continue;
                var it = h.collider.GetComponent<Interactable>();
                if (it != null && _bottles != null && _bottles.Holding && !_chairs.Contains(it)) return null; // a bottle in the hand: only sitting down
                if (it == _tableJoin) return NearTable(); // the table — only if you stand close
                if (it != null) return h.distance <= it.MaxDistance && it.IsEnabled ? it : null;
                if (!h.collider.isTrigger) return null;
            }

            return null;
        }

        private void SetHover(Interactable it)
        {
            if (_hover == it) return;
            if (_hover != null) _hover.SetHovered(false);
            _hover = it;
            if (_hover != null) _hover.SetHovered(true);
        }

        private IEnumerator StartMatch()
        {
            _starting = true;
            _bottles?.Clear(); // the match starts: the bottle in the hand is gone
            if (!Online && !_game.Roster.TeamMode) _game.Roster.ClearTeams(); // team mode needs 4 players, 2 vs 2
            Toast(Loc.T("Let's play!"), new Color(1f, 0.85f, 0.35f), 1.5f);
            yield return new WaitForSeconds(1f);
            Active = false;
            SetHover(null);
            LockCursor(false);
            foreach (var go in _spawned)
                if (go != null && go != _panel.gameObject)
                    go.SetActive(false);
            var tableCamera = _cam.GetComponent<TableCamera>();
            if (tableCamera != null) tableCamera.enabled = true;
            _game.BeginMatch();
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Toast(string text, Color color, float seconds) => Toast(new[] { (text, color) }, seconds);

        /// <summary>A message of several lines, each in its own color (one under another).</summary>
        private void Toast((string text, Color color)[] lines, float seconds)
        {
            _toast = lines;
            _toastUntil = Time.unscaledTime + seconds;
        }

        // ------------------------------------------------------------------ UI

        private void OnGUI()
        {
            if (!Active || _panel.IsOpen) return;
            Gui.Begin();

            // money
            var money = new Rect(Gui.Width - 200, 16, 184, 44);
            Gui.Card(money, Gui.Panel, 12f, 2f);
            Gui.Text(money, $"${ProfileStore.Current.money:N0}", 24, new Color(0.25f, 0.55f, 0.25f), TextAnchor.MiddleCenter);

            // crosshair and hint
            var c = new Vector2(Gui.Width / 2f, Gui.Height / 2f);
            bool paused = Cursor.lockState != CursorLockMode.Locked || _settingsOpen || SettingsPanel.IsOpen; // pause / settings: no crosshair
            if (!paused)
            {
            Gui.Round(new Rect(c.x - 4, c.y - 4, 8, 8), new Color(0f, 0f, 0f, 0.5f), 4f);
            Gui.Round(new Rect(c.x - 2.5f, c.y - 2.5f, 5, 5), _hover != null ? new Color(1f, 0.85f, 0.3f) : Color.white, 2.5f);
            if (_hover != null) Gui.OutlinedLabel(new Rect(0, c.y + 22, Gui.Width, 30), $"{Controls.Name(Control.Interact)} — {Loc.T(_hover.Prompt)}", 20, Color.white);
            else if (_mySeat >= 0)
            {
                var action = CurrentSeatedAction();
                if (action != SeatedAction.None)
                    Gui.OutlinedLabel(new Rect(0, c.y + 22, Gui.Width, 30), $"{Controls.Name(Control.Interact)} — " + (action == SeatedAction.Drink ? Loc.T("Drink beer") : Loc.T("Eat crab")), 20, Color.white);
            }
            }

            if (Time.unscaledTime < _toastUntil)
                for (int i = 0; i < _toast.Length; i++)
                    Gui.OutlinedLabel(new Rect(0, 110 + i * 38, Gui.Width, 44), _toast[i].text, 26, _toast[i].color);
            DrawModeHint();
            if (_ready)
            {
                Gui.OutlinedLabel(new Rect(0, c.y + 22, Gui.Width, 34), Loc.T("Ready"), 26, new Color(0.5f, 1f, 0.5f));
                string atTable = Online
                    ? Loc.F("Players ready: {0}/{1}", _net.Lobby.ReadyCount, _net.Lobby.Players.Count()) + (_net.Lobby.Players.Count() < 2 ? Loc.T(" — need at least 2 players") : "")
                      + (_net.Lobby.teamMode && !_net.Lobby.TeamsReady ? Loc.T(" — team mode needs 4 players, 2 on each side") : "")
                    : Loc.F("Players at the table: {0}/{1}", _bots.Count(b => b.walker.ArrivedAtTable) + 1, _bots.Count + 1);
                Gui.OutlinedLabel(new Rect(0, 160, Gui.Width, 30), atTable, 18, Color.white);
            }

            if (Online)
            {
                DrawRoomPanel();
                DrawNameTags();
            }

            string bottle = _bottles != null && _bottles.Holding
                ? (_bottles.HoldingFull ? Loc.T("LMB — drink the bottle  •  ") : Loc.F("{0} — throw it  •  ", Controls.Name(Control.ThrowBottle)))
                : null;
            if (Tutorial.Active == null) Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30), bottle != null
                ? bottle + (_mySeat >= 0 ? Loc.F("{0} — stand up", Controls.Name(Control.StandUp)) : Loc.F("{0} — sit down", Controls.Name(Control.Interact)))
                : _mySeat >= 0
                ? Loc.F("{0} — eat / drink  •  {1} — stand up", Controls.Name(Control.Interact), Controls.Name(Control.StandUp))
                : Loc.F("{0}{1}{2}{3} — move  •  ", Controls.Name(Control.MoveForward), Controls.Name(Control.MoveLeft), Controls.Name(Control.MoveBack), Controls.Name(Control.MoveRight)) +
                  Loc.F("{0} — run  •  {1} — interact", Controls.Name(Control.Run), Controls.Name(Control.Interact)), 17, Color.white);

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (_settingsOpen) return; // the settings window (uGUI) is open

                bool showCode = Online && !string.IsNullOrEmpty(_net.Code);
                var r = Gui.Centered(320, showCode ? 340 : 270);
                Gui.Card(r, Gui.Panel, 18f);
                Gui.OutlinedLabel(new Rect(r.x, r.y + 12, r.width, 40), Loc.T("Paused"), 28, Color.white);
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 64, r.width - 60, 40), Loc.T("Continue"), new Color(0.36f, 0.72f, 0.4f))) LockCursor(true);
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 114, r.width - 60, 40), Loc.T("Settings"), new Color(0.85f, 0.6f, 0.25f)))
                {
                    _settingsOpen = true;
                    SettingsPanel.Open(OnPanelClosed);
                }
                // the rules and all the cards — to read them while waiting in the room
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 164, r.width - 60, 40), Loc.T("Game rules"), new Color(0.62f, 0.45f, 0.8f)))
                {
                    _settingsOpen = true;
                    RulesPanel.Open(OnPanelClosed);
                }
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 214, r.width - 60, 40), Loc.T("Main menu"), new Color(0.3f, 0.5f, 0.8f)))
                {
                    if (Online) GameSession.Instance.LeaveOnline();
                    else GameSession.GoToMenu();
                }

                // the room code — under the button: for friends to join (C or the button — copy)
                if (showCode)
                {
                    Gui.Text(new Rect(r.x, r.y + 264, r.width, 30), Loc.F("Room code: {0}", _net.Code), 20, Gui.Ink, TextAnchor.MiddleCenter);
                    if (Gui.CartoonButton(new Rect(r.x + 90, r.y + 296, r.width - 180, 30), Loc.T("Copy"), new Color(0.55f, 0.55f, 0.6f))) CopyCode();
                }
            }
        }

        /// <summary>The settings or the rules window (opened from the pause) closed — back to the pause.</summary>
        private void OnPanelClosed()
        {
            _settingsOpen = false;
            _settingsClosedFrame = Time.frameCount;
        }

        /// <summary>By the table: which mode the next match is in, and how to switch it (Z — only the host).</summary>
        private void DrawModeHint()
        {
            if (_ready || _mySeat >= 0 || !CloseToTable()) return;
            int players = Online ? _net.Lobby.Players.Count() : _game.Roster.Count;
            if (players != 4 && !TeamModeOn) return; // teams need exactly 4 players — no hint with fewer or more
            string z = Controls.Name(Control.TeamMode);
            string text;
            if (!TeamModeOn) text = Loc.T("Everyone plays for themselves") + (IsHost ? Loc.F("  •  press {0} for team mode", z) : "");
            else
            {
                text = Loc.T("Team mode: press E at a short end of the table to pick a team") + (IsHost ? Loc.F("  •  {0} — everyone for themselves", z) : "");
                if (players != 4) text += Loc.T("  (needs 4 players)");
            }

            Gui.OutlinedLabel(new Rect(0, 200, Gui.Width, 30), text, 18, new Color(1f, 0.92f, 0.65f));
        }

        private void CopyCode()
        {
            if (!Online || string.IsNullOrEmpty(_net.Code)) return;
            GUIUtility.systemCopyBuffer = _net.Code;
            Sfx.Play(SoundId.UiClick);
            Toast(Loc.F("Room code {0} copied", _net.Code), new Color(0.5f, 1f, 0.5f), 2f);
        }

        /// <summary>Top left: the player list (who is ready). The room code is in the pause menu (Esc).</summary>
        private void DrawRoomPanel()
        {
            var lobby = _net.Lobby;
            var members = lobby.members;
            bool match = lobby.matchRunning;
            // the panel is as wide as its longest row: nickname, money and state columns are measured
            var rows = members.Select(m => (
                m,
                who: m.name + (IsHostMember(m) ? Loc.T(" (host)") : ""),
                money: m.money >= 0 ? $"${m.money:N0}" : "",
                state: m.spectator ? "watching" : match ? (m.slot == lobby.currentSlot ? "→ " : "") + m.score
                    : m.ready ? (lobby.teamMode && m.team >= 0 ? lobby.TeamName(m.team) : "ready") : "")).ToList();
            float nameW = rows.Count > 0 ? rows.Max(x => Gui.MeasureText(x.who, 17)) : 0f;
            float moneyW = rows.Count > 0 ? rows.Max(x => Gui.MeasureText(x.money, 15)) : 0f;
            float stateW = rows.Count > 0 ? rows.Max(x => Gui.MeasureText(x.state, 15)) : 0f;
            const float pad = 14f, mark = 18f, gap = 14f;
            string header = Loc.F("Match in progress — round {0}", Mathf.Max(1, lobby.matchRound));
            float width = pad + mark + nameW + (moneyW > 0 ? gap + moneyW : 0f) + (stateW > 0 ? gap + stateW : 0f) + pad;
            if (match) width = Mathf.Max(width, pad + Gui.MeasureText(header, 15) + pad);
            var r = new Rect(16, 16, Mathf.Max(160f, width), 16 + members.Count * 30 + (match ? 28 : 0));
            Gui.Card(r, Gui.Panel, 12f, 2f);
            float y = r.y + 8;
            if (match)
            {
                // a match is running: the score and whose turn (seen by those who stayed in the room)
                Gui.Text(new Rect(r.x + pad, y, r.width - 2 * pad, 26), header, 15, new Color(0.7f, 0.4f, 0.15f));
                y += 28;
            }
            foreach (var x in rows)
            {
                Gui.Round(new Rect(r.x + pad, y + 6, 10, 18), _game.ColorOfSlot(x.m.slot), 5f);
                float nx = r.x + pad + mark;
                Gui.Text(new Rect(nx, y, nameW + 4, 30), x.who, 17, Gui.Ink);
                if (x.money.Length > 0) // everyone's money, next to the nickname
                    Gui.Text(new Rect(nx + nameW + gap, y, moneyW + 4, 30), x.money, 15, new Color(0.25f, 0.55f, 0.25f));
                Gui.Text(new Rect(r.x, y, r.width - pad, 30), x.state, 15, x.m.ready && !match ? new Color(0.25f, 0.6f, 0.3f) : Gui.Ink, TextAnchor.MiddleRight);
                y += 30;
            }
        }

        /// <summary>The room host — whoever has the server clientId (0).</summary>
        private static bool IsHostMember(LobbyMember m) => m.clientId == Unity.Netcode.NetworkManager.ServerClientId;

        /// <summary>Nicknames above other players' heads.</summary>
        private void DrawNameTags()
        {
            foreach (var r in _remotes.Values)
            {
                if (!r.HasPose) continue;
                var world = r.TagPosition;
                var sp = _cam.WorldToScreenPoint(world);
                float dist = Vector3.Distance(_cam.transform.position, world);
                if (sp.z <= 0f || dist > 14f) continue;
                var ui = new Vector2(sp.x, Screen.height - sp.y) / Gui.Scale; // screen pixels → UI coordinates
                int size = Mathf.RoundToInt(Mathf.Lerp(20f, 13f, dist / 14f));
                Gui.OutlinedLabel(new Rect(ui.x - 150, ui.y - 16, 300, 32), r.Name, size, Color.white);
            }
        }

        // ------------------------------------------------------------------ debug (DevBridge)

        private static HubController Find() => FindAnyObjectByType<HubController>();

        public static string DebugState()
        {
            var h = Find();
            if (h == null) return "no hub";
            var pos = h._fp != null ? h._fp.transform.position : Vector3.zero;
            if (h.Online)
            {
                string remotes = string.Join(", ", h._remotes.Values.Select(r => $"{r.Name}@{r.transform.position:F1}{(r.Seat >= 0 ? " sit" + r.Seat : "")}{(r.HasPose ? "" : " (no pose)")}"));
                return $"hub={h.Active} player={pos:F2} ready={h._ready} net: {NetSession.DebugState()} people=[{remotes}]";
            }

            var bots = string.Join(", ", h._bots.Select(b => $"{b.player.DisplayName}@{b.avatar.transform.position:F1}{(b.avatar.Sitting ? " sit" : "")}{(b.walker.ArrivedAtTable ? " ready" : "")}"));
            return $"hub={h.Active} player={pos:F2} target={(h._hover != null ? h._hover.Prompt : "-")} money=${ProfileStore.Current.money} ready={h._ready} bots=[{bots}]";
        }

        /// <summary>Debug: which (non-seated) bots currently stand inside an obstacle on the HubNav grid.</summary>
        public static string DebugBotsInObstacles()
        {
            var h = Find();
            if (h == null) return "no hub";
            // sitting down or standing up (below the floor) and walking right up to a chair — that's normal
            bool nearSeat(Vector3 p) => HubLayout.Seats.Any(s => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.approach.x, s.approach.z)) < 0.45f);
            var bad = h._bots.Where(b => !b.avatar.Sitting && b.avatar.transform.position.y > HubLayout.FloorY - 0.05f
                                         && !nearSeat(b.avatar.transform.position) && HubNav.IsBlocked(b.avatar.transform.position))
                .Select(b => $"{b.player.DisplayName}@{b.avatar.transform.position:F2}");
            return string.Join(", ", bad);
        }

        /// <summary>Stand at a point and look at a target: «x,z,targetX,targetY,targetZ».</summary>
        public static string DebugLook(string args)
        {
            var h = Find();
            if (h == null) return "no hub";
            var v = args.Split(',').Select(s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var feet = new Vector3(v[0], HubLayout.FloorY, v[1]);
            var eye = feet + Vector3.up * FirstPersonController.EyeHeight;
            var dir = new Vector3(v[2], v[3], v[4]) - eye;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            h._fp.Teleport(feet, yaw);
            h._fp.SetPitch(-Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg);
            LockCursor(true);
            return DebugState();
        }

        /// <summary>Press E on whatever is under the crosshair.</summary>
        public static string DebugUse()
        {
            var h = Find();
            if (h == null) return "no hub";
            var it = h.FindTarget();
            if (it == null) return "nothing under the crosshair";
            it.OnUse?.Invoke();
            return $"used: {it.Prompt}";
        }

        /// <summary>Look at the point «x,y,z» without moving (also while seated).</summary>
        public static string DebugAim(string args)
        {
            var h = Find();
            if (h == null) return "no hub";
            var v = args.Split(',').Select(s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var dir = new Vector3(v[0], v[1], v[2]) - h._cam.transform.position;
            h._fp.SetYawPitch(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg);
            return DebugState();
        }

        /// <summary>Press E while seated (eat a crab or drink beer — whichever is closer to the gaze).</summary>
        public static string DebugSeatedUse()
        {
            var h = Find();
            if (h == null || h._mySeat < 0) return "not seated";
            var action = h.CurrentSeatedAction();
            if (action == SeatedAction.Drink) h.Drink();
            else if (action == SeatedAction.Eat) h.Eat();
            return action.ToString();
        }

        /// <summary>Sit on chair or stool number k.</summary>
        public static string DebugSit(string k)
        {
            var h = Find();
            if (h == null) return "no hub";
            h.SitDown(int.Parse(k));
            return DebugState();
        }

        public static string DebugReady()
        {
            var h = Find();
            if (h == null) return "no hub";
            h.OnReady();
            return "ready";
        }

        public static string DebugCloseCustomization()
        {
            var h = Find();
            if (h == null || !h._panel.IsOpen) return "the window is closed";
            h.CloseCustomization();
            return "closed";
        }
    }
}
