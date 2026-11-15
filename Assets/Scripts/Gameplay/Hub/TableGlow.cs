using System.Collections;
using PocketHex.Table;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Слабая жёлтая подсветка по контуру бильярдного стола (пока все в комнате) —
    /// подсказывает, куда идти, чтобы начать игру. Гаснет, когда начинается матч.
    /// Это светящиеся полосы на верхе деревянных бортов (между лузами, чтобы не висеть над вырезами)
    /// и несколько тёплых огоньков над бортами.
    /// </summary>
    public sealed class TableGlow : MonoBehaviour
    {
        private static readonly Color Warm = new Color(1f, 0.82f, 0.35f);

        // размеры модели стола (Table.fbx): верх бортов, ширина борта, края вырезов луз
        private const float RailTopY = 0.047f;      // верх бортов чуть выше 0.046
        private const float CushionDepth = 0.045f;   // резиновый борт от края сукна до дерева
        private const float CornerGap = 0.075f;      // вырез угловой лузы на длинном борту (от угла сукна)
        private const float CornerGapEnd = 0.07f;    // вырез угловой лузы на коротком борту
        private const float SideGap = 0.095f;        // половина выреза боковой лузы

        private Material _mat;
        private Light[] _lights;
        private float _alpha = 1f;

        public void Init(TableSettings spec)
        {
            float hl = spec.HalfLength, hw = spec.HalfWidth;
            float inner = CushionDepth + 0.012f;
            float band = spec.railWidth - CushionDepth - 0.022f;       // ширина полосы на дереве борта
            float midX = hl + inner + band / 2f, midZ = hw + inner + band / 2f;

            _mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "TableGlow" };
            _mat.SetFloat("_Surface", 1f);
            _mat.SetFloat("_Blend", 2f);
            _mat.SetOverrideTag("RenderType", "Transparent");
            _mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _mat.SetFloat("_DstBlend", (float)BlendMode.One);
            _mat.SetFloat("_ZWrite", 0f);
            _mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _mat.renderQueue = (int)RenderQueue.Transparent;
            _mat.SetTexture("_BaseMap", BandTexture());

            // длинные борта: по два отрезка (между угловой и боковой лузой), короткие — по одному
            float from = SideGap, to = hl - CornerGap;
            float len = to - from, cx = (from + to) / 2f;
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Strip(new Vector3(sx * cx, RailTopY, sz * midZ), len, band, 0f);
            foreach (float sx in new[] { -1f, 1f })
                Strip(new Vector3(sx * midX, RailTopY, 0f), (hw - CornerGapEnd) * 2f, band, 90f);

            // тёплые огоньки над бортами — подсвечивают дерево и край сукна
            var spots = new[]
            {
                new Vector3(cx, 0f, midZ), new Vector3(-cx, 0f, midZ),
                new Vector3(cx, 0f, -midZ), new Vector3(-cx, 0f, -midZ),
                new Vector3(midX, 0f, 0f), new Vector3(-midX, 0f, 0f),
            };
            _lights = new Light[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                var l = new GameObject("TableGlowLight").AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.transform.position = spots[i] + Vector3.up * 0.16f;
                l.type = LightType.Point;
                l.color = Warm;
                l.range = 0.7f;
                l.shadows = LightShadows.None;
                _lights[i] = l;
            }

            Apply();
        }

        private void Strip(Vector3 center, float length, float width, float yaw)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "TableGlowStrip";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(transform, false);
            quad.transform.SetPositionAndRotation(center, Quaternion.Euler(90f, yaw, 0f));
            quad.transform.localScale = new Vector3(length, width, 1f);
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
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
            _mat.SetColor("_BaseColor", new Color(Warm.r, Warm.g, Warm.b, 0.75f * _alpha * pulse));
            foreach (var l in _lights) l.intensity = 0.3f * _alpha * pulse;
        }

        /// <summary>Светящаяся полоса: ярче посередине, мягко гаснет к краям и к концам отрезка.</summary>
        private static Texture2D BandTexture()
        {
            const int w = 128, h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TableGlowBand" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = Mathf.Abs((y + 0.5f) / h - 0.5f) * 2f;           // 0 — середина, 1 — край
                float along = Mathf.Min((x + 0.5f) / w, 1f - (x + 0.5f) / w);   // 0 — конец отрезка
                float a = Mathf.Exp(-across * across * 3.5f) * Mathf.SmoothStep(0f, 1f, along / 0.06f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }

            tex.Apply();
            return tex;
        }
    }
}
