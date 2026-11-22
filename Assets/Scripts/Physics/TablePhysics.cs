using System;
using System.Collections.Generic;
using System.Linq;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Table physics (component on the Table object).
    ///
    /// Unity physics is switched to manual mode (Physics.simulationMode = Script): every FixedUpdate
    /// we first apply the cloth corrections to the balls, then step PhysX, then check pockets and events.
    /// The same Step() method is used by the tests and the bot to "play out" a shot instantly.
    ///
    /// The table can be moved, but not rotated or scaled: computations use world axes with the table offset.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TablePhysics : MonoBehaviour
    {
        [SerializeField] private TableSettings table;
        [SerializeField] private BallPhysicsSettings physics;

        [Tooltip("Step physics automatically in FixedUpdate (off in tests)")]
        [SerializeField] private bool autoStep = true;

        private readonly List<Ball> _balls = new List<Ball>();
        private readonly List<ShotEvent> _stepEvents = new List<ShotEvent>();
        private readonly List<ShotEvent> _shotEvents = new List<ShotEvent>();
        private readonly HashSet<int> _cushionContact = new HashSet<int>();
        private PhysicsMaterial _ballMaterial, _cushionMaterial;
        private float _time, _shotStart;
        private bool _initialized;

        public TableSettings Table => table;
        public BallPhysicsSettings Settings => physics;
        public IReadOnlyList<Ball> Balls => _balls;
        public IReadOnlyList<ShotEvent> StepEvents => _stepEvents;
        public IReadOnlyList<ShotEvent> ShotEvents => _shotEvents;
        public bool ShotInProgress { get; private set; }

        /// <summary>Result of the last finished shot (for the bot sandbox — without the ShotFinished event).</summary>
        public ShotOutcome LastOutcome { get; private set; }

        /// <summary>Default pocket pull (Magnet Pockets), m/s²; in the game the value comes from the card balance.</summary>
        public const float MagnetPull = 4f;

        /// <summary>Pull radius from the pocket mouth — two ball diameters.</summary>
        public float MagnetRadius => table.ballRadius * 4f;

        private TableEffects _effects = TableEffects.None;

        /// <summary>Temporary table effects for the current turn (cards). Walls in front of pockets turn on at once.</summary>
        public TableEffects Effects
        {
            get => _effects;
            set
            {
                _effects = value;
                ApplyWalls(value.WallMask);
                ApplyJaws(PocketScale);
            }
        }

        /// <summary>Current pocket width multiplier (1 — normal).</summary>
        public float PocketScale => _effects.PocketScale > 0f ? _effects.PocketScale : 1f;

        /// <summary>Don't raise events (the bot's sandbox table).</summary>
        public bool Silent { get; set; }
        public float SimulationTime => _time;

        public bool AutoStep
        {
            get => autoStep;
            set => autoStep = value;
        }

        /// <summary>All balls stopped after a shot.</summary>
        public event Action<ShotOutcome> ShotFinished;

        /// <summary>A physics event (ball contact, cushion, pocket) — for sounds and effects.</summary>
        public event Action<ShotEvent> EventRaised;

        /// <summary>Assign settings from code (tests, scene builder).</summary>
        public void Setup(TableSettings tableSettings, BallPhysicsSettings physicsSettings)
        {
            table = tableSettings;
            physics = physicsSettings;
            _initialized = false;
        }

        private void Awake() => Initialize();

        /// <summary>Set up Unity physics, find the balls and cushion colliders. Safe to call again.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            if (table == null || physics == null)
            {
                Debug.LogError("TablePhysics: TableSettings or BallPhysicsSettings not assigned", this);
                return;
            }

            ApplyGlobalPhysics(physics);
            CreateMaterials();

            _balls.Clear();
            _balls.AddRange(GetComponentsInChildren<Ball>(true).OrderBy(b => b.Number));
            foreach (var ball in _balls) ball.Configure(physics, table.ballRadius, _ballMaterial);

            var cushions = transform.Find(TableColliders.RootName);
            if (cushions != null)
                foreach (var c in cushions.GetComponentsInChildren<Collider>(true))
                    c.sharedMaterial = _cushionMaterial;

            _initialized = true;
        }

        /// <summary>Global PhysX settings for billiards.</summary>
        public static void ApplyGlobalPhysics(BallPhysicsSettings s)
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            Time.fixedDeltaTime = s.FixedStep;
            UnityEngine.Physics.defaultSolverIterations = s.solverIterations;
            UnityEngine.Physics.defaultSolverVelocityIterations = s.solverVelocityIterations;
            // By default PhysX doesn't bounce impacts slower than 2 m/s — for billiards that kills soft shots.
            UnityEngine.Physics.bounceThreshold = 0.02f;
            UnityEngine.Physics.defaultContactOffset = 0.01f;
            UnityEngine.Physics.defaultMaxAngularSpeed = 1000f;
        }

        private void CreateMaterials()
        {
            _ballMaterial = new PhysicsMaterial("Ball")
            {
                bounciness = physics.ballBounciness,
                dynamicFriction = physics.ballFriction,
                staticFriction = physics.ballFriction,
                bounceCombine = PhysicsMaterialCombine.Average,
                frictionCombine = PhysicsMaterialCombine.Average,
            };

            // At the cushion the priority modes apply: bounciness from the cushion (Minimum), friction from the cushion (Maximum).
            _cushionMaterial = new PhysicsMaterial("Cushion")
            {
                bounciness = physics.cushionBounciness,
                dynamicFriction = physics.cushionFriction,
                staticFriction = physics.cushionFriction,
                bounceCombine = PhysicsMaterialCombine.Minimum,
                frictionCombine = PhysicsMaterialCombine.Maximum,
            };
        }

        private void FixedUpdate()
        {
            if (autoStep && _initialized) Step(Time.fixedDeltaTime);
        }

        // ------------------------------------------------------------------ table coordinates

        public Vector2 ToTable(Vector3 world)
        {
            var local = world - transform.position;
            return new Vector2(local.x, local.z);
        }

        public Vector3 ToWorld(Vector2 tablePoint, float height) =>
            transform.position + new Vector3(tablePoint.x, height, tablePoint.y);

        public Ball Find(int number) => _balls.FirstOrDefault(b => b.Number == number);
        public Ball CueBall => Find(0);

        public bool AnyMoving => _balls.Any(b => b.IsMoving(physics.stopSpeed));

        // ------------------------------------------------------------------ strike and step

        /// <summary>Strike the cue ball: direction (radians, from the X axis toward Z), power 0..1, spin −1..1.</summary>
        public bool Strike(float angle, float power, float topSpin = 0f)
        {
            Initialize();
            var cue = CueBall;
            if (cue == null || cue.Pocketed || ShotInProgress || AnyMoving) return false;

            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float speed = physics.SpeedForPower(power) * (Effects.PowerScale > 0f ? Effects.PowerScale : 1f);
            cue.SetMotion(dir * speed, dir * (speed * physics.spinPerTopSpin * Mathf.Clamp(topSpin, -1f, 1f)));

            _shotEvents.Clear();
            _cushionContact.Clear();
            _shotStart = _time;
            ShotInProgress = true;
            return true;
        }

        /// <summary>One step: cloth → contacts (prediction) → PhysX → pockets → end of the shot.</summary>
        public void Step(float dt)
        {
            Initialize();
            _stepEvents.Clear();

            foreach (var b in _balls) b.ApplyCloth(dt, physics, Effects.RollingScale);
            if (ShotInProgress && Effects.PocketPull > 0f) PullTowardPockets(dt);
            DetectBallContacts(dt);

            gameObject.scene.GetPhysicsScene().Simulate(dt);
            _time += dt;

            DetectCushionContacts();
            if (ShotInProgress && PocketScale > 1.001f) CheckWidePockets();
            CheckPockets();

            if (_stepEvents.Count > 0)
            {
                _shotEvents.AddRange(_stepEvents);
                if (!Silent)
                    foreach (var e in _stepEvents) EventRaised?.Invoke(e);
            }

            if (!ShotInProgress) return;
            bool timedOut = _time - _shotStart >= physics.maxShotSeconds;
            if (AnyMoving && !timedOut) return;

            foreach (var b in _balls) b.Stop();
            ShotInProgress = false;
            LastOutcome = ShotOutcome.FromEvents(_shotEvents, _time - _shotStart, timedOut);
            if (!Silent) ShotFinished?.Invoke(LastOutcome);
        }

        /// <summary>
        /// Pocket pull (Magnet Pockets): a rolling object ball within two diameters of a pocket mouth
        /// is pulled toward it. The cue ball and pockets blocked by a wall are not pulled.
        /// </summary>
        private void PullTowardPockets(float dt)
        {
            float reach = MagnetRadius;
            var pockets = TableColliders.PocketCenters(table);
            var mouths = TableColliders.PocketMouths(table);
            foreach (var b in _balls)
            {
                // The magnet doesn't pull the cue ball: otherwise it drops in by itself — a foul, and potted balls don't count.
                if (b.IsCueBall || b.Pocketed || !b.IsMoving(physics.stopSpeed)) continue;
                var p = ToTable(b.transform.position);
                for (int i = 0; i < pockets.Length; i++)
                {
                    if ((_effects.WallMask & (1 << i)) != 0) continue;
                    float dist = Vector2.Distance(mouths[i].Target, p);
                    if (dist > reach) continue;
                    var d = pockets[i] - p;
                    if (d.sqrMagnitude < 1e-8f) continue;
                    b.AddPlanarVelocity(d.normalized * (_effects.PocketPull * dt));
                }
            }
        }

        // ------------------------------------------------------------------ pocket size (Big Pockets / Tiny Pockets)

        /// <summary>
        /// Big Pockets: a moving object ball or cue ball that touches a cushion near a pocket mouth — within the widened mouth —
        /// drops in, as if the jaws had moved apart. Pockets behind a wall don't grow.
        /// </summary>
        private void CheckWidePockets()
        {
            float r = table.ballRadius, eps = 0.012f; // PhysX bounces a ball up to its contact offset (1 cm) before it touches
            var mouths = TableColliders.PocketMouths(table);
            var pockets = TableColliders.PocketCenters(table);
            foreach (var b in _balls)
            {
                if (b.Pocketed || !b.IsMoving(physics.stopSpeed)) continue;
                var p = ToTable(b.transform.position);
                bool atCushion = Mathf.Abs(p.x) >= table.HalfLength - r - eps || Mathf.Abs(p.y) >= table.HalfWidth - r - eps;
                if (!atCushion) continue;
                for (int i = 0; i < mouths.Length; i++)
                {
                    if ((_effects.WallMask & (1 << i)) != 0) continue;
                    var mid = (mouths[i].JawA + mouths[i].JawB) / 2f;
                    float half = Vector2.Distance(mouths[i].JawA, mouths[i].JawB) / 2f;
                    if (Vector2.Distance(p, mid) > half * PocketScale) continue;
                    b.SendToPocket(i, ToWorld(pockets[i], -table.ballRadius * 3f));
                    _stepEvents.Add(new ShotEvent(ShotEventType.Pocketed, _time, b.Number, pocket: i));
                    break;
                }
            }
        }

        public const string JawsRootName = "PocketJaws";

        /// <summary>
        /// Tiny Pockets: two blocks at the ends of every pocket mouth make it narrower (each covers half of the lost width).
        /// Returns the block geometry: center, direction along the mouth, length.
        /// </summary>
        public static (Vector2 center, Vector2 along, float length)[] JawGeometry(TableSettings spec, int pocket, float scale)
        {
            var (center, along, width) = WallGeometry(spec, pocket);
            float length = width * (1f - Mathf.Clamp01(scale)) / 2f;
            return new[]
            {
                (center - along * (width / 2f - length / 2f), along, length),
                (center + along * (width / 2f - length / 2f), along, length),
            };
        }

        private float _jawScale = 1f;

        private void ApplyJaws(float scale)
        {
            if (scale > 0.999f) scale = 1f;
            if (Mathf.Abs(scale - _jawScale) < 1e-4f) return;
            _jawScale = scale;
            var root = transform.Find(JawsRootName);
            if (root != null)
            {
                root.SetParent(null);
                if (Application.isPlaying) Destroy(root.gameObject);
                else DestroyImmediate(root.gameObject);
            }

            if (scale >= 1f) return;
            root = new GameObject(JawsRootName).transform;
            root.SetParent(transform, false);
            Initialize();
            for (int i = 0; i < 6; i++)
            foreach (var (center, along, length) in JawGeometry(table, i, scale))
            {
                var go = new GameObject($"Jaw_{i}");
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(center.x, table.ballRadius, center.y);
                go.transform.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(length + 0.01f, 0.1f, WallThickness); // slightly into the cushion — no gap at the jaw
                box.contactOffset = 0.01f;
                box.sharedMaterial = _cushionMaterial;
            }

            UnityEngine.Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ walls in front of pockets (Brick Wall)

        public const string WallsRootName = "PocketWalls";
        public const float WallThickness = 0.03f;

        /// <summary>
        /// Wall in front of a pocket (table coordinates): stands in the pocket mouth between the jaws, slightly inside the table —
        /// so it doesn't go into the cushions or the pocket rim. width — the mouth width (jaw to jaw).
        /// </summary>
        public static (Vector2 center, Vector2 along, float width) WallGeometry(TableSettings spec, int pocket)
        {
            var mouth = TableColliders.PocketMouths(spec)[pocket];
            var along = (mouth.JawB - mouth.JawA).normalized;
            var outward = new Vector2(-along.y, along.x);
            var mid = (mouth.JawA + mouth.JawB) / 2f;
            if (Vector2.Dot(outward, mid) < 0f) outward = -outward; // outward from the table center
            return (mid - outward * (WallThickness / 2f), along, Vector2.Distance(mouth.JawA, mouth.JawB));
        }

        private void ApplyWalls(int mask)
        {
            for (int i = 0; i < 6; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                var wall = FindWall(i, create: on);
                if (wall != null && wall.gameObject.activeSelf != on) wall.gameObject.SetActive(on);
            }
        }

        private BoxCollider FindWall(int pocket, bool create)
        {
            var root = transform.Find(WallsRootName);
            var existing = root != null ? root.Find($"Wall_{pocket}") : null;
            if (existing != null || !create) return existing != null ? existing.GetComponent<BoxCollider>() : null;

            if (root == null)
            {
                root = new GameObject(WallsRootName).transform;
                root.SetParent(transform, false);
            }

            var (center, along, width) = WallGeometry(table, pocket);
            float length = width + 0.02f; // the collider goes slightly into the cushion colliders — no gaps (it isn't visible)
            var go = new GameObject($"Wall_{pocket}");
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(center.x, table.ballRadius, center.y);
            go.transform.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(length, 0.1f, WallThickness);
            box.contactOffset = 0.01f;
            Initialize();
            box.sharedMaterial = _cushionMaterial;
            return box;
        }

        /// <summary>Copy the layout and effects from another table (the bot sandbox).</summary>
        public void CopyStateFrom(TablePhysics source)
        {
            Initialize();
            var from = source.transform.position;
            var to = transform.position;
            foreach (var src in source.Balls)
            {
                var ball = Find(src.Number);
                if (ball != null) ball.ApplyState(src.CaptureState(from), to);
            }

            Effects = source.Effects;
            ShotInProgress = false;
            _shotEvents.Clear();
            _cushionContact.Clear();
            UnityEngine.Physics.SyncTransforms();
        }

        /// <summary>Run the shot until the balls stop, instantly (tests, bot, server).</summary>
        public ShotOutcome RunToRest()
        {
            if (!ShotInProgress) return ShotOutcome.FromEvents(Array.Empty<ShotEvent>(), 0f, false);
            int maxSteps = Mathf.CeilToInt(physics.maxShotSeconds * physics.stepsPerSecond) + 2;
            for (int i = 0; i < maxSteps && ShotInProgress; i++) Step(physics.FixedStep);
            return LastOutcome;
        }

        // ------------------------------------------------------------------ events

        /// <summary>
        /// Ball contacts are predicted before the PhysX step from the velocities (contact time within the step):
        /// after the step fast balls are already flying apart, and the contact can't be caught from positions.
        /// </summary>
        private void DetectBallContacts(float dt)
        {
            float d2 = table.ballRadius * 2f;
            for (int i = 0; i < _balls.Count; i++)
            {
                var a = _balls[i];
                if (a.Pocketed) continue;
                for (int j = i + 1; j < _balls.Count; j++)
                {
                    var b = _balls[j];
                    if (b.Pocketed) continue;
                    var d = ToTable(b.transform.position) - ToTable(a.transform.position);
                    var u = b.PlanarVelocity - a.PlanarVelocity;
                    float closing = Vector2.Dot(d, u);
                    if (closing >= 0f) continue;

                    float uu = u.sqrMagnitude;
                    float c = d.sqrMagnitude - (d2 + 0.0005f) * (d2 + 0.0005f);
                    float disc = closing * closing - uu * c;
                    if (disc < 0f) continue;
                    float t = c <= 0f ? 0f : (-closing - Mathf.Sqrt(disc)) / uu;
                    if (t > dt) continue;

                    _stepEvents.Add(new ShotEvent(ShotEventType.BallBall, _time + t, a.Number, b.Number,
                        impactSpeed: -closing / Mathf.Max(d.magnitude, 1e-6f)));
                }
            }
        }

        private void DetectCushionContacts()
        {
            float r = table.ballRadius, eps = 0.002f;
            foreach (var b in _balls)
            {
                if (b.Pocketed) continue;
                var p = ToTable(b.transform.position);
                bool touching = Mathf.Abs(p.x) >= table.HalfLength - r - eps || Mathf.Abs(p.y) >= table.HalfWidth - r - eps;
                if (touching && _cushionContact.Add(b.Number))
                    _stepEvents.Add(new ShotEvent(ShotEventType.Cushion, _time, b.Number, impactSpeed: b.PlanarVelocity.magnitude));
                else if (!touching)
                    _cushionContact.Remove(b.Number);
            }
        }

        /// <summary>The ball's center went past the cushion line (only possible in a pocket mouth) — it is pocketed.</summary>
        private void CheckPockets()
        {
            float depth = table.ballRadius * table.pocketCaptureDepth;
            var pockets = TableColliders.PocketCenters(table);
            foreach (var b in _balls)
            {
                if (b.Pocketed) continue;
                var p = ToTable(b.transform.position);
                if (Mathf.Abs(p.x) <= table.HalfLength + depth && Mathf.Abs(p.y) <= table.HalfWidth + depth) continue;

                int nearest = 0;
                for (int i = 1; i < pockets.Length; i++)
                    if ((pockets[i] - p).sqrMagnitude < (pockets[nearest] - p).sqrMagnitude) nearest = i;

                b.SendToPocket(nearest, ToWorld(pockets[nearest], -table.ballRadius * 3f));
                _stepEvents.Add(new ShotEvent(ShotEventType.Pocketed, _time, b.Number, pocket: nearest));
            }
        }

        // ------------------------------------------------------------------ rack

        /// <summary>New game: all balls to the starting position.</summary>
        public void Rack()
        {
            Initialize();
            foreach (var placement in RackLayout.Standard(table))
            {
                var ball = Find(placement.Number);
                if (ball == null) continue;
                ball.ResetTo(ToWorld(placement.Position, table.ballRadius));
                // A random rotation is only for looks (stripes and numbers face different ways, like on a real table).
                ball.transform.rotation = UnityEngine.Random.rotation;
            }

            ShotInProgress = false;
            UnityEngine.Physics.SyncTransforms();
        }

        /// <summary>Put a ball back on the table (the cue ball after a foul) at a free point near the desired one.</summary>
        public void Respot(int number, Vector2 preferred)
        {
            var ball = Find(number);
            if (ball == null) return;
            ball.ResetTo(ToWorld(FindFreeSpot(preferred, ball), table.ballRadius));
            UnityEngine.Physics.SyncTransforms();
        }

        private Vector2 FindFreeSpot(Vector2 preferred, Ball self)
        {
            float step = table.ballRadius * 2.05f;
            for (int ring = 0; ring < 40; ring++)
            for (int side = 0; side <= ring; side++)
            foreach (int sign in new[] { 1, -1 })
            {
                var p = preferred + new Vector2(-ring * step, sign * side * step);
                if (IsFree(p, self)) return p;
            }

            return preferred;
        }

        /// <summary>Can a ball stand at point p (inside the cushions, not on another ball)? self — the ball being placed.</summary>
        public bool IsSpotFree(Vector2 p, Ball self) => IsFree(p, self);

        private bool IsFree(Vector2 p, Ball self)
        {
            float r = table.ballRadius;
            if (Mathf.Abs(p.x) > table.HalfLength - r || Mathf.Abs(p.y) > table.HalfWidth - r) return false;
            foreach (var b in _balls)
                if (b != self && !b.Pocketed && Vector2.Distance(ToTable(b.transform.position), p) < 2 * r + 1e-3f) return false;
            return true;
        }
    }
}
