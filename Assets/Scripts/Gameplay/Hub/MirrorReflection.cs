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

        private void OnDestroy()
        {
            PocketHex.App.GraphicsQuality.Changed -= OnGraphicsChanged;
            if (_rt != null) _rt.Release();
        }
    }
}
