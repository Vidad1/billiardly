using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PocketHex.Core;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace PocketHex.Net
{
    /// <summary>Player position in the room (broadcast ~15 times per second).</summary>
    public struct HubPose
    {
        public float X, Z, Yaw, Walk;
        public int Seat;     // the chair or stool they sit on (-1 — standing)
        public float Time;   // when it was received (for smoothing)
    }

    /// <summary>What a player did in the room (visible to the others).</summary>
    public enum HubAct : byte
    {
        Drink = 1,
        Eat = 2,
        /// <summary>Bet on the roulette: the number is RouletteMachine.PackSpin (color, number, bet, joins an open round).</summary>
        Roulette = 3,
        /// <summary>Changed the roulette bet: the number is the amount (the others see it on the console screen).</summary>
        Bet = 4,
        /// <summary>Shook the dice on the wall: the number is WallDice.Pack (push direction, strength, seed).</summary>
        Dice = 5,
    }

    /// <summary>
    /// Online room: Unity Services sign-in, creating a room with a code (Relay) or joining by code, messaging.
    ///
    /// Built as a "star": clients send their data to the host, the host runs the room roster (<see cref="OnlineLobby"/>)
    /// and broadcasts it to everyone. There are no Netcode network objects — only named messages:
    ///  • bl.state  client → host: nickname, appearance, readiness (reliable);
    ///  • bl.lobby  host → all: the whole room roster (reliable, on change and every 3 s);
    ///  • bl.pose   client → host: own position; bl.poses host → all: everyone's positions (unreliable, 15 Hz);
    ///  • bl.act    an action in the room (drank beer, ate a crab, spun the roulette) — via the host to everyone.
    /// Lives between scenes (DontDestroyOnLoad).
    /// </summary>
    public sealed class NetSession : MonoBehaviour
    {
        public enum Status { Offline, Connecting, Online }

        private const string MsgState = "bl.state", MsgLobby = "bl.lobby", MsgPose = "bl.pose", MsgPoses = "bl.poses", MsgAct = "bl.act";
        private const float PoseRate = 1f / 15f, LobbyRate = 3f, JoinTimeout = 20f;

        public static NetSession Instance { get; private set; }

        /// <summary>What else to attach to the network object on creation (chat).</summary>
        public static Action<GameObject> ChatFactory;

        /// <summary>An online game is running now (a room was created or joined).</summary>
        public static bool IsOnline => Instance != null && Instance.State == Status.Online;

        public Status State { get; private set; } = Status.Offline;
        public bool IsHost { get; private set; }
        public string Code { get; private set; }
        public string LastError { get; set; }
        public OnlineLobby Lobby { get; private set; } = new OnlineLobby();

        public ulong LocalClientId => _nm != null ? _nm.LocalClientId : 0;
        public LobbyMember Me => State == Status.Online ? Lobby.Find(LocalClientId) : null;

        /// <summary>Joined the room and got a slot — the hub room can be loaded.</summary>
        public event Action Joined;
        public event Action LobbyChanged;
        public event Action<int, HubAct, int> ActReceived;   // player slot, action, chair
        /// <summary>Connection lost (not by our choice) — the reason for the menu screen.</summary>
        public event Action<string> Disconnected;

        private NetworkManager _nm;
        private ISession _session;
        private readonly Dictionary<int, HubPose> _poses = new Dictionary<int, HubPose>();
        private HubPose _localPose = new HubPose { Seat = -1 };
        private bool _hasLocalPose;
        private float _nextPose, _nextLobby, _joinDeadline;
        private bool _leaving, _joinedFired;
        private string _myName;
        private Appearance _myLook;
        private bool _myReady;
        private float _myStartSeat = -1f;

        public static NetSession GetOrCreate()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[NetSession]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetSession>();
            ChatFactory?.Invoke(go); // the chat (App layer) is attached here too
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _trace = Array.IndexOf(Environment.GetCommandLineArgs(), "-bl-trace") >= 0;
            if (_trace) ActReceived += (slot, act, seat) => Debug.Log($"[Net-trace] act: slot {slot} {act} seat {seat}");
        }

        // -bl-trace: a copy of the game logs what it sees on the network every 2 s (for testing without a screen)
        private bool _trace;
        private float _nextTrace;

        // ------------------------------------------------------------------ joining and leaving

        public void Host(string name, Appearance look) => _ = Connect(null, name, look);

        public void Join(string code, string name, Appearance look) => _ = Connect(code, name, look);

        private async Task Connect(string code, string name, Appearance look)
        {
            if (State != Status.Offline) return;
            State = Status.Connecting;
            LastError = null;
            _leaving = false;
            _joinedFired = false;
            _myName = PlayerProfile.CleanName(name);
            _myLook = look?.Clone() ?? new Appearance();
            _myReady = false;
            _myStartSeat = -1f;
            _poses.Clear();
            NetGuard.Reset();
            Lobby = new OnlineLobby();
            try
            {
                await SignIn();
                EnsureNetworkManager();
                if (code == null)
                {
                    var options = new SessionOptions { MaxPlayers = OnlineLobby.MaxMembers, IsPrivate = true }.WithRelayNetwork();
                    _session = await MultiplayerService.Instance.CreateSessionAsync(options);
                    IsHost = true;
                }
                else
                {
                    _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
                    IsHost = false;
                }

                if (_leaving) return; // Back was pressed while connecting
                Code = _session.Code;
                State = Status.Online;
                _joinDeadline = Time.unscaledTime + JoinTimeout;
                if (IsHost)
                {
                    Lobby.Join(LocalClientId, _myName, _myLook);
                    LobbyUpdated();
                }
                else if (_nm.IsConnectedClient) SendState();
                Debug.Log($"[Net] {(IsHost ? "room created" : "joining room")} {Code}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Net] failed to {(code == null ? "create room" : "join")}: {e}");
                LastError = Friendly(e, code != null);
                await Shutdown();
            }
        }

        /// <summary>Leave the room (host — close it for everyone).</summary>
        public void Leave() => _ = LeaveAsync();

        private async Task LeaveAsync()
        {
            if (State == Status.Offline) return;
            _leaving = true;
            try
            {
                if (_session != null)
                {
                    if (IsHost) await _session.AsHost().DeleteAsync();
                    else await _session.LeaveAsync();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Net] leave: {e.Message}");
            }

            await Shutdown();
        }

        private Task Shutdown()
        {
            if (_nm != null && (_nm.IsListening || _nm.ShutdownInProgress)) _nm.Shutdown();
            _session = null;
            State = Status.Offline;
            IsHost = false;
            Code = null;
            Lobby = new OnlineLobby();
            _poses.Clear();
            return Task.CompletedTask;
        }

        private static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // each running copy of the game has its own anonymous player — otherwise two copies on one computer
                // would count as one person and the second couldn't join the room
                var options = new InitializationOptions();
                options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private void EnsureNetworkManager()
        {
            if (_nm != null) return;
            _nm = NetworkManager.Singleton;
            if (_nm == null)
            {
                var go = new GameObject("[NetworkManager]");
                go.SetActive(false);
                var transport = go.AddComponent<UnityTransport>();
                transport.DisconnectTimeoutMS = 10000; // a vanished player (crash, dropout) is removed after 10 s instead of 30
                _nm = go.AddComponent<NetworkManager>();
                _nm.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = transport,
                    EnableSceneManagement = false, // everyone loads scenes themselves
                    ConnectionApproval = false,
                    TickRate = 30,
                };
                go.SetActive(true);
            }

            _nm.OnClientStarted += RegisterHandlers;
            _nm.OnClientConnectedCallback += OnClientConnected;
            _nm.OnClientDisconnectCallback += OnClientDisconnected;
            _nm.OnClientStopped += OnClientStopped;
        }

        private static string Friendly(Exception e, bool joining)
        {
            string m = e.Message ?? "";
            if (joining && (m.Contains("not found") || m.Contains("NotFound") || m.Contains("404"))) return "Room not found. Check the code.";
            if (m.Contains("full") || m.Contains("Full")) return "This room is full (4 players max).";
            if (m.Contains("network") || m.Contains("Network") || m.Contains("connect")) return "No connection to the server. Check your internet.";
            return joining ? Loc.T("Couldn't join the room.") : Loc.T("Couldn't create a room.");
        }

        // ------------------------------------------------------------------ Netcode events

        private void RegisterHandlers()
        {
            var cm = _nm.CustomMessagingManager;
            cm.RegisterNamedMessageHandler(MsgState, OnState);
            cm.RegisterNamedMessageHandler(MsgLobby, OnLobby);
            cm.RegisterNamedMessageHandler(MsgPose, OnPose);
            cm.RegisterNamedMessageHandler(MsgPoses, OnPoses);
            cm.RegisterNamedMessageHandler(MsgAct, OnAct);
            foreach (var kv in _custom) RegisterCustom(kv.Key);
        }

        // ------------------------------------------------------------------ match messages (bytes; parsed by NetMatch)

        private readonly Dictionary<string, Action<ulong, byte[]>> _custom = new Dictionary<string, Action<ulong, byte[]>>();

        /// <summary>Subscribe to a message (the handler gets the sender and the bytes).</summary>
        public void RegisterMessage(string name, Action<ulong, byte[]> handler)
        {
            _custom[name] = handler;
            if (_nm != null && _nm.CustomMessagingManager != null) RegisterCustom(name);
        }

        public void UnregisterMessage(string name)
        {
            _custom.Remove(name);
            if (_nm != null && _nm.CustomMessagingManager != null) _nm.CustomMessagingManager.UnregisterNamedMessageHandler(name);
        }

        private void RegisterCustom(string name) =>
            _nm.CustomMessagingManager.RegisterNamedMessageHandler(name, (sender, reader) =>
            {
                if (!FromTrusted(sender, name, 40f, 80f)) return;
                try
                {
                    reader.ReadValueSafe(out byte[] data);
                    if (data == null || (_nm.IsServer && data.Length > NetGuard.MaxClientMessage)) return;
                    if (_custom.TryGetValue(name, out var handler)) handler(sender, data);
                }
                catch (Exception e)
                {
                    NetGuard.Warn(sender, $"broken '{name}' message ({e.GetType().Name})"); // a malformed packet is dropped, the room goes on
                }
            });

        /// <summary>
        /// Who may send this: a client listens only to the host; the host takes a client's messages within a rate limit.
        /// </summary>
        private bool FromTrusted(ulong sender, string kind, float perSecond, float burst)
        {
            if (!_nm.IsServer) return sender == NetworkManager.ServerClientId;
            return sender == _nm.LocalClientId || NetGuard.Allow(sender, kind, perSecond, burst);
        }

        /// <summary>Client → host. Reliable — in order (in fragments if large).</summary>
        public void SendToHost(string name, byte[] data, bool reliable = true)
        {
            if (State != Status.Online || IsHost || _nm == null || !_nm.IsConnectedClient) return;
            Send(name, NetworkManager.ServerClientId, (ref FastBufferWriter w) => w.WriteValueSafe(data),
                reliable ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.UnreliableSequenced);
        }

        /// <summary>Host → all clients (except except). All reliable match messages go through one channel — the order is kept.</summary>
        public void SendToClients(string name, byte[] data, bool reliable = true, ulong except = ulong.MaxValue)
        {
            if (State != Status.Online || !IsHost) return;
            SendToClients(name, (ref FastBufferWriter w) => w.WriteValueSafe(data),
                reliable ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.UnreliableSequenced,
                except == ulong.MaxValue ? _nm.LocalClientId : except);
        }

        /// <summary>Host: score of the running match — so people in the room (who joined during the match) can see it.</summary>
        public void SetMatchInfo(IEnumerable<(int slot, int score)> scores, int round, int currentSlot)
        {
            if (!IsHost || State != Status.Online) return;
            foreach (var (slot, score) in scores)
            {
                var m = Lobby.FindSlot(slot);
                if (m != null) m.score = score;
            }

            Lobby.matchRound = round;
            Lobby.currentSlot = currentSlot;
            LobbyUpdated();
        }

        /// <summary>The sender's slot number (or -1).</summary>
        public int SlotOf(ulong clientId) => Lobby.Find(clientId)?.slot ?? -1;

        /// <summary>Host: the match started (new arrivals are spectators) or ended (everyone back in the room, Ready reset).</summary>
        public void SetMatchRunning(bool running)
        {
            if (!IsHost || State != Status.Online) return;
            if (running) Lobby.matchRunning = true;
            else Lobby.EndMatch();
            _myReady = false;
            _myStartSeat = -1f;
            _myTeam = -1;
            LobbyUpdated();
        }

        private void OnClientConnected(ulong clientId)
        {
            // client: connected to the host — introduce ourselves
            if (!_nm.IsServer && clientId == _nm.LocalClientId) SendState();
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (!_nm.IsServer || clientId == _nm.LocalClientId) return;
            var m = Lobby.Find(clientId);
            if (m != null)
            {
                _poses.Remove(m.slot);
                // dropped (didn't leave by themselves) — the room service still holds their slot; free it so they can come back
                // (only an id no one else in the room holds: a client can't make the host kick somebody else by sending their id)
                if (!string.IsNullOrEmpty(m.authId) && _session != null && !Lobby.members.Any(o => o != m && o.authId == m.authId))
                    _ = FreeServiceSeat(m.authId);
            }
            NetGuard.Forget(clientId);
            if (Lobby.Leave(clientId)) LobbyUpdated();
        }

        private async Task FreeServiceSeat(string authId)
        {
            try
            {
                if (_session?.Players != null && _session.Players.Any(p => p.Id == authId)) await _session.AsHost().RemovePlayerAsync(authId);
            }
            catch (Exception e)
            {
                Debug.Log($"[Net] service slot not released: {e.Message}");
            }
        }

        private void OnClientStopped(bool wasHost)
        {
            if (State == Status.Offline || _leaving) return;
            LostConnection(wasHost ? Loc.T("The room was closed.") : Loc.T("Lost connection to the room (the host may have left)."));
        }

        private void LostConnection(string reason)
        {
            Debug.LogWarning($"[Net] {reason}");
            _ = Shutdown();
            LastError = reason;
            Disconnected?.Invoke(reason);
        }

        // ------------------------------------------------------------------ own state

        /// <summary>Nickname or appearance changed (customization at the mirror).</summary>
        public void SetLook(Appearance look)
        {
            _myLook = look?.Clone() ?? new Appearance();
            PushState();
        }

        /// <summary>Pressed Ready at the table (startSeat — the table spot where they stand; team — the side in team mode).</summary>
        public void SetReady(bool ready, float startSeat, int team = -1)
        {
            if (_myReady == ready && Mathf.Approximately(_myStartSeat, startSeat) && _myTeam == team) return;
            _myReady = ready;
            _myStartSeat = startSeat;
            _myTeam = team;
            PushState();
        }

        private int _myTeam = -1;
        private int _sentMoney = int.MinValue;

        /// <summary>Host: team mode on / off (Z at the table). Everyone's readiness is reset — the teams are picked again.</summary>
        public void SetTeamMode(bool on)
        {
            if (!IsHost || State != Status.Online || Lobby.matchRunning) return;
            Lobby.SetTeamMode(on);
            foreach (var m in Lobby.members) { m.ready = false; m.startSeat = -1f; }
            _myReady = false;
            _myStartSeat = -1f;
            _myTeam = -1;
            LobbyUpdated();
        }

        public void SetLocalPose(Vector3 feet, float yaw, float walk, int seat)
        {
            _localPose = new HubPose { X = feet.x, Z = feet.z, Yaw = yaw, Walk = walk, Seat = seat };
            _hasLocalPose = true;
        }

        public void SendAct(HubAct act, int seat)
        {
            if (State != Status.Online) return;
            if (IsHost)
            {
                var me = Me;
                if (me != null) BroadcastAct(me.slot, act, seat, except: _nm.LocalClientId);
            }
            else Send(MsgAct, NetworkManager.ServerClientId, (ref FastBufferWriter w) =>
            {
                w.WriteValueSafe((byte)act);
                w.WriteValueSafe(seat);
            }, NetworkDelivery.Reliable);
        }

        public bool TryGetPose(int slot, out HubPose pose) => _poses.TryGetValue(slot, out pose);

        private void PushState()
        {
            if (State != Status.Online) return;
            if (IsHost)
            {
                ApplyState(_nm.LocalClientId, CurrentState());
                LobbyUpdated();
            }
            else SendState();
        }

        [Serializable]
        private sealed class MemberState
        {
            public string name;
            public Appearance look;
            public bool ready;
            public float startSeat;
            public int team = -1;
            public string authId;
            public int money = -1;
        }

        private MemberState CurrentState() => new MemberState
        {
            name = _myName, look = _myLook, ready = _myReady, startSeat = _myStartSeat, team = _myTeam,
            money = PocketHex.App.ProfileStore.Current != null ? PocketHex.App.ProfileStore.Current.money : -1,
            authId = AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : "",
        };

        private void SendState()
        {
            if (_nm == null || !_nm.IsConnectedClient) return;
            string json = JsonUtility.ToJson(CurrentState());
            Send(MsgState, NetworkManager.ServerClientId, (ref FastBufferWriter w) => w.WriteValueSafe(json), NetworkDelivery.ReliableSequenced);
        }

        private void ApplyState(ulong clientId, MemberState s)
        {
            var m = Lobby.Join(clientId, s.name, SafeLook(s.look));
            if (m == null) return; // no free slots (the session lets in at most 4 anyway)
            // the service id is taken once and must be the client's own: not the host's, not another member's
            string auth = s.authId ?? "";
            if (string.IsNullOrEmpty(m.authId) && auth.Length <= 64 && auth != MyAuthId && !Lobby.members.Any(o => o != m && o.authId == auth))
                m.authId = auth;
            m.money = Mathf.Max(-1, s.money); // display only: the host never pays or charges by it
            float seat = NetGuard.Finite(s.startSeat) ? Mathf.Clamp(s.startSeat, -1f, 64f) : -1f;
            int team = s.team == 0 || s.team == 1 ? s.team : -1;
            Lobby.SetReady(clientId, s.ready, seat, team);
        }

        // ------------------------------------------------------------------ message handling

        private void OnState(ulong sender, FastBufferReader r)
        {
            if (!_nm.IsServer || !FromTrusted(sender, MsgState, 4f, 8f)) return;
            MemberState s;
            try
            {
                r.ReadValueSafe(out string json);
                if (json == null || json.Length > NetGuard.MaxClientMessage) return;
                s = JsonUtility.FromJson<MemberState>(json);
            }
            catch (Exception)
            {
                NetGuard.Warn(sender, "broken state");
                return;
            }

            if (s == null) return;
            ApplyState(sender, s);
            LobbyUpdated();
        }

        private static string MyAuthId => AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : "";

        /// <summary>Only known items in the right slots; anything else — the default one (a fake id can't break the avatar).</summary>
        private static Appearance SafeLook(Appearance look)
        {
            var safe = new Appearance();
            if (look == null) return safe;
            foreach (CosmeticSlot slot in Enum.GetValues(typeof(CosmeticSlot)))
            {
                var item = CosmeticCatalog.Get(look.Get(slot));
                if (item != null && item.Slot == slot) safe.Set(slot, item.Id);
            }

            return safe;
        }

        private void OnLobby(ulong sender, FastBufferReader r)
        {
            if (_nm.IsServer || sender != NetworkManager.ServerClientId) return;
            OnlineLobby lobby;
            try
            {
                r.ReadValueSafe(out string json);
                lobby = JsonUtility.FromJson<OnlineLobby>(json);
            }
            catch (Exception)
            {
                return;
            }

            if (lobby?.members == null) return;
            Lobby = lobby;
            foreach (int slot in new List<int>(_poses.Keys))
                if (Lobby.FindSlot(slot) == null) _poses.Remove(slot);
            LobbyChanged?.Invoke();
            FireJoined();
        }

        private void OnPose(ulong sender, FastBufferReader r)
        {
            if (!_nm.IsServer || !FromTrusted(sender, MsgPose, 30f, 45f)) return;
            var m = Lobby.Find(sender);
            if (m == null) return;
            try
            {
                if (SafePose(ReadPose(ref r), out var pose)) _poses[m.slot] = pose;
                else NetGuard.Warn(sender, "impossible position");
            }
            catch (Exception)
            {
                NetGuard.Warn(sender, "broken position");
            }
        }

        /// <summary>A position inside the room with finite numbers; the chair index — an existing chair or −1.</summary>
        private static bool SafePose(HubPose p, out HubPose safe)
        {
            safe = p;
            if (!NetGuard.Finite(p.X) || !NetGuard.Finite(p.Z) || !NetGuard.Finite(p.Yaw) || !NetGuard.Finite(p.Walk)) return false;
            safe.X = Mathf.Clamp(p.X, -RoomHalf, RoomHalf);
            safe.Z = Mathf.Clamp(p.Z, -RoomHalf, RoomHalf);
            safe.Walk = Mathf.Clamp(p.Walk, 0f, 20f);
            safe.Yaw = Mathf.Repeat(p.Yaw, 360f);
            if (safe.Seat < -1 || safe.Seat >= PocketHex.Gameplay.HubLayout.Seats.Length) safe.Seat = -1;
            return true;
        }

        private const float RoomHalf = 8f; // the room is 12 × 9.2 m around the origin

        private void OnPoses(ulong sender, FastBufferReader r)
        {
            if (_nm.IsServer || sender != NetworkManager.ServerClientId) return;
            try
            {
                r.ReadValueSafe(out byte count);
                int mine = Me?.slot ?? -1;
                for (int i = 0; i < count && i < OnlineLobby.MaxMembers; i++)
                {
                    r.ReadValueSafe(out byte slot);
                    if (SafePose(ReadPose(ref r), out var pose) && slot != mine && slot < OnlineLobby.MaxMembers) _poses[slot] = pose;
                }
            }
            catch (Exception)
            {
                // a cut packet: keep the poses we have
            }
        }

        private void OnAct(ulong sender, FastBufferReader r)
        {
            if (!FromTrusted(sender, MsgAct, 4f, 8f)) return; // bet changes come at most twice a second
            try
            {
                if (_nm.IsServer)
                {
                    r.ReadValueSafe(out byte act);
                    r.ReadValueSafe(out int seat);
                    var m = Lobby.Find(sender);
                    if (m == null || !SafeAct((HubAct)act, seat)) return;
                    ActReceived?.Invoke(m.slot, (HubAct)act, seat);
                    BroadcastAct(m.slot, (HubAct)act, seat, except: sender);
                }
                else
                {
                    r.ReadValueSafe(out byte slot);
                    r.ReadValueSafe(out byte act);
                    r.ReadValueSafe(out int seat);
                    if (SafeAct((HubAct)act, seat)) ActReceived?.Invoke(slot, (HubAct)act, seat);
                }
            }
            catch (Exception)
            {
                NetGuard.Warn(sender, "broken action");
            }
        }

        /// <summary>A known action; for the roulette — a real wheel number (0..36) and color.</summary>
        private static bool SafeAct(HubAct act, int seat)
        {
            if (!Enum.IsDefined(typeof(HubAct), act)) return false;
            if (act == HubAct.Bet || act == HubAct.Dice) return seat >= 0;
            if (act != HubAct.Roulette) return true;
            var (color, number, _) = PocketHex.Gameplay.RouletteMachine.UnpackSpin(seat);
            return Enum.IsDefined(typeof(RouletteColor), color) && number <= 36;
        }

        private void BroadcastAct(int slot, HubAct act, int seat, ulong except) =>
            SendToClients(MsgAct, (ref FastBufferWriter w) =>
            {
                w.WriteValueSafe((byte)slot);
                w.WriteValueSafe((byte)act);
                w.WriteValueSafe(seat);
            }, NetworkDelivery.Reliable, except);

        private static HubPose ReadPose(ref FastBufferReader r)
        {
            r.ReadValueSafe(out float x);
            r.ReadValueSafe(out float z);
            r.ReadValueSafe(out float yaw);
            r.ReadValueSafe(out float walk);
            r.ReadValueSafe(out sbyte seat);
            return new HubPose { X = x, Z = z, Yaw = yaw, Walk = walk, Seat = seat, Time = UnityEngine.Time.unscaledTime };
        }

        private static void WritePose(ref FastBufferWriter w, HubPose p)
        {
            w.WriteValueSafe(p.X);
            w.WriteValueSafe(p.Z);
            w.WriteValueSafe(p.Yaw);
            w.WriteValueSafe(p.Walk);
            w.WriteValueSafe((sbyte)p.Seat);
        }

        /// <summary>Host: the roster changed — broadcast it and tell our own game.</summary>
        private void LobbyUpdated()
        {
            if (!IsHost || State != Status.Online) return;
            BroadcastLobby();
            LobbyChanged?.Invoke();
            FireJoined();
        }

        private void BroadcastLobby()
        {
            _nextLobby = Time.unscaledTime + LobbyRate;
            string json = JsonUtility.ToJson(Lobby);
            SendToClients(MsgLobby, (ref FastBufferWriter w) => w.WriteValueSafe(json), NetworkDelivery.ReliableFragmentedSequenced, _nm.LocalClientId);
        }

        private void FireJoined()
        {
            if (_joinedFired || Me == null) return;
            _joinedFired = true;
            Joined?.Invoke();
        }

        // ------------------------------------------------------------------ sending

        private delegate void Writer(ref FastBufferWriter w);

        private void Send(string msg, ulong to, Writer write, NetworkDelivery delivery)
        {
            if (_nm == null || _nm.CustomMessagingManager == null) return;
            var w = new FastBufferWriter(256, Allocator.Temp, 64 * 1024);
            try
            {
                write(ref w);
                _nm.CustomMessagingManager.SendNamedMessage(msg, to, w, delivery);
            }
            finally
            {
                w.Dispose();
            }
        }

        /// <summary>Host: to all connected clients except except.</summary>
        private void SendToClients(string msg, Writer write, NetworkDelivery delivery, ulong except)
        {
            if (_nm == null || !_nm.IsServer) return;
            foreach (var id in _nm.ConnectedClientsIds)
                if (id != except) Send(msg, id, write, delivery);
        }

        private void Update()
        {
            if (State == Status.Connecting || _nm == null) return;
            if (State != Status.Online) return;

            // the client never got a slot in the room
            if (!IsHost && Me == null && Time.unscaledTime > _joinDeadline)
            {
                LostConnection(Loc.T("Couldn't join the room."));
                return;
            }

            // money changed (roulette, a won match) — the others see the new amount next to the nickname
            int money = PocketHex.App.ProfileStore.Current != null ? PocketHex.App.ProfileStore.Current.money : -1;
            if (money != _sentMoney)
            {
                _sentMoney = money;
                PushState();
            }

            float now = Time.unscaledTime;
            if (now >= _nextPose)
            {
                _nextPose = now + PoseRate;
                if (IsHost)
                {
                    var me = Me;
                    if (me != null && _hasLocalPose) _poses[me.slot] = _localPose;
                    if (_poses.Count > 0)
                        SendToClients(MsgPoses, (ref FastBufferWriter w) =>
                        {
                            w.WriteValueSafe((byte)_poses.Count);
                            foreach (var kv in _poses)
                            {
                                w.WriteValueSafe((byte)kv.Key);
                                WritePose(ref w, kv.Value);
                            }
                        }, NetworkDelivery.UnreliableSequenced, _nm.LocalClientId);
                }
                else if (_hasLocalPose && _nm.IsConnectedClient && Me != null)
                    Send(MsgPose, NetworkManager.ServerClientId, (ref FastBufferWriter w) => WritePose(ref w, _localPose), NetworkDelivery.UnreliableSequenced);
            }

            if (IsHost && now >= _nextLobby) BroadcastLobby();
            if (_trace && now >= _nextTrace)
            {
                _nextTrace = now + 2f;
                Debug.Log("[Net-trace] " + DebugState());
            }
        }

        private void OnApplicationQuit()
        {
            if (State == Status.Offline) return;
            _leaving = true;
            // the game was closed — report at once: the host closes the room, a guest leaves it
            if (_session != null) _ = IsHost ? _session.AsHost().DeleteAsync() : _session.LeaveAsync();
            if (_nm != null && _nm.IsListening) _nm.Shutdown();
        }

        // ------------------------------------------------------------------ debug (DevBridge)

        public static string DebugState()
        {
            var s = Instance;
            if (s == null) return "no network";
            string members = string.Join(", ", s.Lobby.members.ConvertAll(m => $"{m.slot}:{m.name}{(m.ready ? $" ready@{m.startSeat:0.0}" : "")}{(m.clientId == s.LocalClientId ? " (me)" : "")}"));
            string poses = string.Join(" ", System.Linq.Enumerable.Select(s._poses, kv => $"{kv.Key}:({kv.Value.X:0.0},{kv.Value.Z:0.0}{(kv.Value.Seat >= 0 ? " sit" + kv.Value.Seat : "")})"));
            return $"{s.State} {(s.IsHost ? "host" : "client")} code={s.Code} [{members}] poses=[{poses}] error={s.LastError}";
        }
    }
}
