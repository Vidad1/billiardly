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
    /// The shot of the player whose turn it is (GameManager runs the turn order). Keys are rebindable (Controls); defaults:
    ///  • A/D — slide freely around the table (Shift — slowly), the camera follows (arrows choose cards);
    ///  • mouse — shot direction from the cue ball;
    ///  • hold LMB — charge, release — shoot; E — cancel the charged shot;
    ///  • Ctrl — overview of the whole table; Shift while the balls roll — speed up ×4; Tab — active cards (open / close).
    /// The bot's turn is run by PlayBotShot: the cue turns smoothly and charges in full view of everyone.
    /// </summary>
    public sealed class ShotInput : MonoBehaviour
    {
        private const float ChargeSeconds = 1.4f;
        private const float SlideMetersPerSecond = 1.6f; // speed of walking around the table
        private const float AimLineLength = 0.48f;       // aim line length, m
        private const float MaxElevation = 11f;          // maximum cue elevation at a cushion, degrees

        private GameManager _game;
        private TablePhysics _table;
        private TableCamera _camera3D;
        private Camera _camera;
        private LineRenderer _aimLine, _aimEdge;
        private LineRenderer _pathLine, _pathEdge; // Trajectory: where the object ball goes
        private LineRenderer _ghostRing;           // Trajectory: the cue ball at the moment of contact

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

        // card effects on the current shot
        private float _aimLineScale = 1f;
        private float _wobbleDegrees;

        public float SeatPosition => _seatPos;
        public bool IsCharging => _charging;

        /// <summary>While the card window is open: you can aim and walk, but not shoot.</summary>
        public bool AimLocked { get; set; }

        /// <summary>Card effects: aim line length and aim "wobble".</summary>
        public void SetModifiers(float aimLineScale, float wobbleDegrees)
        {
            _aimLineScale = aimLineScale;
            _wobbleDegrees = wobbleDegrees;
        }

        private bool _trajectory, _invertAim;
        private int _allowedSide = -1;

        /// <summary>Card effects: Trajectory (object ball path), Mouse Inverse, Bad Angle (the only side to shoot from; −1 — any).</summary>
        public void SetCardEffects(bool trajectory, bool invertAim, int allowedSide)
        {
            _trajectory = trajectory;
            _invertAim = invertAim;
            _allowedSide = allowedSide; // Bad Angle: the shooter can't walk off this side (the cue still turns freely)
        }

        private float Margin => _game.Config.seatMargin;

        /// <summary>Ball in Hand: the human at this computer is placing the cue ball now.</summary>
        public bool PlacingCueBall => _active && _humanControl && _game.BallInHandPending;

        private Vector2? _placeSpot;

        /// <summary>The cue ball was put down (Ball in Hand) — aim from the new spot.</summary>
        public void AfterCuePlaced()
        {
            _placeSpot = null;
            _waitRelease = Mouse.current != null && Mouse.current.leftButton.isPressed; // the click that put the ball down doesn't charge
            if (_placingView) { _placingView = false; _camera3D?.ApplyPreferred(); }
        }

        private bool _placingView;

        /// <summary>
        /// Ball in Hand: the cue ball follows the cursor over the table (from above), walk keys / arrows nudge it;
        /// LMB or the card play key puts it down (the host checks the spot is free).
        /// </summary>
        private void HandlePlacing(Keyboard kb, Mouse mouse)
        {
            var cue = _table.CueBall;
            if (cue == null) return;
            if (!_placingView) { _placingView = true; _camera3D?.SetMode(TableCamera.Mode.Overview); }
            var spec = _table.Table;
            var spot = _placeSpot ?? _table.ToTable(cue.transform.position);
            if (mouse != null && mouse.delta.ReadValue().sqrMagnitude > 0.01f && TryGetTablePoint(mouse.position.ReadValue(), out var p)) spot = p;
            if (kb != null)
            {
                var nudge = new Vector2(
                    (Controls.Held(Control.WalkRight) || Controls.Held(Control.AimRight) ? 1 : 0) - (Controls.Held(Control.WalkLeft) || Controls.Held(Control.AimLeft) ? 1 : 0),
                    (Controls.Held(Control.CameraUp) ? 1 : 0) - (Controls.Held(Control.CameraDown) ? 1 : 0));
                spot += nudge * (0.5f * Time.unscaledDeltaTime);
            }

            float r = spec.ballRadius;
            spot.x = Mathf.Clamp(spot.x, -spec.HalfLength + r, spec.HalfLength - r);
            spot.y = Mathf.Clamp(spot.y, -spec.HalfWidth + r, spec.HalfWidth - r);
            _placeSpot = spot;
            bool free = _table.IsSpotFree(spot, cue);
            // the preview: the ball itself moves (nothing rolls while aiming); a red ring — the spot is taken
            if (free) cue.ResetTo(_table.ToWorld(spot, r));
            DrawRing(_ghostRing, free ? spot : spot, r * 1.25f, free ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.35f, 0.3f));

            if (_waitRelease)
            {
                if (mouse == null || !mouse.leftButton.isPressed) _waitRelease = false;
                return;
            }

            bool confirm = (mouse != null && mouse.leftButton.wasPressedThisFrame) || (kb != null && Controls.Pressed(Control.CardPlay));
            if (confirm && free) _game.Submit(new PlaceCueBallCommand(_player.Id, spot.x, spot.y));
        }

        private void DrawRing(LineRenderer ring, Vector2 center, float radius, Color color)
        {
            ring.enabled = true;
            ring.sharedMaterial.color = color;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / ring.positionCount;
                ring.SetPosition(i, _table.ToWorld(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, _table.Table.ballRadius * 0.15f));
            }
        }

        /// <summary>The angle including hand wobble (Shaky Hands card): the aim drifts smoothly.</summary>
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
            // aim line: bright and a bit thicker, with a dark edge — visible on the light cloth and from afar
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

            _pathLine = MakeLine("TrajectoryLine", 0.006f, new Color(0.55f, 0.95f, 1f));
            _pathEdge = MakeLine("TrajectoryLineEdge", 0.011f, new Color(0.08f, 0.16f, 0.22f));
            _ghostRing = MakeLine("GhostBall", 0.004f, new Color(0.55f, 0.95f, 1f));
            _ghostRing.positionCount = 32;
            _ghostRing.loop = true;
            _ghostRing.numCapVertices = 0;
        }

        private LineRenderer MakeLine(string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.numCapVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = color };
            line.enabled = false;
            return line;
        }

        /// <summary>Hand the shot to a player: their cue, their table spot; human = false — a bot shoots.</summary>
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
            _camera3D?.ApplyPreferred(); // top view, if the player left it on with the camera view key
        }

        /// <summary>The shot is made or the turn is over: control is turned off, the table spot is remembered.</summary>
        public void EndTurn()
        {
            if (_placingView) { _placingView = false; _camera3D?.ApplyPreferred(); }
            _placeSpot = null;
            _active = false;
            _charging = false;
            _power = 0f;
            StopAllCoroutines();
        }

        private int SeatCount => _game.Seats.Count;

        // The viewer is the player at this computer. When someone else (a bot) shoots, the camera stands at the viewer's own spot,
        // and they can walk around the table (A / D); their next turn starts there.
        private PlayerInfo _viewer;
        private float _viewSeat;

        public bool HasViewer => _viewer != null;
        public float ViewSeat => _viewSeat;

        public void SetViewer(PlayerInfo viewer, float seat)
        {
            _viewer = viewer;
            _viewSeat = Mathf.Repeat(seat, Mathf.Max(1, SeatCount));
        }

        /// <summary>The camera belongs to the viewer now (the shooter is not the human at this computer, or the balls are rolling).</summary>
        private bool Watching => _viewer != null && !(_active && _humanControl);

        private void Update()
        {
            if (_table == null || _player == null) return;
            if (_camera == null) _camera = Camera.main;
            var kb = ChatBox.Captures ? null : Keyboard.current; // while typing in chat — keys are ignored
            var mouse = Mouse.current;

            // the speed-up key speeds up only rolling balls
            if (GameManager.Paused) return; // the "leave the match?" window — time is stopped, input doesn't work
            // no speed-up online: the host computes the balls, everyone must have the same time
            Time.timeScale = kb != null && Controls.Held(Control.SpeedUp) && _table.ShotInProgress && !_game.Online ? 4f : 1f;
            var tutorial = Tutorial.Active; // the tutorial unlocks the controls one at a time
            if (kb != null && Controls.Pressed(Control.CameraView) && _camera3D != null && (tutorial == null || tutorial.AllowView)) _camera3D.ToggleOverview();

            bool human = _active && _humanControl;
            if (_active && !_humanControl && _hasRemoteAim) FollowRemoteAim();
            bool cardsBusy = _game.Cards != null && _game.Cards.KeyboardBusy; // the walk keys are choosing a card now
            if (_camera3D != null) _camera3D.UpdateHeight(kb != null && !cardsBusy && !PlacingCueBall && (tutorial == null || tutorial.AllowHeight)); // camera arrows
            if (human && !cardsBusy && (tutorial == null || tutorial.AllowWalk)) HandleSeatSliding(kb);
            if (human && _player == _viewer) _viewSeat = _seatPos;
            if (Watching && !cardsBusy) SlideView(kb);
            UpdateSeatCamera(instant: false);

            var cueBall = _table.CueBall;
            bool canAim = _active && !_table.ShotInProgress && cueBall != null && !cueBall.Pocketed;
            bool placing = canAim && human && _game.BallInHandPending;
            _aimLine.enabled = canAim && human && _aimLineScale > 0f && !placing; // Blind Aim — no line
            _aimEdge.enabled = _aimLine.enabled;
            _pathLine.enabled = _pathEdge.enabled = false;
            _ghostRing.enabled = false;
            if (placing)
            {
                if (_cue != null) _cue.SetVisible(false);
                HandlePlacing(kb, mouse);
                return;
            }
            if (_cue != null) _cue.SetVisible(canAim);
            // While aiming the camera looks at the cue ball, while the balls roll — at the table center.
            _camera3D?.SetFocus(canAim ? cueBall.transform.position : (Vector3?)null);
            if (!canAim)
            {
                _charging = false;
                return;
            }

            var cuePos = _table.ToTable(cueBall.transform.position);
            // the cards info key is held (the cursor is for hovering cards) or the tutorial's end screen is up: the cue stays still
            bool info = CardController.InfoOpen || (tutorial != null && tutorial.Finished);
            if (human && !info && !(_game.Cards != null && _game.Cards.KeyboardBusy)) KeyboardAim(cuePos); // arrows choose cards while picking
            if (human && mouse != null && !info)
            {
                if (Cursor.lockState == CursorLockMode.Locked) TurnAim(mouse, kb, cuePos);
                else if (TryGetTablePoint(mouse.position.ReadValue(), out var point))
                {
                    var dir = point - cuePos;
                    if (dir.sqrMagnitude > 1e-6f) _angle = Mathf.Atan2(dir.y, dir.x);
                }
            }

            if (human && !AimLocked && !info && (tutorial == null || tutorial.AllowShot)) HandleCharge(kb, mouse);
            else if (AimLocked) _waitRelease = mouse != null && mouse.leftButton.isPressed;
            UpdateVisuals(cuePos);
        }

        /// <summary>Initial cue direction — from the player's spot through the cue ball.</summary>
        private void AimFromSeat()
        {
            var cueBall = _table.CueBall;
            if (cueBall == null) return;
            var seat = SeatLayout.Evaluate(_table.Table, SeatCount, _game.Config.seatMargin, _seatPos);
            var d = _table.ToTable(cueBall.transform.position) - seat.Position;
            if (d.sqrMagnitude > 1e-6f) _angle = Mathf.Atan2(d.y, d.x);
        }

        // ------------------------------------------------------------------ table spots

        /// <summary>
        /// Free sliding: while a walk key is held, the camera moves along the perimeter and stops anywhere.
        /// The precise key (Shift) — slowly, for fine adjustment. The nearest "spot" (for the network and the bot) is the rounded position.
        /// </summary>
        private void HandleSeatSliding(Keyboard kb)
        {
            int dir = 0;
            if (kb != null && !_charging)
            {
                if (Controls.Held(Control.WalkLeft)) dir -= 1; // the arrows are busy choosing cards
                if (Controls.Held(Control.WalkRight)) dir += 1;
            }

            if (dir == 0) return;
            float speed = SlideMetersPerSecond / SeatSpacing * (Controls.Held(Control.PreciseAim) ? 0.3f : 1f);
            float next = Mathf.Repeat(_seatPos + dir * speed * Time.unscaledDeltaTime, SeatCount);
            // Bad Angle: the barriers at the corners don't let the shooter walk off their side
            if (_allowedSide >= 0 && !SeatLayout.OnSide(_table.Table, Margin, SeatLayout.Evaluate(_table.Table, SeatCount, Margin, next).Position, _allowedSide)) return;
            _seatPos = next;
            int nearest = Mathf.RoundToInt(_seatPos) % SeatCount;
            if (nearest != _seatTarget && _game.Submit(new ChangeSeatCommand(_player.Id, nearest))) _seatTarget = nearest;
        }

        // ------------------------------------------------------------------ network: another person's aim

        private bool _hasRemoteAim;
        private float _remoteSeat, _remoteAngle, _remotePower;

        /// <summary>The aim of whoever shoots on another computer (arrives ~15 times per second).</summary>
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

        /// <summary>Smoothly follow someone else's aim: where they stand, where they aim, how much power they charged.</summary>
        private void FollowRemoteAim()
        {
            float k = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            float walk = Mathf.DeltaAngle(_seatPos / SeatCount * 360f, _remoteSeat / SeatCount * 360f) / 360f * SeatCount;
            _seatPos = Mathf.Repeat(_seatPos + walk * k, SeatCount);
            _angle += Mathf.DeltaAngle(_angle * Mathf.Rad2Deg, _remoteAngle * Mathf.Rad2Deg) * Mathf.Deg2Rad * k;
            _power = _remotePower;
        }

        /// <summary>Our own aim — to send to the others (if this player is shooting now).</summary>
        public bool TryGetLocalAim(out float seat, out float angle, out float power)
        {
            seat = _seatPos;
            angle = _angle;
            power = _charging ? _power : 0f;
            return _active && _humanControl;
        }

        /// <summary>The viewer walks around the table while another player shoots.</summary>
        private void SlideView(Keyboard kb)
        {
            if (kb == null) return;
            int dir = (Controls.Held(Control.WalkRight) ? 1 : 0) - (Controls.Held(Control.WalkLeft) ? 1 : 0);
            if (dir == 0) return;
            float speed = SlideMetersPerSecond / SeatSpacing * (Controls.Held(Control.PreciseAim) ? 0.3f : 1f);
            _viewSeat = Mathf.Repeat(_viewSeat + dir * speed * Time.unscaledDeltaTime, SeatCount);
        }

        /// <summary>Distance between neighbouring spots along the perimeter, m.</summary>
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
            if (_allowedSide >= 0 && !SeatLayout.OnSide(_table.Table, Margin, SeatLayout.Evaluate(_table.Table, SeatCount, Margin, next).Position, _allowedSide)) return; // Bad Angle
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

        // ------------------------------------------------------------------ human shot

        private void HandleCharge(Keyboard kb, Mouse mouse)
        {
            if (mouse == null) return;

            // The cancel key — cancel the charged shot; a new charge only after the mouse button is released.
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

        /// <summary>Cancel the power charge (e.g. when the turn time runs out).</summary>
        public void CancelCharge()
        {
            _charging = false;
            _power = 0f;
        }

        // ------------------------------------------------------------------ bot shot

        /// <summary>Bot: smoothly turn the cue to the needed angle, charge the power and shoot.</summary>
        public void PlayBotShot(float angle, float power) => StartCoroutine(BotShotRoutine(angle, power));

        private IEnumerator BotShotRoutine(float targetAngle, float targetPower)
        {
            yield return new WaitForSeconds(0.3f);

            // Walk around the table: stand on the shot line behind the cue ball (as a human would).
            var cueBall = _table.CueBall;
            if (cueBall != null && !cueBall.Pocketed)
            {
                var cuePos = _table.ToTable(cueBall.transform.position);
                var back = -new Vector2(Mathf.Cos(targetAngle), Mathf.Sin(targetAngle));
                float margin = _game.Config.seatMargin;
                var spot = SeatLayout.RayToPerimeter(_table.Table, margin, cuePos, back);
                if (_allowedSide >= 0 && !SeatLayout.OnSide(_table.Table, margin, spot, _allowedSide))
                {
                    // Bad Angle: the bot stays on its side — at the nearest spot of it (the cue still turns to the shot)
                    var (a, b) = SeatLayout.SideCorners(_table.Table, margin, _allowedSide);
                    var ab = b - a;
                    spot = a + ab * Mathf.Clamp(Vector2.Dot(spot - a, ab) / ab.sqrMagnitude, 0.03f, 0.97f);
                }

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

        // ------------------------------------------------------------------ cue and aim

        private void UpdateVisuals(Vector2 cuePos)
        {
            var spec = _table.Table;
            float r = spec.ballRadius;
            float angle = EffectiveAngle;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            // the line is no longer than the distance to the cushion (the ball center doesn't pass the cushion nose): a long Long Sight stays on the table
            var end = cuePos + dir * Mathf.Min(AimLineLength * _aimLineScale, DistanceToRail(cuePos, dir));
            if (_trajectory && _aimLine.enabled) DrawTrajectory(cuePos, dir, ref end);
            _aimLine.SetPosition(0, _table.ToWorld(cuePos, r));
            _aimLine.SetPosition(1, _table.ToWorld(end, r));
            _aimEdge.SetPosition(0, _table.ToWorld(cuePos, r - 0.002f)); // edge — slightly lower and wider
            _aimEdge.SetPosition(1, _table.ToWorld(end, r - 0.002f));

            if (_cue == null) return;
            float pull = 0.02f + 0.25f * _power;
            var tip = _table.ToWorld(cuePos - dir * (r + pull), r);
            _cue.PlaceAt(tip, Quaternion.Euler(0f, 90f - angle * Mathf.Rad2Deg, 0f));
            _cue.SetElevation(ElevationFor(cuePos, dir, pull));
        }

        /// <summary>
        /// Trajectory: shows where the object ball really goes. The ideal "line of centers" is off by several degrees on cut
        /// shots (the balls' friction and the physics engine's contact handling throw the object ball), so the shot is played
        /// out in an invisible copy of the table (the same physics, the same layout and card effects) up to the first contact:
        /// the main line stops where the cue ball meets the ball (a ring shows it there), a second line shows the direction
        /// the object ball actually leaves in. While the aim moves faster than the copy can follow, the ideal line is shown.
        /// </summary>
        private void DrawTrajectory(Vector2 cuePos, Vector2 dir, ref Vector2 end)
        {
            float r = _table.Table.ballRadius;
            float angle = Mathf.Atan2(dir.y, dir.x);
            UpdateProbe(angle);
            Vector2 contact, ballPos, push;
            bool fresh = _probeDone && !_probeRunning && Mathf.Abs(_probePower - _probeTargetPower) < 1e-3f
                         && Mathf.Abs(Mathf.DeltaAngle(_probeAngle * Mathf.Rad2Deg, angle * Mathf.Rad2Deg)) < 0.05f;
            if (fresh && _probeHit != null)
            {
                contact = _probeContact;
                ballPos = _table.ToTable(_probeHit.transform.position);
                push = _probeDir;
            }
            else if (fresh)
            {
                end = cuePos + dir * DistanceToRail(cuePos, dir); // the cue ball meets no ball before the cushion
                return;
            }
            else if (!IdealContact(cuePos, dir, out contact, out ballPos, out push, ref end)) return;

            // the line goes on until it touches the object ball (or to the ghost ball's center, if the aim line passes beside it)
            var toBall = ballPos - cuePos;
            float alongBall = Vector2.Dot(toBall, dir), sideBall2 = toBall.sqrMagnitude - alongBall * alongBall;
            end = sideBall2 < r * r ? cuePos + dir * (alongBall - Mathf.Sqrt(r * r - sideBall2)) : contact;
            float len = Mathf.Min(AimLineLength * 1.4f, DistanceToRail(ballPos, push));
            var to = ballPos + push * len;
            _pathLine.enabled = _pathEdge.enabled = true;
            _pathLine.SetPosition(0, _table.ToWorld(ballPos, r));
            _pathLine.SetPosition(1, _table.ToWorld(to, r));
            _pathEdge.SetPosition(0, _table.ToWorld(ballPos, r - 0.002f));
            _pathEdge.SetPosition(1, _table.ToWorld(to, r - 0.002f));
            DrawRing(_ghostRing, contact, r, new Color(0.55f, 0.95f, 1f));
        }

        /// <summary>The ideal geometry: the first ball on the aim line and the line of centers at contact.</summary>
        private bool IdealContact(Vector2 cuePos, Vector2 dir, out Vector2 contact, out Vector2 ballPos, out Vector2 push, ref Vector2 end)
        {
            float r = _table.Table.ballRadius;
            float best = DistanceToRail(cuePos, dir);
            Ball hit = null;
            foreach (var b in _table.Balls)
            {
                if (b.IsCueBall || b.Pocketed) continue;
                var c = _table.ToTable(b.transform.position) - cuePos;
                float along = Vector2.Dot(c, dir);
                if (along <= 0f) continue;
                float side2 = c.sqrMagnitude - along * along;
                float reach2 = 4f * r * r;
                if (side2 >= reach2) continue;
                float t = along - Mathf.Sqrt(reach2 - side2); // the cue ball center at contact
                if (t < best) { best = t; hit = b; }
            }

            contact = cuePos + dir * best;
            ballPos = push = Vector2.zero;
            if (hit == null)
            {
                end = contact; // nothing in the way: the line goes all the way to the cushion
                return false;
            }

            ballPos = _table.ToTable(hit.transform.position);
            push = (ballPos - contact).normalized;
            return true;
        }

        // ------------------------------------------------------------------ Trajectory: the test shot in a copy of the table

        private ShotSimulator _probe;
        private float _probeAngle = float.NaN, _probePower = -1f, _probeTarget = float.NaN, _probeTargetPower;
        private int _probeLayout;
        private bool _probeDone, _probeRunning, _probeHitFound;
        private int _probeSteps, _probeAfter;
        private Ball _probeHit;
        private Vector2 _probeContact, _probeDir;
        private const float ProbeBudgetMs = 4f;   // physics time per frame for the test shot
        private const int ProbeMaxSteps = 1200;   // 5 s of play at most before the first contact
        private const int ProbeStepsAfter = 10;   // the object ball's direction is read this many steps after the contact

        /// <summary>A rough fingerprint of where the balls are: the test shot is redone when it changes.</summary>
        private int LayoutHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var b in _table.Balls)
                {
                    if (b.Pocketed) { h = h * 31 + 7; continue; }
                    var p = _table.ToTable(b.transform.position);
                    h = h * 31 + Mathf.RoundToInt(p.x * 2000f);
                    h = h * 31 + Mathf.RoundToInt(p.y * 2000f);
                }

                return h;
            }
        }

        /// <summary>
        /// Keep the test shot up to date: (re)start it when the aim, the power (in 5 % steps; a middle power while not charging)
        /// or the layout changes, and step it within a small time budget per frame.
        /// </summary>
        private void UpdateProbe(float angle)
        {
            float power = _charging ? Mathf.Round(Mathf.Max(0.05f, _power) * 20f) / 20f : 0.5f;
            int layout = LayoutHash();
            bool changed = float.IsNaN(_probeTarget) || Mathf.Abs(Mathf.DeltaAngle(_probeTarget * Mathf.Rad2Deg, angle * Mathf.Rad2Deg)) > 0.01f
                           || Mathf.Abs(power - _probeTargetPower) > 1e-3f || layout != _probeLayout;
            if (changed)
            {
                _probeTarget = angle;
                _probeTargetPower = power;
                _probeLayout = layout;
                _probeRunning = false;
            }

            if (!_probeRunning && changed)
            {
                if (_probe == null)
                {
                    try { _probe = ShotSimulator.CreateFor(_table); }
                    catch (System.Exception e) { Debug.LogWarning("Trajectory: no test table: " + e.Message); return; }
                }

                var sb = _probe.Sandbox;
                sb.CopyStateFrom(_table);
                _probeRunning = sb.Strike(angle, power);
                _probeHitFound = false;
                _probeSteps = _probeAfter = 0;
                if (!_probeRunning) return;
            }

            if (!_probeRunning) return;
            var box = _probe.Sandbox;
            float dt = box.Settings.FixedStep;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalMilliseconds < ProbeBudgetMs)
            {
                if (!box.ShotInProgress || _probeSteps >= ProbeMaxSteps) { Finish(null, Vector2.zero, Vector2.zero); return; }
                var cueBefore = box.ToTable(box.CueBall.transform.position);
                box.Step(dt);
                _probeSteps++;
                if (!_probeHitFound)
                {
                    foreach (var e in box.ShotEvents)
                    {
                        if (e.Type == ShotEventType.Cushion && e.BallA == 0) { Finish(null, Vector2.zero, Vector2.zero); return; } // a cushion first
                        if (e.Type != ShotEventType.BallBall || (e.BallA != 0 && e.BallB != 0)) continue;
                        _probeHitFound = true;
                        _probeHitNumber = e.BallA == 0 ? e.BallB : e.BallA;
                        _probeContactPos = cueBefore; // the cue ball just before the touch
                        break;
                    }

                    continue;
                }

                if (++_probeAfter < ProbeStepsAfter) continue;
                Ball sandHit = null, realHit = null;
                foreach (var b in box.Balls) if (b.Number == _probeHitNumber) sandHit = b;
                foreach (var b in _table.Balls) if (b.Number == _probeHitNumber) realHit = b;
                var v = sandHit != null ? sandHit.PlanarVelocity : Vector2.zero;
                if (realHit == null || v.sqrMagnitude < 1e-8f) { Finish(null, Vector2.zero, Vector2.zero); return; }
                // the contact point: where the cue ball center was when it touched (one ball diameter from the object ball's spot)
                var ballPos = _table.ToTable(realHit.transform.position);
                var toBall = ballPos - _probeContactPos;
                var contact = ballPos - toBall.normalized * (2f * _table.Table.ballRadius);
                Finish(realHit, contact, v.normalized);
                return;
            }

            void Finish(Ball hit, Vector2 contact, Vector2 direction)
            {
                _probeRunning = false;
                _probeDone = true;
                _probeAngle = _probeTarget;
                _probePower = _probeTargetPower;
                _probeHit = hit;
                _probeContact = contact;
                _probeDir = direction;
            }
        }

        private int _probeHitNumber;
        private Vector2 _probeContactPos;

        private void OnDestroy() => _probe?.Dispose();

        /// <summary>How far a ball center can roll from point in direction dir before the cushion (accounting for the ball radius).</summary>
        private float DistanceToRail(Vector2 point, Vector2 dir)
        {
            var spec = _table.Table;
            float hx = spec.HalfLength - spec.ballRadius, hz = spec.HalfWidth - spec.ballRadius;
            float tx = Mathf.Abs(dir.x) > 1e-5f ? ((dir.x > 0f ? hx : -hx) - point.x) / dir.x : float.MaxValue;
            float tz = Mathf.Abs(dir.y) > 1e-5f ? ((dir.y > 0f ? hz : -hz) - point.y) / dir.y : float.MaxValue;
            return Mathf.Max(0f, Mathf.Min(tx, tz));
        }

        /// <summary>
        /// Cue elevation: the base angle, but if the cue ball is at a cushion — raise the cue just enough
        /// for it to pass over the cushion and not "dive" into the table.
        /// </summary>
        private float ElevationFor(Vector2 cuePos, Vector2 dir, float pull)
        {
            var spec = _table.Table;
            var back = -dir;
            float dx = Mathf.Abs(back.x) > 1e-5f ? ((back.x > 0 ? spec.HalfLength : -spec.HalfLength) - cuePos.x) / back.x : float.MaxValue;
            float dy = Mathf.Abs(back.y) > 1e-5f ? ((back.y > 0 ? spec.HalfWidth : -spec.HalfWidth) - cuePos.y) / back.y : float.MaxValue;
            float toRail = Mathf.Max(0.01f, Mathf.Min(dx, dy) - spec.ballRadius - pull);
            float clearance = spec.cushionHeight + 0.012f - spec.ballRadius; // top of the cushion + a small margin
            float needed = Mathf.Atan2(clearance, toRail) * Mathf.Rad2Deg;
            // Not above MaxElevation: otherwise the cue covers the camera and the aim line (a light touch of the cushion is fine).
            return Mathf.Clamp(Mathf.Max(_cue.DefaultElevation, needed), 0f, MaxElevation);
        }

        /// <summary>
        /// The cursor is hidden and locked (match): moving the mouse left-right turns the cue around the cue ball — in any direction,
        /// even where there is no table point on the screen. The precise key (Shift) — slowly, for exact aiming.
        /// </summary>
        private void TurnAim(Mouse mouse, Keyboard kb, Vector2 cuePos)
        {
            float dx = mouse.delta.ReadValue().x;
            if (Mathf.Abs(dx) < 0.01f || _camera == null) return;
            float speed = AimRadiansPerPixel * (GameSettings.MouseSensitivity / GameSettings.DefaultSensitivity);
            if (kb != null && Controls.Held(Control.PreciseAim)) speed *= 0.25f;
            if (_invertAim) speed = -speed; // Mouse Inverse
            _angle = Mathf.Repeat(_angle + AimSide(cuePos) * dx * speed + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
        }

        /// <summary>Arrow keys (AimLeft / AimRight) turn the cue like the mouse does; the precise key slows them down.</summary>
        private void KeyboardAim(Vector2 cuePos)
        {
            int key = (Controls.Held(Control.AimRight) ? 1 : 0) - (Controls.Held(Control.AimLeft) ? 1 : 0);
            if (key == 0 || _camera == null) return;
            float speed = KeyboardAimRadiansPerSecond * (Controls.Held(Control.PreciseAim) ? 0.2f : 1f) * (_invertAim ? -1f : 1f);
            _angle = Mathf.Repeat(_angle + AimSide(cuePos) * key * speed * Time.unscaledDeltaTime + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
        }

        private const float KeyboardAimRadiansPerSecond = 0.9f;

        /// <summary>Which way the angle must change for «turn right» (+1 or −1): clockwise on screen.</summary>
        private float AimSide(Vector2 cuePos)
        {
            // Mouse right (or →) always turns the cue clockwise as seen on screen. The table is always seen from above, so this
            // sense never flips and the cue can be turned round and round in one direction. (The old rule — "the line end moves
            // the way the mouse moves" — flipped when the line pointed back at the camera, so the cue stopped at a half turn.)
            // a growing angle turns every direction the same way on screen, so the table's two axes tell which way that is
            var c = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos, 0f));
            var ta = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos + new Vector2(1f, 0f) * 0.1f, 0f)) - c;
            var tb = (Vector2)_camera.WorldToScreenPoint(_table.ToWorld(cuePos + new Vector2(0f, 1f) * 0.1f, 0f)) - c;
            float ccw = ta.x * tb.y - ta.y * tb.x; // > 0 — a growing angle turns counter-clockwise on screen (screen Y is up)
            float side = ccw > 0f ? -1f : 1f;
            return side;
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

        // ------------------------------------------------------------------ debug (DevBridge)

        public static string DebugBreakShot()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null || input._player == null) return "no ShotInput (not in Play mode?)";
            bool ok = input._game.Commands.Submit(new ShotCommand(input._player.Id, 0.0, 1.0));
            return ok ? "break" : "shot rejected";
        }

        public static string DebugLastOutcome()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "no ShotInput";
            return input._table.ShotInProgress ? "moving" : input._lastOutcome?.ToString() ?? "no shot";
        }

        public static string DebugCharge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "no ShotInput";
            input._charging = true;
            input._power = 0.2f;
            input._waitRelease = false;
            return "charging from 20%";
        }

        public static string DebugNudge()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "no ShotInput";
            input._seatPos = Mathf.Repeat(input._seatPos + 0.5f, input.SeatCount);
            return $"position {input._seatPos:0.00}";
        }

        public static string DebugSlide()
        {
            var input = FindAnyObjectByType<ShotInput>();
            if (input == null) return "no ShotInput";
            input.StepSeat(1);
            return $"spot {input._seatTarget}";
        }

        // ------------------------------------------------------------------ power indicator

        private static readonly (float t, Color c)[] PowerGradient =
        {
            (0f, new Color(0.36f, 0.84f, 0.36f)),    // green
            (0.4f, new Color(1f, 0.86f, 0.22f)),     // yellow
            (0.7f, new Color(1f, 0.55f, 0.16f)),     // orange
            (1f, new Color(0.93f, 0.22f, 0.2f)),     // red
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

        /// <summary>A cartoon power bar at the bottom of the screen (no labels): thick outline, highlight, color from green to red.</summary>
        private void OnGUI()
        {
            if (_table == null || !_charging) return;
            Gui.Begin();

            const float w = 290f, h = 18f;
            float x = (Gui.Width - w) / 2f, y = Gui.Height - 96f;
            // at maximum the bar "shakes"
            if (_power >= 0.99f) x += Mathf.Sin(Time.unscaledTime * 40f) * 2.5f;
            var bar = new Rect(x, y, w, h);

            Gui.Round(new Rect(x - 5, y - 1, w + 10, h + 12), new Color(0f, 0f, 0f, 0.28f), 22f);   // shadow
            Gui.Round(new Rect(x - 5, y - 5, w + 10, h + 10), Gui.Ink, 22f);                         // outline
            Gui.Round(bar, new Color(0.3f, 0.27f, 0.33f), 17f);                                      // groove

            if (_power > 0.001f)
            {
                float fw = Mathf.Max(h, w * _power);
                var color = PowerColor(_power);
                Gui.Round(new Rect(x, y, fw, h), color, 17f);
                Gui.Round(new Rect(x, y + h * 0.55f, fw, h * 0.45f), Color.Lerp(color, Color.black, 0.18f), 17f); // volume at the bottom
                Gui.Round(new Rect(x + 8, y + 3, Mathf.Max(0, fw - 16), h * 0.26f), new Color(1f, 1f, 1f, 0.45f), 6f); // highlight
            }

            for (int i = 1; i < 4; i++) // marks at 25 / 50 / 75 %
                Gui.Round(new Rect(x + w * i / 4f - 1.5f, y + 4, 3, h - 8), new Color(0.14f, 0.11f, 0.16f, 0.35f), 1.5f);
        }
    }
}
