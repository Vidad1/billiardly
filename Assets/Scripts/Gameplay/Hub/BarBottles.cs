using PocketHex.App;
using PocketHex.Audio;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Bottles on the bar counter and on the wall shelves behind it (BarBottle_k, ShelfBottle_k in the room model) —
    /// different shapes and sizes, each can be taken.
    ///  • E on a bottle — take it (no need to sit down); a new one appears on the counter 15 s later;
    ///  • left mouse button — drink it (on the move too); the empty bottle stays in the hand;
    ///  • Q (Control.ThrowBottle) — throw it where you look: it flies with physics and breaks on whatever it hits
    ///    (walls, furniture, other players); the shards disappear after 5 s.
    /// With a bottle in the hand the player can't use anything else — only sit down (HubController filters the targets).
    /// Online the others see the bottle in that player's hand, the drinking and the same throw.
    /// </summary>
    public sealed class BarBottles : MonoBehaviour
    {
        public const float RespawnSeconds = 15f, ShardSeconds = 5f, ThrowSpeed = 11f, MaxThrowSpeed = 25f;

        private sealed class Spot
        {
            public Transform T;
            public Vector3 Pos, Scale, WorldScale;
            public float Height;
            public Quaternion Rot;
        }

        private readonly List<Spot> _spots = new List<Spot>();
        private Camera _cam;
        private Collider _player;
        private Transform _held;
        private int _heldIndex = -1;
        private bool _full, _drinking;

        /// <summary>Someone else's bottle in their hand: slot → (bottle, which counter bottle it was).</summary>
        private readonly Dictionary<int, (Transform t, int index)> _remoteHeld = new Dictionary<int, (Transform, int)>();

        /// <summary>The local player took bottle k / drank it / threw it (position, velocity, spin) — to send online.</summary>
        public event Action<int> Taken;
        public event Action Drunk;
        public event Action<int, Vector3, Vector3, Vector3> Thrown;

        public bool Holding => _held != null;
        public bool HoldingFull => _held != null && _full;
        public int Count => _spots.Count;
        public bool Available(int k) => k >= 0 && k < _spots.Count && _spots[k].T.gameObject.activeSelf;
        public Vector3 SpotPosition(int k) => _spots[k].Pos;
        public float SpotHeight(int k) => _spots[k].Height;

        public void Init(Func<string, Transform> find, Camera cam, Collider player)
        {
            _cam = cam;
            _player = player;
            foreach (var prefix in new[] { "BarBottle_", "ShelfBottle_" })
                for (int k = 0; ; k++)
                {
                    var t = find(prefix + k);
                    if (t == null) break;
                    foreach (var c in t.GetComponentsInChildren<Collider>()) Destroy(c);
                    var r = t.GetComponent<Renderer>();
                    _spots.Add(new Spot
                    {
                        T = t, Pos = t.position, Rot = t.rotation, Scale = t.localScale, WorldScale = t.lossyScale,
                        Height = r != null ? r.bounds.size.y : 0.28f,
                    });
                }
        }

        // ------------------------------------------------------------------ the local player

        public void Take(int k)
        {
            if (Holding || !Available(k)) return;
            _heldIndex = k;
            _heldHeight = _spots[k].Height;
            _held = CopyOf(k, _cam.transform);
            _held.localPosition = HandPose;
            _held.localRotation = HandTilt;
            _full = true;
            Hide(k);
            Sfx.Play(SoundId.UiTick, _spots[k].Pos);
            Taken?.Invoke(k);
        }

        private static readonly Vector3 HandPose = new Vector3(0.26f, -0.3f, 0.6f);
        private static readonly Quaternion HandTilt = Quaternion.Euler(-8f, 0f, -6f);
        // drinking: the neck at the mouth (just under the eyes), the bottle tilted up 30° — its center is half a bottle further
        private static readonly Quaternion MouthTilt = Quaternion.Euler(-120f, 0f, 0f);
        private Vector3 MouthPose => new Vector3(0.02f, -0.04f + 0.25f * _heldHeight, 0.06f + 0.433f * _heldHeight);
        private float _heldHeight = 0.28f;

        /// <summary>Mouse and keys (HubController calls this only while the player controls the room: no chat, no pause).</summary>
        public void UpdateInput()
        {
            if (!Holding || _drinking) return;
            var mouse = Mouse.current;
            if (_full && mouse != null && mouse.leftButton.wasPressedThisFrame) StartCoroutine(DrinkRoutine());
            else if (Controls.Pressed(Control.ThrowBottle)) Throw();
        }

        private IEnumerator DrinkRoutine()
        {
            _drinking = true;
            var t = _held;
            yield return Move(t, HandPose, HandTilt, MouthPose, MouthTilt, 0.35f);
            if (t == null) yield break;
            Sfx.Play(SoundId.Drink, _cam.transform.position);
            for (float s = 0f; s < 1.1f && t != null; s += Time.deltaTime)
            {
                t.localPosition = MouthPose + Vector3.up * Mathf.Sin(s * 9f) * 0.004f; // gulps
                yield return null;
            }

            yield return Move(t, MouthPose, MouthTilt, HandPose, HandTilt, 0.35f);
            _full = false;
            _drinking = false;
            Drunk?.Invoke();
        }

        private static IEnumerator Move(Transform t, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float seconds)
        {
            for (float s = 0f; s < 1f && t != null; s += Time.deltaTime / seconds)
            {
                float e = Mathf.SmoothStep(0f, 1f, s);
                t.localPosition = Vector3.Lerp(p0, p1, e);
                t.localRotation = Quaternion.Slerp(r0, r1, e);
                yield return null;
            }

            if (t == null) yield break;
            t.localPosition = p1;
            t.localRotation = r1;
        }

        private void Throw()
        {
            var c = _cam.transform;
            var pos = c.position + c.forward * 0.45f + c.right * 0.12f - c.up * 0.08f;
            var vel = c.forward * ThrowSpeed + Vector3.up * 1.5f;
            var spin = new Vector3(UnityEngine.Random.Range(-14f, 14f), UnityEngine.Random.Range(-4f, 4f), UnityEngine.Random.Range(-14f, 14f));
            int k = _heldIndex;
            Destroy(_held.gameObject);
            _held = null;
            _heldIndex = -1;
            Launch(k, pos, vel, spin, _player);
            Thrown?.Invoke(k, pos, vel, spin);
        }

        // ------------------------------------------------------------------ debug (DevBridge / script eval)

        public static string DebugDrink()
        {
            var b = FindAnyObjectByType<BarBottles>();
            if (b == null || !b.HoldingFull || b._drinking) return "no full bottle in the hand";
            b.StartCoroutine(b.DrinkRoutine());
            return "drinking";
        }

        public static string DebugThrow()
        {
            var b = FindAnyObjectByType<BarBottles>();
            if (b == null || !b.Holding || b._drinking) return "no bottle in the hand";
            b.Throw();
            return "thrown";
        }

        /// <summary>Drop the bottle quietly (the match starts, the room closes).</summary>
        public void Clear()
        {
            if (_held != null) Destroy(_held.gameObject);
            _held = null;
            _heldIndex = -1;
            _drinking = false;
        }

        // ------------------------------------------------------------------ other players (online)

        public void RemoteTake(int slot, int k, Transform body)
        {
            if (k < 0 || k >= _spots.Count || body == null) return;
            RemoteDrop(slot);
            var t = CopyOf(k, body);
            t.localPosition = new Vector3(0.26f, 1.05f, 0.28f); // in the right hand, in front of the body
            t.localRotation = Quaternion.identity;
            _remoteHeld[slot] = (t, k);
            if (Available(k)) Hide(k);
        }

        public void RemoteDrink(int slot, Vector3 mouth)
        {
            if (_remoteHeld.TryGetValue(slot, out var h) && h.t != null) StartCoroutine(RemoteDrinkRoutine(h.t, mouth));
        }

        private IEnumerator RemoteDrinkRoutine(Transform t, Vector3 mouth)
        {
            var rest = t.localPosition;
            var target = t.parent.InverseTransformPoint(mouth) + new Vector3(0f, -0.05f, 0.06f);
            yield return Move(t, rest, Quaternion.identity, target, Quaternion.Euler(-120f, 0f, 0f), 0.35f);
            Sfx.Play(SoundId.Drink, mouth, 0.7f);
            yield return new WaitForSeconds(1.1f);
            yield return Move(t, target, Quaternion.Euler(-120f, 0f, 0f), rest, Quaternion.identity, 0.35f);
        }

        public void RemoteThrow(int slot, int k, Vector3 pos, Vector3 vel, Vector3 spin, Collider thrower)
        {
            RemoteDrop(slot);
            if (k < 0 || k >= _spots.Count) return;
            Launch(k, pos, vel, spin, thrower);
        }

        public void RemoteDrop(int slot)
        {
            if (!_remoteHeld.TryGetValue(slot, out var h)) return;
            if (h.t != null) Destroy(h.t.gameObject);
            _remoteHeld.Remove(slot);
        }

        // ------------------------------------------------------------------ the counter and the flight

        /// <summary>
        /// A copy of counter bottle k inside a pivot: the pivot's identity rotation means "standing upright"
        /// (whatever axes the imported mesh has), so poses below are simple.
        /// </summary>
        private Transform CopyOf(int k, Transform parent)
        {
            var s = _spots[k];
            var pivot = new GameObject("Bottle").transform;
            pivot.SetParent(parent, false);
            pivot.localScale = Inverse(parent.lossyScale);
            var go = Instantiate(s.T.gameObject, pivot, false);
            go.SetActive(true);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = s.Rot;
            go.transform.localScale = s.WorldScale;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            return pivot;
        }

        private static Vector3 Inverse(Vector3 v) => new Vector3(1f / Mathf.Max(1e-4f, v.x), 1f / Mathf.Max(1e-4f, v.y), 1f / Mathf.Max(1e-4f, v.z));

        private void Hide(int k)
        {
            _spots[k].T.gameObject.SetActive(false);
            StartCoroutine(Respawn(_spots[k]));
        }

        private static IEnumerator Respawn(Spot s)
        {
            yield return new WaitForSeconds(RespawnSeconds);
            s.T.SetPositionAndRotation(s.Pos, s.Rot);
            s.T.localScale = Vector3.zero;
            s.T.gameObject.SetActive(true);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
            {
                s.T.localScale = s.Scale * Mathf.SmoothStep(0f, 1f, t);
                yield return null;
            }

            s.T.localScale = s.Scale;
        }

        private void Launch(int k, Vector3 pos, Vector3 vel, Vector3 spin, Collider ignore)
        {
            var s = _spots[k];
            var go = Instantiate(s.T.gameObject, pos, s.Rot);
            go.name = "ThrownBottle";
            go.SetActive(true);
            go.transform.localScale = s.WorldScale;
            var col = go.AddComponent<CapsuleCollider>();
            var mf = go.GetComponent<MeshFilter>();
            var b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(0.07f, 0.28f, 0.07f));
            col.center = b.center;
            int axis = b.size.y >= b.size.x && b.size.y >= b.size.z ? 1 : b.size.z >= b.size.x ? 2 : 0;
            col.direction = axis;
            col.height = b.size[axis];
            col.radius = Mathf.Min(b.size[(axis + 1) % 3], b.size[(axis + 2) % 3]) * 0.5f;
            if (ignore != null) Physics.IgnoreCollision(col, ignore);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = Vector3.ClampMagnitude(vel, MaxThrowSpeed);
            rb.angularVelocity = spin;
            go.AddComponent<ThrownBottle>();
        }
    }

    /// <summary>A bottle in flight: breaks on the first real hit (or after 4 s anyway) into shards that vanish after 5 s.</summary>
    public sealed class ThrownBottle : MonoBehaviour
    {
        private float _born;
        private bool _broken;

        private void Start() => _born = Time.time;

        private void Update()
        {
            if (!_broken && Time.time - _born > 4f)
            {
                WetStain.SpawnBelow(transform.position);
                Break(transform.position, Vector3.zero);
            }
        }

        private void OnCollisionEnter(Collision c)
        {
            if (_broken || c.relativeVelocity.magnitude < 1.2f) return;
            var contact = c.contactCount > 0 ? c.GetContact(0) : default;
            var at = c.contactCount > 0 ? contact.point : transform.position;
            // a wet stain on what it hit — a wall, the floor, furniture; on a person or anything that moves — on the floor below
            bool still = c.rigidbody == null && c.collider is not CharacterController && c.collider.GetComponentInParent<CharacterAvatar>() == null;
            if (still && c.contactCount > 0) WetStain.Spawn(at, contact.normal, c.collider);
            else WetStain.SpawnBelow(at);
            Break(at, c.relativeVelocity);
        }

        private void Break(Vector3 at, Vector3 hit)
        {
            _broken = true;
            Sfx.Play(SoundId.GlassBreak, at);
            var r = GetComponent<Renderer>();
            var glass = r != null ? r.sharedMaterial : null;
            var rb = GetComponent<Rigidbody>();
            var carry = rb != null ? rb.linearVelocity * 0.25f : Vector3.zero;
            for (int i = 0; i < 10; i++)
            {
                var shard = GameObject.CreatePrimitive(i % 3 == 0 ? PrimitiveType.Quad : PrimitiveType.Cube);
                shard.name = "Shard";
                shard.transform.position = at + UnityEngine.Random.insideUnitSphere * 0.05f;
                shard.transform.rotation = UnityEngine.Random.rotation;
                shard.transform.localScale = new Vector3(UnityEngine.Random.Range(0.018f, 0.045f), UnityEngine.Random.Range(0.004f, 0.03f), UnityEngine.Random.Range(0.012f, 0.035f));
                var sr = shard.GetComponent<Renderer>();
                if (glass != null) sr.sharedMaterial = glass;
                sr.shadowCastingMode = ShadowCastingMode.Off;
                if (shard.GetComponent<MeshCollider>() is MeshCollider mc) Destroy(mc); // a quad's collider is flat — a small box instead
                if (shard.GetComponent<BoxCollider>() == null) shard.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, 0.2f);
                var srb = shard.AddComponent<Rigidbody>();
                srb.mass = 0.02f;
                srb.linearVelocity = carry + UnityEngine.Random.insideUnitSphere * 2.2f + Vector3.up * 1.2f - hit.normalized * 0.6f;
                srb.angularVelocity = UnityEngine.Random.insideUnitSphere * 20f;
                shard.AddComponent<Shard>();
            }

            Destroy(gameObject);
        }
    }

    /// <summary>A glass shard: lies for a while, then shrinks away (5 s in all).</summary>
    public sealed class Shard : MonoBehaviour
    {
        private float _born;
        private Vector3 _scale;

        private void Start()
        {
            _born = Time.time;
            _scale = transform.localScale;
        }

        private void Update()
        {
            float age = Time.time - _born, life = BarBottles.ShardSeconds;
            if (age > life - 0.5f) transform.localScale = _scale * Mathf.Clamp01((life - age) / 0.5f);
            if (age >= life) Destroy(gameObject);
        }
    }

    /// <summary>
    /// A wet stain where a bottle broke: an uneven dark blot lying on the surface it hit, it spreads out a little,
    /// then dries up (fades away) — 14 s in all.
    /// </summary>
    public sealed class WetStain : MonoBehaviour
    {
        public const float Life = 14f, FadeTime = 5f;
        private static Material _mat;
        private static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color Wet = new Color(0.12f, 0.08f, 0.05f, 0.5f);
        private MaterialPropertyBlock _block;
        private Renderer _renderer;
        private float _born, _size;

        /// <summary>On the floor (or a table) under a point.</summary>
        public static void SpawnBelow(Vector3 at)
        {
            if (Physics.Raycast(at + Vector3.up * 0.1f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                && hit.rigidbody == null && hit.collider is not CharacterController)
                Spawn(hit.point, hit.normal, hit.collider);
        }

        public static void Spawn(Vector3 at, Vector3 normal, Collider on)
        {
            if (normal.sqrMagnitude < 0.5f) return;
            var go = new GameObject("WetStain");
            // a few millimetres off the surface (stains on top of each other at slightly different heights — no flicker)
            go.transform.position = at + normal * UnityEngine.Random.Range(0.003f, 0.006f);
            go.transform.rotation = Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            go.AddComponent<MeshFilter>().sharedMesh = Blot();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = StainMaterial();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var s = go.AddComponent<WetStain>();
            s._renderer = r;
            s._size = UnityEngine.Random.Range(0.28f, 0.42f) * (normal.y > 0.7f ? 1f : 0.7f); // smaller on walls
        }

        private void Start()
        {
            _born = Time.time;
            _block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float age = Time.time - _born;
            transform.localScale = Vector3.one * (_size * Mathf.Lerp(0.4f, 1f, Mathf.SmoothStep(0f, 1f, age / 0.35f)));
            var c = Wet;
            c.a *= Mathf.Clamp01((Life - age) / FadeTime);
            _block.SetColor(ColorId, c);
            _renderer.SetPropertyBlock(_block);
            if (age >= Life) Destroy(gameObject);
        }

        /// <summary>An uneven round blot of radius ~0.5 in the XY plane facing +Z (a new shape every time).</summary>
        private static Mesh Blot()
        {
            const int n = 18;
            var v = new Vector3[n + 1];
            var t = new int[n * 3];
            float phase = UnityEngine.Random.Range(0f, 10f);
            for (int i = 0; i < n; i++)
            {
                float a = 2f * Mathf.PI * i / n;
                float r = 0.5f * (0.75f + 0.2f * Mathf.Sin(a * 3f + phase) + 0.12f * Mathf.Sin(a * 5f + phase * 2f) + UnityEngine.Random.Range(-0.06f, 0.06f));
                v[i + 1] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
                t[i * 3] = 0;
                t[i * 3 + 1] = 1 + (i + 1) % n;
                t[i * 3 + 2] = 1 + i;
            }

            var m = new Mesh { name = "WetStain", vertices = v, triangles = t };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Material StainMaterial()
        {
            if (_mat != null) return _mat;
            _mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "WetStain" };
            _mat.SetFloat("_Surface", 1f);
            _mat.SetFloat("_Blend", 0f);
            _mat.SetOverrideTag("RenderType", "Transparent");
            _mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _mat.SetFloat("_ZWrite", 0f);
            _mat.SetFloat("_Cull", (float)CullMode.Off);
            _mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _mat.renderQueue = (int)RenderQueue.Transparent - 10;
            _mat.SetColor(ColorId, Wet);
            return _mat;
        }
    }
}
