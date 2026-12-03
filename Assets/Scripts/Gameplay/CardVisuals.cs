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

        private static Texture2D _ray;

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

        /// <summary>Double Points: golden rays radiating from the cue's shaft, slowly turning and pulsing.</summary>
        public static GameObject CueRays(Transform model, float back)
        {
            var root = new GameObject("GoldRays");
            root.transform.SetParent(model, false);
            root.layer = model.gameObject.layer;
            var mat = Transparent(new Color(1f, 0.8f, 0.25f, 0.7f), additive: true);
            mat.SetTexture("_BaseMap", RayTexture());
            var rng = new System.Random(3);
            const int count = 14;
            for (int i = 0; i < count; i++)
            {
                float z = Mathf.Lerp(back * 0.15f, back * 0.95f, (i + 0.5f) / count);
                float around = i * 137.5f; // spread evenly around the shaft
                float len = 0.12f + 0.12f * (float)rng.NextDouble();
                var pivot = new GameObject("Ray").transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = new Vector3(0f, 0f, z);
                pivot.localRotation = Quaternion.Euler(0f, 0f, around);
                // a quad lying across the shaft: its bottom edge at the shaft, pointing out (local +Y of the pivot)
                Part(PrimitiveType.Quad, pivot, new Vector3(0f, len * 0.5f + 0.01f, 0f), new Vector3(0.035f, len, 1f), mat, "RayA");
                Part(PrimitiveType.Quad, pivot, new Vector3(0f, len * 0.5f + 0.01f, 0f), new Vector3(0.035f, len, 1f), mat, "RayB",
                    Quaternion.Euler(0f, 90f, 0f));
            }

            root.AddComponent<RaysSpin>().Init(mat);
            return root;
        }

        private sealed class RaysSpin : MonoBehaviour
        {
            private Material _mat;
            public void Init(Material mat) => _mat = mat;

            private void Update()
            {
                transform.localRotation = Quaternion.Euler(0f, 0f, Time.time * 40f);
                float pulse = 0.55f + 0.3f * Mathf.Sin(Time.time * 5f);
                _mat.SetColor("_BaseColor", new Color(1.6f, 1.2f, 0.35f, pulse)); // HDR: bloom makes it shine
            }
        }
    }

    /// <summary>
    /// The cards on the head above a cue (what the others see on that player):
    ///  • Fog — a round cloud of fog around the head;
    ///  • Blind Aim — a blindfold over the eyes;
    ///  • Weak Arm — the head smoothly shrinks and stretches up;
    ///  • Shaky Hands — the head trembles;
    ///  • Steady Hands — sunglasses and a lit cigarette with a wisp of smoke, and none of the debuffs above show.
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
            _head.localScale = Vector3.Scale(_restScale, Vector3.Lerp(Vector3.one, new Vector3(0.62f, 0.98f, 0.62f), w));

            // Shaky Hands: a quick small tremble
            if (_shaky > 0f)
            {
                float t = Time.time * 22f;
                var jitter = new Vector3(Mathf.PerlinNoise(_seed, t) - 0.5f, Mathf.PerlinNoise(_seed + 7f, t) - 0.5f, Mathf.PerlinNoise(_seed + 13f, t) - 0.5f);
                _head.localPosition += jitter * (0.05f * _shaky);
                _head.localRotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(_seed + 21f, t) - 0.5f) * 14f * _shaky);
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
                for (int i = 0; i < 12; i++)
                {
                    float s = 0.16f + 0.05f * (i % 3);
                    _puffs.Add(CardVisuals.Part(PrimitiveType.Sphere, _cloud.transform, Vector3.zero, Vector3.one * s, _cloudMat, "Puff").transform);
                }
            }

            _cloud.SetActive(true);
            _cloud.transform.localPosition = _head.localPosition + Center;
            var c = _cloudMat.GetColor("_BaseColor");
            c.a = 0.4f * _fog;
            _cloudMat.SetColor("_BaseColor", c);
            float grow = Mathf.SmoothStep(0.3f, 1f, _fog);
            for (int i = 0; i < _puffs.Count; i++)
            {
                // a ring of puffs around the head, slowly turning, rising and sinking
                float a = i / (float)_puffs.Count * Mathf.PI * 2f + Time.time * 0.35f;
                float r = (0.24f + 0.04f * Mathf.Sin(Time.time * 0.9f + i)) * grow;
                float y = 0.09f * Mathf.Sin(Time.time * 0.7f + i * 1.7f) + (i % 2 == 0 ? 0.05f : -0.04f);
                _puffs[i].localPosition = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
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
                var cloth = CardVisuals.Lit(new Color(0.13f, 0.15f, 0.24f), 0.1f);
                // the band: a flat ring hugging the head at eye level
                var band = CardVisuals.Part(PrimitiveType.Cylinder, _blindfold.transform, Vector3.zero, Vector3.one, cloth, "Band");
                band.GetComponent<MeshFilter>().sharedMesh = Band();
                CardVisuals.Part(PrimitiveType.Sphere, _blindfold.transform, new Vector3(0f, 0f, -0.163f), new Vector3(0.05f, 0.045f, 0.035f), cloth, "Knot");
                CardVisuals.Part(PrimitiveType.Cube, _blindfold.transform, new Vector3(-0.02f, -0.045f, -0.172f), new Vector3(0.022f, 0.08f, 0.006f), cloth, "TailL",
                    Quaternion.Euler(-15f, 0f, -12f));
                CardVisuals.Part(PrimitiveType.Cube, _blindfold.transform, new Vector3(0.022f, -0.05f, -0.17f), new Vector3(0.022f, 0.09f, 0.006f), cloth, "TailR",
                    Quaternion.Euler(-12f, 0f, 14f));
            }

            _blindfold.SetActive(true);
            _blindfold.transform.localPosition = new Vector3(0f, 0.195f, 0.013f); // over the eyes
            float k = Mathf.SmoothStep(0f, 1f, _blind);
            _blindfold.transform.localScale = new Vector3(1f, k, 1f); // it opens out from a thin line
        }

        /// <summary>A ring (an open tube) around the head at eye level: an ellipse 0.18 × 0.165 m, 5.5 cm high.</summary>
        private static Mesh _band;

        private static Mesh Band()
        {
            if (_band != null) return _band;
            const int seg = 28;
            const float rx = 0.178f, rz = 0.162f, h = 0.036f;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Sin(a) * rx, 0f, Mathf.Cos(a) * rz);
                var normal = new Vector3(Mathf.Sin(a) / rx, 0f, Mathf.Cos(a) / rz).normalized;
                v.Add(p + Vector3.up * h);
                v.Add(p - Vector3.up * h);
                n.Add(normal);
                n.Add(normal);
                if (i == seg) break;
                int b = i * 2;
                tri.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 }); // facing out
            }

            _band = new Mesh { name = "BlindfoldBand" };
            _band.SetVertices(v);
            _band.SetNormals(n);
            _band.SetTriangles(tri, 0);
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
