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
        private const float AimLineLength = 0.48f;       // длина линии прицела, м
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

        /// <summary>Для автоматической проверки (DevBridge): показать шкалу силы с 20% (без удара).</summary>
        public static string DebugCharge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "нет ShotInput";
            input._charging = true;
            input._power = 0.2f;
            input._waitRelease = false;
            return "набор с 20%";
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
            _aimLine.SetPosition(1, _table.ToWorld(cuePos + dir * AimLineLength, r));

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

        // ------------------------------------------------------------------ индикатор силы

        private static readonly (float t, Color c)[] PowerGradient =
        {
            (0f, new Color(0.36f, 0.84f, 0.36f)),    // зелёный
            (0.4f, new Color(1f, 0.86f, 0.22f)),     // жёлтый
            (0.7f, new Color(1f, 0.55f, 0.16f)),     // оранжевый
            (1f, new Color(0.93f, 0.22f, 0.2f)),     // красный
        };

        private static Color PowerColor(float p)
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

        // В линейном цветовом пространстве IMGUI высветляет цвета — переводим их заранее, чтобы были сочными.
        private static Color Ui(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? new Color(c.linear.r, c.linear.g, c.linear.b, c.a) : c;

        private static void Round(Rect r, Color c, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Ui(c), 0f, radius);

        private GUIStyle _powerLabel;

        /// <summary>Мультяшная шкала силы внизу экрана: толстая обводка, блик, цвет от зелёного к красному.</summary>
        private void OnGUI()
        {
            if (_table == null || !_charging) return;
            Gui.Begin();

            const float w = 380f, h = 34f;
            float x = (Gui.Width - w) / 2f, y = Gui.Height - 96f;
            // на максимуме шкала «дрожит»
            if (_power >= 0.99f) x += Mathf.Sin(Time.unscaledTime * 40f) * 2.5f;
            var bar = new Rect(x, y, w, h);

            Round(new Rect(x - 5, y - 1, w + 10, h + 12), new Color(0f, 0f, 0f, 0.28f), 22f);   // тень
            Round(new Rect(x - 5, y - 5, w + 10, h + 10), new Color(0.14f, 0.11f, 0.16f), 22f); // обводка
            Round(bar, new Color(0.3f, 0.27f, 0.33f), 17f);                                      // жёлоб

            if (_power > 0.001f)
            {
                float fw = Mathf.Max(h, w * _power);
                var color = PowerColor(_power);
                Round(new Rect(x, y, fw, h), color, 17f);
                Round(new Rect(x, y + h * 0.55f, fw, h * 0.45f), Color.Lerp(color, Color.black, 0.18f), 17f); // объём снизу
                Round(new Rect(x + 8, y + 5, Mathf.Max(0, fw - 16), h * 0.26f), new Color(1f, 1f, 1f, 0.45f), 6f); // блик
            }

            for (int i = 1; i < 4; i++) // деления 25 / 50 / 75 %
                Round(new Rect(x + w * i / 4f - 1.5f, y + 6, 3, h - 12), new Color(0.14f, 0.11f, 0.16f, 0.35f), 1.5f);

            if (_powerLabel == null)
            {
                _powerLabel = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }

            string text = $"СИЛА  {Mathf.RoundToInt(_power * 100)}%     E — отмена";
            var labelRect = new Rect(x, y - 36, w, 30);
            _powerLabel.normal.textColor = Ui(new Color(0.14f, 0.11f, 0.16f));
            foreach (var o in new[] { new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2), new Vector2(0, 2), new Vector2(0, 3) })
                GUI.Label(new Rect(labelRect.x + o.x, labelRect.y + o.y, labelRect.width, labelRect.height), text, _powerLabel);
            _powerLabel.normal.textColor = Color.white;
            GUI.Label(labelRect, text, _powerLabel);
        }
    }
}
