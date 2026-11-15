using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Слабая жёлтая подсветка снизу бильярдного стола по всему контуру (пока все в комнате) —
    /// подсказывает, куда идти, чтобы начать игру. Гаснет, когда начинается матч.
    /// Это светящаяся полоса на полу вдоль края стола и несколько тёплых огоньков под столешницей.
    /// </summary>
    public sealed class TableGlow : MonoBehaviour
    {
        private static readonly Color Warm = new Color(1f, 0.82f, 0.35f);

        private Material _mat;
        private Light[] _lights;
        private float _alpha = 1f;

        /// <param name="half">Половина размеров стола (по внешнему краю бортов), м.</param>
        public void Init(Vector2 half, float floorY)
        {
            const float pad = 0.45f;
            var size = new Vector2(half.x + pad, half.y + pad) * 2f;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "TableGlowFloor";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(transform, false);
            quad.transform.position = new Vector3(0f, floorY + 0.025f, 0f);
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            _mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "TableGlow" };
            _mat.SetFloat("_Surface", 1f);
            _mat.SetFloat("_Blend", 2f);
            _mat.SetOverrideTag("RenderType", "Transparent");
            _mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _mat.SetFloat("_DstBlend", (float)BlendMode.One);
            _mat.SetFloat("_ZWrite", 0f);
            _mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _mat.renderQueue = (int)RenderQueue.Transparent;
            _mat.SetTexture("_BaseMap", BandTexture(half, size));
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            // тёплые огоньки под краем столешницы
            var spots = new[]
            {
                new Vector3(half.x * 0.6f, 0f, half.y), new Vector3(-half.x * 0.6f, 0f, half.y),
                new Vector3(half.x * 0.6f, 0f, -half.y), new Vector3(-half.x * 0.6f, 0f, -half.y),
                new Vector3(half.x, 0f, 0f), new Vector3(-half.x, 0f, 0f),
            };
            _lights = new Light[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                var l = new GameObject("TableGlowLight").AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.transform.position = new Vector3(spots[i].x * 0.92f, floorY + 0.35f, spots[i].z * 0.85f);
                l.type = LightType.Point;
                l.color = Warm;
                l.range = 1.1f;
                l.shadows = LightShadows.None;
                _lights[i] = l;
            }

            Apply();
        }

        /// <summary>Погасить (начался матч).</summary>
        public void FadeOut() => StartCoroutine(Fade());

        private IEnumerator Fade()
        {
            while (_alpha > 0f)
            {
                _alpha = Mathf.MoveTowards(_alpha, 0f, Time.unscaledDeltaTime / 0.8f);
                Apply();
                yield return null;
            }

            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_alpha >= 1f) Apply(); // лёгкое «дыхание», пока светит
        }

        private void Apply()
        {
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 1.6f);
            _mat.SetColor("_BaseColor", new Color(Warm.r, Warm.g, Warm.b, 0.42f * _alpha * pulse));
            foreach (var l in _lights) l.intensity = 0.35f * _alpha * pulse;
        }

        /// <summary>Полоса света вдоль контура стола: ярче у края, мягко гаснет внутрь и наружу.</summary>
        private static Texture2D BandTexture(Vector2 half, Vector2 size)
        {
            const int w = 256, h = 160;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TableGlowBand" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(((x + 0.5f) / w - 0.5f) * size.x, ((y + 0.5f) / h - 0.5f) * size.y);
                // расстояние до прямоугольника стола (со скруглёнными углами)
                var q = new Vector2(Mathf.Abs(p.x) - (half.x - 0.1f), Mathf.Abs(p.y) - (half.y - 0.1f));
                float d = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - 0.1f;
                float a = d > 0f ? Mathf.Exp(-d / 0.16f) : Mathf.Exp(d / 0.22f) * 0.8f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }

            tex.Apply();
            return tex;
        }
    }
}
