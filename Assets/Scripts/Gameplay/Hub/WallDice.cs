using System;
using System.Collections.Generic;
using PocketHex.Audio;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The two big dice hanging on the wall behind the roulette (Room.fbx: WallDie_0 / WallDie_1, each pivoted at the nail).
    /// They are real PhysX bodies: a box collider each, hung from the nail by a joint (the cord is stiff), so they hit the wall,
    /// each other, a thrown bottle or the player and bounce off. E pushes them away from the player: an impulse at a point on
    /// the near side of each die, with its own direction, strength and offset (so they spin), added to whatever motion they
    /// already have — no two shakes look the same. Online the push is sent to the others (packed in one int) and replayed there.
    /// "Gravity" for them points from the nail to where the die hangs in the model (the art hangs them a little off the wall),
    /// so they settle back to that pose.
    /// </summary>
    public sealed class WallDice : MonoBehaviour
    {
        private const float Size = 0.21f;          // build_room.py wall_dice(size)
        private const float Mass = 0.8f;           // light hollow wooden dice: they fly off a push instead of creeping
        private const float TwistSpring = 0.035f, TwistDamping = 0.02f;  // the cord untwists the die (N·m per radian)
        private const float SwingDamping = 0.6f, SettleDamping = 3f;      // angular damping: swinging, and once nearly still
        private const float SettleSpeed = 0.5f, StillSpeed = 0.04f;       // rad/s: below these it settles, then goes to sleep
        private const float DampingGrowth = 0.5f;                         // per second after a push: every swing dies out in ~8 s
        private const float SwingDrag = 0.15f, DragGrowth = 0.35f;        // linear damping of the swing, and its growth per second
        private const float TouchGap = 0.003f;                            // m between the two dice at rest (they look touching)
        private const float WallGap = 0.01f;                              // m between a die at rest and the wall
        private const float FreeSwing = 2.5f;                             // s after a push with only the light drag
        private const float PushSpeed = 4.6f;                             // m/s of a full push (± 0.8): a wide swing

        // the dice's own rotation in the model (build_room.py wall_dice: Rotation(Y) @ Rotation(Z), degrees)
        private static readonly Vector2[] BlenderYZ = { new Vector2(18f, -14f), new Vector2(-24f, 12f) };

        private sealed class Die
        {
            public Rigidbody Body;
            public Vector3 Down;      // the die's own "gravity": nail → die center at rest (unit)
            public Quaternion RestRot;
            public float Still;       // seconds it has been nearly still
            public float Pushed;      // Time.time of the last push
        }

        private Die[] _dice = Array.Empty<Die>();
        private Vector3 _along, _out; // the wall's direction and its normal into the room (horizontal)
        private bool _live;

        /// <summary>A shake of ours: the packed push (send it to the others).</summary>
        public event Action<int> Shaken;

        public Vector3 Center { get; private set; }
        public bool Ready => _dice.Length > 0;

        public void Init(Func<string, Transform> find)
        {
            var list = new List<Die>();
            var mat = new PhysicsMaterial("Die") { bounciness = 0.35f, dynamicFriction = 0.4f, staticFriction = 0.5f, bounceCombine = PhysicsMaterialCombine.Maximum };
            for (int k = 0; k < 2; k++)
            {
                var t = find("WallDie_" + k);
                if (t == null) continue;
                foreach (var mc in t.GetComponents<MeshCollider>()) Destroy(mc); // the import's mesh collider (a moving body needs its own)

                var center = BodyCenter(t);
                var box = new GameObject("DieBox").AddComponent<BoxCollider>();
                box.transform.SetParent(t, false);
                box.transform.SetPositionAndRotation(center, t.rotation * FromBlender(BlenderYZ[k].x, BlenderYZ[k].y));
                box.size = Vector3.one * (Size - 0.004f);
                box.sharedMaterial = mat;

                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = Mass;
                rb.useGravity = false;
                rb.linearDamping = SwingDrag;
                rb.angularDamping = SwingDamping;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.solverIterations = 12;
                rb.maxAngularVelocity = 25f;

                var joint = t.gameObject.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = Vector3.zero;                 // the body's origin is the nail
                joint.connectedAnchor = t.position;          // fixed to the world
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Free;
                joint.enableCollision = false;

                t.gameObject.AddComponent<DieContact>();
                list.Add(new Die { Body = rb, Down = (center - t.position).normalized, RestRot = t.rotation });
            }

            _dice = list.ToArray();
            if (_dice.Length == 0) return;
            var sum = Vector3.zero;
            foreach (var d in _dice) sum += d.Body.worldCenterOfMass;
            Center = sum / _dice.Length;
            // the wall: the dice hang in front of it; its normal points from the nail toward the room's middle
            var toRoom = -Center;
            toRoom.y = 0f;
            _out = Mathf.Abs(toRoom.x) > Mathf.Abs(toRoom.z) ? new Vector3(Mathf.Sign(toRoom.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(toRoom.z));
            _along = Vector3.Cross(Vector3.up, _out);
            if (_dice.Length == 2) HangTogether(_dice[0], _dice[1]);
            foreach (var d in _dice) ClearOfWall(d);
        }

        /// <summary>
        /// The art spreads the two dice on their cords (their middles ~42 cm apart), so they never met. Like fuzzy dice on one nail
        /// they hang together: both rest poses are turned about the nail toward each other until the cubes all but touch.
        /// </summary>
        private static void HangTogether(Die a, Die b)
        {
            var boxA = a.Body.GetComponentInChildren<BoxCollider>();
            var boxB = b.Body.GetComponentInChildren<BoxCollider>();
            if (boxA == null || boxB == null) return;
            var axis = Vector3.Cross(a.Down, b.Down);
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            for (int step = 0; step < 120; step++)
            {
                Physics.SyncTransforms();
                if (Near(boxA, boxB, TouchGap)) break;
                Turn(a, Quaternion.AngleAxis(0.25f, axis));
                Turn(b, Quaternion.AngleAxis(-0.25f, axis));
            }
        }

        private static void Turn(Die d, Quaternion turn)
        {
            var t = d.Body.transform;
            t.rotation = turn * t.rotation;
            d.Body.rotation = t.rotation;
            d.Down = turn * d.Down;
            d.RestRot = t.rotation;
        }

        private static bool Near(BoxCollider a, BoxCollider b, float gap)
        {
            foreach (var c in Physics.OverlapBox(a.transform.position, a.size * 0.5f + Vector3.one * gap, a.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                if (c == b) return true;
            return false;
        }

        /// <summary>
        /// The nail is 2 cm off the wall and the art hangs a die 17 cm out from it — less than half the cube's diagonal (18 cm),
        /// so any turn of the die put a corner into the wall: pulled toward its pose by its own "gravity" it knocked and rocked
        /// against the wall for good and never came to rest. So the rest pose is turned about the nail away from the wall
        /// until a die turned any way clears it.
        /// </summary>
        private void ClearOfWall(Die d)
        {
            var rb = d.Body;
            var axis = Vector3.Cross(d.Down, _out);
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            float need = Size * 0.5f * Mathf.Sqrt(3f) + WallGap;
            for (int step = 0; step < 40 && WallDistance(rb) < need; step++)
            {
                var turn = Quaternion.AngleAxis(0.5f, axis);
                rb.transform.rotation = turn * rb.transform.rotation;
                rb.rotation = rb.transform.rotation;
                d.Down = turn * d.Down;
            }

            d.RestRot = rb.rotation;
        }

        /// <summary>From the die's middle to the wall behind it (straight back), m.</summary>
        private float WallDistance(Rigidbody rb)
        {
            var box = rb.GetComponentInChildren<BoxCollider>();
            var center = box != null ? box.transform.position : rb.worldCenterOfMass;
            foreach (var hit in Physics.RaycastAll(center, -_out, 1f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null) return hit.distance;
            return float.MaxValue;
        }

        /// <summary>The middle of the die's body (its first submesh) in world space (the submesh bounds need no read access).</summary>
        private static Vector3 BodyCenter(Transform t)
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.subMeshCount == 0) return t.position + Vector3.down * 0.45f;
            return t.TransformPoint(mf.sharedMesh.GetSubMesh(0).bounds.center);
        }

        /// <summary>A Blender rotation (about Y, then Z — degrees) in Unity's axes (x, y, z) → (−x, z, −y).</summary>
        private static Quaternion FromBlender(float yDeg, float zDeg)
        {
            float a = yDeg * Mathf.Deg2Rad, b = zDeg * Mathf.Deg2Rad;
            var ry = Matrix4x4.identity;
            ry.m00 = Mathf.Cos(a); ry.m02 = Mathf.Sin(a); ry.m20 = -Mathf.Sin(a); ry.m22 = Mathf.Cos(a);
            var rz = Matrix4x4.identity;
            rz.m00 = Mathf.Cos(b); rz.m01 = -Mathf.Sin(b); rz.m10 = Mathf.Sin(b); rz.m11 = Mathf.Cos(b);
            var m = Matrix4x4.zero;
            m.m00 = -1f; m.m12 = 1f; m.m21 = -1f; m.m33 = 1f;
            return (m * ry * rz * m.transpose).rotation;
        }

        /// <summary>Shake from a point (the player's position): a push away from it.</summary>
        public void ShakeFrom(Vector3 from)
        {
            if (!Ready) return;
            var dir = Center - from;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = -_out;
            float angle = Mathf.Atan2(Vector3.Dot(dir, _out), Vector3.Dot(dir, _along)) * Mathf.Rad2Deg; // in the wall's frame
            int packed = Pack(angle, UnityEngine.Random.Range(0.75f, 1f), UnityEngine.Random.Range(0, 4096));
            Apply(packed);
            Shaken?.Invoke(packed);
        }

        /// <summary>Another player shook them.</summary>
        public void PlayRemote(int packed) => Apply(packed);

        /// <summary>Angle (deg, wall frame) 9 bits, strength 8 bits, seed 12 bits.</summary>
        public static int Pack(float angleDeg, float strength, int seed)
        {
            int a = Mathf.RoundToInt(Mathf.Repeat(angleDeg, 360f)) % 360;
            int s = Mathf.Clamp(Mathf.RoundToInt(strength * 255f), 0, 255);
            return a | (s << 9) | ((seed & 0xFFF) << 17);
        }

        public static (float angleDeg, float strength, int seed) Unpack(int packed) =>
            (packed & 0x1FF, ((packed >> 9) & 0xFF) / 255f, (packed >> 17) & 0xFFF);

        private void Apply(int packed)
        {
            var (angleDeg, strength, seed) = Unpack(packed);
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble() * 2f - 1f;
            float sideways = (seed & 1) == 0 ? 1f : -1f;
            foreach (var d in _dice)
            {
                // each die gets its own share of the push: the direction turned a little (and a little up), its own speed,
                // hit off its middle (up/down, left/right) so it spins
                // a push straight at the wall only knocked them against it: most of it turns along the wall (to one side,
                // from the seed — both dice the same way), so they swing out wide
                float a = (angleDeg + R() * 25f) * Mathf.Deg2Rad;
                float along = Mathf.Cos(a), across = Mathf.Sin(a);
                if (across < 0f) across *= 0.35f;
                along += sideways * (1f - Mathf.Abs(along)) * 0.9f;
                var dir = (_along * along + _out * across + Vector3.up * (0.2f + 0.15f * R())).normalized;
                float speed = strength * (PushSpeed + 0.8f * R()); // m/s right after the push
                var side = Vector3.Cross(Vector3.up, dir).normalized;
                var at = d.Body.worldCenterOfMass - dir * (Size * 0.5f) + side * (R() * 0.035f) + Vector3.up * (R() * 0.035f);
                d.Body.WakeUp();
                d.Pushed = Time.time;
                d.Body.AddForceAtPosition(dir * (speed * Mass), at, ForceMode.Impulse);
            }

            SetLive(true);
            Sfx.Play(SoundId.DiceShake, Center, 0.6f + 0.4f * strength);
        }

        private void FixedUpdate()
        {
            bool moving = false;
            foreach (var d in _dice)
            {
                var rb = d.Body;
                if (rb == null || rb.IsSleeping()) continue;
                moving = true;
                // nearly still: the air and the cord eat the rest of the swing quickly, then the die sleeps (stops for good)
                float w = rb.angularVelocity.magnitude;
                // a swing on the cord is mostly the die's middle moving (the joint turns that back into a turn of the die), so the
                // air's drag is on both: a light drag right after a push, growing until every swing dies out
                float age = Mathf.Max(0f, Time.time - d.Pushed - FreeSwing); // a free swing first, then the drag grows
                float damping = Mathf.Min(SwingDamping + DampingGrowth * age, 6f);
                bool settling = w < SettleSpeed && Time.time - d.Pushed > FreeSwing; // not at the turn of a swing right after a push
                rb.angularDamping = settling ? Mathf.Max(SettleDamping, damping) : damping;
                rb.linearDamping = settling ? Mathf.Max(SettleDamping, damping) : SwingDrag + DragGrowth * age;
                d.Still = w < StillSpeed && rb.linearVelocity.sqrMagnitude < 1e-4f ? d.Still + Time.fixedDeltaTime : 0f;
                if (d.Still > 0.4f)
                {
                    rb.angularVelocity = Vector3.zero;
                    rb.linearVelocity = Vector3.zero;
                    rb.Sleep();
                    d.Still = 0f;
                    continue;
                }

                rb.AddForce(d.Down * Physics.gravity.magnitude, ForceMode.Acceleration);

                // the cord untwists: a weak spring on the turn around the cord. The twist is the part of the turn from the
                // rest pose about the cord as it hangs at rest (a swing alone is no twist — measured about the moving cord,
                // every swing read as a little twist and the spring kept pumping the swing)
                var q = rb.rotation * Quaternion.Inverse(d.RestRot);
                var v = new Vector3(q.x, q.y, q.z);
                float twist = 2f * Mathf.Atan2(Vector3.Dot(v, d.Down), q.w);
                if (twist > Mathf.PI) twist -= 2f * Mathf.PI;
                if (twist < -Mathf.PI) twist += 2f * Mathf.PI;
                var axis = (rb.worldCenterOfMass - rb.position).normalized;
                rb.AddTorque(axis * (-TwistSpring * twist - TwistDamping * Vector3.Dot(rb.angularVelocity, axis)));
            }

            if (!moving) SetLive(false);
        }

        /// <summary>
        /// While the dice move PhysX must step on an online client too (there nothing steps it but flying glass, see BarBottles).
        /// </summary>
        private void SetLive(bool live)
        {
            if (_live == live) return;
            _live = live;
            BarBottles.LiveGlass += live ? 1 : -1;
        }

        private void OnDisable() => SetLive(false);

        /// <summary>A knock on the wall, the other die or anything else: the sound by how hard.</summary>
        private sealed class DieContact : MonoBehaviour
        {
            private float _last;

            private void OnCollisionEnter(Collision c)
            {
                float v = c.relativeVelocity.magnitude;
                if (v < 0.35f || Time.time - _last < 0.08f) return;
                _last = Time.time;
                Sfx.Play(SoundId.DiceShake, c.GetContact(0).point, Mathf.Clamp01(v * 0.35f));
            }
        }

        // ------------------------------------------------------------------ debug (DevBridge / script eval)

        public static string DebugShake(float fromX, float fromZ)
        {
            var w = FindAnyObjectByType<WallDice>();
            if (w == null || !w.Ready) return "no dice";
            w.ShakeFrom(new Vector3(fromX, 0f, fromZ));
            return "shaken";
        }
    }
}
