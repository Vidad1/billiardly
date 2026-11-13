using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Управление ударом игрока:
    ///  • A/D или ←/→ — свободно скользить вокруг стола (Shift — медленно), камера едет следом;
    ///  • мышь — направление удара от битка;
    ///  • зажать ЛКМ — набор силы, отпустить — удар; E — отменить набранный удар;
    ///  • Tab — обзор всего стола; R — расставить шары заново; пробел — ускорить ×4.
    /// Ходы по очереди и бот появятся в блоке «Правила и ходы»; пока бьёт первый игрок.
    /// </summary>
    public sealed class ShotInput : MonoBehaviour
    {
        private const float ChargeSeconds = 1.4f;
        private const float SlideMetersPerSecond = 1.6f; // скорость обхода стола
        private const float MaxElevation = 11f;      // максимальный подъём кия у борта, градусы

        private GameManager _game;
        private TablePhysics _table;
        private TableCamera _camera3D;
        private PlayerInfo _player;
        private PlayerCue _cue;
        private Camera _camera;
        private LineRenderer _aimLine;

        private float _angle;
        private float _power;
        private bool _charging;
        private bool _waitRelease;
        private ShotOutcome _lastOutcome;
        private int _shots;

        private int _seatTarget;
        private float _seatPos;

        public void Init(GameManager game, PlayerInfo player, PlayerCue cue, TableCamera tableCamera)
        {
            _game = game;
            _table = game.Table;
            _player = player;
            _cue = cue;
            _camera3D = tableCamera;
            _seatTarget = player.SeatIndex;
            _seatPos = player.SeatIndex;
            _table.ShotFinished += o =>
            {
                _lastOutcome = o;
                Debug.Log($"[Удар {_shots}] {o}");
            };

            _aimLine = new GameObject("AimLine").AddComponent<LineRenderer>();
            _aimLine.transform.SetParent(transform, false);
            _aimLine.positionCount = 2;
            _aimLine.widthMultiplier = 0.004f;
            _aimLine.numCapVertices = 2;
            _aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _aimLine.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 1f, 1f, 0.9f) };

            UpdateSeatCamera(instant: true);
        }

        private int SeatCount => _game.Seats.Count;

        private void Update()
        {
            if (_table == null) return;
            if (_camera == null) _camera = Camera.main;
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            Time.timeScale = kb != null && kb.spaceKey.isPressed ? 4f : 1f;
            if (kb != null && kb.rKey.wasPressedThisFrame && !_table.ShotInProgress)
            {
                _table.Rack();
                _lastOutcome = null;
            }

            if (kb != null && kb.tabKey.wasPressedThisFrame && _camera3D != null) _camera3D.ToggleOverview();

            HandleSeatSliding(kb);

            var cueBall = _table.CueBall;
            bool canAim = !_table.ShotInProgress && cueBall != null && !cueBall.Pocketed;
            _aimLine.enabled = canAim;
            // Пока целимся — камера смотрит на биток, пока шары катятся — на центр стола.
            if (_camera3D != null) _camera3D.SetFocus(canAim ? cueBall.transform.position : (Vector3?)null);
            if (!canAim)
            {
                _charging = false;
                if (cueBall != null && cueBall.Pocketed && !_table.ShotInProgress)
                    _table.Respot(0, _table.Table.HeadSpot); // биток в лузе — вернуть на «дом»
                return;
            }

            var cuePos = _table.ToTable(cueBall.transform.position);
            if (mouse != null && TryGetTablePoint(mouse.position.ReadValue(), out var point))
            {
                var dir = point - cuePos;
                if (dir.sqrMagnitude > 1e-6f) _angle = Mathf.Atan2(dir.y, dir.x);
            }

            HandleCharge(kb, mouse);
            UpdateVisuals(cuePos);
        }

        // ------------------------------------------------------------------ точки у стола

        /// <summary>
        /// Свободное скольжение: пока зажата A/D (←/→), камера едет по периметру и останавливается где угодно.
        /// Shift — медленно, для точной подстройки. Ближайшая «точка» (для сети и бота) — округление позиции.
        /// </summary>
        private void HandleSeatSliding(Keyboard kb)
        {
            int dir = 0;
            if (kb != null && !_charging)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dir -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dir += 1;
            }

            if (dir != 0)
            {
                float speed = SlideMetersPerSecond / SeatSpacing * (kb.shiftKey.isPressed ? 0.3f : 1f);
                _seatPos = Mathf.Repeat(_seatPos + dir * speed * Time.unscaledDeltaTime, SeatCount);
                int nearest = Mathf.RoundToInt(_seatPos) % SeatCount;
                if (nearest != _seatTarget && _game.Commands.Submit(new ChangeSeatCommand(_player.Id, nearest))) _seatTarget = nearest;
            }

            UpdateSeatCamera(instant: false);
        }

        /// <summary>Расстояние между соседними точками по периметру, м.</summary>
        private float SeatSpacing
        {
            get
            {
                var t = _table.Table;
                float m = _game.Config.seatMargin;
                return 4f * (t.HalfLength + t.HalfWidth + 2f * (t.railWidth + m)) / SeatCount;
            }
        }

        private void StepSeat(int dir)
        {
            int next = ((Mathf.RoundToInt(_seatPos) + dir) % SeatCount + SeatCount) % SeatCount;
            if (_game.Commands.Submit(new ChangeSeatCommand(_player.Id, next)))
            {
                _seatTarget = next;
                _seatPos = next;
            }
        }

        private void UpdateSeatCamera(bool instant)
        {
            if (_camera3D == null) return;
            var seat = SeatLayout.Evaluate(_table.Table, SeatCount, _game.Config.seatMargin, _seatPos);
            _camera3D.FollowSeat(seat.Position, seat.FacingAngle, instant);
            if (instant) _camera3D.SetMode(TableCamera.Mode.Seat);
        }

        /// <summary>Для автоматической проверки (DevBridge): сдвинуться на полточки (позиция между точками).</summary>
        public static string DebugNudge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input._seatPos = Mathf.Repeat(input._seatPos + 0.5f, input.SeatCount);
            return $"позиция {input._seatPos:0.00}";
        }

        /// <summary>Для автоматической проверки (DevBridge): перейти на точку вперёд.</summary>
        public static string DebugSlide()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input.StepSeat(1);
            return $"точка {input._seatTarget}";
        }

        // ------------------------------------------------------------------ удар

        private void HandleCharge(Keyboard kb, Mouse mouse)
        {
            if (mouse == null) return;

            // E — отменить набранный удар; новый набор только после отпускания кнопки мыши.
            if (_charging && kb != null && kb.eKey.wasPressedThisFrame)
            {
                _charging = false;
                _power = 0f;
                _waitRelease = mouse.leftButton.isPressed;
                return;
            }

            if (_waitRelease)
            {
                if (!mouse.leftButton.isPressed) _waitRelease = false;
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _charging = true;
                _power = 0f;
            }

            if (_charging) _power = Mathf.Min(1f, _power + Time.unscaledDeltaTime / ChargeSeconds);
            if (_charging && mouse.leftButton.wasReleasedThisFrame)
            {
                _charging = false;
                if (_game.Commands.Submit(new ShotCommand(_player.Id, _angle, _power))) _shots++;
                _power = 0f;
            }
        }

        private void UpdateVisuals(Vector2 cuePos)
        {
            var spec = _table.Table;
            float r = spec.ballRadius;
            var dir = new Vector2(Mathf.Cos(_angle), Mathf.Sin(_angle));
            _aimLine.SetPosition(0, _table.ToWorld(cuePos, r));
            _aimLine.SetPosition(1, _table.ToWorld(cuePos + dir * 0.6f, r));

            if (_cue == null) return;
            float pull = 0.02f + 0.25f * _power;
            var tip = _table.ToWorld(cuePos - dir * (r + pull), r);
            _cue.PlaceAt(tip, Quaternion.Euler(0f, 90f - _angle * Mathf.Rad2Deg, 0f));
            _cue.SetElevation(ElevationFor(cuePos, dir, pull));
        }

        /// <summary>
        /// Наклон кия: базовый угол, но если биток у борта — поднимаем кий ровно настолько,
        /// чтобы он прошёл над бортом и не «нырял» в стол.
        /// </summary>
        private float ElevationFor(Vector2 cuePos, Vector2 dir, float pull)
        {
            var spec = _table.Table;
            var back = -dir;
            float dx = Mathf.Abs(back.x) > 1e-5f ? ((back.x > 0 ? spec.HalfLength : -spec.HalfLength) - cuePos.x) / back.x : float.MaxValue;
            float dy = Mathf.Abs(back.y) > 1e-5f ? ((back.y > 0 ? spec.HalfWidth : -spec.HalfWidth) - cuePos.y) / back.y : float.MaxValue;
            float toRail = Mathf.Max(0.01f, Mathf.Min(dx, dy) - spec.ballRadius - pull);
            float clearance = spec.cushionHeight + 0.012f - spec.ballRadius; // верх борта + небольшой запас
            float needed = Mathf.Atan2(clearance, toRail) * Mathf.Rad2Deg;
            // Не выше MaxElevation: иначе кий закрывает камеру и линию прицела (лёгкое касание борта допустимо).
            return Mathf.Clamp(Mathf.Max(_cue.DefaultElevation, needed), 0f, MaxElevation);
        }

        private bool TryGetTablePoint(Vector2 screen, out Vector2 point)
        {
            point = Vector2.zero;
            if (_camera == null) return false;
            var ray = _camera.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, _table.ToWorld(Vector2.zero, _table.Table.ballRadius));
            if (!plane.Raycast(ray, out float dist)) return false;
            point = _table.ToTable(ray.GetPoint(dist));
            return true;
        }

        /// <summary>Для автоматической проверки (DevBridge): сильный разбой без мыши.</summary>
        public static string DebugBreakShot()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput (не в режиме игры?)";
            bool ok = input._game.Commands.Submit(new ShotCommand(input._player.Id, 0.0, 1.0));
            if (ok) input._shots++;
            return ok ? "разбой" : "удар отклонён";
        }

        /// <summary>Для автоматической проверки: итог последнего удара.</summary>
        public static string DebugLastOutcome()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            return input._table.ShotInProgress ? "moving" : input._lastOutcome?.ToString() ?? "нет удара";
        }

        private void OnGUI()
        {
            if (_table == null) return;
            Gui.Begin();
            string state = _table.ShotInProgress ? "шары катятся…" : _charging ? "набор силы (E — отмена)" : "прицел";
            string outcome = _lastOutcome == null ? "—" : _lastOutcome.ToString();
            GUI.Box(new Rect(Gui.Width - 372, 12, 360, 150),
                $"Удар\nТочка у стола: {_seatTarget + 1} из {SeatCount}   Состояние: {state}\nСила: {(int)(_power * 100)}%\nПоследний удар: {outcome}", Gui.Box);

            if (!_charging) return;
            var bar = new Rect(Gui.Width / 2 - 150, Gui.Height - 80, 300, 18);
            GUI.Box(bar, GUIContent.none);
            GUI.Box(new Rect(bar.x, bar.y, bar.width * _power, bar.height), GUIContent.none);
        }
    }
}
