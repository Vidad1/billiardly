using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// What the cards look like on the players: shared run-time materials (the shaders are kept for the build by
    /// Resources/RuntimeShaders), the golden rays of Double Points on a cue and <see cref="HeadCardFx"/> on the head above a cue.
    /// Everything is built from Unity's primitives — no assets to import.
    /// </summary>
    public static class CardVisuals
    {
        /// <summary>A see-through unlit material (alpha blended, or additive — a glow). Both sides are drawn.</summary>
        public static Material Transparent(Color color, bool additive)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = additive ? "FX_Glow" : "FX_Ghost" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", color);
            return m;
        }

        public static Material Lit(Color color, float smoothness = 0.2f)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FX_Lit" };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        /// <summary>Unlit: a bright (HDR) color glows with bloom.</summary>
        public static Material Unlit(Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "FX_Unlit" };
            m.SetColor("_BaseColor", color);
            return m;
        }

        /// <summary>A primitive without a collider and without shadows, parented in local space.</summary>
        public static GameObject Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat, string name, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (parent != null) go.layer = parent.gameObject.layer;
            return go;
        }

        private static Texture2D _ray, _glowTex;

        /// <summary>A glow strip: brightest along its middle line, fading out to both sides and softly at both ends.</summary>
        private static Texture2D GlowTexture()
        {
            if (_glowTex != null) return _glowTex;
            const int w = 32, h = 64;
            _glowTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FX_Glow" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                float ends = Mathf.SmoothStep(0f, 1f, Mathf.Min((y + 0.5f) / h, 1f - (y + 0.5f) / h) * 12f);
                _glowTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(across, 2.5f) * ends));
            }

            _glowTex.Apply();
            return _glowTex;
        }

        /// <summary>A soft streak: bright along the middle, fading to the sides and to the far end.</summary>
        private static Texture2D RayTexture()
        {
            if (_ray != null) return _ray;
            const int w = 16, h = 64;
            _ray = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FX_Ray" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                float along = 1f - (y + 0.5f) / h;
                float a = Mathf.Pow(across, 2f) * Mathf.Pow(along, 0.8f);
                _ray.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }

            _ray.Apply();
            return _ray;
        }

        /// <summary>Double Points: a golden glow along the whole cue — many short rays from the shaft, slowly turning and pulsing.</summary>
        public static GameObject CueRays(Transform model, float back)
        {
            var root = new GameObject("GoldRays");
            root.transform.SetParent(model, false);
            root.layer = model.gameObject.layer;
            var mat = Transparent(new Color(1f, 0.8f, 0.25f, 0.7f), additive: true);
            mat.SetTexture("_BaseMap", RayTexture());
            var rng = new System.Random(3);
            // a soft glow round the whole shaft: crossed strips along it, bright on the shaft and fading out to the sides
            var glow = Transparent(new Color(1f, 0.8f, 0.25f, 0.5f), additive: true);
            glow.SetTexture("_BaseMap", GlowTexture());
            for (int k = 0; k < 4; k++)
                Part(PrimitiveType.Quad, root.transform, new Vector3(0f, 0f, back * 0.5f), new Vector3(0.075f, back * 1.02f, 1f), glow, "Glow",
                    Quaternion.Euler(0f, 0f, k * 45f) * Quaternion.Euler(90f, 0f, 0f));
            const int count = 44;
            for (int i = 0; i < count; i++)
            {
                float z = Mathf.Lerp(back * 0.01f, back * 0.99f, (i + 0.5f) / count);
                float around = i * 137.5f; // spread evenly around the shaft
                float len = 0.02f + 0.02f * (float)rng.NextDouble();
                var pivot = new GameObject("Ray").transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = new Vector3(0f, 0f, z);
                pivot.localRotation = Quaternion.Euler(0f, 0f, around);
                // a quad lying across the shaft: its bottom edge at the shaft, pointing out (local +Y of the pivot)
                Part(PrimitiveType.Quad, pivot, new Vector3(0f, len * 0.5f + 0.006f, 0f), new Vector3(0.018f, len, 1f), mat, "RayA");
                Part(PrimitiveType.Quad, pivot, new Vector3(0f, len * 0.5f + 0.006f, 0f), new Vector3(0.018f, len, 1f), mat, "RayB",
                    Quaternion.Euler(0f, 90f, 0f));
            }

            root.AddComponent<RaysSpin>().Init(mat, glow);
            return root;
        }

        private sealed class RaysSpin : MonoBehaviour
        {
            private Material _mat, _glow;

            public void Init(Material mat, Material glow)
            {
                _mat = mat;
                _glow = glow;
            }

            private void Update()
            {
                transform.localRotation = Quaternion.Euler(0f, 0f, Time.time * 40f);
                float pulse = 0.6f + 0.2f * Mathf.Sin(Time.time * 4f);
                _mat.SetColor("_BaseColor", new Color(1.6f, 1.2f, 0.35f, pulse * 0.8f)); // HDR: bloom makes it shine
                _glow.SetColor("_BaseColor", new Color(1.3f, 0.95f, 0.3f, 0.35f + 0.15f * Mathf.Sin(Time.time * 4f)));
            }
        }
    }

    /// <summary>
    /// The cards on the head above a cue (what the others see on that player):
    ///  • Fog — the head inside a round cloud of fog;
    ///  • Blind Aim — a red cloth blindfold over the eyes, knotted at the back;
    ///  • Weak Arm — the head smoothly shrinks and stretches up;
    ///  • Shaky Hands — the head trembles;
    ///  • Steady Hands — a slightly bigger head in sunglasses with a lit cigarette and a wisp of smoke; none of the debuffs above show.
    /// Every effect fades in and out. Head local space: forward +Z, the head's center at (0, 0.18, 0.013), radius ≈ 0.17.
    /// </summary>
    public sealed class HeadCardFx : MonoBehaviour
    {
        private Transform _head;
        private Vector3 _restPos, _restScale;
        private float _seed;

        private float _fog, _blind, _weak, _shaky, _steady;           // 0..1, how far each effect is in
        private bool _wantFog, _wantBlind, _wantWeak, _wantShaky, _wantSteady;

        private GameObject _cloud, _blindfold, _glasses, _cigarette;
        private Material _cloudMat, _emberMat;
        private readonly List<Transform> _puffs = new List<Transform>();
        private Transform _tip;
        private readonly List<(Transform t, Material m, float born)> _smoke = new List<(Transform, Material, float)>();
        private float _nextSmoke;

        private static readonly Vector3 Center = new Vector3(0f, 0.18f, 0.013f);

        public void Init(Transform head)
        {
            _head = head;
            _headRenderer = head.GetComponent<Renderer>();
            _restPos = head.localPosition;
            _restScale = head.localScale; // the head shape chosen at the mirror
            _seed = Random.Range(0f, 100f);
        }

        /// <summary>The effects now on this player.</summary>
        public void Set(IEnumerable<CardId> cards)
        {
            _wantFog = _wantBlind = _wantWeak = _wantShaky = _wantSteady = false;
            foreach (var c in cards)
                switch (c)
                {
                    case CardId.Fog: _wantFog = true; break;
                    case CardId.BlindAim: _wantBlind = true; break;
                    case CardId.WeakArm: _wantWeak = true; break;
                    case CardId.ShakyHands: _wantShaky = true; break;
                    case CardId.SteadyHands: _wantSteady = true; break;
                }
        }

        private void LateUpdate()
        {
            if (_head == null) return;
            float dt = Time.deltaTime, step = dt * 2f;
            bool calm = _wantSteady; // Steady Hands: no debuff shows on this head
            _steady = Mathf.MoveTowards(_steady, _wantSteady ? 1f : 0f, step);
            _fog = Mathf.MoveTowards(_fog, _wantFog && !calm ? 1f : 0f, step);
            _blind = Mathf.MoveTowards(_blind, _wantBlind && !calm ? 1f : 0f, step * 1.5f);
            _weak = Mathf.MoveTowards(_weak, _wantWeak && !calm ? 1f : 0f, dt * 0.8f); // slowly
            _shaky = Mathf.MoveTowards(_shaky, _wantShaky && !calm ? 1f : 0f, step);

            // the avatar sets the head's pose in its Update (a slight sway); the cards go on top of it here, in LateUpdate
            // Weak Arm: smaller and longer (the neck stays where it is)
            float w = Mathf.SmoothStep(0f, 1f, _weak);
            float proud = 1f + 0.12f * Mathf.SmoothStep(0f, 1f, _steady); // Steady Hands: a bigger head
            _head.localScale = Vector3.Scale(_restScale, Vector3.Lerp(Vector3.one, new Vector3(0.62f, 0.98f, 0.62f), w)) * proud;

            // Shaky Hands: a small tremble
            if (_shaky > 0f)
            {
                float t = Time.time * 11f;
                var jitter = new Vector3(Mathf.PerlinNoise(_seed, t) - 0.5f, Mathf.PerlinNoise(_seed + 7f, t) - 0.5f, Mathf.PerlinNoise(_seed + 13f, t) - 0.5f);
                _head.localPosition += jitter * (0.04f * _shaky);
                _head.localRotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(_seed + 21f, t) - 0.5f) * 11f * _shaky);
            }

            // the head is hidden (with its cue, or the camera is right at it): so is everything on it
            _shown = _headRenderer == null || _headRenderer.enabled;
            UpdateFog();
            UpdateBlindfold();
            UpdateSteady(dt);
        }

        private Renderer _headRenderer;
        private bool _shown = true;

        // ------------------------------------------------------------------ Fog

        private const int Puffs = 26;

        private void UpdateFog()
        {
            if (_fog <= 0f || !_shown)
            {
                if (_cloud != null) _cloud.SetActive(false);
                return;
            }

            if (_cloud == null)
            {
                _cloud = new GameObject("FogCloud");
                _cloud.transform.SetParent(transform, false); // the root: the cloud doesn't shrink with Weak Arm
                _cloud.layer = gameObject.layer;
                _cloudMat = CardVisuals.Transparent(new Color(0.9f, 0.91f, 0.94f, 0f), additive: false);
                for (int i = 0; i < Puffs; i++)
                {
                    float s = 0.17f + 0.04f * (i % 3);
                    _puffs.Add(CardVisuals.Part(PrimitiveType.Sphere, _cloud.transform, Vector3.zero, Vector3.one * s, _cloudMat, "Puff").transform);
                }
            }

            _cloud.SetActive(true);
            _cloud.transform.localPosition = _head.localPosition + Center;
            var c = _cloudMat.GetColor("_BaseColor");
            c.a = 0.3f * _fog;
            _cloudMat.SetColor("_BaseColor", c);
            float grow = Mathf.SmoothStep(0.3f, 1f, _fog);
            for (int i = 0; i < _puffs.Count; i++)
            {
                // puffs spread evenly over a ball around the head (a Fibonacci sphere, a little flattened), slowly turning and breathing
                float y = 1f - 2f * (i + 0.5f) / _puffs.Count;
                float ring = Mathf.Sqrt(1f - y * y);
                float a = i * 2.39996f + Time.time * 0.3f;
                float r = (0.21f + 0.03f * Mathf.Sin(Time.time * 0.9f + i)) * grow;
                _puffs[i].localPosition = new Vector3(Mathf.Cos(a) * ring * r, y * r * 0.85f, Mathf.Sin(a) * ring * r);
            }
        }

        // ------------------------------------------------------------------ Blind Aim

        private void UpdateBlindfold()
        {
            if (_blind <= 0f || !_shown)
            {
                if (_blindfold != null) _blindfold.SetActive(false);
                return;
            }

            if (_blindfold == null)
            {
                _blindfold = new GameObject("Blindfold");
                _blindfold.transform.SetParent(_head, false);
                _blindfold.layer = gameObject.layer;
                var cloth = CardVisuals.Lit(new Color(0.72f, 0.06f, 0.07f), 0.25f);
                // the cloth: wide over the eyes, narrowing to a band at the back of the head
                var band = CardVisuals.Part(PrimitiveType.Cylinder, _blindfold.transform, Vector3.zero, Vector3.one, cloth, "Band");
                band.GetComponent<MeshFilter>().sharedMesh = Band();
                // the knot at the back and its two loose ends hanging down
                CardVisuals.Part(PrimitiveType.Sphere, _blindfold.transform, new Vector3(0f, 0f, -0.166f), new Vector3(0.042f, 0.036f, 0.03f), cloth, "Knot");
                CardVisuals.Part(PrimitiveType.Cube, _blindfold.transform, new Vector3(-0.022f, -0.06f, -0.178f), new Vector3(0.03f, 0.11f, 0.005f), cloth, "TailL",
                    Quaternion.Euler(-18f, 0f, -14f));
                CardVisuals.Part(PrimitiveType.Cube, _blindfold.transform, new Vector3(0.024f, -0.068f, -0.176f), new Vector3(0.03f, 0.125f, 0.005f), cloth, "TailR",
                    Quaternion.Euler(-14f, 0f, 16f));
            }

            _blindfold.SetActive(true);
            _blindfold.transform.localPosition = new Vector3(0f, 0.195f, 0.013f); // over the eyes
            float k = Mathf.SmoothStep(0f, 1f, _blind);
            _blindfold.transform.localScale = new Vector3(1f, k, 1f); // it opens out from a thin line
        }

        /// <summary>
        /// The blindfold's cloth around the head at eye level (an ellipse 0.18 × 0.16 m): about 10 cm high over the eyes,
        /// a 3 cm band at the back; three rows of points, the middle one a little out, so the cloth looks padded and soft.
        /// </summary>
        private static Mesh _band;

        private static Mesh Band()
        {
            if (_band != null) return _band;
            const int seg = 36;
            const float rx = 0.178f, rz = 0.162f;
            var v = new List<Vector3>();
            var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float front = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a)), 1.6f); // 1 in front of the eyes, 0 at the sides and back
                float h = Mathf.Lerp(0.016f, 0.05f, front);
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var p = new Vector3(dir.x * rx, 0f, dir.z * rz);
                var outward = new Vector3(dir.x / rx, 0f, dir.z / rz).normalized;
                v.Add(p + outward * 0.001f + Vector3.up * h);
                v.Add(p + outward * (0.004f + 0.008f * front));
                v.Add(p + outward * 0.001f - Vector3.up * h * 0.9f);
                if (i == seg) break;
                int b = i * 3;
                for (int r = 0; r < 2; r++)
                    tri.AddRange(new[] { b + r, b + r + 1, b + r + 3, b + r + 1, b + r + 4, b + r + 3 }); // facing out
            }

            _band = new Mesh { name = "BlindfoldBand" };
            _band.SetVertices(v);
            _band.SetTriangles(tri, 0);
            _band.RecalculateNormals();
            _band.RecalculateBounds();
            return _band;
        }

        // ------------------------------------------------------------------ Steady Hands

        private void UpdateSteady(float dt)
        {
            bool on = _steady > 0f;
            if (on && _glasses == null) BuildSteady();
            if (_glasses != null)
            {
                _glasses.SetActive(on && _shown);
                _cigarette.SetActive(on && _shown);
                float k = Mathf.SmoothStep(0f, 1f, _steady);
                _glasses.transform.localScale = Vector3.one * k;
                _cigarette.transform.localScale = Vector3.one * k;
            }

            // the ember breathes (brighter on a puff) and the smoke rises from it
            if (on)
            {
                float glow = 0.75f + 0.25f * Mathf.Sin(Time.time * 1.3f + _seed) + 0.15f * Mathf.PerlinNoise(_seed, Time.time * 6f);
                _emberMat.SetColor("_BaseColor", new Color(3.2f, 0.55f, 0.12f) * glow);
                if (Time.time >= _nextSmoke && _steady > 0.9f && _shown)
                {
                    _nextSmoke = Time.time + 0.22f;
                    var m = CardVisuals.Transparent(new Color(0.62f, 0.66f, 0.74f, 0f), additive: false);
                    var puff = CardVisuals.Part(PrimitiveType.Sphere, null, _tip.position, Vector3.one * 0.012f, m, "Smoke");
                    puff.transform.position = _tip.position;
                    _smoke.Add((puff.transform, m, Time.time));
                }
            }

            for (int i = _smoke.Count - 1; i >= 0; i--)
            {
                var (t, m, born) = _smoke[i];
                float age = (Time.time - born) / SmokeLife;
                if (age >= 1f || t == null)
                {
                    if (t != null) Destroy(t.gameObject);
                    Destroy(m);
                    _smoke.RemoveAt(i);
                    continue;
                }

                // a thin wisp: rises, drifts, swells and fades (bluish at the tip, grey higher up)
                t.position += new Vector3(Mathf.Sin(born * 9f + Time.time * 2f) * 0.02f, 0.11f, Mathf.Cos(born * 7f) * 0.012f) * dt;
                t.localScale = Vector3.one * Mathf.Lerp(0.01f, 0.035f, age);
                var c = Color.Lerp(new Color(0.6f, 0.66f, 0.78f), new Color(0.72f, 0.72f, 0.72f), age);
                c.a = 0.45f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, age * 1.4f)) * (1f - age);
                m.SetColor("_BaseColor", c);
            }
        }

        private const float SmokeLife = 1.6f;

        private void OnDestroy()
        {
            foreach (var (t, m, _) in _smoke)
            {
                if (t != null) Destroy(t.gameObject);
                Destroy(m);
            }
        }

        private void BuildSteady()
        {
            // sunglasses: two dark round lenses, a bridge and the arms back to the ears
            _glasses = new GameObject("Sunglasses");
            _glasses.transform.SetParent(_head, false);
            _glasses.layer = gameObject.layer;
            _glasses.transform.localPosition = new Vector3(0f, 0.203f, 0.013f);
            var lens = CardVisuals.Lit(new Color(0.05f, 0.05f, 0.07f), 0.9f);
            var frame = CardVisuals.Lit(new Color(0.1f, 0.08f, 0.07f), 0.5f);
            var face = Quaternion.Euler(90f, 0f, 0f); // a cylinder's axis turned to face forward
            CardVisuals.Part(PrimitiveType.Cylinder, _glasses.transform, new Vector3(-0.064f, 0f, 0.168f), new Vector3(0.092f, 0.008f, 0.078f), lens, "LensL", face);
            CardVisuals.Part(PrimitiveType.Cylinder, _glasses.transform, new Vector3(0.064f, 0f, 0.168f), new Vector3(0.092f, 0.008f, 0.078f), lens, "LensR", face);
            CardVisuals.Part(PrimitiveType.Cube, _glasses.transform, new Vector3(0f, 0.01f, 0.172f), new Vector3(0.05f, 0.01f, 0.01f), frame, "Bridge");
            // hinges from the lenses to the sides of the head, the arms along the sides back to the ears
            CardVisuals.Part(PrimitiveType.Cube, _glasses.transform, new Vector3(-0.132f, 0.005f, 0.163f), new Vector3(0.07f, 0.01f, 0.01f), frame, "HingeL");
            CardVisuals.Part(PrimitiveType.Cube, _glasses.transform, new Vector3(0.132f, 0.005f, 0.163f), new Vector3(0.07f, 0.01f, 0.01f), frame, "HingeR");
            CardVisuals.Part(PrimitiveType.Cube, _glasses.transform, new Vector3(-0.168f, 0.005f, 0.08f), new Vector3(0.008f, 0.01f, 0.17f), frame, "ArmL");
            CardVisuals.Part(PrimitiveType.Cube, _glasses.transform, new Vector3(0.168f, 0.005f, 0.08f), new Vector3(0.008f, 0.01f, 0.17f), frame, "ArmR");

            // the cigarette: from the corner of the mouth, slightly down and to the side; filter, paper, grey ash rim, a red ember
            _cigarette = new GameObject("Cigarette");
            _cigarette.transform.SetParent(_head, false);
            _cigarette.layer = gameObject.layer;
            _cigarette.transform.localPosition = new Vector3(0.045f, 0.105f, 0.155f);
            _cigarette.transform.localRotation = Quaternion.Euler(12f, 20f, 0f); // along +Z: forward, a bit down and out
            var along = Quaternion.Euler(90f, 0f, 0f);
            CardVisuals.Part(PrimitiveType.Cylinder, _cigarette.transform, new Vector3(0f, 0f, 0.012f), new Vector3(0.016f, 0.012f, 0.016f),
                CardVisuals.Lit(new Color(0.85f, 0.55f, 0.28f), 0.2f), "Filter", along);
            CardVisuals.Part(PrimitiveType.Cylinder, _cigarette.transform, new Vector3(0f, 0f, 0.05f), new Vector3(0.0155f, 0.026f, 0.0155f),
                CardVisuals.Lit(new Color(0.96f, 0.95f, 0.92f), 0.2f), "Paper", along);
            CardVisuals.Part(PrimitiveType.Cylinder, _cigarette.transform, new Vector3(0f, 0f, 0.0795f), new Vector3(0.0158f, 0.0035f, 0.0158f),
                CardVisuals.Lit(new Color(0.55f, 0.54f, 0.52f), 0.05f), "Ash", along);
            _emberMat = CardVisuals.Unlit(new Color(3f, 0.5f, 0.1f));
            var ember = CardVisuals.Part(PrimitiveType.Sphere, _cigarette.transform, new Vector3(0f, 0f, 0.083f), new Vector3(0.0135f, 0.0135f, 0.008f), _emberMat, "Ember");
            _tip = ember.transform;
        }
    }
}
