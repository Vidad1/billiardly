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
    ///  • Q (Control.ThrowBottle) — once it's empty, throw it where you look: it flies with physics and breaks on whatever it hits
    ///    (walls, furniture, other players); the shards disappear after 5 s.
    /// With a bottle in the hand the player can't use anything else — only sit down (HubController filters the targets).
    /// Online the others see the bottle in that player's hand, the drinking and the same throw.
    /// PhysX is stepped by the pool table (manual simulation); on a client the host moves the balls and the table doesn't
    /// step, so while bottles or shards fly this class steps PhysX itself, with the balls held still.
    /// </summary>
    public sealed class BarBottles : MonoBehaviour
    {
        public const float RespawnSeconds = 15f, ShardSeconds = 5f, ThrowSpeed = 11f, MaxThrowSpeed = 25f;

        /// <summary>Thrown bottles and shards live on this layer; the pool table's top (TableTopLayer) collides only with it.</summary>
        public const int BottleLayer = 27, TableTopLayer = 28, BottleOnlyLayer = 26;

        /// <summary>
        /// Layers that only thrown bottles feel: the pool table's top (28) and solid props that are otherwise walk-through
        /// or click-through, like the casino console (26). Balls, players and the crosshair don't see them.
        /// </summary>
        public static void SetupLayers()
        {
            for (int i = 0; i < 32; i++)
            {
                Physics.IgnoreLayerCollision(TableTopLayer, i, i != BottleLayer);
                Physics.IgnoreLayerCollision(BottleOnlyLayer, i, i != BottleLayer);
            }
        }

        /// <summary>Raycasts of the room (the crosshair) skip the bottle-only layers.</summary>
        public const int InteractMask = ~((1 << TableTopLayer) | (1 << BottleOnlyLayer) | (1 << BottleLayer));

        /// <summary>The pool balls' colliders: a bottle passes them by (it must never move a ball).</summary>
        private static void IgnoreBalls(Collider c)
        {
            PocketHex.Simulation.TablePhysics table = null; // the real table, not a sandbox copy (the bot's, the Trajectory card's)
            foreach (var t in FindObjectsByType<PocketHex.Simulation.TablePhysics>())
                if (t.AutoStep) table = t;
            if (table == null) return;
            foreach (var bc in table.GetComponentsInChildren<Collider>())
                if (bc.attachedRigidbody != null) Physics.IgnoreCollision(c, bc);
        }

        public static void IgnoreBallsFor(Collider c) => IgnoreBalls(c);

        private sealed class Spot
        {
            public Transform T;
            public Vector3 Pos, Scale, WorldScale;
            public float Height;
            public Quaternion Rot;
        }

        /// <summary>Thrown bottles and shards alive now (they need PhysX to move).</summary>
        internal static int LiveGlass;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => LiveGlass = 0; // the editor keeps statics between Play runs

        // ------------------------------------------------------------------ testing without a screen
        // -bl-trace: log every bottle's flight (launch, where it is 0.5 s later, where and how it broke).
        // -bl-bottles: a copy of the game takes a bottle, drinks it and throws it, again and again (a guest for network tests).

        public static bool TraceOn = Array.IndexOf(Environment.GetCommandLineArgs(), "-bl-trace") >= 0;
        private static readonly bool AutoThrow = Array.IndexOf(Environment.GetCommandLineArgs(), "-bl-bottles") >= 0;
        private float _nextAuto = 8f;

        internal static void Trace(string text)
        {
            if (TraceOn) Debug.Log("[Bottle-trace] " + text);
        }

        private void Update()
        {
            if (!AutoThrow || _drinking || Time.timeSinceLevelLoad < _nextAuto) return;
            if (!Holding)
            {
                for (int k = 0; k < _spots.Count; k++)
                    if (Available(k)) { Take(k); break; }
            }
            else if (_full) StartCoroutine(DrinkRoutine());
            else
            {
                StartCoroutine(ThrowRoutine());
                _nextAuto = Time.timeSinceLevelLoad + 8f;
            }
        }

        private static IEnumerator TraceFlight(Transform t, Vector3 from)
        {
            yield return new WaitForSeconds(0.5f);
            if (t != null) Trace($"0.5 s later at {t.position:F2} (moved {(t.position - from).magnitude:F2} m)");
        }

        private readonly List<Rigidbody> _frozen = new List<Rigidbody>();

        /// <summary>
        /// On a client nothing steps PhysX (the table is moved by the host's positions), so a thrown bottle would hang
        /// in the air: step it here while glass flies, the balls made kinematic for the step so they don't move.
        /// </summary>
        private void FixedUpdate()
        {
            if (LiveGlass <= 0 || Physics.simulationMode != SimulationMode.Script) return;
            var tables = FindObjectsByType<PocketHex.Simulation.TablePhysics>();
            foreach (var t in tables)
                if (t.AutoStep) return; // the table steps PhysX itself (offline, the host)

            _frozen.Clear();
            foreach (var t in tables)
                foreach (var rb in t.GetComponentsInChildren<Rigidbody>())
                    if (!rb.isKinematic)
                    {
                        rb.isKinematic = true;
                        _frozen.Add(rb);
                    }

            Physics.Simulate(Time.fixedDeltaTime);
            foreach (var rb in _frozen)
                if (rb != null) rb.isKinematic = false;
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
            else if (!_full && Controls.Pressed(Control.ThrowBottle)) StartCoroutine(ThrowRoutine()); // only an empty bottle can be thrown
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

        // the wind-up before a throw: the bottle goes back over the shoulder, neck forward — like the pause before drinking
        private static readonly Vector3 WindUpPose = new Vector3(0.3f, -0.08f, 0.12f);
        private static readonly Quaternion WindUpTilt = Quaternion.Euler(40f, 0f, -20f);
        public const float WindUpSeconds = 0.35f;

        /// <summary>Q: a short wind-up (the bottle drawn back), then the throw. Nothing else can be done meanwhile.</summary>
        private IEnumerator ThrowRoutine()
        {
            _drinking = true;
            var t = _held;
            yield return Move(t, HandPose, HandTilt, WindUpPose, WindUpTilt, WindUpSeconds);
            yield return new WaitForSeconds(0.08f);
            _drinking = false;
            if (t == null || _held != t) yield break;
            Throw();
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
            if (b._full) return "drink it first";
            b.StartCoroutine(b.ThrowRoutine());
            return "throwing";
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
            go.layer = BottleLayer;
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
            IgnoreBalls(col);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = Vector3.ClampMagnitude(vel, MaxThrowSpeed);
            rb.angularVelocity = spin;
            go.AddComponent<ThrownBottle>();
            Trace($"launch bottle {k} at {pos:F2}, speed {vel.magnitude:F1}");
            if (TraceOn) StartCoroutine(TraceFlight(go.transform, pos));
        }
    }

    /// <summary>
    /// A bottle in flight: breaks on the first real hit (or after 4 s anyway) into shards that vanish after 5 s.
    /// The pool table is the exception — out of respect for the game the bottle breaks on it without leaving any shards,
    /// and it never touches the balls.
    /// </summary>
    public sealed class ThrownBottle : MonoBehaviour
    {
        private float _born;
        private bool _broken;

        private void OnEnable() => BarBottles.LiveGlass++;
        private void OnDisable() => BarBottles.LiveGlass--;
        private void Start() => _born = Time.time;

        private void Update()
        {
            if (_broken || Time.time - _born <= 4f) return;
            BarBottles.Trace("no hit in 4 s — broken by the timer");
            Break(transform.position, Vector3.zero);
        }

        private static bool IsTable(Collider c) =>
            c.gameObject.layer == BarBottles.TableTopLayer || c.GetComponentInParent<PocketHex.Simulation.TablePhysics>() != null
            || c.GetComponent<TableBlocker>() != null;

        private void OnCollisionEnter(Collision c)
        {
            if (_broken) return;
            var at = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            if (IsTable(c.collider))
            {
                Break(at, Vector3.zero, shards: false); // the glass sound, the bottle is gone — nothing left on the table
                return;
            }

            if (c.relativeVelocity.magnitude < 1.2f) return;
            Break(at, c.relativeVelocity);
        }

        /// <summary>
        /// A flat piece of glass of a random shape — a triangle, a rhombus, a long sliver or an uneven four-sided chip —
        /// with random proportions and size (1.5–5 cm), 6–10 mm thick. No two breaks look alike.
        /// </summary>
        private static Mesh ShardMesh()
        {
            float size = UnityEngine.Random.Range(0.015f, 0.05f);
            Vector2[] outline;
            switch (UnityEngine.Random.Range(0, 4))
            {
                case 0: // a triangle
                    outline = new[] { Polar(90f, 1f), Polar(210f + UnityEngine.Random.Range(-25f, 25f), UnityEngine.Random.Range(0.6f, 1f)), Polar(330f + UnityEngine.Random.Range(-25f, 25f), UnityEngine.Random.Range(0.6f, 1f)) };
                    break;
                case 1: // a rhombus
                    float w = UnityEngine.Random.Range(0.35f, 0.8f);
                    outline = new[] { new Vector2(0f, 1f), new Vector2(w, 0f), new Vector2(0f, -1f), new Vector2(-w, 0f) };
                    break;
                case 2: // a long thin sliver
                    float t = UnityEngine.Random.Range(0.12f, 0.25f);
                    outline = new[] { new Vector2(0f, 1.3f), new Vector2(t, -0.6f), new Vector2(-t * 0.6f, -0.9f) };
                    break;
                default: // an uneven four-sided chip
                    outline = new Vector2[4];
                    for (int i = 0; i < 4; i++) outline[i] = Polar(45f + i * 90f + UnityEngine.Random.Range(-20f, 20f), UnityEngine.Random.Range(0.55f, 1f));
                    break;
            }

            float half = UnityEngine.Random.Range(0.003f, 0.005f); // 6–10 mm thick: chunky enough to read as glass, not paper
            int n = outline.Length;
            var v = new List<Vector3>();
            var tris = new List<int>();
            // top and bottom faces (a fan — every outline here is convex)
            for (int side = 0; side < 2; side++)
            {
                int b = v.Count;
                foreach (var o in outline) v.Add(new Vector3(o.x * size, side == 0 ? half : -half, o.y * size));
                for (int i = 1; i < n - 1; i++)
                {
                    if (side == 0) tris.AddRange(new[] { b, b + i + 1, b + i });
                    else tris.AddRange(new[] { b, b + i, b + i + 1 });
                }
            }

            // the edges (their own vertices so the faces stay flat-shaded)
            for (int i = 0; i < n; i++)
            {
                var a0 = outline[i] * size;
                var a1 = outline[(i + 1) % n] * size;
                int b = v.Count;
                v.Add(new Vector3(a0.x, half, a0.y));
                v.Add(new Vector3(a1.x, half, a1.y));
                v.Add(new Vector3(a1.x, -half, a1.y));
                v.Add(new Vector3(a0.x, -half, a0.y));
                tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }

            var m = new Mesh { name = "Shard" };
            m.SetVertices(v);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Vector2 Polar(float degrees, float r) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad)) * r;

        private void Break(Vector3 at, Vector3 hit, bool shards = true)
        {
            _broken = true;
            BarBottles.Trace($"broke at {at:F2} after {Time.time - _born:F2} s{(shards ? "" : " (on the pool table)")}");
            if (!shards)
            {
                Sfx.Play(SoundId.GlassBreak, at);
                Destroy(gameObject);
                return;
            }

            MirrorReflection.TryCrack(at); // hit the mirror — it cracks for a while
            Sfx.Play(SoundId.GlassBreak, at);
            var r = GetComponent<Renderer>();
            var glass = r != null ? r.sharedMaterial : null;
            var rb = GetComponent<Rigidbody>();
            var carry = rb != null ? rb.linearVelocity * 0.25f : Vector3.zero;
            int count = UnityEngine.Random.Range(8, 14);
            for (int i = 0; i < count; i++)
            {
                var shard = new GameObject("Shard") { layer = BarBottles.BottleLayer };
                shard.transform.position = at + UnityEngine.Random.insideUnitSphere * 0.05f;
                shard.transform.rotation = UnityEngine.Random.rotation;
                var mesh = ShardMesh();
                shard.AddComponent<MeshFilter>().sharedMesh = mesh;
                var sr = shard.AddComponent<MeshRenderer>();
                if (glass != null) sr.sharedMaterial = glass;
                sr.shadowCastingMode = ShadowCastingMode.Off;
                var box = shard.AddComponent<BoxCollider>();
                BarBottles.IgnoreBallsFor(box);
                box.center = mesh.bounds.center;
                box.size = Vector3.Max(mesh.bounds.size, new Vector3(0.006f, 0.006f, 0.006f));
                var srb = shard.AddComponent<Rigidbody>();
                srb.mass = 0.02f;
                srb.linearVelocity = carry + UnityEngine.Random.insideUnitSphere * 2.2f + Vector3.up * 1.2f - hit.normalized * 0.6f;
                srb.angularVelocity = UnityEngine.Random.insideUnitSphere * 20f;
                shard.AddComponent<Shard>();
            }

            Destroy(gameObject);
        }
    }

    /// <summary>Marks the invisible walls around the pool table: a bottle bounces off them, it doesn't break.</summary>
    public sealed class TableBlocker : MonoBehaviour
    {
    }

    /// <summary>A glass shard: lies for a while, then shrinks away (5 s in all). Its mesh is destroyed with it.</summary>
    public sealed class Shard : MonoBehaviour
    {
        private float _born;
        private Vector3 _scale;

        private void OnEnable() => BarBottles.LiveGlass++;
        private void OnDisable() => BarBottles.LiveGlass--;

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

        private void OnDestroy()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Shard") Destroy(mf.sharedMesh);
        }
    }
}
