using PocketHex.Core.Commands;
using PocketHex.Core.Geometry;
using PocketHex.Core.Physics;
using PocketHex.Core.Players;
using PocketHex.Game.Avatars;
using PocketHex.Game.Table;
using PocketHex.Game.UI;
using PocketHex.Game.Util;
using PocketHex.Game.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Game.Debugging
{
    /// <summary>
    /// Временное управление ударом для проверки физики (блок 2). В блоке «Удар и камера»
    /// заменится настоящим прицелом с точками у стола.
    /// Мышь — направление от битка, зажать ЛКМ — набор силы, отпустить — удар.
    /// R — заново расставить шары, пробел (удерживать) — ускорить симуляцию ×4.
    /// </summary>
    public sealed class DebugShotInput : MonoBehaviour
    {
        private const float ChargeSeconds = 1.4f;

        private TableView _table;
        private TableSimulationDriver _driver;
        private ICommandSink _commands;
        private PlayerId _player;
        private CueAvatar _cue;
        private Camera _camera;
        private LineRenderer _aimLine;

        private double _angle;
        private float _power;
        private bool _charging;
        private ShotOutcome _lastOutcome;
        private int _shots;

        public void Init(TableView table, TableSimulationDriver driver, ICommandSink commands, PlayerId player, CueAvatar cue)
        {
            _table = table;
            _driver = driver;
            _commands = commands;
            _player = player;
            _cue = cue;
            _driver.ShotFinished += o =>
            {
                _lastOutcome = o;
                Debug.Log($"[Удар {_shots}] {o}");
            };

            _aimLine = new GameObject("AimLine").AddComponent<LineRenderer>();
            _aimLine.transform.SetParent(transform, false);
            _aimLine.positionCount = 2;
            _aimLine.widthMultiplier = 0.006f;
            _aimLine.sharedMaterial = Shapes.Material(new Color(1f, 1f, 1f), 0f);
            _aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void Update()
        {
            if (_driver == null) return;
            if (_camera == null) _camera = Camera.main;
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            _driver.timeScale = kb != null && kb.spaceKey.isPressed ? 4f : 1f;
            if (kb != null && kb.rKey.wasPressedThisFrame && !_driver.IsMoving)
            {
                _driver.Rack();
                _lastOutcome = null;
            }

            var cueBall = _driver.Simulation.CueBall;
            bool canAim = !_driver.IsMoving && cueBall != null && !cueBall.Pocketed;
            _aimLine.enabled = canAim;
            if (!canAim)
            {
                _charging = false;
                if (cueBall != null && cueBall.Pocketed && !_driver.IsMoving)
                {
                    _driver.Simulation.Respot(0, _driver.Simulation.Spec.HeadSpot); // биток в лузе — вернуть на «дом»
                    _driver.SyncView();
                }
                return;
            }

            if (mouse != null && TryGetTablePoint(mouse.position.ReadValue(), out var point))
            {
                var dir = point - cueBall.Position;
                if (dir.LengthSquared > 1e-6) _angle = dir.Angle;
            }

            if (mouse != null && mouse.leftButton.wasPressedThisFrame) { _charging = true; _power = 0; }
            if (_charging) _power = Mathf.Min(1f, _power + Time.deltaTime / ChargeSeconds);
            if (_charging && mouse != null && mouse.leftButton.wasReleasedThisFrame)
            {
                _charging = false;
                if (_commands.Submit(new ShotCommand(_player, _angle, _power))) _shots++;
                _power = 0;
            }

            UpdateVisuals(cueBall.Position);
        }

        private void UpdateVisuals(Vec2 cueBallPos)
        {
            float r = (float)_driver.Simulation.Spec.BallRadius;
            var dir = Vec2.FromAngle(_angle);
            var from = TableSpace.ToWorld(cueBallPos, r);
            _aimLine.SetPosition(0, from);
            _aimLine.SetPosition(1, TableSpace.ToWorld(cueBallPos + dir * 0.6, r));

            if (_cue == null) return;
            // Кий за битком, оттягивается назад при наборе силы.
            float pull = 0.02f + 0.25f * _power;
            var tip = TableSpace.ToWorld(cueBallPos - dir * (r + pull), r);
            _cue.PlaceAt(tip, TableSpace.YawFromTableAngle(_angle));
        }

        /// <summary>Для автоматической проверки: сильный разбой без мыши (вызывается из DevBridge).</summary>
        public static string DebugBreakShot()
        {
            var input = FindAnyObjectByType<DebugShotInput>();
            if (input == null) return "нет DebugShotInput (не в режиме игры?)";
            bool ok = input._commands.Submit(new ShotCommand(input._player, 0.0, 1.0));
            if (ok) input._shots++;
            return ok ? "разбой" : "удар отклонён";
        }

        /// <summary>Для автоматической проверки: текст итога последнего удара.</summary>
        public static string DebugLastOutcome()
        {
            var input = FindAnyObjectByType<DebugShotInput>();
            if (input == null) return "нет DebugShotInput";
            return input._driver.IsMoving ? "moving" : input._lastOutcome?.ToString() ?? "нет удара";
        }

        private bool TryGetTablePoint(Vector2 screen, out Vec2 point)
        {
            point = Vec2.Zero;
            if (_camera == null) return false;
            var ray = _camera.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, new Vector3(0, (float)_driver.Simulation.Spec.BallRadius, 0));
            if (!plane.Raycast(ray, out float dist)) return false;
            point = TableSpace.ToTable(_table.transform.InverseTransformPoint(ray.GetPoint(dist)));
            return true;
        }

        private void OnGUI()
        {
            if (_driver == null) return;
            Gui.Begin();
            var box = new Rect(Gui.Width - 372, 12, 360, 150);
            string state = _driver.IsMoving ? "шары катятся…" : "прицел";
            string outcome = _lastOutcome == null ? "—" : _lastOutcome.ToString();
            GUI.Box(box, $"Отладка физики\nУдаров: {_shots}   Состояние: {state}\nСила: {(int)(_power * 100)}%\nПоследний удар: {outcome}", Gui.Box);

            if (_charging)
            {
                var bar = new Rect(Gui.Width / 2 - 150, Gui.Height - 80, 300, 18);
                GUI.Box(bar, GUIContent.none);
                GUI.Box(new Rect(bar.x, bar.y, bar.width * _power, bar.height), GUIContent.none);
            }
        }
    }
}
