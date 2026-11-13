using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Временное управление ударом для проверки физики. В блоке «Удар и камера» заменится настоящим прицелом.
    /// Мышь — направление от битка, зажать ЛКМ — набор силы, отпустить — удар.
    /// R — расставить шары заново, пробел (удерживать) — ускорить ×4.
    /// </summary>
    public sealed class DebugShotInput : MonoBehaviour
    {
        private const float ChargeSeconds = 1.4f;

        private GameManager _game;
        private TablePhysics _table;
        private PlayerId _player;
        private PlayerCue _cue;
        private Camera _camera;
        private LineRenderer _aimLine;

        private float _angle;
        private float _power;
        private bool _charging;
        private ShotOutcome _lastOutcome;
        private int _shots;

        public void Init(GameManager game, PlayerId player, PlayerCue cue)
        {
            _game = game;
            _table = game.Table;
            _player = player;
            _cue = cue;
            _table.ShotFinished += o =>
            {
                _lastOutcome = o;
                Debug.Log($"[Удар {_shots}] {o}");
            };

            _aimLine = new GameObject("AimLine").AddComponent<LineRenderer>();
            _aimLine.transform.SetParent(transform, false);
            _aimLine.positionCount = 2;
            _aimLine.widthMultiplier = 0.005f;
            _aimLine.numCapVertices = 2;
            _aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _aimLine.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 1f, 1f, 0.9f) };
        }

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

            var cueBall = _table.CueBall;
            bool canAim = !_table.ShotInProgress && cueBall != null && !cueBall.Pocketed;
            _aimLine.enabled = canAim;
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

            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                _charging = true;
                _power = 0f;
            }

            if (_charging) _power = Mathf.Min(1f, _power + Time.unscaledDeltaTime / ChargeSeconds);
            if (_charging && mouse != null && mouse.leftButton.wasReleasedThisFrame)
            {
                _charging = false;
                if (_game.Commands.Submit(new ShotCommand(_player, _angle, _power))) _shots++;
                _power = 0f;
            }

            UpdateVisuals(cuePos);
        }

        private void UpdateVisuals(Vector2 cuePos)
        {
            float r = _table.Table.ballRadius;
            var dir = new Vector2(Mathf.Cos(_angle), Mathf.Sin(_angle));
            _aimLine.SetPosition(0, _table.ToWorld(cuePos, r));
            _aimLine.SetPosition(1, _table.ToWorld(cuePos + dir * 0.6f, r));

            if (_cue == null) return;
            float pull = 0.02f + 0.25f * _power;
            var tip = _table.ToWorld(cuePos - dir * (r + pull), r);
            _cue.PlaceAt(tip, Quaternion.Euler(0f, 90f - _angle * Mathf.Rad2Deg, 0f));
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
            var input = FindAnyObjectByType<DebugShotInput>();
            if (input == null) return "нет DebugShotInput (не в режиме игры?)";
            bool ok = input._game.Commands.Submit(new ShotCommand(input._player, 0.0, 1.0));
            if (ok) input._shots++;
            return ok ? "разбой" : "удар отклонён";
        }

        /// <summary>Для автоматической проверки: итог последнего удара.</summary>
        public static string DebugLastOutcome()
        {
            var input = FindAnyObjectByType<DebugShotInput>();
            if (input == null) return "нет DebugShotInput";
            return input._table.ShotInProgress ? "moving" : input._lastOutcome?.ToString() ?? "нет удара";
        }

        private void OnGUI()
        {
            if (_table == null) return;
            Gui.Begin();
            string state = _table.ShotInProgress ? "шары катятся…" : "прицел";
            string outcome = _lastOutcome == null ? "—" : _lastOutcome.ToString();
            GUI.Box(new Rect(Gui.Width - 372, 12, 360, 150),
                $"Отладка физики\nУдаров: {_shots}   Состояние: {state}\nСила: {(int)(_power * 100)}%\nПоследний удар: {outcome}", Gui.Box);

            if (!_charging) return;
            var bar = new Rect(Gui.Width / 2 - 150, Gui.Height - 80, 300, 18);
            GUI.Box(bar, GUIContent.none);
            GUI.Box(new Rect(bar.x, bar.y, bar.width * _power, bar.height), GUIContent.none);
        }
    }
}
