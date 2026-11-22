using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Visible effects at the pockets (added to GameManager):
    ///  • a brick wall in front of a pocket (Brick Wall) and a semi-transparent "try-on" while choosing the pocket;
    ///  • purple light from the pockets (Magnet Pockets): a flash as a column of light when played, then a soft flicker until the turn ends.
    /// Collisions with the wall are computed by TablePhysics — this is only the picture.
    /// </summary>
    public sealed class PocketFx : MonoBehaviour
    {
        private static readonly Color Purple = new Color(0.68f, 0.32f, 1f);
        private const float WallHeight = 0.075f;

        private TablePhysics _table;
        private readonly GameObject[] _walls = new GameObject[6];
        private GameObject _preview;
        private int _previewPocket = -1;
        private Material _brickMat, _previewMat, _beamMat;

        private Light[] _lights;
        private Transform[] _beams;
        private Material[] _beamMats;
        private Transform[] _discs;
        private Material _discMat;
        private bool _magnetOn;
        private float _magnetTime;
        private float _magnetFade; // 0..1 overall brightness

        public void Init(TablePhysics table)
        {
            _table = table;
            _brickMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FX_Brick" };
            _brickMat.SetTexture("_BaseMap", BrickTexture());
            _brickMat.SetFloat("_Smoothness", 0.1f);
            // wall projection: semi-transparent bricks and a glowing orange column around them — pulsing, visible from afar
            _previewMat = Transparent(new Color(1f, 0.72f, 0.45f, 0.8f), additive: false);
            _previewMat.SetTexture("_BaseMap", _brickMat.GetTexture("_BaseMap"));
            _previewGlowMat = Transparent(new Color(1f, 0.55f, 0.15f, 0.35f), additive: true);
        }

        private Material _previewGlowMat;
        private GameObject _previewGlow;

        // ------------------------------------------------------------------ walls

        public void SetWalls(int mask)
        {
            for (int i = 0; i < 6; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                if (on && _walls[i] == null) _walls[i] = CreateWall(i, _brickMat, "BrickWall_" + i);
                if (_walls[i] != null) _walls[i].SetActive(on);
            }
        }

        /// <summary>Show a semi-transparent wall at the pocket (−1 — hide): while the player chooses a pocket.</summary>
        public void Preview(int pocket)
        {
            if (pocket == _previewPocket) return;
            _previewPocket = pocket;
            if (_preview != null) Destroy(_preview);
            if (_previewGlow != null) Destroy(_previewGlow);
            if (pocket < 0) return;
            _preview = CreateWall(pocket, _previewMat, "BrickWall_Preview");
            // a glowing "shell" slightly bigger and taller than the wall
            _previewGlow = CreateWall(pocket, _previewGlowMat, "BrickWall_PreviewGlow");
            var sc = _previewGlow.transform.localScale;
            _previewGlow.transform.localScale = new Vector3(sc.x + 0.03f, sc.y * 2.2f, sc.z * 3f);
            _previewGlow.transform.position += Vector3.up * (sc.y * 0.6f);
        }

        /// <summary>Pulse of the wall projection (while the player chooses a pocket).</summary>
        private void PulsePreview()
        {
            if (_preview == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            _previewMat.SetColor("_BaseColor", new Color(1f, 0.72f, 0.45f, Mathf.Lerp(0.6f, 0.95f, pulse)));
            _previewGlowMat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f, Mathf.Lerp(0.18f, 0.5f, pulse)));
        }

        private GameObject CreateWall(int pocket, Material material, string name)
        {
            var spec = _table.Table;
            var (center, along, width) = TablePhysics.WallGeometry(spec, pocket);
            float length = width - 0.006f; // exactly between the jaws, without going into the cushions
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>()); // collisions are in TablePhysics
            go.transform.SetParent(transform, false);
            go.transform.position = _table.ToWorld(center, WallHeight / 2f);
            go.transform.rotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
            go.transform.localScale = new Vector3(length, WallHeight, TablePhysics.WallThickness);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = material == _brickMat ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (material == _brickMat)
            {
                var block = new MaterialPropertyBlock();
                block.SetVector("_BaseMap_ST", new Vector4(length / 0.15f, 1f, 0f, 0f)); // the bricks don't stretch
                r.SetPropertyBlock(block);
            }

            return go;
        }

        // ------------------------------------------------------------------ magnet light

        public void SetMagnet(bool on)
        {
            if (on && !_magnetOn) _magnetTime = 0f; // a new flash
            _magnetOn = on;
            if (on && _lights == null) CreateMagnetFx();
        }

        private void CreateMagnetFx()
        {
            var pockets = TableColliders.PocketCenters(_table.Table);
            var mouths = TableColliders.PocketMouths(_table.Table);
            _lights = new Light[pockets.Length];
            _beams = new Transform[pockets.Length];
            _beamMats = new Material[pockets.Length];
            _discs = new Transform[pockets.Length];
            _discMat = Transparent(new Color(Purple.r, Purple.g, Purple.b, 0f), additive: true);
            _discMat.SetTexture("_BaseMap", RadiusTexture());
            for (int i = 0; i < pockets.Length; i++)
            {
                // pull zone: a circle of radius MagnetRadius around the pocket mouth, lying on the cloth (not visible under the cushions)
                var disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
                disc.name = "MagnetRadius_" + i;
                Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(transform, false);
                disc.transform.position = _table.ToWorld(mouths[i].Target, 0.002f);
                disc.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var dr = disc.GetComponent<MeshRenderer>();
                dr.sharedMaterial = _discMat;
                dr.shadowCastingMode = ShadowCastingMode.Off;
                _discs[i] = disc.transform;

                var light = new GameObject("MagnetLight_" + i).AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.transform.position = _table.ToWorld(pockets[i], 0.05f);
                light.type = LightType.Point;
                light.color = Purple;
                light.range = 0.45f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                _lights[i] = light;

                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "MagnetBeam_" + i;
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(transform, false);
                _beamMats[i] = Transparent(new Color(Purple.r, Purple.g, Purple.b, 0f), additive: true);
                var r = beam.GetComponent<MeshRenderer>();
                r.sharedMaterial = _beamMats[i];
                r.shadowCastingMode = ShadowCastingMode.Off;
                _beams[i] = beam.transform;
                _beams[i].position = _table.ToWorld(pockets[i], 0f);
            }
        }

        private void Update()
        {
            PulsePreview();
            if (_lights == null) return;
            _magnetTime += Time.deltaTime;
            _magnetFade = Mathf.MoveTowards(_magnetFade, _magnetOn ? 1f : 0f, Time.deltaTime * (_magnetOn ? 4f : 1.5f));

            // flash: the light and the column grow and fall quickly, then the pockets flicker softly
            float burst = _magnetOn ? Mathf.Exp(-_magnetTime * 2.2f) : 0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_magnetTime / 0.35f));
            float radius = _table.Table.pocketRadius * 1.15f;
            for (int i = 0; i < _lights.Length; i++)
            {
                _lights[i].intensity = _magnetFade * (1.2f + 0.6f * pulse + 7f * burst);
                float height = Mathf.Lerp(0.03f, 0.4f, rise) * (0.3f + 0.7f * Mathf.Max(burst, 0.12f));
                _beams[i].localScale = new Vector3(radius * 2f, height / 2f, radius * 2f);
                var p = _beams[i].position;
                _beams[i].position = new Vector3(p.x, _table.transform.position.y + height / 2f, p.z);
                _beamMats[i].SetColor("_BaseColor", new Color(Purple.r, Purple.g, Purple.b, _magnetFade * (0.08f + 0.05f * pulse + 0.5f * burst)));
                _beams[i].gameObject.SetActive(_magnetFade > 0.01f);

                float size = _table.MagnetRadius * 2f * Mathf.Lerp(0.6f, 1f, rise);
                _discs[i].localScale = new Vector3(size, size, 1f);
                _discs[i].gameObject.SetActive(_magnetFade > 0.01f);
            }

            _discMat.SetColor("_BaseColor", new Color(Purple.r, Purple.g, Purple.b, _magnetFade * (0.55f + 0.25f * pulse + 0.4f * burst)));
        }

        /// <summary>The magnet zone circle: a bright rim at the edge and a light fill inside.</summary>
        private static Texture2D RadiusTexture()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude;
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.93f) / 0.035f, 2f));
                float fill = r < 1f ? 0.22f * (1f - r * 0.6f) : 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(rim + fill)));
            }

            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ materials

        /// <summary>Transparent URP Unlit material (additive — glowing).</summary>
        private static Material Transparent(Color color, bool additive)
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

        /// <summary>Masonry texture: two rows of offset bricks, light mortar.</summary>
        private static Texture2D BrickTexture()
        {
            const int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var mortar = new Color(0.86f, 0.8f, 0.7f);
            var rng = new System.Random(5);
            var shades = new Color[8];
            for (int i = 0; i < shades.Length; i++)
                shades[i] = Color.Lerp(new Color(0.72f, 0.3f, 0.2f), new Color(0.85f, 0.45f, 0.3f), (float)rng.NextDouble());
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int row = y / 16;
                int xs = (x + (row % 2) * 16) % w;
                bool gap = y % 16 < 2 || xs % 32 < 2;
                tex.SetPixel(x, y, gap ? mortar : shades[(row * 2 + xs / 32) % shades.Length]);
            }

            tex.Apply();
            return tex;
        }
    }
}
