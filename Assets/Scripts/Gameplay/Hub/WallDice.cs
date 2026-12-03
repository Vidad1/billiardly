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
        private const float TwistSpring = 0.035f, TwistDamping = 0.006f; // the cord untwists the die (N·m per radian)

        // the dice's own rotation in the model (build_room.py wall_dice: Rotation(Y) @ Rotation(Z), degrees)
        private static readonly Vector2[] BlenderYZ = { new Vector2(18f, -14f), new Vector2(-24f, 12f) };

        private sealed class Die
        {
            public Rigidbody Body;
            public Vector3 Down;      // the die's own "gravity": nail → die center at rest (unit)
            public Quaternion RestRot;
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
                rb.linearDamping = 0.02f;
                rb.angularDamping = 0.3f;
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
            foreach (var d in _dice)
            {
                // each die gets its own share of the push: the direction turned a little (and a little up), its own speed,
                // hit off its middle (up/down, left/right) so it spins
                float a = (angleDeg + R() * 25f) * Mathf.Deg2Rad;
                var dir = (_along * Mathf.Cos(a) + _out * Mathf.Sin(a) + Vector3.up * (0.15f + 0.15f * R())).normalized;
                float speed = strength * (2.3f + 0.7f * R()); // m/s right after the push
                var side = Vector3.Cross(Vector3.up, dir).normalized;
                var at = d.Body.worldCenterOfMass - dir * (Size * 0.5f) + side * (R() * 0.07f) + Vector3.up * (R() * 0.07f);
                d.Body.WakeUp();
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
                rb.AddForce(d.Down * Physics.gravity.magnitude, ForceMode.Acceleration);

                // the cord untwists: a weak spring on the turn around the cord (nail → die)
                var axis = (rb.worldCenterOfMass - rb.position).normalized;
                var q = rb.rotation * Quaternion.Inverse(d.RestRot);
                var v = new Vector3(q.x, q.y, q.z);
                float twist = 2f * Mathf.Atan2(Vector3.Dot(v, axis), q.w);
                if (twist > Mathf.PI) twist -= 2f * Mathf.PI;
                if (twist < -Mathf.PI) twist += 2f * Mathf.PI;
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
