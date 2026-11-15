using System;
using System.Collections.Generic;
using System.Linq;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Физика стола (компонент на объекте Table).
    ///
    /// Физика Unity переведена в ручной режим (Physics.simulationMode = Script): каждый FixedUpdate
    /// мы сначала применяем поправки сукна к шарам, затем делаем шаг PhysX, затем проверяем лузы и события.
    /// Тот же метод Step() используют тесты и (позже) бот, чтобы «проиграть» удар мгновенно.
    ///
    /// Стол можно двигать, но не вращать и не масштабировать: расчёты ведутся в осях мира со смещением стола.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TablePhysics : MonoBehaviour
    {
        [SerializeField] private TableSettings table;
        [SerializeField] private BallPhysicsSettings physics;

        [Tooltip("Шагать физику автоматически в FixedUpdate (выключается в тестах)")]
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

        /// <summary>Итог последнего законченного удара (для песочницы бота — без события ShotFinished).</summary>
        public ShotOutcome LastOutcome { get; private set; }

        /// <summary>Притяжение лузы (Magnet Pockets), м/с².</summary>
        public const float MagnetPull = 4f;

        /// <summary>Радиус притяжения от «рта» лузы — два диаметра шара.</summary>
        public float MagnetRadius => table.ballRadius * 4f;

        private TableEffects _effects = TableEffects.None;

        /// <summary>Временные эффекты стола на текущий ход (карты). Стенки перед лузами включаются сразу.</summary>
        public TableEffects Effects
        {
            get => _effects;
            set
            {
                _effects = value;
                ApplyWalls(value.WallMask);
            }
        }

        /// <summary>Не вызывать события (стол-песочница бота).</summary>
        public bool Silent { get; set; }
        public float SimulationTime => _time;

        public bool AutoStep
        {
            get => autoStep;
            set => autoStep = value;
        }

        /// <summary>Все шары остановились после удара.</summary>
        public event Action<ShotOutcome> ShotFinished;

        /// <summary>Событие физики (касание шаров, борт, луза) — для звуков и эффектов.</summary>
        public event Action<ShotEvent> EventRaised;

        /// <summary>Назначить настройки из кода (тесты, сборщик сцены).</summary>
        public void Setup(TableSettings tableSettings, BallPhysicsSettings physicsSettings)
        {
            table = tableSettings;
            physics = physicsSettings;
            _initialized = false;
        }

        private void Awake() => Initialize();

        /// <summary>Настроить физику Unity, найти шары и коллайдеры бортов. Безопасно вызывать повторно.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            if (table == null || physics == null)
            {
                Debug.LogError("TablePhysics: не назначены TableSettings или BallPhysicsSettings", this);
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

        /// <summary>Глобальные настройки PhysX под бильярд.</summary>
        public static void ApplyGlobalPhysics(BallPhysicsSettings s)
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            Time.fixedDeltaTime = s.FixedStep;
            UnityEngine.Physics.defaultSolverIterations = s.solverIterations;
            UnityEngine.Physics.defaultSolverVelocityIterations = s.solverVelocityIterations;
            // По умолчанию PhysX не отражает удары медленнее 2 м/с — для бильярда это убивает мягкие удары.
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

            // У борта приоритетные режимы: упругость берётся бортовая (Minimum), трение — бортовое (Maximum).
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

        // ------------------------------------------------------------------ координаты стола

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

        // ------------------------------------------------------------------ удар и шаг

        /// <summary>Удар по битку: направление (радианы, от оси X к оси Z), сила 0..1, вращение −1..1.</summary>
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

        /// <summary>Один шаг: сукно → контакты (предсказание) → PhysX → лузы → конец удара.</summary>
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
        /// Притяжение луз (Magnet Pockets): катящийся прицельный шар в пределах двух диаметров от «рта» лузы
        /// подтягивается к ней. Биток и закрытые стенкой лузы — не тянут.
        /// </summary>
        private void PullTowardPockets(float dt)
        {
            float reach = MagnetRadius;
            var pockets = TableColliders.PocketCenters(table);
            var mouths = TableColliders.PocketMouths(table);
            foreach (var b in _balls)
            {
                // Биток магнит не тянет: иначе он сам падает в лузу — фол, и забитые шары не засчитываются.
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

        // ------------------------------------------------------------------ стенки перед лузами (Brick Wall)

        public const string WallsRootName = "PocketWalls";
        public const float WallThickness = 0.03f;

        /// <summary>
        /// Стенка перед лузой (координаты стола): стоит во «рту» лузы между губками, чуть внутрь стола —
        /// так она не заходит ни в борта, ни в обод лузы. width — ширина «рта» (от губки до губки).
        /// </summary>
        public static (Vector2 center, Vector2 along, float width) WallGeometry(TableSettings spec, int pocket)
        {
            var mouth = TableColliders.PocketMouths(spec)[pocket];
            var along = (mouth.JawB - mouth.JawA).normalized;
            var outward = new Vector2(-along.y, along.x);
            var mid = (mouth.JawA + mouth.JawB) / 2f;
            if (Vector2.Dot(outward, mid) < 0f) outward = -outward; // наружу от центра стола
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
            float length = width + 0.02f; // коллайдер чуть заходит в коллайдеры бортов — щелей нет (его не видно)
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

        /// <summary>Скопировать расстановку и эффекты с другого стола (песочница бота).</summary>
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

        /// <summary>Досчитать удар до остановки шаров мгновенно (тесты, бот, сервер).</summary>
        public ShotOutcome RunToRest()
        {
            if (!ShotInProgress) return ShotOutcome.FromEvents(Array.Empty<ShotEvent>(), 0f, false);
            int maxSteps = Mathf.CeilToInt(physics.maxShotSeconds * physics.stepsPerSecond) + 2;
            for (int i = 0; i < maxSteps && ShotInProgress; i++) Step(physics.FixedStep);
            return LastOutcome;
        }

        // ------------------------------------------------------------------ события

        /// <summary>
        /// Касания шаров предсказываем до шага PhysX по скоростям (время касания внутри шага):
        /// после шага быстрые шары уже разлетаются, и по позициям касание не поймать.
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

        /// <summary>Шар ушёл центром за линию борта (это возможно только в «рту» лузы) — он забит.</summary>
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

        // ------------------------------------------------------------------ расстановка

        /// <summary>Новая игра: все шары в стартовую позицию.</summary>
        public void Rack()
        {
            Initialize();
            foreach (var placement in RackLayout.Standard(table))
            {
                var ball = Find(placement.Number);
                if (ball == null) continue;
                ball.ResetTo(ToWorld(placement.Position, table.ballRadius));
                // Случайный поворот — только вид (полоски и номера смотрят в разные стороны, как на настоящем столе).
                ball.transform.rotation = UnityEngine.Random.rotation;
            }

            ShotInProgress = false;
            UnityEngine.Physics.SyncTransforms();
        }

        /// <summary>Вернуть шар на стол (биток после фола) в свободную точку рядом с желаемой.</summary>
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
