using PocketHex.Core;
using PocketHex.Audio;
using System.Collections.Generic;
using System.IO;
using PocketHex.Net;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PocketHex.App
{
    /// <summary>
    /// Online room chat (lives next to NetSession, works both in the room and in the match).
    /// T — write, Enter — send, Esc — cancel. Messages at the bottom left fade after 10 s;
    /// while typing, the last 8 are visible. Players joining and leaving — grey lines.
    /// Network: client → host «bl.say» (text), the host checks it and broadcasts «bl.chat» (slot + text) to everyone.
    /// </summary>
    public sealed class ChatBox : MonoBehaviour
    {
        public const int MaxLength = 100;
        private const float ShowSeconds = 10f;
        private const int MaxLines = 8, FontSize = 17;
        private const string MsgSay = "bl.say", MsgChat = "bl.chat";

        // the same slot colors as the players in the match (GameManager.playerColors by default)
        private static readonly Color[] SlotColors =
        {
            new Color(0.93f, 0.42f, 0.2f),
            new Color(0.25f, 0.5f, 0.85f),
            new Color(0.4f, 0.75f, 0.35f),
            new Color(0.95f, 0.78f, 0.25f),
        };

        private static readonly Color SystemColor = new Color(0.8f, 0.8f, 0.8f);

        /// <summary>A message is being typed — the game controls ignore keys.</summary>
        public static bool Typing { get; private set; }

        private static int _closedFrame = -10;
        private static readonly bool Trace = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bl-trace") >= 0;

        /// <summary>The keyboard is taken by the chat (including the frame it was closed with Enter or Esc).</summary>
        public static bool Captures => Typing || Time.frameCount - _closedFrame <= 1;

        private readonly List<(string who, Color color, string text, float time)> _lines = new List<(string, Color, string, float)>();
        private readonly Dictionary<ulong, string> _known = new Dictionary<ulong, string>();
        private NetSession _net;
        private string _draft = "";
        private bool _focusPending;
        private int _openFrame;
        private bool _knownReady;

        private void Start()
        {
            _net = GetComponent<NetSession>();
            _net.RegisterMessage(MsgSay, OnSay);
            _net.RegisterMessage(MsgChat, OnChat);
            _net.LobbyChanged += OnLobbyChanged;
        }

        private void OnDestroy()
        {
            if (_net != null) _net.LobbyChanged -= OnLobbyChanged;
        }

        private static bool InGame => SceneManager.GetActiveScene().name == SceneNames.Game;

        private void Update()
        {
            if (!NetSession.IsOnline)
            {
                // left the room — the chat is clean for the next one
                Typing = false;
                _lines.Clear();
                _known.Clear();
                _knownReady = false;
                return;
            }

            var kb = Keyboard.current;
            if (!Typing && InGame && kb != null && Controls.Pressed(Control.Chat) && Time.frameCount - _closedFrame > 1)
            {
                Typing = true;
                _draft = "";
                _focusPending = true;
                _openFrame = Time.frameCount;
            }
        }

        private void Close()
        {
            Typing = false;
            _closedFrame = Time.frameCount;
            GUI.FocusControl(null);
        }

        // ------------------------------------------------------------------ network

        private void Send(string raw)
        {
            string text = Clean(raw);
            if (text.Length == 0) return;
            if (_net.IsHost)
            {
                var me = _net.Me;
                if (me == null) return;
                Deliver(me.slot, text);
                Broadcast(me.slot, text);
            }
            else _net.SendToHost(MsgSay, Pack(w => w.Write(text)));
        }

        /// <summary>Host: a message from a player — check it and broadcast to everyone (including the sender).</summary>
        private void OnSay(ulong sender, byte[] data)
        {
            if (!_net.IsHost) return;
            int slot = _net.SlotOf(sender);
            if (slot < 0) return;
            if (sender != _net.LocalClientId && !PocketHex.Net.NetGuard.Allow(sender, "chat", 0.5f, 4f)) return; // anti-spam: 4 at once, then one per 2 s
            string text;
            using (var r = new BinaryReader(new MemoryStream(data))) text = Clean(r.ReadString());
            if (text.Length == 0) return;
            Deliver(slot, text);
            Broadcast(slot, text);
        }

        private void Broadcast(int slot, string text) =>
            _net.SendToClients(MsgChat, Pack(w =>
            {
                w.Write((byte)slot);
                w.Write(text);
            })); // to all clients (the host already showed it locally)

        private void OnChat(ulong sender, byte[] data)
        {
            if (_net.IsHost) return;
            using var r = new BinaryReader(new MemoryStream(data));
            int slot = r.ReadByte();
            Deliver(slot, Clean(r.ReadString()));
        }

        private void Deliver(int slot, string text)
        {
            var m = _net.Lobby.FindSlot(slot);
            Add(m != null ? m.name : "?", SlotColors[Mathf.Abs(slot) % SlotColors.Length], text);
        }

        /// <summary>Who joined and left — a grey line in the chat.</summary>
        private void OnLobbyChanged()
        {
            var now = new Dictionary<ulong, string>();
            foreach (var m in _net.Lobby.members) now[m.clientId] = m.name;
            if (_knownReady)
            {
                foreach (var kv in now)
                    if (!_known.ContainsKey(kv.Key)) Add(null, SystemColor, Loc.F("{0} joined the room", kv.Value));
                foreach (var kv in _known)
                    if (!now.ContainsKey(kv.Key)) Add(null, SystemColor, Loc.F("{0} left the room", kv.Value));
            }

            _known.Clear();
            foreach (var kv in now) _known[kv.Key] = kv.Value;
            _knownReady = true;
        }

        private void Add(string who, Color color, string text)
        {
            _lines.Add((who, color, text, Time.unscaledTime));
            Sfx.Play(SoundId.ChatPop);
            if (Trace) Debug.Log($"[Chat] {who ?? "*"}: {text}");
            if (_lines.Count > 30) _lines.RemoveAt(0);
        }

        /// <summary>No control characters, no extra spaces, no longer than 100 characters.</summary>
        public static string Clean(string raw)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw ?? "")
            {
                if (sb.Length >= MaxLength) break;
                if (char.IsControl(c)) continue;
                if (c == '<' || c == '>') continue; // no rich-text tags: <size=500> or <color> in a message would take over everyone's screen
                if (c == ' ' && (sb.Length == 0 || sb[sb.Length - 1] == ' ')) continue;
                sb.Append(c);
            }

            return sb.ToString().Trim();
        }

        private static byte[] Pack(System.Action<BinaryWriter> write)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) write(w);
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ UI

        private GUIStyle _field;

        /// <summary>Split text by words into lines no wider than width.</summary>
        private static List<string> Wrap(string text, float width)
        {
            var rows = new List<string>();
            string cur = "";
            foreach (var word in (text ?? "").Split(' '))
            {
                string next = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && Gui.MeasureText(next, FontSize) > width)
                {
                    rows.Add(cur);
                    cur = word;
                }
                else cur = next;
            }

            rows.Add(cur);
            return rows;
        }

        private void OnGUI()
        {
            if (!NetSession.IsOnline || !InGame) return;
            Gui.Begin();
            GUI.depth = -30; // above the match and the cards

            if (Typing) HandleKeys();

            // lines: bottom to top; while typing — all recent ones, otherwise only fresh ones (fading)
            float x = 16f, y = Gui.Height - (Typing ? 92f : 62f);
            int shown = 0;
            for (int i = _lines.Count - 1; i >= 0 && shown < MaxLines; i--)
            {
                var line = _lines[i];
                float age = Time.unscaledTime - line.time;
                if (!Typing && age > ShowSeconds) break;
                float alpha = Typing ? 1f : Mathf.Clamp01((ShowSeconds - age) / 1.5f);
                // a long message — several lines (no wider than 460 pixels: in the match the power bar is in the middle, cards on the right)
                const float maxW = 460f;
                string who = line.who != null ? line.who + ": " : null;
                float nameW = who != null ? Gui.MeasureText(who, FontSize) : 0f;
                var rows = Wrap(line.text, maxW - nameW);
                y -= 24f * rows.Count;
                if (who != null) Gui.OutlinedLabel(new Rect(x, y, nameW + 4, 24), who, FontSize, Fade(Color.white, alpha), TextAnchor.MiddleLeft);
                for (int k = 0; k < rows.Count; k++)
                    Gui.OutlinedLabel(new Rect(x + nameW, y + 24f * k, maxW - nameW + 20, 24), rows[k], FontSize,
                        Fade(line.who != null ? Color.white : SystemColor, alpha), TextAnchor.MiddleLeft);
                shown++;
            }

            if (!Typing)
            {
                if (_lines.Count == 0 || Time.unscaledTime - _lines[_lines.Count - 1].time > ShowSeconds)
                    Gui.Text(new Rect(x, Gui.Height - 62, 300, 24), Loc.T("T — chat"), 14, new Color(1f, 1f, 1f, 0.55f));
                return;
            }

            var box = new Rect(x, Gui.Height - 84, 560, 38);
            Gui.Round(box, new Color(0.08f, 0.07f, 0.1f, 0.75f), 10f);
            _field ??= new GUIStyle(GUI.skin.textField)
            {
                fontSize = FontSize,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 4, 4),
            };
            GUI.SetNextControlName("ChatInput");
            _draft = GUI.TextField(new Rect(box.x + 4, box.y + 4, box.width - 8, box.height - 8), _draft ?? "", MaxLength, _field);
            if (_focusPending)
            {
                GUI.FocusControl("ChatInput");
                _focusPending = false;
            }

            Gui.Text(new Rect(box.xMax + 10, box.y, 260, box.height), Loc.T("Enter — send  •  Esc — cancel"), 13, new Color(1f, 1f, 1f, 0.7f));
        }

        private void HandleKeys()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown) return;
            // the T that opened the chat must not end up in the message
            if (Time.frameCount <= _openFrame + 1 && (e.character == 't' || e.character == 'T') && string.IsNullOrEmpty(_draft))
            {
                e.Use();
                return;
            }

            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n')
            {
                Send(_draft);
                _draft = "";
                Close();
                e.Use();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                _draft = "";
                Close();
                e.Use();
            }
        }

        private static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        // ------------------------------------------------------------------ debug (DevBridge)

        public static string DebugSay(string text)
        {
            var chat = NetSession.Instance != null ? NetSession.Instance.GetComponent<ChatBox>() : null;
            if (chat == null || !NetSession.IsOnline) return "no network";
            chat.Send(text);
            return "sent";
        }

        public static string DebugLines()
        {
            var chat = NetSession.Instance != null ? NetSession.Instance.GetComponent<ChatBox>() : null;
            if (chat == null) return "no chat";
            return string.Join(" | ", chat._lines.ConvertAll(l => $"{l.who ?? "*"}: {l.text}"));
        }
    }
}
