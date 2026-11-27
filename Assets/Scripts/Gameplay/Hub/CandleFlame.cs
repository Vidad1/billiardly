using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The lit candle on the dresser by the mirror: a wick, a two-layer flame (orange outside, light yellow core) that sways
    /// and flickers, and a small warm light whose brightness flickers with it. Created by RoomLighting.SetupScene (room, menu).
    /// </summary>
    public sealed class CandleFlame : MonoBehaviour
    {
        private const string ObjectName = "CandleFlame";

        private Transform _outer, _inner;
        private Light _light;
        private Material _outerMat, _innerMat;
        private float _seed;

        /// <summary>Light the candle if it isn't lit yet (the top of the candle in the room model: HubLayout.CandleTop).</summary>
        public static void Ensure()
        {
            if (GameObject.Find(ObjectName) != null) return;
            var go = new GameObject(ObjectName);
            go.transform.position = HubLayout.CandleTop;
            go.AddComponent<CandleFlame>();
        }

        private void Awake()
        {
            _seed = Random.value * 100f;
            var wick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wick.name = "Wick";
            Destroy(wick.GetComponent<Collider>());
            wick.transform.SetParent(transform, false);
            wick.transform.localPosition = new Vector3(0f, 0.006f, 0f);
            wick.transform.localScale = new Vector3(0.003f, 0.006f, 0.003f);
            var wr = wick.GetComponent<MeshRenderer>();
            wr.material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            wr.material.SetColor("_BaseColor", new Color(0.08f, 0.06f, 0.05f));
            wr.shadowCastingMode = ShadowCastingMode.Off;

            _outerMat = Glow(new Color(1f, 0.55f, 0.15f, 0.85f));
            _innerMat = Glow(new Color(1f, 0.93f, 0.65f, 1f));
            _outer = Drop("Flame", _outerMat, 0.016f, 0.042f);
            _inner = Drop("FlameCore", _innerMat, 0.008f, 0.022f);

            _light = new GameObject("CandleLight").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            _light.type = LightType.Point;
            _light.color = new Color(1f, 0.68f, 0.35f);
            _light.range = 1.4f;
            _light.intensity = 0.5f;
            _light.shadows = LightShadows.None;
        }

        private Transform Drop(string name, Material mat, float width, float height)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(width, height, width);
            go.transform.localPosition = new Vector3(0f, 0.012f + height * 0.45f, 0f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Unlit, additive-looking glow (brighter than the room, not lit by it).</summary>
        private static Material Glow(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "CandleGlow" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", c * new Color(1.6f, 1.6f, 1.6f, 1f)); // HDR — the bloom catches it
            return m;
        }

        /// <summary>0..1: a soft friendly glow — the flame and its light swell slowly (the tutorial points to the mirror with it).</summary>
        public static float Highlight;

        private void Update()
        {
            float t = Time.time + _seed;
            float flicker = Mathf.PerlinNoise(t * 7f, 0.3f);           // 0..1
            float sway = (Mathf.PerlinNoise(t * 2.3f, 5.1f) - 0.5f) * 14f; // degrees
            float stretch = 0.85f + 0.3f * flicker;
            float light = 0.38f + 0.25f * flicker;

            // Highlight: a slow, even breath instead of the flicker — it dims well below normal and swells a little above,
            // so it reads as "look here" without flashing. With Highlight at 0 the candle is exactly as usual.
            if (Highlight > 0f)
            {
                float breath = 0.5f + 0.5f * Mathf.Sin(Time.time * 2f);
                float calm = Mathf.Lerp(0.2f, 0.85f, breath);   // brightness: from a low ember to a soft glow
                light = Mathf.Lerp(light, calm, Highlight);
                stretch = Mathf.Lerp(stretch, Mathf.Lerp(0.75f, 1.05f, breath), Highlight);
                sway *= 1f - 0.7f * Highlight;                 // the flame stays almost still
            }

            _outer.localScale = new Vector3(0.016f, 0.042f * stretch, 0.016f);
            _outer.localRotation = Quaternion.Euler(sway, 0f, sway * 0.6f);
            _inner.localScale = new Vector3(0.008f, 0.022f * stretch, 0.008f);
            _inner.localRotation = _outer.localRotation;
            _light.intensity = light;
            _light.range = 1.4f;
        }
    }
}
