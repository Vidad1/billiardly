using PocketHex.App;
using System.Collections;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Удар игрока, чей сейчас ход (очерёдностью управляет GameManager):
    ///  • A/D — свободно скользить вокруг стола (Shift — медленно), камера едет следом (стрелки — выбор карт);
    ///  • мышь — направление удара от битка;
    ///  • зажать ЛКМ — набор силы, отпустить — удар; E — отменить набранный удар;
    ///  • Tab — обзор всего стола; пробел, пока катятся шары, — ускорить ×4.
    /// Ходом бота управляет PlayBotShot: кий плавно доворачивается и набирает силу у всех на виду.
    /// </summary>
    public sealed class ShotInput : MonoBehaviour
    {
        private const float ChargeSeconds = 1.4f;
        private const float SlideMetersPerSecond = 1.6f; // скорость обхода стола
        private const float AimLineLength = 0.48f;       // длина линии прицела, м
        private const float MaxElevation = 11f;          // максимальный подъём кия у борта, градусы

        private GameManager _game;
        private TablePhysics _table;
        private TableCamera _camera3D;
        private Camera _camera;
        private LineRenderer _aimLine, _aimEdge;

        private PlayerInfo _player;
        private PlayerCue _cue;
        private bool _humanControl;
        private bool _active;

        private float _angle;
        private float _power;
        private bool _charging;
        private bool _waitRelease;
        private ShotOutcome _lastOutcome;

        private int _seatTarget;
        private float _seatPos;

        // эффекты карт на текущий удар
        private float _aimLineScale = 1f;
        private float _wobbleDegrees;

        public float SeatPosition => _seatPos;
        public bool IsCharging => _charging;

        /// <summary>Пока идёт окно карт: можно целиться и ходить, но не бить.</summary>
        public bool AimLocked { get; set; }

        /// <summary>Эффекты карт: длина линии прицела и «дрожь» прицела.</summary>
        public void SetModifiers(float aimLineScale, float wobbleDegrees)
        {
            _aimLineScale = aimLineScale;
            _wobbleDegrees = wobbleDegrees;
        }

        /// <summary>Угол с учётом дрожи рук (карта Shaky Hands): прицел плавно «гуляет».</summary>
        private float EffectiveAngle
        {
            get
            {
                if (_wobbleDegrees <= 0f) return _angle;
                float t = Time.time;
                float w = (Mathf.Sin(t * 2.1f) + 0.6f * Mathf.Sin(t * 5.3f + 1.3f)) / 1.6f;
                return _angle + w * _wobbleDegrees * Mathf.Deg2Rad;
            }
        }

        public void Init(GameManager game, TableCamera tableCamera)
        {
            _game = game;
            _table = game.Table;
            _camera3D = tableCamera;
            _table.ShotFinished += o => _lastOutcome = o;

            _aimLine = new GameObject("AimLine").AddComponent<LineRenderer>();
            _aimLine.transform.SetParent(transform, false);
            _aimLine.positionCount = 2;
            // линия прицела: яркая и потолще, с тёмной каймой — видна и на светлом сукне, и издалека
            _aimLine.widthMultiplier = 0.007f;
            _aimLine.numCapVertices = 4;
            _aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _aimLine.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.97f, 0.8f) };
            _aimLine.enabled = false;
            _aimEdge = new GameObject("AimLineEdge").AddComponent<LineRenderer>();
            _aimEdge.transform.SetParent(transform, false);
            _aimEdge.positionCount = 2;
            _aimEdge.widthMultiplier = 0.0125f;
            _aimEdge.numCapVertices = 4;
            _aimEdge.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _aimEdge.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.12f, 0.1f, 0.14f) };
            _aimEdge.enabled = false;
        }

        /// <summary>Передать удар игроку: его кий, его позиция у стола; human = false — бьёт бот.</summary>
        public void BeginTurn(PlayerInfo player, PlayerCue cue, bool human, float seatPosition, bool instantCamera)
        {
            _player = player;
            _cue = cue;
            _humanControl = human;
            _active = true;
            _charging = false;
            _waitRelease = Mouse.current != null && Mouse.current.leftButton.isPressed;
            _power = 0f;
            _hasRemoteAim = false;
            _seatPos = Mathf.Repeat(seatPosition, SeatCount);
            _seatTarget = Mathf.RoundToInt(_seatPos) % SeatCount;
            AimFromSeat();
            UpdateSeatCamera(instantCamera);
            _camera3D?.ApplyPreferred(); // вид сверху, если игрок оставил его клавишей Tab
        }

        /// <summary>Удар сделан или ход закончился: управление отключается, позиция у стола запоминается.</summary>
        public void EndTurn()
        {
            _active = false;
            _charging = false;
            _power = 0f;
            StopAllCoroutines();
        }

        private int SeatCount => _game.Seats.Count;

        // Зритель — игрок за этим компьютером. Когда бьёт кто-то другой (бот), камера стоит у его собственной точки,
        // и он может ходить вокруг стола (A / D); там же он начнёт свой следующий ход.
        private PlayerInfo _viewer;
        private float _viewSeat;

        public bool HasViewer => _viewer != null;
        public float ViewSeat => _viewSeat;

        public void SetViewer(PlayerInfo viewer, float seat)
        {
            _viewer = viewer;
            _viewSeat = Mathf.Repeat(seat, Mathf.Max(1, SeatCount));
        }

        /// <summary>Камера сейчас у зрителя (бьёт не человек за этим компьютером, или шары катятся).</summary>
        private bool Watching => _viewer != null && !(_active && _humanControl);

        private void Update()
        {
            if (_table == null || _player == null) return;
            if (_camera == null) _camera = Camera.main;
            var kb = ChatBox.Captures ? null : Keyboard.current; // пока пишут в чат — клавиши не трогаем
            var mouse = Mouse.current;

            // пробел ускоряет только катящиеся шары (в остальное время пробел — выбор карты)
            if (GameManager.Paused) return; // окно «выйти из партии?» — время стоит, ввод не работает
            // в сети не ускоряем: шары считает хост, у всех должно идти одно время
            Time.timeScale = kb != null && Controls.Held(Control.SpeedUp) && _table.ShotInProgress && !_game.Online ? 4f : 1f;
            if (kb != null && Controls.Pressed(Control.CameraView) && _camera3D != null) _camera3D.ToggleOverview();

            bool human = _active && _humanControl;
            if (_active && !_humanControl && _hasRemoteAim) FollowRemoteAim();
            bool cardsBusy = _game.Cards != null && _game.Cards.KeyboardBusy; // A / D сейчас выбирают карту
            if (human && !cardsBusy) HandleSeatSliding(kb);
            if (human && _player == _viewer) _viewSeat = _seatPos;
            if (Watching && !cardsBusy) SlideView(kb);
            UpdateSeatCamera(instant: false);

            var cueBall = _table.CueBall;
            bool canAim = _active && !_table.ShotInProgress && cueBall != null && !cueBall.Pocketed;
            _aimLine.enabled = canAim && human && _aimLineScale > 0f; // Blind Aim — линии нет
            _aimEdge.enabled = _aimLine.enabled;
            if (_cue != null) _cue.SetVisible(canAim);
            // Пока целятся — камера смотрит на биток, пока шары катятся — на центр стола.
            _camera3D?.SetFocus(canAim ? cueBall.transform.position : (Vector3?)null);
            if (!canAim)
            {
                _charging = false;
                return;
            }

            var cuePos = _table.ToTable(cueBall.transform.position);
            bool info = CardController.InfoOpen; // зажат Tab: курсор — для наведения на карты, кий стоит
            if (human && mouse != null && !info)
            {
                if (Cursor.lockState == CursorLockMode.Locked) TurnAim(mouse, kb, cuePos);
                else if (TryGetTablePoint(mouse.position.ReadValue(), out var point))
                {
                    var dir = point - cuePos;
                    if (dir.sqrMagnitude > 1e-6f) _angle = Mathf.Atan2(dir.y, dir.x);
                }
            }

            if (human && !AimLocked && !info) HandleCharge(kb, mouse);
            else if (AimLocked) _waitRelease = mouse != null && mouse.leftButton.isPressed;
            UpdateVisuals(cuePos);
        }

        /// <summary>Начальное направление кия — от точки игрока через биток.</summary>
        private void AimFromSeat()
        {
            var cueBall = _table.CueBall;
            if (cueBall == null) return;
            var seat = SeatLayout.Evaluate(_table.Table, SeatCount, _game.Config.seatMargin, _seatPos);
            var d = _table.ToTable(cueBall.transform.position) - seat.Position;
            if (d.sqrMagnitude > 1e-6f) _angle = Mathf.Atan2(d.y, d.x);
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
                if (Controls.Held(Control.WalkLeft)) dir -= 1; // стрелки заняты выбором карт
                if (Controls.Held(Control.WalkRight)) dir += 1;
            }

            if (dir == 0) return;
            float speed = SlideMetersPerSecond / SeatSpacing * (Controls.Held(Control.PreciseAim) ? 0.3f : 1f);
            _seatPos = Mathf.Repeat(_seatPos + dir * speed * Time.unscaledDeltaTime, SeatCount);
            int nearest = Mathf.RoundToInt(_seatPos) % SeatCount;
            if (nearest != _seatTarget && _game.Submit(new ChangeSeatCommand(_player.Id, nearest))) _seatTarget = nearest;
        }

        // ------------------------------------------------------------------ сеть: прицел другого человека

        private bool _hasRemoteAim;
        private float _remoteSeat, _remoteAngle, _remotePower;

        /// <summary>Прицел того, кто бьёт на другом компьютере (приходит ~15 раз в секунду).</summary>
        public void SetRemoteAim(float seat, float angle, float power)
        {
            if (!_active || _humanControl) return;
            if (!_hasRemoteAim)
            {
                _seatPos = Mathf.Repeat(seat, SeatCount);
                _angle = angle;
            }

            _hasRemoteAim = true;
            _remoteSeat = seat;
            _remoteAngle = angle;
            _remotePower = power;
        }

        /// <summary>Плавно повторять чужой прицел: где стоит, куда целится, сколько набрал силы.</summary>
        private void FollowRemoteAim()
        {
            float k = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            float walk = Mathf.DeltaAngle(_seatPos / SeatCount * 360f, _remoteSeat / SeatCount * 360f) / 360f * SeatCount;
            _seatPos = Mathf.Repeat(_seatPos + walk * k, SeatCount);
            _angle += Mathf.DeltaAngle(_angle * Mathf.Rad2Deg, _remoteAngle * Mathf.Rad2Deg) * Mathf.Deg2Rad * k;
            _power = _remotePower;
        }

        /// <summary>Свой прицел — для отправки остальным (если сейчас бьёт этот игрок).</summary>
        public bool TryGetLocalAim(out float seat, out float angle, out float power)
        {
            seat = _seatPos;
            angle = _angle;
            power = _charging ? _power : 0f;
            return _active && _humanControl;
        }

        /// <summary>Зритель ходит вокруг стола, пока бьёт другой игрок.</summary>
        private void SlideView(Keyboard kb)
        {
            if (kb == null) return;
            int dir = (Controls.Held(Control.WalkRight) ? 1 : 0) - (Controls.Held(Control.WalkLeft) ? 1 : 0);
            if (dir == 0) return;
            float speed = SlideMetersPerSecond / SeatSpacing * (Controls.Held(Control.PreciseAim) ? 0.3f : 1f);
            _viewSeat = Mathf.Repeat(_viewSeat + dir * speed * Time.unscaledDeltaTime, SeatCount);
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
            if (_game.Submit(new ChangeSeatCommand(_player.Id, next)))
            {
                _seatTarget = next;
                _seatPos = next;
            }
        }

        private void UpdateSeatCamera(bool instant)
        {
            if (_camera3D == null) return;
            var seat = SeatLayout.Evaluate(_table.Table, SeatCount, _game.Config.seatMargin, Watching ? _viewSeat : _seatPos);
            _camera3D.FollowSeat(seat.Position, seat.FacingAngle, instant);
        }

        // ------------------------------------------------------------------ удар человека

        private void HandleCharge(Keyboard kb, Mouse mouse)
        {
            if (mouse == null) return;

            // E — отменить набранный удар; новый набор только после отпускания кнопки мыши.
            if (_charging && kb != null && Controls.Pressed(Control.CancelShot))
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
                _game.Submit(new ShotCommand(_player.Id, EffectiveAngle, _power));
                _power = 0f;
            }
        }

        /// <summary>Отменить набор силы (например, когда вышло время хода).</summary>
        public void CancelCharge()
        {
            _charging = false;
            _power = 0f;
        }

        // ------------------------------------------------------------------ удар бота

        /// <summary>Бот: плавно довернуть кий к нужному углу, набрать силу и ударить.</summary>
        public void PlayBotShot(float angle, float power) => StartCoroutine(BotShotRoutine(angle, power));

        private IEnumerator BotShotRoutine(float targetAngle, float targetPower)
        {
            yield return new WaitForSeconds(0.3f);

            // Обойти стол: встать на линию удара позади битка (как сделал бы человек).
            var cueBall = _table.CueBall;
            if (cueBall != null && !cueBall.Pocketed)
            {
                var cuePos = _table.ToTable(cueBall.transform.position);
                var back = -new Vector2(Mathf.Cos(targetAngle), Mathf.Sin(targetAngle));
                float margin = _game.Config.seatMargin;
                var spot = SeatLayout.RayToPerimeter(_table.Table, margin, cuePos, back);
                float target = SeatLayout.SeatAt(_table.Table, SeatCount, margin, spot);
                float walk = Mathf.DeltaAngle(_seatPos / SeatCount * 360f, target / SeatCount * 360f) / 360f * SeatCount;
                float seatsPerSecond = SlideMetersPerSecond * 1.2f / SeatSpacing;
                float duration = Mathf.Abs(walk) / seatsPerSecond;
                float from = _seatPos;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    _seatPos = Mathf.Repeat(from + walk * Mathf.SmoothStep(0f, 1f, t / duration), SeatCount);
                    AimFromSeat();
                    yield return null;
                }

                _seatPos = Mathf.Repeat(from + walk, SeatCount);
                AimFromSeat();
                int nearest = Mathf.RoundToInt(_seatPos) % SeatCount;
                if (_game.Commands.Submit(new ChangeSeatCommand(_player.Id, nearest))) _seatTarget = nearest;
                yield return new WaitForSeconds(0.2f);
            }

            float start = _angle;
            float delta = Mathf.DeltaAngle(start * Mathf.Rad2Deg, targetAngle * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
            {
                _angle = start + delta * Mathf.SmoothStep(0f, 1f, t);
                yield return null;
            }

            _angle = targetAngle;
            yield return new WaitForSeconds(0.25f);
            _charging = true;
            _power = 0f;
            while (_power < targetPower)
            {
                _power = Mathf.Min(targetPower, _power + Time.deltaTime / ChargeSeconds);
                yield return null;
            }

            yield return new WaitForSeconds(0.15f);
            _charging = false;
            _game.Commands.Submit(new ShotCommand(_player.Id, EffectiveAngle, _power));
            _power = 0f;
        }

        // ------------------------------------------------------------------ кий и прицел

        private void UpdateVisuals(Vector2 cuePos)
        {
            var spec = _table.Table;
            float r = spec.ballRadius;
            float angle = EffectiveAngle;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            // линия не длиннее, чем до борта (центр шара не заходит за нос борта): длинная Long Sight не вылезает за стол
            var end = cuePos + dir * Mathf.Min(AimLineLength * _aimLineScale, DistanceToRail(cuePos, dir));
            _aimLine.SetPosition(0, _table.ToWorld(cuePos, r));
            _aimLine.SetPosition(1, _table.ToWorld(end, r));
            _aimEdge.SetPosition(0, _table.ToWorld(cuePos, r - 0.002f)); // кайма — чуть ниже и шире
            _aimEdge.SetPosition(1, _table.ToWorld(end, r - 0.002f));

            if (_cue == null) return;
            float pull = 0.02f + 0.25f * _power;
            var tip = _table.ToWorld(cuePos - dir * (r + pull), r);
            _cue.PlaceAt(tip, Quaternion.Euler(0f, 90f - angle * Mathf.Rad2Deg, 0f));
            _cue.SetElevation(ElevationFor(cuePos, dir, pull));
        }

        /// <summary>Сколько может прокатиться центр шара из point в направлении dir до борта (с учётом радиуса шара).</summary>
        private float DistanceToRail(Vector2 point, Vector2 dir)
        {
            var spec = _table.Table;
            float hx = spec.HalfLength - spec.ballRadius, hz = spec.HalfWidth - spec.ballRadius;
            float tx = Mathf.Abs(dir.x) > 1e-5f ? ((dir.x > 0f ? hx : -hx) - point.x) / dir.x : float.MaxValue;
            float tz = Mathf.Abs(dir.y) > 1e-5f ? ((dir.y > 0f ? hz : -hz) - point.y) / dir.y : float.MaxValue;
            return Mathf.Max(0f, Mathf.Min(tx, tz));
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

        /// <summary>
        /// Курсор скрыт и захвачен (матч): мышь влево-вправо поворачивает кий вокруг битка — в любую сторону,
        /// даже туда, где точки стола нет на экране. Shift — медленно, для точного прицела.
        /// </summary>
        private void TurnAim(Mouse mouse, Keyboard kb, Vector2 cuePos)
        {
            float dx = mouse.delta.ReadValue().x;
            if (Mathf.Abs(dx) < 0.01f || _camera == null) return;
            float speed = AimRadiansPerPixel * (GameSettings.MouseSensitivity / GameSettings.DefaultSensitivity);
            if (kb != null && Controls.Held(Control.PreciseAim)) speed *= 0.25f;
            var dir = new Vector2(Mathf.Cos(_angle), Mathf.Sin(_angle));
            var tangent = new Vector2(-dir.y, dir.x);
            float side;
            if (_camera3D != null && _camera3D.IsOverview)
            {
                // Вид сверху: мышь вправо — кий всегда по часовой стрелке на экране. Знак «куда едет конец линии»
                // здесь не годится: когда линия смотрит вбок экрана, он переворачивается и кий упирается в «границу».
                var c = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos, 0f));
                var a = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos + dir * 0.1f, 0f)) - c;
                var b = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos + (dir + tangent * 0.05f).normalized * 0.1f, 0f)) - c;
                float ccw = a.x * b.y - a.y * b.x; // > 0 — рост угла крутит линию против часовой (экранная Y — вверх)
                side = ccw > 0f ? -1f : 1f;
            }
            else
            {
                // Вид от игрока: камера за битком, конец линии едет туда же, куда мышь
                var w = _table.ToWorld(cuePos + tangent, 0f) - _table.ToWorld(cuePos, 0f);
                side = Vector3.Dot(_camera.transform.right, w) >= 0f ? 1f : -1f;
            }
            _angle = Mathf.Repeat(_angle + side * dx * speed + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
        }

        private const float AimRadiansPerPixel = 0.0035f;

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

        // ------------------------------------------------------------------ отладка (DevBridge)

        public static string DebugBreakShot()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null || input._player == null) return "нет ShotInput (не в режиме игры?)";
            bool ok = input._game.Commands.Submit(new ShotCommand(input._player.Id, 0.0, 1.0));
            return ok ? "разбой" : "удар отклонён";
        }

        public static string DebugLastOutcome()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            return input._table.ShotInProgress ? "moving" : input._lastOutcome?.ToString() ?? "нет удара";
        }

        public static string DebugCharge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input._charging = true;
            input._power = 0.2f;
            input._waitRelease = false;
            return "набор с 20%";
        }

        public static string DebugNudge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input._seatPos = Mathf.Repeat(input._seatPos + 0.5f, input.SeatCount);
            return $"позиция {input._seatPos:0.00}";
        }

        public static string DebugSlide()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input.StepSeat(1);
            return $"точка {input._seatTarget}";
        }

        // ------------------------------------------------------------------ индикатор силы

        private static readonly (float t, Color c)[] PowerGradient =
        {
            (0f, new Color(0.36f, 0.84f, 0.36f)),    // зелёный
            (0.4f, new Color(1f, 0.86f, 0.22f)),     // жёлтый
            (0.7f, new Color(1f, 0.55f, 0.16f)),     // оранжевый
            (1f, new Color(0.93f, 0.22f, 0.2f)),     // красный
        };

        public static Color PowerColor(float p)
        {
            for (int i = 1; i < PowerGradient.Length; i++)
            {
                if (p > PowerGradient[i].t) continue;
                var a = PowerGradient[i - 1];
                var b = PowerGradient[i];
                return Color.Lerp(a.c, b.c, Mathf.InverseLerp(a.t, b.t, p));
            }

            return PowerGradient[PowerGradient.Length - 1].c;
        }

        /// <summary>Мультяшная шкала силы внизу экрана (без подписей): толстая обводка, блик, цвет от зелёного к красному.</summary>
        private void OnGUI()
        {
            if (_table == null || !_charging) return;
            Gui.Begin();

            const float w = 290f, h = 18f;
            float x = (Gui.Width - w) / 2f, y = Gui.Height - 96f;
            // на максимуме шкала «дрожит»
            if (_power >= 0.99f) x += Mathf.Sin(Time.unscaledTime * 40f) * 2.5f;
            var bar = new Rect(x, y, w, h);

            Gui.Round(new Rect(x - 5, y - 1, w + 10, h + 12), new Color(0f, 0f, 0f, 0.28f), 22f);   // тень
            Gui.Round(new Rect(x - 5, y - 5, w + 10, h + 10), Gui.Ink, 22f);                         // обводка
            Gui.Round(bar, new Color(0.3f, 0.27f, 0.33f), 17f);                                      // жёлоб

            if (_power > 0.001f)
            {
                float fw = Mathf.Max(h, w * _power);
                var color = PowerColor(_power);
                Gui.Round(new Rect(x, y, fw, h), color, 17f);
                Gui.Round(new Rect(x, y + h * 0.55f, fw, h * 0.45f), Color.Lerp(color, Color.black, 0.18f), 17f); // объём снизу
                Gui.Round(new Rect(x + 8, y + 3, Mathf.Max(0, fw - 16), h * 0.26f), new Color(1f, 1f, 1f, 0.45f), 6f); // блик
            }

            for (int i = 1; i < 4; i++) // деления 25 / 50 / 75 %
                Gui.Round(new Rect(x + w * i / 4f - 1.5f, y + 4, 3, h - 8), new Color(0.14f, 0.11f, 0.16f, 0.35f), 1.5f);
        }
    }
}
