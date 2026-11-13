using System.Collections.Generic;
using System.Linq;
using PocketHex.Core.Commands;
using PocketHex.Core.Players;
using PocketHex.Core.Table;
using PocketHex.Game.App;
using PocketHex.Game.Avatars;
using PocketHex.Game.Debugging;
using PocketHex.Game.Table;
using PocketHex.Game.UI;
using PocketHex.Game.Util;
using PocketHex.Game.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Game.Match
{
    /// <summary>
    /// Сцена Game: собирает окружение (свет, камера, стол), запускает физику стола,
    /// расставляет кии игроков по точкам у стола и создаёт шину команд.
    /// Логика ходов появится в блоке «Правила и ходы»; пока первый игрок бьёт отладочным управлением.
    /// </summary>
    public sealed class MatchBootstrap : MonoBehaviour
    {
        private GameSession _session;
        private TableView _table;
        private List<Seat> _seats;
        private TableSimulationDriver _driver;
        private readonly Dictionary<PlayerId, IPlayerAvatar> _avatars = new Dictionary<PlayerId, IPlayerAvatar>();
        private bool _showResults;

        public CommandBus Commands { get; private set; }
        public TableView Table => _table;
        public TableSimulationDriver Driver => _driver;
        public IReadOnlyList<Seat> Seats => _seats;
        public GameSession Session => _session;

        private void Start()
        {
            _session = GameSession.EnsureExists();
            _session.EnsureDefaultRoster();
            _session.SetState(AppState.Match);

            Commands = new CommandBus();
            Commands.Register<ChangeSeatCommand>(HandleChangeSeat);
            Commands.Register<ShotCommand>(HandleShot);
            Commands.Rejected += (cmd, reason) => Debug.Log($"[Match] команда {cmd} отклонена: {reason}");

            BuildEnvironment();
            SpawnAvatars();
            AttachDebugInput();
        }

        private void BuildEnvironment()
        {
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.rotation = Quaternion.Euler(60f, -30f, 0f);
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;

            var lampGo = new GameObject("TableLamp");
            lampGo.transform.SetParent(transform, false);
            lampGo.transform.position = new Vector3(0, 1.4f, 0);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 4f;
            lamp.intensity = 2f;
            lamp.color = new Color(1f, 0.95f, 0.85f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.32f, 0.36f);

            _table = TableView.Build(transform, _session.Table, _session.TableConfig);
            _driver = TableSimulationDriver.Create(_table, _session.Table);
            TableCamera.Create(transform, _session.Table, _session.GameConfig.seatMargin);

            _seats = SeatLayout.Build(_session.Table, _session.Rules.SeatCount, _session.GameConfig.seatMargin);
            foreach (var seat in _seats)
                Shapes.Disc($"Seat_{seat.Index}", _table.transform, TableSpace.ToWorld(seat.Position, -0.02f), 0.03f, 0.005f, new Color(0.45f, 0.45f, 0.5f));
        }

        private void SpawnAvatars()
        {
            var players = _session.Roster.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                player.SeatIndex = _seats.Count * i / players.Count;
                var avatar = CueAvatar.Create(transform, player);
                _avatars[player.Id] = avatar;
                PlaceAvatar(player);
            }
        }

        private void PlaceAvatar(PlayerInfo player)
        {
            if (!_avatars.TryGetValue(player.Id, out var avatar)) return;
            var seat = _seats[player.SeatIndex];

            // Пока кий просто лежит у своей точки и смотрит в центр стола; прицел — в блоке «Удар и камера».
            var pos = TableSpace.ToWorld(seat.Position, 0.04f);
            avatar.PlaceAt(pos, TableSpace.YawFromTableAngle(seat.FacingAngle));
        }

        private void AttachDebugInput()
        {
            var first = _session.Roster.Players.FirstOrDefault();
            if (first == null) return;
            var input = gameObject.AddComponent<DebugShotInput>();
            input.Init(_table, _driver, Commands, first.Id, _avatars[first.Id] as CueAvatar);
        }

        private bool HandleShot(ShotCommand cmd)
        {
            if (_session.Roster.Find(cmd.Issuer) == null) return false;
            return _driver.Strike(cmd.Angle, cmd.Power, cmd.TopSpin);
        }

        private bool HandleChangeSeat(ChangeSeatCommand cmd)
        {
            var player = _session.Roster.Find(cmd.Issuer);
            if (player == null || cmd.SeatIndex < 0 || cmd.SeatIndex >= _seats.Count) return false;
            player.SeatIndex = cmd.SeatIndex;
            PlaceAvatar(player);
            return true;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                _showResults = !_showResults;
                _session.SetState(_showResults ? AppState.Results : AppState.Match);
            }

            // Смена точки у стола (A/D, стрелки) вернётся в блоке «Удар и камера» вместе с прицелом.
        }

        private void OnGUI()
        {
            Gui.Begin();
            var players = _session.Roster.Players;

            string list = string.Join("\n", players.Select(p => $"• {p.DisplayName}{(p.IsBot ? " [бот]" : "")} — очки: {p.Score}, точка {p.SeatIndex}"));
            GUI.Box(new Rect(12, 12, 340, 40 + players.Count * 24), $"Игроки\n{list}", Gui.Box);
            GUI.Label(new Rect(12, Gui.Height - 34, Gui.Width - 24, 30), "Мышь — прицел, зажать ЛКМ — сила, отпустить — удар  •  R — расставить  •  Пробел — ускорить  •  Esc — итоги", Gui.Label);

            if (!_showResults) return;
            var rect = Gui.Centered(420, 260);
            GUILayout.BeginArea(rect, Gui.Box);
            GUILayout.Label("Итоги матча", Gui.Title, GUILayout.Height(56));
            int place = 1;
            foreach (var p in players.OrderByDescending(p => p.Score))
                GUILayout.Label($"{place++}. {p.DisplayName} — {p.Score}", Gui.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("В меню", Gui.Button, GUILayout.Height(40))) _session.GoToMenu();
            GUILayout.EndArea();
        }
    }
}
