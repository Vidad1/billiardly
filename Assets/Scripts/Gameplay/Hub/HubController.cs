using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Комната перед матчем (хаб). Игрок ходит от первого лица (WASD + мышь), наводит прицел и жмёт E:
    ///  • зеркало у вешалки — кастомизация персонажа и кия (покупка за $);
    ///  • рулетка — «−» / «+» меняют ставку, кнопки цветов запускают колесо;
    ///  • бильярдный стол — Ready: боты подходят к столу, и начинается матч.
    /// Боты пока гуляют по комнате и сидят на стульях. Esc — отпустить курсор (меню).
    /// </summary>
    public sealed class HubController : MonoBehaviour
    {
        private GameManager _game;
        private CharacterAvatar _prefab;
        private Camera _cam;
        private FirstPersonController _fp;
        private CustomizationPanel _panel;
        private RouletteMachine _roulette;
        private readonly Dictionary<PlayerId, Appearance> _looks = new Dictionary<PlayerId, Appearance>();
        private readonly List<(PlayerInfo player, CharacterAvatar avatar, BotWalker walker)> _bots = new List<(PlayerInfo, CharacterAvatar, BotWalker)>();
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private bool[] _seatTaken;
        private Interactable _hover;
        private bool _ready, _starting;
        private float _readyTime;
        private string _toast;
        private float _toastUntil;
        private Color _toastColor = Color.white;

        public bool Active { get; private set; }

        /// <summary>Внешний вид игрока (свой — из профиля, у остальных — случайный).</summary>
        public Appearance AppearanceOf(PlayerInfo p) => _looks.TryGetValue(p.Id, out var a) ? a : new Appearance();

        public void Init(GameManager game, CharacterAvatar prefab, PlayerCue cuePrefab)
        {
            _game = game;
            _prefab = prefab;
            _cam = Camera.main;
            Active = true;
            _seatTaken = new bool[HubLayout.Seats.Length];

            var rng = new System.Random();
            var local = game.LocalPlayer;
            foreach (var p in game.Roster.Players)
                _looks[p.Id] = p == local ? ProfileStore.Current.look.Clone() : Appearance.Random(rng);

            // камера: в хабе её ведёт игрок, TableCamera включится к матчу
            var tableCamera = _cam != null ? _cam.GetComponent<TableCamera>() : null;
            if (tableCamera != null) tableCamera.enabled = false;
            _cam.fieldOfView = 70f;

            var me = new GameObject("LocalPlayer");
            me.transform.position = HubLayout.Spawn;
            me.AddComponent<CharacterController>();
            _fp = me.AddComponent<FirstPersonController>();
            _fp.Init(_cam, HubLayout.SpawnYaw);
            _spawned.Add(me);

            // боты гуляют; другие люди (игра на одном компьютере) просто стоят у стола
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

                var capsule = avatar.gameObject.AddComponent<CapsuleCollider>(); // чтобы сквозь ботов не ходить
                capsule.center = new Vector3(0f, 0.9f, 0f);
                capsule.height = 1.8f;
                capsule.radius = 0.22f;
                k++;
            }

            BuildInteractables(cuePrefab);
            LockCursor(true);
            Toast("Walk to the table and press E when you're ready", Color.white, 4f);
        }

        // ------------------------------------------------------------------ комната

        private void BuildInteractables(PlayerCue cuePrefab)
        {
            // стол: нельзя пройти сквозь (бортики вокруг, шары до них не достают) + «Ready»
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
            }

            float y = (HubLayout.FloorY + 0.12f) / 2f, h = 0.12f - HubLayout.FloorY;
            Wall(new Vector3(0f, y, hz + 0.05f), new Vector3(hx * 2f + 0.2f, h, 0.1f));
            Wall(new Vector3(0f, y, -hz - 0.05f), new Vector3(hx * 2f + 0.2f, h, 0.1f));
            Wall(new Vector3(hx + 0.05f, y, 0f), new Vector3(0.1f, h, hz * 2f + 0.2f));
            Wall(new Vector3(-hx - 0.05f, y, 0f), new Vector3(0.1f, h, hz * 2f + 0.2f));

            var table = Interactable.Create("ReadyTable", new Vector3(0f, -0.2f, 0f), new Vector3(hx * 2f + 0.3f, 0.9f, hz * 2f + 0.3f), "Ready", OnReady);
            table.MaxDistance = 3.2f;
            table.Enabled = () => !_ready;
            _spawned.Add(table.gameObject);

            // зеркало у вешалки — кастомизация
            var mirror = Interactable.Create("Mirror", HubLayout.Mirror + HubLayout.MirrorFacing * 0.12f, new Vector3(0.25f, 0.8f, 0.8f), "Customize", OpenCustomization);
            mirror.MaxDistance = 2.6f;
            _spawned.Add(mirror.gameObject);

            _panel = new GameObject("Customization").AddComponent<CustomizationPanel>();
            _panel.Init(_prefab, cuePrefab, _game.LocalPlayer != null ? _game.ColorOf(_game.LocalPlayer) : Color.white);
            _panel.Changed += () =>
            {
                if (_game.LocalPlayer != null) _looks[_game.LocalPlayer.Id] = ProfileStore.Current.look.Clone();
            };
            _spawned.Add(_panel.gameObject);

            // зеркало отражает комнату: отражение снимается один раз при входе
            var probe = new GameObject("MirrorReflection").AddComponent<ReflectionProbe>();
            probe.transform.position = HubLayout.Mirror + HubLayout.MirrorFacing * 2.5f;
            probe.size = new Vector3(12.2f, 3.4f, 9.4f);
            probe.center = new Vector3(-probe.transform.position.x, 0.75f - probe.transform.position.y, -probe.transform.position.z);
            probe.boxProjection = true;
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.resolution = 256;
            QualitySettings.realtimeReflectionProbes = true;
            probe.RenderProbe();
            _spawned.Add(probe.gameObject);

            // рулетка
            var wheel = FindByName("RouletteWheel");
            var ball = FindByName("RouletteBall");
            if (wheel != null)
            {
                _roulette = new GameObject("Roulette").AddComponent<RouletteMachine>();
                _roulette.Build(wheel, ball);
                _roulette.Announce += (text, color) => Toast(text, color, 3f);
            }
        }

        private static Transform FindByName(string n)
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == n) return t;
            return null;
        }

        /// <summary>Точка у бильярдного стола для игрока (его точка из SeatLayout, чуть дальше от стола) и куда смотреть.</summary>
        public (Vector3 feet, Vector3 look) TableSpot(PlayerInfo p)
        {
            var spec = _game.Table.Table;
            var seat = SeatLayout.Evaluate(spec, _game.Seats.Count, _game.Config.seatMargin, p.SeatIndex);
            var flat = seat.Position + seat.Position.normalized * 0.25f;
            var feet = _game.Table.ToWorld(flat, 0f);
            feet.y = HubLayout.FloorY;
            return (feet, new Vector3(0f, HubLayout.FloorY, 0f));
        }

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

        // ------------------------------------------------------------------ действия

        private void OnReady()
        {
            if (_ready) return;
            _ready = true;
            _readyTime = Time.time;
            Toast("Ready! Waiting for the others…", new Color(0.5f, 1f, 0.5f), 3f);
            foreach (var b in _bots)
            {
                var (feet, look) = TableSpot(b.player);
                b.walker.GoToTable(feet, look);
            }
        }

        private void OpenCustomization()
        {
            _panel.Open();
            _fp.ControlEnabled = false;
        }

        private void CloseCustomization()
        {
            _panel.Close();
            _fp.ControlEnabled = true;
        }

        private void Update()
        {
            if (!Active) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (_panel.IsOpen)
            {
                if (kb != null && (kb.eKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) CloseCustomization();
                return;
            }

            if (kb != null && kb.escapeKey.wasPressedThisFrame) LockCursor(Cursor.lockState != CursorLockMode.Locked);
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                SetHover(null);
                return;
            }

            SetHover(FindTarget());
            bool use = (kb != null && kb.eKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (use && _hover != null) _hover.OnUse?.Invoke();

            // все у стола — начинаем
            if (_ready && !_starting && (_bots.All(b => b.walker.ArrivedAtTable) || Time.time - _readyTime > 25f))
                StartCoroutine(StartMatch());
        }

        /// <summary>Что под прицелом: первый Interactable на луче из глаз (стена или мебель перекрывают).</summary>
        private Interactable FindTarget()
        {
            var ray = new Ray(_cam.transform.position, _cam.transform.forward);
            var hits = Physics.RaycastAll(ray, 4f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(_fp.transform)) continue;
                var it = h.collider.GetComponent<Interactable>();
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
            Toast("Let's play!", new Color(1f, 0.85f, 0.35f), 1.5f);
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

        private void Toast(string text, Color color, float seconds)
        {
            _toast = text;
            _toastColor = color;
            _toastUntil = Time.unscaledTime + seconds;
        }

        // ------------------------------------------------------------------ интерфейс

        private void OnGUI()
        {
            if (!Active || _panel.IsOpen) return;
            Gui.Begin();

            // деньги
            var money = new Rect(Gui.Width - 200, 16, 184, 44);
            Gui.Card(money, Gui.Panel, 12f, 2f);
            Gui.Text(money, $"${ProfileStore.Current.money:N0}", 24, new Color(0.25f, 0.55f, 0.25f), TextAnchor.MiddleCenter);

            // прицел и подсказка
            var c = new Vector2(Gui.Width / 2f, Gui.Height / 2f);
            Gui.Round(new Rect(c.x - 4, c.y - 4, 8, 8), new Color(0f, 0f, 0f, 0.5f), 4f);
            Gui.Round(new Rect(c.x - 2.5f, c.y - 2.5f, 5, 5), _hover != null ? new Color(1f, 0.85f, 0.3f) : Color.white, 2.5f);
            if (_hover != null) Gui.OutlinedLabel(new Rect(0, c.y + 22, Gui.Width, 30), $"E — {_hover.Prompt}", 20, Color.white);

            if (Time.unscaledTime < _toastUntil) Gui.OutlinedLabel(new Rect(0, 110, Gui.Width, 44), _toast, 26, _toastColor);
            if (_ready)
            {
                int arrived = _bots.Count(b => b.walker.ArrivedAtTable);
                Gui.OutlinedLabel(new Rect(0, 160, Gui.Width, 30), $"Players at the table: {arrived + 1}/{_bots.Count + 1}", 18, Color.white);
            }

            Gui.Text(new Rect(16, Gui.Height - 34, Gui.Width - 32, 30),
                "WASD — move  •  Shift — run  •  Mouse — look  •  E — interact  •  Esc — cursor", 17, Color.white);

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                var r = Gui.Centered(320, 170);
                Gui.Card(r, Gui.Panel, 18f);
                Gui.OutlinedLabel(new Rect(r.x, r.y + 12, r.width, 40), "Paused", 28, Color.white);
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 64, r.width - 60, 40), "Continue", new Color(0.36f, 0.72f, 0.4f))) LockCursor(true);
                if (Gui.CartoonButton(new Rect(r.x + 30, r.y + 114, r.width - 60, 40), "Menu", new Color(0.3f, 0.5f, 0.8f))) GameSession.GoToMenu();
            }
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        private static HubController Find() => FindAnyObjectByType<HubController>();

        public static string DebugState()
        {
            var h = Find();
            if (h == null) return "нет хаба";
            var pos = h._fp != null ? h._fp.transform.position : Vector3.zero;
            var bots = string.Join(", ", h._bots.Select(b => $"{b.player.DisplayName}@{b.avatar.transform.position:F1}{(b.avatar.Sitting ? " sit" : "")}{(b.walker.ArrivedAtTable ? " ready" : "")}"));
            return $"хаб={h.Active} игрок={pos:F2} цель={(h._hover != null ? h._hover.Prompt : "-")} деньги=${ProfileStore.Current.money} готов={h._ready} боты=[{bots}]";
        }

        /// <summary>Встать в точку и посмотреть на цель: «x,z,targetX,targetY,targetZ».</summary>
        public static string DebugLook(string args)
        {
            var h = Find();
            if (h == null) return "нет хаба";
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

        /// <summary>Нажать E на том, что под прицелом.</summary>
        public static string DebugUse()
        {
            var h = Find();
            if (h == null) return "нет хаба";
            var it = h.FindTarget();
            if (it == null) return "под прицелом ничего";
            it.OnUse?.Invoke();
            return $"нажато: {it.Prompt}";
        }

        public static string DebugReady()
        {
            var h = Find();
            if (h == null) return "нет хаба";
            h.OnReady();
            return "ready";
        }

        public static string DebugCloseCustomization()
        {
            var h = Find();
            if (h == null || !h._panel.IsOpen) return "окно закрыто";
            h.CloseCustomization();
            return "закрыто";
        }
    }
}
