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
            IgnoreBallPairs();

            var cushions = transform.Find(TableColliders.RootName);
            if (cushions != null)
                foreach (var c in cushions.GetComponentsInChildren<Collider>(true))
                    c.sharedMaterial = _cushionMaterial;

            // the cushion colliders baked in the prefab may be from older settings (the side mouth was wider): fit them now
            _jawScale = -1f;
            ApplyJaws(PocketScale);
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
            ResolveBallContacts(dt);

            gameObject.scene.GetPhysicsScene().Simulate(dt);
            _time += dt;

            DetectCushionContacts();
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

        private float _jawScale = 1f;

        /// <summary>
        /// Tiny / Big Pockets: the cushion ends grow into the mouths or pull back (TableColliders.Cushions) —
        /// the table model's cushions move the same way (PocketFx).
        /// </summary>
        private void ApplyJaws(float scale)
        {
            if (Mathf.Abs(scale - 1f) < 1e-3f) scale = 1f;
            if (transform.Find(TableColliders.RootName) == null) return;
            if (Mathf.Abs(scale - _jawScale) < 1e-4f) return;
            _jawScale = scale;
            TableColliders.Resize(transform.Find(TableColliders.RootName), table, scale);
            UnityEngine.Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ walls in front of pockets (Brick Wall)

        public const string WallsRootName = "PocketWalls";
        public const float WallThickness = 0.03f;

        /// <summary>
        /// Wall in front of a pocket (table coordinates): stands in the pocket mouth between the jaws, slightly inside the table —
        /// so it doesn't go into the cushions or the pocket rim. width — the mouth width (jaw to jaw).
        /// </summary>
        public static (Vector2 center, Vector2 along, float width) WallGeometry(TableSettings spec, int pocket, float scale = 1f)
        {
            var mouth = TableColliders.PocketMouths(spec, Mathf.Max(1f, scale))[pocket]; // Big Pockets: between the pulled-back jaws
            var along = (mouth.JawB - mouth.JawA).normalized;
            var outward = new Vector2(-along.y, along.x);
            var mid = (mouth.JawA + mouth.JawB) / 2f;
            if (Vector2.Dot(outward, mid) < 0f) outward = -outward; // outward from the table center
            return (mid - outward * (WallThickness / 2f), along, Vector2.Distance(mouth.JawA, mouth.JawB));
        }

        /// <summary>A ball stands where a Brick Wall would go in front of this pocket (at the current pocket size) — it can't be built there.</summary>
        public bool WallBlocked(int pocket)
        {
            if (pocket < 0 || pocket > 5) return true;
            var (center, along, width) = WallGeometry(table, pocket, PocketScale);
            var across = new Vector2(-along.y, along.x);
            float r = table.ballRadius + 0.002f;
            foreach (var b in _balls)
            {
                if (b.Pocketed || !b.gameObject.activeInHierarchy) continue;
                var d = ToTable(b.transform.position) - center;
                if (Mathf.Abs(Vector2.Dot(d, along)) <= width / 2f + r && Mathf.Abs(Vector2.Dot(d, across)) <= WallThickness / 2f + r) return true;
            }

            return false;
        }

        private void ApplyWalls(int mask)
        {
            for (int i = 0; i < 6; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                var wall = FindWall(i, create: on);
                if (wall != null && wall.gameObject.activeSelf != on) wall.gameObject.SetActive(on);
                if (wall != null && on)
                {
                    // Big Pockets pulls the cushion ends back — the wall stands between the new jaws
                    var (center, along, width) = WallGeometry(table, i, PocketScale);
                    wall.transform.localPosition = new Vector3(center.x, table.ballRadius, center.y);
                    wall.transform.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
                    var size = wall.size;
                    size.x = width + 0.02f;
                    wall.size = size;
                }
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
        /// Ball-to-ball collisions are solved here, exactly, not by PhysX: the contact time within the step is found from
        /// the velocities, the two balls meet at that moment, the impulse goes along the line of centers (elastic, with the
        /// balls' restitution), and their positions are set so that after the step they are where they'd be had they
        /// touched at that time and flown apart since. PhysX caught fast contacts early (its contact offset is ~2 cm),
        /// so a cut sent the object ball several degrees off the line of centers — more or less depending on the power —
        /// and the Trajectory card's line couldn't be trusted. Now the object ball leaves on the line of centers whatever
        /// the power. (PhysX still does the cushions and the cloth; collisions between balls are switched off for it.)
        /// </summary>
        private void ResolveBallContacts(float dt)
        {
            float d = table.ballRadius * 2f, e = physics.ballBounciness;
            for (int pass = 0; pass < 6; pass++) // a hit can set off another one in the same step (the break)
            {
                bool any = false;
                for (int i = 0; i < _balls.Count; i++)
                {
                    var a = _balls[i];
                    if (a.Pocketed || a.Body.isKinematic) continue;
                    for (int j = i + 1; j < _balls.Count; j++)
                    {
                        var b = _balls[j];
                        if (b.Pocketed || b.Body.isKinematic) continue;
                        var pa = a.Body.position;
                        var pb = b.Body.position;
                        var va = a.Body.linearVelocity;
                        var vb = b.Body.linearVelocity;
                        var dp = new Vector2(pb.x - pa.x, pb.z - pa.z);
                        var u = new Vector2(vb.x - va.x, vb.z - va.z);
                        float closing = Vector2.Dot(dp, u);
                        if (closing >= 0f) continue; // not approaching
                        float uu = u.sqrMagnitude;
                        float c = dp.sqrMagnitude - d * d;
                        float disc = closing * closing - uu * c;
                        if (disc < 0f) continue; // they pass by
                        float t = c <= 0f ? 0f : (-closing - Mathf.Sqrt(disc)) / uu;
                        if (t > dt) continue; // not in this step

                        var n = dp + u * t; // the line of centers at the touch
                        if (n.sqrMagnitude < 1e-12f) continue;
                        n.Normalize();
                        float rel = Vector2.Dot(new Vector2(va.x - vb.x, va.z - vb.z), n); // closing speed along it
                        if (rel <= 0f) continue;
                        float k = (1f + e) * 0.5f * rel; // equal masses
                        var n3 = new Vector3(n.x, 0f, n.y);
                        var va2 = va - n3 * k;
                        var vb2 = vb + n3 * k;
                        a.Body.linearVelocity = va2;
                        b.Body.linearVelocity = vb2;
                        // PhysX will move them by v·dt: shift them so they end the step where the real paths end
                        a.Body.position = pa + (va - va2) * t;
                        b.Body.position = pb + (vb - vb2) * t;
                        a.transform.position = a.Body.position;
                        b.transform.position = b.Body.position;
                        _stepEvents.Add(new ShotEvent(ShotEventType.BallBall, _time + t, a.Number, b.Number, impactSpeed: rel));
                        any = true;
                    }
                }

                if (!any) break;
            }
        }

        /// <summary>PhysX doesn't collide the balls with each other: ResolveBallContacts does that exactly.</summary>
        private void IgnoreBallPairs()
        {
            for (int i = 0; i < _balls.Count; i++)
            {
                var ca = _balls[i].GetComponent<Collider>();
                for (int j = i + 1; j < _balls.Count; j++)
                {
                    var cb = _balls[j].GetComponent<Collider>();
                    if (ca != null && cb != null) UnityEngine.Physics.IgnoreCollision(ca, cb);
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
                if (Mathf.Abs(p.x) <= table.HalfLength + depth && Mathf.Abs(p.y) <= table.HalfWidth + depth && !InCornerHole(p)) continue;

                int nearest = 0;
                for (int i = 1; i < pockets.Length; i++)
                    if ((pockets[i] - p).sqrMagnitude < (pockets[nearest] - p).sqrMagnitude) nearest = i;

                b.SendToPocket(nearest, ToWorld(pockets[nearest], -table.ballRadius * 3f));
                _stepEvents.Add(new ShotEvent(ShotEventType.Pocketed, _time, b.Number, pocket: nearest));
            }
        }

        /// <summary>
        /// A corner pocket's hole starts on the diagonal line across its mouth (just behind the jaws' noses, where the cushions
        /// stand on the cloth), not on the cushion lines: a ball whose center is past that line is over the hole and drops,
        /// even before it crosses either cushion line (it used to sit there, over the hole, and not fall).
        /// </summary>
        private bool InCornerHole(Vector2 p)
        {
            float hx = table.HalfLength, hz = table.HalfWidth, cut = table.cornerPocketCut * PocketScale;
            float behindNoses = table.ballRadius * 0.9f; // the hole's edge behind the noses' line, along the pocket's axis
            float sx = Mathf.Sign(p.x), sz = Mathf.Sign(p.y);
            var kk = new Vector2(sx, sz) * 0.70710678f;
            var jaw = new Vector2(sx * (hx - cut), sz * hz);
            return Vector2.Dot(p - jaw, kk) > behindNoses;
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
