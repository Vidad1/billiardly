using UnityEngine;

namespace PocketHex.Simulation
{
    /// <summary>
    /// A pool ball: Rigidbody + SphereCollider (PhysX computes collisions) plus our cloth corrections.
    ///
    /// The corrections are needed because PhysX knows nothing about cloth: a ball either slides forever or rolls forever.
    /// Here, every physics step:
    ///  • sliding — friction at the contact with the table removes slip and spins the ball up
    ///    (this is how follow, draw and the cue ball "stop" after a head-on hit appear);
    ///  • rolling — rolling resistance slows the ball down smoothly;
    ///  • spin around the vertical decays; a very slow ball stops.
    /// The ball doesn't jump: its height is frozen (this removes balls flying off the table).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    [DisallowMultipleComponent]
    public sealed class Ball : MonoBehaviour
    {
        private const float Gravity = 9.81f;

        [SerializeField] private int number;

        [Tooltip("Speed of falling into a pocket (animation only)")]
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

        /// <summary>Apply the physics settings (called by the table on start and in tests).</summary>
        public void Configure(BallPhysicsSettings settings, float radius, PhysicsMaterial material)
        {
            Cache();
            Radius = radius;
            _collider.radius = radius;

            // The ball model has unit diameter: the size comes from TableSettings.ballRadius,
            // so the balls can be resized with one setting without rebuilding the prefabs.
            var mesh = transform.Find("Mesh");
            if (mesh != null) mesh.localScale = Vector3.one * (radius * 2f);
            _collider.center = Vector3.zero;
            _collider.sharedMaterial = material;
            // Contacts are created early (at ~0.6 radius): at full power a ball travels ~3 cm per step,
            // and without this PhysX notices the contact too late — the balls manage to "enter" each other.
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

        /// <summary>Velocity on the table plane (x, z).</summary>
        public Vector2 PlanarVelocity
        {
            get
            {
                var v = Body.linearVelocity;
                return new Vector2(v.x, v.z);
            }
        }

        /// <summary>Slip of the contact point with the cloth (x, z). Zero — pure rolling.</summary>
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
        /// Set the motion: velocity on the table and "spin" — the ball surface speed from rotation
        /// (equal to the velocity for pure rolling). Used for the cue strike.
        /// </summary>
        public void SetMotion(Vector2 velocity, Vector2 spinSurface)
        {
            Body.linearVelocity = new Vector3(velocity.x, 0f, velocity.y);
            Body.angularVelocity = new Vector3(spinSurface.y / Radius, 0f, -spinSurface.x / Radius);
        }

        /// <summary>A ball snapshot (relative to the table) — to copy the layout into the bot's "sandbox".</summary>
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

        /// <summary>Apply a snapshot (used for the sandbox table, without the falling animation).</summary>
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

        /// <summary>Add velocity on the table (pocket pull from the "Magnet Pockets" card).</summary>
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

        /// <summary>Cloth friction over time dt (called before every PhysX step).</summary>
        /// <param name="rollingScale">Rolling resistance multiplier ("ice" / "sticky cloth" cards).</param>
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
                // Slip decreases at a rate of 3.5·μ·g (1 from braking + 2.5 from spinning the ball up).
                float t = Mathf.Min(left, slipLen / (3.5f * slideDecel));
                var dv = -slip / slipLen * (slideDecel * t);
                v += dv;
                w.x += -2.5f * dv.y / r;
                w.z += 2.5f * dv.x / r;
                left -= t;
            }

            if (left > 0f)
            {
                // Pure rolling: slow down with rolling resistance, the spin matches the velocity.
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

        /// <summary>The ball fell into a pocket: remove it from physics and play the fall.</summary>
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

        /// <summary>Put the ball back on the table at a point (world coordinates of the ball center).</summary>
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
