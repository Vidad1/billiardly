using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Менеджер матча (объект GameManager в сцене Game): состав игроков, кии, точки у стола, шина команд.
    /// Логика ходов появится в блоке «Правила и ходы»; пока первый игрок бьёт отладочным управлением.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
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

        private readonly Dictionary<PlayerId, PlayerCue> _cues = new Dictionary<PlayerId, PlayerCue>();
        private List<Seat> _seats;
        private PlayerRoster _roster;
        private bool _showResults;

        public CommandBus Commands { get; private set; }
        public TablePhysics Table => table;
        public IReadOnlyList<Seat> Seats => _seats;
        public PlayerRoster Roster => _roster;
        public GameConfig Config => config;

        private void Start()
        {
            _roster = GameSession.Instance != null && GameSession.Instance.Roster.Count > 0
                ? GameSession.Instance.Roster
                : DefaultRoster();

            Commands = new CommandBus();
            Commands.Register<ShotCommand>(HandleShot);
            Commands.Register<ChangeSeatCommand>(HandleChangeSeat);
            Commands.Rejected += (cmd, reason) => Debug.Log($"[Матч] команда {cmd} отклонена: {reason}");

            table.Rack();
            _seats = SeatLayout.Build(table.Table, config.seatCount, config.seatMargin);
            SpawnCues();

            if (tableCamera == null) tableCamera = FindAnyObjectByType<TableCamera>();
            var first = _roster.Players.FirstOrDefault();
            if (first != null)
                gameObject.AddComponent<ShotInput>().Init(this, first, _cues[first.Id], tableCamera);
        }

        private PlayerRoster DefaultRoster()
        {
            var roster = new PlayerRoster(config.maxPlayers);
            roster.Add("Игрок 1");
            roster.Add("Бот 1", isBot: true);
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
                var cue = Instantiate(cuePrefab, cuesRoot);
                cue.Init(player, ColorOf(player));
                _cues[player.Id] = cue;
                PlaceAtSeat(player);
                // Пока нет очерёдности ходов, виден только кий бьющего игрока (кии у точек висели бы в воздухе).
                cue.SetVisible(i == 0);
            }
        }

        public PlayerCue CueOf(PlayerId id) => _cues.TryGetValue(id, out var cue) ? cue : null;

        private void PlaceAtSeat(PlayerInfo player)
        {
            if (!_cues.TryGetValue(player.Id, out var cue)) return;
            var seat = _seats[player.SeatIndex];
            float yaw = 90f - seat.FacingAngle * Mathf.Rad2Deg;
            cue.PlaceAt(table.ToWorld(seat.Position, 0.06f), Quaternion.Euler(0f, yaw, 0f));
        }

        private bool HandleShot(ShotCommand cmd)
        {
            if (_roster.Find(cmd.Issuer) == null) return false;
            return table.Strike((float)cmd.Angle, (float)cmd.Power, (float)cmd.TopSpin);
        }

        private bool HandleChangeSeat(ChangeSeatCommand cmd)
        {
            var player = _roster.Find(cmd.Issuer);
            if (player == null || cmd.SeatIndex < 0 || cmd.SeatIndex >= _seats.Count) return false;
            player.SeatIndex = cmd.SeatIndex;
            PlaceAtSeat(player);
            return true;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) _showResults = !_showResults;
        }

        private void OnGUI()
        {
            if (_roster == null) return; // OnGUI может прийти раньше Start
            Gui.Begin();
            var players = _roster.Players;
            string list = string.Join("\n", players.Select(p => $"• {p.DisplayName}{(p.IsBot ? " [бот]" : "")} — очки: {p.Score}"));
            GUI.Box(new Rect(12, 12, 300, 40 + players.Count * 24), $"Игроки\n{list}", Gui.Box);
            GUI.Label(new Rect(12, Gui.Height - 34, Gui.Width - 24, 30),
                "A/D — обойти стол (Shift — медленно)  •  мышь — прицел  •  ЛКМ — сила/удар  •  E — отменить удар  •  Tab — обзор  •  R — расставить  •  Esc — итоги", Gui.Label);

            if (!_showResults) return;
            GUILayout.BeginArea(Gui.Centered(420, 260), Gui.Box);
            GUILayout.Label("Итоги матча", Gui.Title, GUILayout.Height(56));
            int place = 1;
            foreach (var p in players.OrderByDescending(p => p.Score))
                GUILayout.Label($"{place++}. {p.DisplayName} — {p.Score}", Gui.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("В меню", Gui.Button, GUILayout.Height(40))) GameSession.GoToMenu();
            GUILayout.EndArea();
        }
    }
}
