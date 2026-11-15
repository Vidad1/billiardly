using UnityEngine;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Бильярдный шар: Rigidbody + SphereCollider (столкновения считает PhysX) и наши поправки для сукна.
    ///
    /// Поправки нужны, потому что PhysX не знает про сукно: в нём шар либо скользит без конца, либо катится вечно.
    /// Здесь каждый шаг физики:
    ///  • скольжение — трение в точке касания со столом гасит проскальзывание и раскручивает шар
    ///    (так появляются накат, оттяжка и «стоп» битка после лобового удара);
    ///  • качение — сопротивление качению плавно тормозит шар;
    ///  • вращение вокруг вертикали затухает; совсем медленный шар останавливается.
    /// Шар не прыгает: позиция по высоте заморожена (это убирает вылеты со стола).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    [DisallowMultipleComponent]
    public sealed class Ball : MonoBehaviour
    {
        private const float Gravity = 9.81f;

        [SerializeField] private int number;

        [Tooltip("Скорость падения в лузу (только анимация)")]
        [SerializeField] private float dropSpeed = 1.2f;

        private Rigidbody _body;
        private SphereCollider _collider;
        private Renderer[] _renderers;
        private bool _dropping;
        private Vector3 _dropTarget;

        public int Number => number;
        public bool IsCueBall => number == 0;
        public bool Pocketed { get; private set; }
        public int PocketIndex { get; private set; } = -1;
        public float Radius { get; private set; }

        public Rigidbody Body
        {
            get
            {
                Cache();
                return _body;
            }
        }

        public void SetNumber(int value) => number = value;

        private void Awake() => Cache();

        private void Cache()
        {
            if (_body != null) return;
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<SphereCollider>();
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>Применить настройки физики (вызывается столом при старте и в тестах).</summary>
        public void Configure(BallPhysicsSettings settings, float radius, PhysicsMaterial material)
        {
            Cache();
            Radius = radius;
            _collider.radius = radius;

            // Модель шара — единичного диаметра: размер берётся из TableSettings.ballRadius,
            // поэтому шары можно увеличить одной настройкой без пересборки префабов.
            var mesh = transform.Find("Mesh");
            if (mesh != null) mesh.localScale = Vector3.one * (radius * 2f);
            _collider.center = Vector3.zero;
            _collider.sharedMaterial = material;
            // Контакты создаются заранее (на расстоянии ~0.6 радиуса): на полной силе шар проходит ~3 см за шаг,
            // и без этого PhysX замечает касание слишком поздно — шары успевают «войти» друг в друга.
            _collider.contactOffset = radius * 0.6f;

            _body.mass = settings.ballMass;
            _body.useGravity = false;
            _body.linearDamping = 0f;
            _body.angularDamping = 0f;
            _body.constraints = RigidbodyConstraints.FreezePositionY;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _body.interpolation = RigidbodyInterpolation.None;
            _body.maxAngularVelocity = 1000f;
            _body.maxDepenetrationVelocity = 0.5f;
            _body.sleepThreshold = 0f;
            _body.solverIterations = settings.solverIterations;
            _body.solverVelocityIterations = settings.solverVelocityIterations;
        }

        /// <summary>Скорость по плоскости стола (x, z).</summary>
        public Vector2 PlanarVelocity
        {
            get
            {
                var v = Body.linearVelocity;
                return new Vector2(v.x, v.z);
            }
        }

        /// <summary>Проскальзывание точки касания с сукном (x, z). Ноль — чистое качение.</summary>
        public Vector2 Slip
        {
            get
            {
                var v = Body.linearVelocity;
                var w = Body.angularVelocity;
                return new Vector2(v.x + Radius * w.z, v.z - Radius * w.x);
            }
        }

        public bool IsMoving(float stopSpeed) =>
            !Pocketed && (PlanarVelocity.sqrMagnitude > stopSpeed * stopSpeed || Slip.sqrMagnitude > stopSpeed * stopSpeed);

        /// <summary>
        /// Задать движение: скорость по столу и «вращение» — скорость поверхности шара от вращения
        /// (при чистом качении равна скорости). Используется для удара кием.
        /// </summary>
        public void SetMotion(Vector2 velocity, Vector2 spinSurface)
        {
            Body.linearVelocity = new Vector3(velocity.x, 0f, velocity.y);
            Body.angularVelocity = new Vector3(spinSurface.y / Radius, 0f, -spinSurface.x / Radius);
        }

        /// <summary>Снимок шара (относительно стола) — чтобы перенести расстановку в «песочницу» бота.</summary>
        public struct State
        {
            public Vector3 LocalPosition;
            public Quaternion Rotation;
            public Vector3 Velocity;
            public Vector3 AngularVelocity;
            public bool Pocketed;
            public int PocketIndex;
        }

        public State CaptureState(Vector3 tableOrigin)
        {
            Cache();
            bool moving = !Body.isKinematic;
            return new State
            {
                LocalPosition = transform.position - tableOrigin,
                Rotation = transform.rotation,
                Velocity = moving ? Body.linearVelocity : Vector3.zero,
                AngularVelocity = moving ? Body.angularVelocity : Vector3.zero,
                Pocketed = Pocketed,
                PocketIndex = PocketIndex,
            };
        }

        /// <summary>Применить снимок (используется для стола-песочницы, без анимации падения).</summary>
        public void ApplyState(State state, Vector3 tableOrigin)
        {
            Cache();
            _dropping = false;
            Pocketed = state.Pocketed;
            PocketIndex = state.PocketIndex;
            var pos = tableOrigin + state.LocalPosition;
            if (state.Pocketed)
            {
                Stop();
                _collider.enabled = false;
                Body.isKinematic = true;
                transform.SetPositionAndRotation(pos, state.Rotation);
                return;
            }

            Body.isKinematic = false;
            _collider.enabled = true;
            transform.SetPositionAndRotation(pos, state.Rotation);
            Body.position = pos;
            Body.rotation = state.Rotation;
            Body.linearVelocity = state.Velocity;
            Body.angularVelocity = state.AngularVelocity;
        }

        /// <summary>Добавить скорость по столу (притяжение лузы от карты «Magnet Pockets»).</summary>
        public void AddPlanarVelocity(Vector2 dv)
        {
            if (Pocketed || Body.isKinematic) return;
            Body.linearVelocity += new Vector3(dv.x, 0f, dv.y);
        }

        public void Stop()
        {
            if (Body.isKinematic) return;
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
        }

        /// <summary>Трение о сукно за время dt (вызывается перед каждым шагом PhysX).</summary>
        /// <param name="rollingScale">Множитель сопротивления качению (карты «лёд» / «липкое сукно»).</param>
        public void ApplyCloth(float dt, BallPhysicsSettings s, float rollingScale = 1f)
        {
            if (Pocketed || Body.isKinematic) return;

            var v3 = Body.linearVelocity;
            var w = Body.angularVelocity;
            float r = Radius;
            var v = new Vector2(v3.x, v3.z);
            var slip = new Vector2(v.x + r * w.z, v.y - r * w.x);
            float left = dt;

            float slideDecel = s.slidingFriction * Gravity;
            float slipLen = slip.magnitude;
            if (slipLen > 1e-5f)
            {
                // Проскальзывание уменьшается со скоростью 3.5·μ·g (1 от торможения + 2.5 от раскрутки шара).
                float t = Mathf.Min(left, slipLen / (3.5f * slideDecel));
                var dv = -slip / slipLen * (slideDecel * t);
                v += dv;
                w.x += -2.5f * dv.y / r;
                w.z += 2.5f * dv.x / r;
                left -= t;
            }

            if (left > 0f)
            {
                // Чистое качение: тормозим сопротивлением качению, вращение согласовано со скоростью.
                float speed = v.magnitude;
                float dec = s.rollingFriction * rollingScale * Gravity * left;
                v = speed <= dec ? Vector2.zero : v * ((speed - dec) / speed);
                w.x = v.y / r;
                w.z = -v.x / r;
            }

            w.y = Mathf.MoveTowards(w.y, 0f, s.spinDeceleration * dt);

            var slipAfter = new Vector2(v.x + r * w.z, v.y - r * w.x);
            if (v.magnitude < s.stopSpeed && slipAfter.magnitude < s.stopSpeed)
            {
                v = Vector2.zero;
                w = new Vector3(0f, Mathf.Abs(w.y) < 1f ? 0f : w.y, 0f);
            }

            Body.linearVelocity = new Vector3(v.x, 0f, v.y);
            Body.angularVelocity = w;
        }

        /// <summary>Шар упал в лузу: убрать из физики и проиграть падение.</summary>
        public void SendToPocket(int pocketIndex, Vector3 dropPoint)
        {
            Stop();
            Pocketed = true;
            PocketIndex = pocketIndex;
            _collider.enabled = false;
            Body.isKinematic = true;
            _dropTarget = dropPoint;
            _dropping = Application.isPlaying;
            if (!_dropping) SetVisible(false);
        }

        /// <summary>Вернуть шар на стол в точку (мировые координаты центра шара).</summary>
        public void ResetTo(Vector3 worldPosition)
        {
            Cache();
            Pocketed = false;
            PocketIndex = -1;
            _dropping = false;
            Body.isKinematic = false;
            _collider.enabled = true;
            transform.position = worldPosition;
            Body.position = worldPosition;
            Stop();
            SetVisible(true);
        }

        private void SetVisible(bool visible)
        {
            foreach (var r in _renderers) r.enabled = visible;
        }

        private void Update()
        {
            if (!_dropping) return;
            transform.position = Vector3.MoveTowards(transform.position, _dropTarget, dropSpeed * Time.deltaTime);
            if ((transform.position - _dropTarget).sqrMagnitude < 1e-6f)
            {
                _dropping = false;
                SetVisible(false);
            }
        }
    }
}
