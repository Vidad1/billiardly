using PocketHex.Audio;
using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Character (model Character.fbx): appearance from Appearance and simple code animation, without a skeleton.
    /// Model parts are separate objects pivoted at the joint: legs — at the hips, arms — at the shoulders, head — at the neck.
    ///  • Walk — walking speed (m/s): legs and arms swing, the body sways;
    ///  • Sit(seatHeight, legsAngle) — sitting: legs forward, the body lowers;
    ///  • HeadOnly — only the head with everything on it (for the head above the cue).
    /// </summary>
    public sealed class CharacterAvatar : MonoBehaviour
    {
        private const float HipHeight = 0.86f;

        private Transform _body, _legL, _legR, _armL, _armR, _head;
        private readonly Dictionary<string, GameObject> _parts = new Dictionary<string, GameObject>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private bool _ready;

        private float _phase;
        private float _speed;
        private bool _sitting;
        private float _sitLegs;
        private float _sitArms;
        private float _sitBlend;
        private Vector3 _bodyRest, _headRest;
        private float _seed;

        public Appearance Look { get; private set; } = new Appearance();
        public Transform Head => _head;

        /// <summary>Walking speed for the animation, m/s.</summary>
        public float Walk
        {
            get => _speed;
            set => _speed = Mathf.Max(0f, value);
        }

        public bool Sitting => _sitting;

        /// <summary>Swing the legs while sitting (amplitude in degrees): main menu — the character sits on the table rail.</summary>
        public float SeatedSwing { get; set; }

        private void Awake() => Setup();

        private void Setup()
        {
            if (_ready) return;
            _ready = true;
            _seed = Random.Range(0f, 10f);
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
                if (child != transform && !_parts.ContainsKey(child.name)) _parts[child.name] = child.gameObject;

            _body = Part("Body");
            _legL = Part("LegL");
            _legR = Part("LegR");
            _armL = Part("ArmL");
            _armR = Part("ArmR");
            _head = Part("Head");

            // Everything on the head moves with it.
            if (_head != null)
                foreach (var kv in _parts)
                    if (kv.Key == "Hair" || kv.Key.StartsWith("Brows_") || kv.Key.StartsWith("Mustache_") || kv.Key.StartsWith("Hat_"))
                        kv.Value.transform.SetParent(_head, true);

            _renderers.AddRange(GetComponentsInChildren<Renderer>(true));
            if (_body != null) _bodyRest = _body.localPosition;
            if (_head != null) _headRest = _head.localPosition;
        }

        private Transform Part(string n) => _parts.TryGetValue(n, out var go) ? go.transform : null;

        // ------------------------------------------------------------------ appearance

        public void Apply(Appearance look)
        {
            Setup();
            Look = look?.Clone() ?? new Appearance();

            var brows = Look.Item(CosmeticSlot.Brows);
            var mustache = Look.Item(CosmeticSlot.Mustache);
            var hat = Look.Item(CosmeticSlot.Hat);
            foreach (var kv in _parts)
            {
                string n = kv.Key;
                if (n.StartsWith("Brows_")) kv.Value.SetActive(n == brows.Model);
                else if (n.StartsWith("Mustache_")) kv.Value.SetActive(n == mustache.Model);
                else if (n.StartsWith("Hat_")) kv.Value.SetActive(n == hat.Model);
                else if (n == "Hair") kv.Value.SetActive(hat.Model == null || hat.Model == "Hat_Crown" || hat.Model == "Hat_Beret");
            }

            ApplyShapes(Look.Item(CosmeticSlot.HeadShape), Look.Item(CosmeticSlot.BodyShape));

            var skin = Look.Item(CosmeticSlot.Skin);
            var shirt = Look.Item(CosmeticSlot.Shirt);
            var hair = Look.Item(CosmeticSlot.HairColor);
            foreach (var r in _renderers)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string m = mats[i].name;
                    if (m.StartsWith("CH_Skin")) r.SetPropertyBlock(CosmeticLook.Block(skin), i);
                    else if (m.StartsWith("CH_Shirt")) r.SetPropertyBlock(CosmeticLook.Block(shirt), i);
                    else if (m.StartsWith("CH_Hair")) r.SetPropertyBlock(CosmeticLook.Block(hair), i);
                }
            }
        }

        private Vector3 _armLRest, _armRRest, _legLRest, _legRRest;
        private bool _shapeRest;

        /// <summary>Head shape (scale from the neck — the hat and face go with it) and figure (body width, arm thickness).</summary>
        private void ApplyShapes(CosmeticItem head, CosmeticItem body)
        {
            if (!_shapeRest)
            {
                _shapeRest = true;
                if (_armL != null) _armLRest = _armL.localPosition;
                if (_armR != null) _armRRest = _armR.localPosition;
                if (_legL != null) _legLRest = _legL.localPosition;
                if (_legR != null) _legRRest = _legR.localPosition;
            }

            var hs = head?.Shape;
            if (_head != null) _head.localScale = hs != null && hs.Length >= 3 ? new Vector3(hs[0], hs[1], hs[2]) : Vector3.one;

            var bs = body?.Shape;
            float width = bs != null && bs.Length >= 1 ? bs[0] : 1f;
            float arms = bs != null && bs.Length >= 2 ? bs[1] : 1f;
            if (_body != null) _body.localScale = new Vector3(width, 1f, width);
            // shoulders and hips move apart with the body, arms get thicker/thinner
            if (_armL != null) { _armL.localPosition = Scaled(_armLRest, width); _armL.localScale = new Vector3(arms, 1f, arms); }
            if (_armR != null) { _armR.localPosition = Scaled(_armRRest, width); _armR.localScale = new Vector3(arms, 1f, arms); }
            float hips = Mathf.Lerp(1f, width, 0.6f);
            if (_legL != null) { _legL.localPosition = Scaled(_legLRest, hips); _legL.localScale = new Vector3(hips, 1f, hips); }
            if (_legR != null) { _legR.localPosition = Scaled(_legRRest, hips); _legR.localScale = new Vector3(hips, 1f, hips); }
        }

        private static Vector3 Scaled(Vector3 rest, float width) => new Vector3(rest.x * width, rest.y, rest.z);

        /// <summary>Keep only the head (with hair, brows, mustache, hat) — for the head above the cue.</summary>
        public void HeadOnly()
        {
            Setup();
            foreach (var t in new[] { _body, _legL, _legR, _armL, _armR })
                if (t != null) t.gameObject.SetActive(false);
            foreach (var r in _renderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Position of the head center relative to the root (for attaching).</summary>
        public Vector3 HeadCenterLocal => (_head != null ? _head.localPosition : Vector3.up * 1.47f) + Vector3.up * 0.18f;

        public void SetLayer(int layer)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        public void SetShadows(bool cast, bool receive)
        {
            foreach (var r in _renderers)
            {
                r.shadowCastingMode = cast ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = receive;
            }
        }

        // ------------------------------------------------------------------ pose

        /// <summary>Sit down: legsAngle — how far the legs go forward (90 — chair, 45 — high stool).</summary>
        public void Sit(float legsAngle = 85f)
        {
            _sitting = true;
            _sitLegs = legsAngle;
            _sitArms = 25f;
        }

        public void Stand() => _sitting = false;

        private float _gestureUntil, _gestureStart;

        /// <summary>Bring the right hand to the mouth (eating a crab / drinking beer) for seconds seconds.</summary>
        public void HandToMouth(float seconds)
        {
            _gestureStart = Time.time;
            _gestureUntil = Time.time + seconds;
        }

        /// <summary>Where the mouth is (for the crab and the mug), world coordinates.</summary>
        public Vector3 MouthPosition => _head != null ? _head.TransformPoint(new Vector3(0f, 0.11f, 0.14f)) : transform.position + Vector3.up * 1.55f;

        /// <summary>How much to lower the root so the hips are on a seat of height seatTop (from the floor).</summary>
        public static float SitDrop(float seatTopAboveFloor) => HipHeight - seatTopAboveFloor - 0.04f;

        private void Update()
        {
            if (_legL == null) return;
            float dt = Time.deltaTime;
            _sitBlend = Mathf.MoveTowards(_sitBlend, _sitting ? 1f : 0f, dt * 3f);

            float walk = Mathf.Clamp01(_speed / 1.2f) * (1f - _sitBlend);
            float prevPhase = _phase;
            _phase += dt * (2f + 5.5f * Mathf.Clamp01(_speed / 1.2f));
            // step: every half period of the leg swing, while walking
            if (walk > 0.15f && Mathf.Floor(prevPhase / Mathf.PI) != Mathf.Floor(_phase / Mathf.PI))
                Sfx.Play(SoundId.Footstep, transform.position, Mathf.Lerp(0.55f, 1f, walk));
            float swing = Mathf.Sin(_phase) * 28f * walk;

            float legs = -_sitLegs * _sitBlend;
            // sitting — the legs swing forward and back in turn
            float dangle = Mathf.Sin(Time.time * 2.4f + _seed) * SeatedSwing * _sitBlend;
            _legL.localRotation = Quaternion.Euler(legs + swing + dangle, 0f, 0f);
            _legR.localRotation = Quaternion.Euler(legs - swing - dangle, 0f, 0f);

            float arms = -_sitArms * _sitBlend;
            float breathe = Mathf.Sin(Time.time * 1.7f + _seed) * 2f;
            // "to the mouth" gesture: the right hand rises and lowers
            float g = Time.time < _gestureUntil
                ? Mathf.Sin(Mathf.Clamp01((Time.time - _gestureStart) / Mathf.Max(0.01f, _gestureUntil - _gestureStart)) * Mathf.PI)
                : 0f;
            _armL.localRotation = Quaternion.Euler(arms - swing * 0.8f, 0f, -4f - breathe);
            _armR.localRotation = Quaternion.Euler(Mathf.Lerp(arms + swing * 0.8f, -125f, Mathf.Clamp01(g * 1.4f)), 0f, Mathf.Lerp(4f + breathe, -25f, g));

            // body sway while walking
            float bob = Mathf.Abs(Mathf.Sin(_phase)) * 0.025f * walk;
            if (_body != null) _body.localPosition = _bodyRest + Vector3.up * bob;
            if (_head != null)
            {
                _head.localPosition = _headRest + Vector3.up * bob;
                _head.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.6f + _seed * 0.7f) * 6f * (1f - walk), Mathf.Sin(_phase) * 3f * walk);
            }
        }
    }
}
