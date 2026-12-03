using PocketHex.Audio;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PocketHex.Core;
using PocketHex.Net;
using PocketHex.Simulation;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Online match (added to GameManager when the game runs online).
    ///
    /// All copies of the game run the same rules (GameManager, CardController) — the same commands
    /// in the same order give the same match. The host sets the order:
    ///  • a client doesn't run its own commands, it sends them to the host (bl.c); the host runs them and broadcasts (bl.m);
    ///  • whatever depends on time and physics is decided only by the host and sent as an event on the same bl.m channel:
    ///    end of the card window, "time's up", the shot result (with the positions of all balls), early match end;
    ///  • only the host computes physics: while balls roll it sends their positions (bl.balls, 20 times per second),
    ///    clients' tables don't compute physics, they show what was sent;
    ///  • the shooter sends their aim (bl.aim) — the others see them walk around the table and aim.
    /// A client applies what arrives in order; if its game hasn't "reached" the right place yet
    /// (e.g. its card window isn't open yet), the command waits in the queue.
    /// </summary>
    public sealed class NetMatch : MonoBehaviour
    {
        private const string MsgMatch = "bl.m", MsgCommand = "bl.c", MsgBalls = "bl.balls", MsgAim = "bl.aim";
        private const float BallRate = 1f / 20f, AimRate = 1f / 15f, QueueGiveUp = 20f;

        private enum Kind : byte
        {
            Command = 1,
            WindowClosed = 2,
            TimeOut = 3,
            ShotResult = 4,
            EndMatch = 5,
            StartMatch = 6,
            PlayerLeft = 7,
            LateDrop = 8,
        }

        private GameManager _game;
        private NetSession _net;
        private TablePhysics _table;
        private readonly Queue<(Func<bool> apply, string what)> _queue = new Queue<(Func<bool>, string)>();
        private float _headSince = -1f;
        private bool _participant;           // this player takes part in the running match (not a spectator)
        private float _nextBalls, _nextAim, _nextIdleBalls;
        private readonly Dictionary<int, (Vector3 pos, Quaternion rot)> _ballTargets = new Dictionary<int, (Vector3, Quaternion)>();

        public bool IsHost => _net != null && _net.IsHost;

        /// <summary>The host sent the match start (HubController starts the match).</summary>
        public event Action<OnlineMatchStart> MatchStarting;

        public void Init(GameManager game, NetSession net)
        {
            _game = game;
            _net = net;
            _table = game.Table;
            if (!IsHost) _table.AutoStep = false; // on a client the host moves the balls
            _net.RegisterMessage(MsgMatch, OnMatchMessage);
            _net.RegisterMessage(MsgCommand, OnClientCommand);
            _net.RegisterMessage(MsgBalls, OnBalls);
            _net.RegisterMessage(MsgAim, OnAim);
            _net.LobbyChanged += OnLobbyChanged;
            if (IsHost)
            {
                _game.Commands.Executed += BroadcastCommand;
                _table.EventRaised += CollectSoundEvent; // ball hits — to the guests along with the positions (for sound)
            }
        }

        // host: ball-on-ball and cushion hits since the last position broadcast
        private readonly List<(byte type, Vector3 at, float speed)> _soundEvents = new List<(byte, Vector3, float)>();

        private void CollectSoundEvent(ShotEvent e)
        {
            if (e.Type == ShotEventType.Pocketed || _soundEvents.Count >= 24) return; // a guest hears the pocket itself from the positions
            var ball = _table.Find(e.BallA);
            if (ball != null) _soundEvents.Add(((byte)e.Type, ball.transform.position - _table.transform.position, e.ImpactSpeed));
        }

        private void OnDestroy()
        {
            if (_table != null) _table.EventRaised -= CollectSoundEvent;
            if (_net == null) return;
            _net.UnregisterMessage(MsgMatch);
            _net.UnregisterMessage(MsgCommand);
            _net.UnregisterMessage(MsgBalls);
            _net.UnregisterMessage(MsgAim);
            _net.LobbyChanged -= OnLobbyChanged;
        }

        // ------------------------------------------------------------------ match start

        /// <summary>Host: everyone is ready — broadcast the roster and the seed, start locally.</summary>
        public void HostStartMatch()
        {
            var start = OnlineMatchStart.From(_net.Lobby, new System.Random().Next(), PocketHex.App.GameSettings.Mode);
            _net.SetMatchRunning(true);
            string json = JsonUtility.ToJson(start);
            SendEvent(Kind.StartMatch, w => w.Write(json));
            _participant = true;
            MatchStarting?.Invoke(start);
        }

        // ------------------------------------------------------------------ commands

        /// <summary>Client: our own command goes to the host (runs everywhere once the host broadcasts it).</summary>
        public void SendCommand(IGameCommand cmd)
        {
            var data = Pack(w => WriteCommand(w, cmd));
            _net.SendToHost(MsgCommand, data);
        }

        /// <summary>Host: a command from a client — check that it commands itself, and run it.</summary>
        private void OnClientCommand(ulong sender, byte[] data)
        {
            if (!IsHost || _game.Match == null) return;
            var cmd = Unpack(data, ReadCommand);
            if (cmd == null || cmd.Issuer.Value != _net.SlotOf(sender)) return;
            _game.Commands.Submit(cmd); // accepted — broadcast via Executed
        }

        private void BroadcastCommand(IGameCommand cmd) => SendEvent(Kind.Command, w => WriteCommand(w, cmd));

        // ------------------------------------------------------------------ host events

        public void SendWindowClosed(int turn) => SendEvent(Kind.WindowClosed, w => w.Write(turn));
        public void SendTimeOut(int turn) => SendEvent(Kind.TimeOut, w => w.Write(turn));
        public void SendEndMatch() => SendEvent(Kind.EndMatch, w => { });

        /// <summary>A ball dropped between shots: whose point it is (the last shooter's slot) and which ball.</summary>
        public void SendLateDrop(int turn, int shooterSlot, int ball, int pocket) => SendEvent(Kind.LateDrop, w =>
        {
            w.Write(turn);
            w.Write(shooterSlot);
            w.Write(ball);
            w.Write(pocket);
        });

        public void SendShotResult(int turn, ShotOutcome outcome) => SendEvent(Kind.ShotResult, w =>
        {
            w.Write(turn);
            WriteOutcome(w, outcome);
            WriteBalls(w, withVelocity: false);
        });

        private void SendEvent(Kind kind, Action<BinaryWriter> body)
        {
            if (!IsHost) return;
            _net.SendToClients(MsgMatch, Pack(w =>
            {
                w.Write((byte)kind);
                body(w);
            }));
        }

        // ------------------------------------------------------------------ client: receiving and queue

        private void OnMatchMessage(ulong sender, byte[] data)
        {
            if (IsHost) return;
            using var r = new BinaryReader(new MemoryStream(data));
            var kind = (Kind)r.ReadByte();
            switch (kind)
            {
                case Kind.StartMatch:
                {
                    var start = JsonUtility.FromJson<OnlineMatchStart>(r.ReadString());
                    var me = _net.Me;
                    _participant = me != null && start.players.Any(p => p.slot == me.slot);
                    _queue.Clear();
                    if (_participant) MatchStarting?.Invoke(start);
                    return;
                }
                case Kind.PlayerLeft:
                {
                    int slot = r.ReadInt32();
                    Enqueue(() => _game.Match != null && _game.MarkLeft(slot), $"left {slot}");
                    return;
                }
            }

            if (!_participant) return; // spectator: not our match, we only see the balls
            switch (kind)
            {
                case Kind.Command:
                {
                    var cmd = ReadCommand(r);
                    if (cmd != null) Enqueue(() => _game.Match != null && _game.Commands.Submit(cmd), cmd.ToString());
                    break;
                }
                case Kind.WindowClosed:
                {
                    int turn = r.ReadInt32();
                    Enqueue(() => _game.Cards != null && _game.Cards.HostClosedWindow(turn), $"window closed, turn {turn}");
                    break;
                }
                case Kind.TimeOut:
                {
                    int turn = r.ReadInt32();
                    Enqueue(() => _game.ReplicaTimeOut(turn), $"time out, turn {turn}");
                    break;
                }
                case Kind.ShotResult:
                {
                    int turn = r.ReadInt32();
                    var outcome = ReadOutcome(r);
                    var balls = ReadBalls(r);
                    Enqueue(() => _game.ReplicaShotResult(turn, outcome, () => ApplyBalls(balls, snap: true)), $"shot result, turn {turn}");
                    break;
                }
                case Kind.EndMatch:
                    Enqueue(() => _game.ForceEnd(), "match end");
                    break;
                case Kind.LateDrop:
                {
                    int turn = r.ReadInt32(), shooter = r.ReadInt32(), ball = r.ReadInt32(), pocket = r.ReadInt32();
                    if (ball < 0 || ball > 15) break; // NetGuard-style: only a real ball
                    Enqueue(() => _game.Match != null && _game.Match.TurnNumber >= turn && _game.LateDrop(shooter, ball, pocket), $"late drop {ball}, turn {turn}");
                    break;
                }
            }
        }

        private void Enqueue(Func<bool> apply, string what) => _queue.Enqueue((apply, what));

        private void ProcessQueue()
        {
            while (_queue.Count > 0)
            {
                var head = _queue.Peek();
                if (!head.apply())
                {
                    // this client's game hasn't reached the right place yet — wait
                    if (_headSince < 0f) _headSince = Time.unscaledTime;
                    if (Time.unscaledTime - _headSince < QueueGiveUp) return;
                    Debug.LogWarning($"[Net-match] could not apply '{head.what}' — skipping");
                }

                _queue.Dequeue();
                _headSince = -1f;
            }
        }

        // ------------------------------------------------------------------ players leaving (host)

        private void OnLobbyChanged()
        {
            if (!IsHost || _game.Match == null || _game.Match.IsOver) return;
            foreach (var p in _game.Roster.Players)
            {
                if (p.Left || _net.Lobby.FindSlot(p.Id.Value) != null) continue;
                SendEvent(Kind.PlayerLeft, w => w.Write(p.Id.Value));
                _game.MarkLeft(p.Id.Value);
            }

            // only one player is left at the table — the match is over
            if (_game.Roster.Players.Count(p => !p.Left) < 2 && !_game.Match.IsOver)
            {
                SendEndMatch();
                _game.ForceEnd();
            }
        }

        // ------------------------------------------------------------------ balls

        private void OnBalls(ulong sender, byte[] data)
        {
            if (IsHost) return;
            using var r = new BinaryReader(new MemoryStream(data));
            ApplyBalls(ReadBalls(r), snap: false);
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            int n = r.ReadByte();
            var origin = _table.transform.position;
            for (int i = 0; i < n; i++)
            {
                var type = (ShotEventType)r.ReadByte();
                var at = origin + new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                TableSounds.Play(type, at, r.ReadSingle());
            }
        }

        private void ApplyBalls(List<(int number, Vector3 local, Quaternion rot, bool pocketed, int pocket)> balls, bool snap)
        {
            var origin = _table.transform.position;
            foreach (var b in balls)
            {
                var ball = _table.Find(b.number);
                if (ball == null) continue;
                if (b.pocketed)
                {
                    _ballTargets.Remove(b.number);
                    if (!ball.Pocketed)
                    {
                        var pockets = Table.TableColliders.PocketCenters(_table.Table);
                        int i = Mathf.Clamp(b.pocket, 0, pockets.Length - 1);
                        TableSounds.Play(ShotEventType.Pocketed, ball.transform.position, 1f);
                        ball.SendToPocket(i, _table.ToWorld(pockets[i], -_table.Table.ballRadius * 3f));
                    }

                    continue;
                }

                var world = origin + b.local;
                if (ball.Pocketed) ball.ResetTo(world); // put back on the table (the cue ball after a foul)
                if (snap)
                {
                    _ballTargets.Remove(b.number);
                    ball.ApplyState(new Ball.State { LocalPosition = b.local, Rotation = b.rot, PocketIndex = -1 }, origin);
                }
                else _ballTargets[b.number] = (world, b.rot);
            }
        }

        private void SmoothBalls()
        {
            if (_ballTargets.Count == 0) return;
            float k = 1f - Mathf.Exp(-25f * Time.unscaledDeltaTime);
            foreach (var kv in _ballTargets)
            {
                var ball = _table.Find(kv.Key);
                if (ball == null || ball.Pocketed) continue;
                ball.transform.position = Vector3.Lerp(ball.transform.position, kv.Value.pos, k);
                ball.transform.rotation = Quaternion.Slerp(ball.transform.rotation, kv.Value.rot, k);
            }
        }

        // ------------------------------------------------------------------ the shooter's aim

        private void OnAim(ulong sender, byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int slot = r.ReadByte();
            float seat = r.ReadSingle(), angle = r.ReadSingle(), power = r.ReadSingle();
            if (!NetGuard.Finite(seat) || !NetGuard.Finite(angle) || !NetGuard.Finite(power)) return;
            Vector2? placing = null; // Ball in Hand: where the shooter moves the cue ball (optional tail)
            if (r.BaseStream.Length - r.BaseStream.Position >= 8)
            {
                float px = r.ReadSingle(), py = r.ReadSingle();
                if (NetGuard.Finite(px) && NetGuard.Finite(py)) placing = new Vector2(Mathf.Clamp(px, -3f, 3f), Mathf.Clamp(py, -3f, 3f));
            }
            power = Mathf.Clamp01(power);
            if (IsHost)
            {
                if (slot != _net.SlotOf(sender)) return;
                _net.SendToClients(MsgAim, data, reliable: false, except: sender); // forward to the others
            }

            _game.RemoteAim(slot, seat, angle, power, placing);
        }

        private void SendAim()
        {
            if (!_game.TryGetLocalAim(out float seat, out float angle, out float power)) return;
            var me = _game.LocalPlayer;
            var data = Pack(w =>
            {
                w.Write((byte)me.Id.Value);
                w.Write(seat);
                w.Write(angle);
                w.Write(power);
                if (_game.TryGetLocalPlacement(out var spot))
                {
                    w.Write(spot.x);
                    w.Write(spot.y);
                }
            });
            if (IsHost) _net.SendToClients(MsgAim, data, reliable: false);
            else _net.SendToHost(MsgAim, data, reliable: false);
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            if (_net == null || !NetSession.IsOnline) return;
            float now = Time.unscaledTime;

            if (IsHost)
            {
                // balls: while rolling — 20 times per second, at rest — once per second (for spectators and late joiners)
                bool moving = _table.ShotInProgress || _soundEvents.Count > 0;
                if ((moving && now >= _nextBalls) || now >= _nextIdleBalls)
                {
                    _nextBalls = now + BallRate;
                    _nextIdleBalls = now + 1f;
                    _net.SendToClients(MsgBalls, Pack(w =>
                    {
                        WriteBalls(w, withVelocity: false);
                        w.Write((byte)_soundEvents.Count);
                        foreach (var (type, at, speed) in _soundEvents)
                        {
                            w.Write(type);
                            w.Write(at.x); w.Write(at.y); w.Write(at.z);
                            w.Write(speed);
                        }
                    }), reliable: false);
                    _soundEvents.Clear();
                }
            }
            else
            {
                ProcessQueue();
                SmoothBalls();
            }

            if (_game.Match != null && now >= _nextAim)
            {
                _nextAim = now + AimRate;
                SendAim();
            }
        }

        // ------------------------------------------------------------------ packing

        private static byte[] Pack(Action<BinaryWriter> write)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) write(w);
            return ms.ToArray();
        }

        private static T Unpack<T>(byte[] data, Func<BinaryReader, T> read)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            return read(r);
        }

        public static void WriteCommand(BinaryWriter w, IGameCommand cmd)
        {
            switch (cmd)
            {
                case ShotCommand s:
                    w.Write((byte)1); w.Write(s.Issuer.Value); w.Write(s.Angle); w.Write(s.Power); w.Write(s.TopSpin);
                    break;
                case PickCardCommand p:
                    w.Write((byte)2); w.Write(p.Issuer.Value); w.Write(p.OfferIndex);
                    break;
                case PlayCardCommand c:
                    w.Write((byte)3); w.Write(c.Issuer.Value); w.Write((int)c.Card); w.Write(c.Pocket);
                    break;
                case ChangeSeatCommand c:
                    w.Write((byte)4); w.Write(c.Issuer.Value); w.Write(c.SeatIndex);
                    break;
                case EndCardsCommand e:
                    w.Write((byte)5); w.Write(e.Issuer.Value);
                    break;
                case PlaceCueBallCommand p:
                    w.Write((byte)6); w.Write(p.Issuer.Value); w.Write(p.X); w.Write(p.Y);
                    break;
                default:
                    throw new ArgumentException($"Command {cmd.GetType().Name} is not sent over the network");
            }
        }

        public static IGameCommand ReadCommand(BinaryReader r)
        {
            byte type = r.ReadByte();
            var issuer = new PlayerId(r.ReadInt32());
            switch (type)
            {
                case 1:
                {
                    double angle = r.ReadDouble(), power = r.ReadDouble(), spin = r.ReadDouble();
                    // NaN or ∞ would break the physics for the whole room
                    return NetGuard.Finite(angle) && NetGuard.Finite(power) && NetGuard.Finite(spin) ? new ShotCommand(issuer, angle, power, spin) : null;
                }
                case 2: return new PickCardCommand(issuer, r.ReadInt32());
                case 3: return new PlayCardCommand(issuer, (CardId)r.ReadInt32(), r.ReadInt32());
                case 4: return new ChangeSeatCommand(issuer, r.ReadInt32());
                case 5: return new EndCardsCommand(issuer);
                case 6:
                {
                    float x = r.ReadSingle(), y = r.ReadSingle();
                    return NetGuard.Finite(x) && NetGuard.Finite(y) ? new PlaceCueBallCommand(issuer, x, y) : null;
                }
                default: return null;
            }
        }

        public static void WriteOutcome(BinaryWriter w, ShotOutcome o)
        {
            w.Write(o.FirstContactBall);
            w.Write(o.CueBallPocketed);
            w.Write(o.CushionHits);
            w.Write(o.Duration);
            w.Write(o.TimedOut);
            w.Write(o.PocketedBalls.Count);
            foreach (int n in o.PocketedBalls) w.Write(n);
        }

        public static ShotOutcome ReadOutcome(BinaryReader r)
        {
            var o = new ShotOutcome
            {
                FirstContactBall = r.ReadInt32(),
                CueBallPocketed = r.ReadBoolean(),
                CushionHits = r.ReadInt32(),
                Duration = r.ReadSingle(),
                TimedOut = r.ReadBoolean(),
            };
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) o.PocketedBalls.Add(r.ReadInt32());
            return o;
        }

        private void WriteBalls(BinaryWriter w, bool withVelocity)
        {
            var origin = _table.transform.position;
            w.Write((byte)_table.Balls.Count);
            foreach (var b in _table.Balls)
            {
                var local = b.transform.position - origin;
                var q = b.transform.rotation;
                w.Write((byte)b.Number);
                w.Write(b.Pocketed);
                w.Write((sbyte)b.PocketIndex);
                w.Write(local.x); w.Write(local.y); w.Write(local.z);
                w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
            }
        }

        private static List<(int number, Vector3 local, Quaternion rot, bool pocketed, int pocket)> ReadBalls(BinaryReader r)
        {
            int count = r.ReadByte();
            var list = new List<(int, Vector3, Quaternion, bool, int)>(count);
            for (int i = 0; i < count; i++)
            {
                int number = r.ReadByte();
                bool pocketed = r.ReadBoolean();
                int pocket = r.ReadSByte();
                var local = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var rot = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                list.Add((number, local, rot, pocketed, pocket));
            }

            return list;
        }

        // ------------------------------------------------------------------ debug

        public string DebugState() => $"{(IsHost ? "host" : "client")} participant={_participant} queue={_queue.Count}{(_queue.Count > 0 ? $" (waiting: {_queue.Peek().what})" : "")}";
    }
}
