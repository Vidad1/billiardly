using System;
using PocketHex.Audio;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The two big dice hanging on the wall behind the roulette (Room.fbx: WallDie_0 / WallDie_1, each pivoted at the nail).
    /// E shakes them: each die is a damped pendulum swinging from the nail (plus a twist around its cord). A shake is a push
    /// away from the player — so it depends on the side you push from — with a random strength, angle and twist for each die,
    /// added to whatever motion they already have: no two shakes look the same. They bounce off the wall instead of going
    /// through it. Online the push is sent to the others (packed in one int) and replayed there.
    /// </summary>
    public sealed class WallDice : MonoBehaviour
    {
        private sealed class Die
        {
            public Transform T;
            public Quaternion RestRot;
            public Vector3 Pivot, Rest;   // the nail, the die's resting position (its origin is at the nail, so Rest == Pivot)
            public float Length;          // nail → die center
            public Vector2 Angle, Speed;  // swing, radians: x — along the wall, y — out from the wall (+ into the room)
            public float Twist, TwistSpeed;
        }

        private Die[] _dice = Array.Empty<Die>();
        private Vector3 _along, _out; // the wall's direction and its normal into the room (horizontal)

        /// <summary>A shake of ours: the packed push (send it to the others).</summary>
        public event Action<int> Shaken;

        public Vector3 Center { get; private set; }
        public bool Ready => _dice.Length > 0;

        public void Init(Func<string, Transform> find)
        {
            var list = new System.Collections.Generic.List<Die>();
            foreach (var name in new[] { "WallDie_0", "WallDie_1" })
            {
                var t = find(name);
                if (t == null) continue;
                var r = t.GetComponent<Renderer>();
                var center = r != null ? r.bounds.center : t.position;
                list.Add(new Die { T = t, RestRot = t.rotation, Pivot = t.position, Rest = t.position, Length = Mathf.Max(0.2f, Vector3.Distance(center, t.position)) });
            }

            _dice = list.ToArray();
            if (_dice.Length == 0) return;
            var sum = Vector3.zero;
            foreach (var d in _dice) sum += d.T.GetComponent<Renderer>() is { } rr ? rr.bounds.center : d.T.position;
            Center = sum / _dice.Length;
            // the wall: the dice hang in front of it; its normal points from the nail toward the room's middle
            var toRoom = -Center;
            toRoom.y = 0f;
            _out = Mathf.Abs(toRoom.x) > Mathf.Abs(toRoom.z) ? new Vector3(Mathf.Sign(toRoom.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(toRoom.z));
            _along = Vector3.Cross(Vector3.up, _out);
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
                // each die gets its own share of the push: its direction turned a little, its own strength and twist
                float a = (angleDeg + R() * 28f) * Mathf.Deg2Rad;
                float kick = strength * (1.1f + 0.5f * R()); // rad/s
                d.Speed += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * kick;
                d.TwistSpeed += R() * 6f * strength;
            }

            Sfx.Play(SoundId.DiceShake, Center, 0.6f + 0.4f * strength);
        }

        private const float Damping = 0.9f, TwistSpring = 9f, TwistDamping = 1.4f, MaxSwing = 0.9f;
        private const float WallLimit = 0.12f; // radians toward the wall before a die touches it (it hangs ~6 cm off)

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            foreach (var d in _dice)
            {
                if (d.T == null) continue;
                if (d.Angle.sqrMagnitude < 1e-7f && d.Speed.sqrMagnitude < 1e-7f && Mathf.Abs(d.Twist) < 1e-4f && Mathf.Abs(d.TwistSpeed) < 1e-4f) continue;

                float w2 = Physics.gravity.magnitude / d.Length; // a pendulum: θ'' = −(g/L)·θ − c·θ'
                d.Speed += (-w2 * d.Angle - Damping * d.Speed) * dt;
                d.Angle += d.Speed * dt;
                if (d.Angle.magnitude > MaxSwing) d.Angle = d.Angle.normalized * MaxSwing;
                if (d.Angle.y < -WallLimit) // hits the wall: bounces back
                {
                    d.Angle.y = -WallLimit;
                    if (d.Speed.y < -0.3f) Sfx.Play(SoundId.DiceShake, d.T.position, Mathf.Clamp01(-d.Speed.y * 0.25f));
                    d.Speed.y = Mathf.Abs(d.Speed.y) * 0.4f;
                }

                d.TwistSpeed += (-TwistSpring * d.Twist - TwistDamping * d.TwistSpeed) * dt;
                d.Twist += d.TwistSpeed * dt;

                // swing: the bottom moves along (Angle.x · along + Angle.y · out); the axis is down × that direction
                var move = _along * d.Angle.x + _out * d.Angle.y;
                float th = move.magnitude;
                var swing = th > 1e-6f ? Quaternion.AngleAxis(th * Mathf.Rad2Deg, Vector3.Cross(Vector3.down, move / th)) : Quaternion.identity;
                var twist = Quaternion.AngleAxis(d.Twist * Mathf.Rad2Deg, Vector3.up);
                var rot = swing * twist;
                d.T.SetPositionAndRotation(d.Pivot + rot * (d.Rest - d.Pivot), rot * d.RestRot);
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
