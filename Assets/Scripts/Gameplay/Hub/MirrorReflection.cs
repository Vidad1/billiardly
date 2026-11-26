using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// A real mirror: a second camera stands at the point symmetric to the player's eyes about the mirror plane
    /// and looks "through" the mirror circle (an oblique view frustum exactly around the circle). Its image is mapped onto the
    /// mirror disc — giving a reflection of the room and of the player (whose body is visible only in the mirror).
    /// The camera works only when the player is near and the mirror is in view.
    /// </summary>
    public sealed class MirrorReflection : MonoBehaviour
    {
        public const int SurfaceLayer = 29;   // the mirror disc itself (the mirror camera doesn't render it)
        public const int SelfLayer = 30;      // the player's body: visible only in the mirror

        private Camera _main;
        private Camera _mirrorCam;
        private RenderTexture _rt;
        private Vector3 _center, _normal, _right, _up;
        private float _radius;
        private Renderer _surface;

        /// <param name="center">Mirror center (slightly in front of the glass).</param>
        /// <param name="normal">Where the mirror faces (into the room).</param>
        public void Init(Camera main, Vector3 center, Vector3 normal, float radius, int hiddenLayers)
        {
            _main = main;
            _center = center;
            _normal = normal.normalized;
            _radius = radius;
            _up = Vector3.up;
            // the right axis is the mirror camera's (it is "behind" the mirror looking into the room, along normal)
            _right = Vector3.Cross(_up, _normal).normalized;

            _rt = MakeTexture();
            PocketHex.App.GraphicsQuality.Changed += OnGraphicsChanged;
            var go = new GameObject("MirrorCamera");
            go.transform.SetParent(transform, false);
            _mirrorCam = go.AddComponent<Camera>();
            _mirrorCam.targetTexture = _rt;
            _mirrorCam.cullingMask = ~((1 << SurfaceLayer) | hiddenLayers);
            _mirrorCam.clearFlags = CameraClearFlags.SolidColor;
            _mirrorCam.backgroundColor = RenderSettings.fogColor;
            _mirrorCam.enabled = false;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; // color grading happens on the main camera when it renders the mirror
            data.renderShadows = PocketHex.App.GraphicsQuality.MirrorShadows; // Low — the reflection is drawn without lamp shadows
            _mirrorData = data;

            // the mirror disc with UVs matching the mirror camera's frame
            var disc = new GameObject("MirrorSurface");
            disc.transform.SetParent(transform, false);
            disc.layer = SurfaceLayer;
            disc.AddComponent<MeshFilter>().sharedMesh = BuildDisc();
            _surface = disc.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "MirrorSurface" };
            mat.SetTexture("_BaseMap", _rt);
            _mat = mat;
            mat.SetColor("_BaseColor", new Color(0.93f, 0.96f, 1f)); // a slight cool tint of glass
            _surface.sharedMaterial = mat;
            _surface.shadowCastingMode = ShadowCastingMode.Off;
            _surface.receiveShadows = false;
            if (_main != null) _main.cullingMask |= 1 << SurfaceLayer;
        }

        private Material _mat;

        // graphics preset: the mirror texture size (Low — 256 and updated every other frame)
        private static RenderTexture MakeTexture()
        {
            int size = PocketHex.App.GraphicsQuality.MirrorResolution;
            return new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "MirrorRT", antiAliasing = 2, wrapMode = TextureWrapMode.Clamp };
        }

        private UnityEngine.Rendering.Universal.UniversalAdditionalCameraData _mirrorData;

        private void OnGraphicsChanged()
        {
            if (_mirrorData != null) _mirrorData.renderShadows = PocketHex.App.GraphicsQuality.MirrorShadows;
            if (_rt == null || _rt.width == PocketHex.App.GraphicsQuality.MirrorResolution) return;
            var old = _rt;
            _rt = MakeTexture();
            if (_mirrorCam != null) _mirrorCam.targetTexture = _rt;
            if (_mat != null) _mat.SetTexture("_BaseMap", _rt);
            old.Release();
        }

        /// <summary>A disc of "wedge" triangles; UV — the point's position in the mirror square as seen by the mirror camera.</summary>
        private Mesh BuildDisc()
        {
            const int seg = 48;
            var verts = new Vector3[seg + 1];
            var uvs = new Vector2[seg + 1];
            var tris = new int[seg * 3];
            verts[0] = _center;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < seg; i++)
            {
                float a = 2f * Mathf.PI * i / seg;
                var local = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * _radius;
                verts[i + 1] = _center + _right * local.x + _up * local.y;
                uvs[i + 1] = new Vector2(0.5f + local.x / (2f * _radius), 0.5f + local.y / (2f * _radius));
                tris[i * 3] = 0;
                tris[i * 3 + 1] = 1 + (i + 1) % seg;
                tris[i * 3 + 2] = 1 + i;
            }

            var mesh = new Mesh { name = "MirrorDisc", vertices = verts, uv = uvs, triangles = tris };
            // triangles must face the room
            if (Vector3.Dot(Vector3.Cross(verts[tris[1]] - verts[0], verts[tris[2]] - verts[0]), _normal) < 0f)
                for (int i = 0; i < tris.Length; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void LateUpdate()
        {
            if (_main == null || _mirrorCam == null) return;
            var eye = _main.transform.position;
            float side = Vector3.Dot(eye - _center, _normal);
            bool visible = side > 0.05f && (eye - _center).sqrMagnitude < 16f * 16f && _surface.isVisible; // the whole room
            if (!visible)
            {
                _mirrorCam.enabled = false;
                return;
            }

            // the eye reflected in the mirror plane
            var reflected = eye - 2f * side * _normal;
            _mirrorCam.transform.SetPositionAndRotation(reflected, Quaternion.LookRotation(_normal, _up));

            // oblique frustum through the square around the disc (Kooima): corners pa (bottom-left), pb (bottom-right), pc (top-left)
            var pa = _center - _right * _radius - _up * _radius;
            var pb = _center + _right * _radius - _up * _radius;
            var pc = _center - _right * _radius + _up * _radius;
            var vn = -_normal; // from the "screen" to the mirror camera's eye
            Vector3 va = pa - reflected, vb = pb - reflected, vc = pc - reflected;
            float d = -Vector3.Dot(va, vn);
            float near = Mathf.Max(0.01f, d), far = 30f;
            float l = Vector3.Dot(_right, va) * near / d;
            float r = Vector3.Dot(_right, vb) * near / d;
            float b = Vector3.Dot(_up, va) * near / d;
            float t = Vector3.Dot(_up, vc) * near / d;
            _mirrorCam.nearClipPlane = near;
            _mirrorCam.farClipPlane = far;
            _mirrorCam.projectionMatrix = Matrix4x4.Frustum(l, r, b, t, near, far);
            // Low graphics: the reflection is redrawn every other frame (the camera keeps its last picture in between)
            _mirrorCam.enabled = !PocketHex.App.GraphicsQuality.MirrorEveryOtherFrame || Time.frameCount % 2 == 0;
        }

        // ------------------------------------------------------------------ a crack (a bottle hit the mirror)

        /// <summary>The mirror in the room (one at a time).</summary>
        public static MirrorReflection Active { get; private set; }

        private void OnEnable() => Active = this;

        public const float CrackSeconds = 10f;
        private GameObject _crack;
        private float _crackUntil;
        private Material _crackMat;
        private MaterialPropertyBlock _crackBlock;

        /// <summary>A bottle broke at this point: if it is on the glass, the mirror cracks from there for 10 s (a new pattern each time).</summary>
        public static bool TryCrack(Vector3 at)
        {
            var m = Active;
            if (m == null) return false;
            var d = at - m._center;
            float along = Vector3.Dot(d, m._normal);
            var flat = d - m._normal * along;
            if (Mathf.Abs(along) > 0.12f || flat.magnitude > m._radius + 0.03f) return false;
            m.Crack(m._center + flat);
            return true;
        }

        private void Crack(Vector3 at)
        {
            if (_crack == null)
            {
                _crack = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _crack.name = "MirrorCrack";
                Destroy(_crack.GetComponent<Collider>());
                _crack.transform.SetParent(transform, false);
                _crack.layer = SurfaceLayer; // seen by the player, not by the mirror camera
                _crack.transform.SetPositionAndRotation(_center + _normal * 0.002f, Quaternion.LookRotation(-_normal, _up));
                _crack.transform.localScale = Vector3.one * (_radius * 2f);
                _crackMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "MirrorCrack" };
                _crackMat.SetFloat("_Surface", 1f);
                _crackMat.SetOverrideTag("RenderType", "Transparent");
                _crackMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _crackMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _crackMat.SetFloat("_ZWrite", 0f);
                _crackMat.SetFloat("_Cull", 0f);
                _crackMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _crackMat.renderQueue = (int)RenderQueue.Transparent;
                var r = _crack.GetComponent<MeshRenderer>();
                r.sharedMaterial = _crackMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                _crackBlock = new MaterialPropertyBlock();
            }

            var local = _crack.transform.InverseTransformPoint(at); // −0.5…0.5 across the quad
            var old = _crackMat.GetTexture("_BaseMap");
            _crackMat.SetTexture("_BaseMap", CrackTexture(new Vector2(local.x + 0.5f, local.y + 0.5f)));
            if (old != null) Destroy(old);
            _crack.SetActive(true);
            _crackUntil = Time.time + CrackSeconds;
        }

        private void Update()
        {
            if (_crack == null || !_crack.activeSelf) return;
            float left = _crackUntil - Time.time;
            _crackBlock.SetColor("_BaseColor", new Color(1f, 1f, 1f, Mathf.Clamp01(left / 1f))); // fades out over the last second
            _crack.GetComponent<MeshRenderer>().SetPropertyBlock(_crackBlock);
            if (left <= 0f) _crack.SetActive(false);
        }

        /// <summary>
        /// A crack pattern: jagged rays from the point of impact, a few broken rings around it, a white chip in the middle;
        /// nothing outside the round glass. Light lines on a clear background.
        /// </summary>
        private static Texture2D CrackTexture(Vector2 hit)
        {
            const int n = 256;
            var px = new Color32[n * n];
            void Dot(float x, float y, byte a)
            {
                int ix = Mathf.RoundToInt(x), iy = Mathf.RoundToInt(y);
                for (int oy = 0; oy <= 1; oy++)
                for (int ox = 0; ox <= 1; ox++)
                {
                    int X = ix + ox, Y = iy + oy;
                    if (X < 0 || Y < 0 || X >= n || Y >= n) continue;
                    float dx = X - n / 2f, dy = Y - n / 2f;
                    if (dx * dx + dy * dy > (n / 2f) * (n / 2f)) continue; // only on the glass
                    int i = Y * n + X;
                    if (px[i].a < a) px[i] = new Color32(235, 242, 248, a);
                }
            }

            void Line(Vector2 a, Vector2 b, byte alpha)
            {
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 1.5f) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    var p = Vector2.Lerp(a, b, i / (float)steps);
                    Dot(p.x, p.y, alpha);
                }
            }

            var c = hit * n;
            int rays = Random.Range(8, 14);
            float turn = Random.Range(0f, Mathf.PI * 2f);
            var ringPoints = new List<Vector2>[3];
            for (int k = 0; k < 3; k++) ringPoints[k] = new List<Vector2>();
            for (int r = 0; r < rays; r++)
            {
                float a = turn + r * Mathf.PI * 2f / rays + Random.Range(-0.25f, 0.25f);
                float length = Random.Range(0.35f, 0.9f) * n;
                var p = c;
                for (float dist = 0f; dist < length;)
                {
                    float seg = Random.Range(8f, 22f);
                    a += Random.Range(-0.35f, 0.35f);
                    var q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * seg;
                    Line(p, q, (byte)Mathf.Lerp(230, 90, dist / length));
                    for (int k = 0; k < 3; k++)
                        if (dist < (k + 1) * 26f && dist + seg >= (k + 1) * 26f) ringPoints[k].Add(q);
                    if (Random.value < 0.18f) // a small branch
                    {
                        float b = a + Random.Range(0.5f, 1.1f) * (Random.value < 0.5f ? -1f : 1f);
                        Line(q, q + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * Random.Range(6f, 18f), 120);
                    }

                    p = q;
                    dist += seg;
                }
            }

            // broken rings: join neighbouring rays at the same distance, skipping some
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < ringPoints[k].Count; i++)
                    if (Random.value < 0.7f) Line(ringPoints[k][i], ringPoints[k][(i + 1) % ringPoints[k].Count], (byte)(190 - k * 40));

            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
                if (x * x + y * y <= 16) Dot(c.x + x, c.y + y, 200); // the chip where it hit

            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "MirrorCrack" };
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (_crackMat != null)
            {
                var t = _crackMat.GetTexture("_BaseMap");
                if (t != null) Destroy(t);
                Destroy(_crackMat);
            }
            PocketHex.App.GraphicsQuality.Changed -= OnGraphicsChanged;
            if (_rt != null) _rt.Release();
        }
    }
}
