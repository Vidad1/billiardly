using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Настоящее зеркало: вторая камера стоит в точке, симметричной глазам игрока относительно плоскости зеркала,
    /// и смотрит «сквозь» круг зеркала (косая пирамида видимости ровно по кругу). Её картинка натягивается на диск
    /// зеркала — получается отражение комнаты и самого игрока (его тело видно только в зеркале).
    /// Камера работает, только когда игрок рядом и зеркало в кадре.
    /// </summary>
    public sealed class MirrorReflection : MonoBehaviour
    {
        public const int SurfaceLayer = 29;   // сам диск зеркала (зеркальная камера его не снимает)
        public const int SelfLayer = 30;      // тело игрока: видно только в зеркале

        private Camera _main;
        private Camera _mirrorCam;
        private RenderTexture _rt;
        private Vector3 _center, _normal, _right, _up;
        private float _radius;
        private Renderer _surface;

        /// <param name="center">Центр зеркала (чуть впереди стекла).</param>
        /// <param name="normal">Куда смотрит зеркало (в комнату).</param>
        public void Init(Camera main, Vector3 center, Vector3 normal, float radius, int hiddenLayers)
        {
            _main = main;
            _center = center;
            _normal = normal.normalized;
            _radius = radius;
            _up = Vector3.up;
            // правая ось — как у зеркальной камеры (она «за» зеркалом и смотрит в комнату, вдоль normal)
            _right = Vector3.Cross(_up, _normal).normalized;

            _rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "MirrorRT", antiAliasing = 2 };
            var go = new GameObject("MirrorCamera");
            go.transform.SetParent(transform, false);
            _mirrorCam = go.AddComponent<Camera>();
            _mirrorCam.targetTexture = _rt;
            _mirrorCam.cullingMask = ~((1 << SurfaceLayer) | hiddenLayers);
            _mirrorCam.clearFlags = CameraClearFlags.SolidColor;
            _mirrorCam.backgroundColor = RenderSettings.fogColor;
            _mirrorCam.enabled = false;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; // цветокоррекция будет у основной камеры, когда она снимет зеркало
            data.renderShadows = true;

            // диск зеркала с UV, совпадающими с кадром зеркальной камеры
            var disc = new GameObject("MirrorSurface");
            disc.transform.SetParent(transform, false);
            disc.layer = SurfaceLayer;
            disc.AddComponent<MeshFilter>().sharedMesh = BuildDisc();
            _surface = disc.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "MirrorSurface" };
            mat.SetTexture("_BaseMap", _rt);
            mat.SetColor("_BaseColor", new Color(0.93f, 0.96f, 1f)); // лёгкий холодный оттенок стекла
            _surface.sharedMaterial = mat;
            _surface.shadowCastingMode = ShadowCastingMode.Off;
            _surface.receiveShadows = false;
            if (_main != null) _main.cullingMask |= 1 << SurfaceLayer;
        }

        /// <summary>Диск из треугольников-«долек»; UV — положение точки в квадрате зеркала со стороны зеркальной камеры.</summary>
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
            // треугольники должны смотреть в комнату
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
            bool visible = side > 0.05f && (eye - _center).sqrMagnitude < 16f * 16f && _surface.isVisible; // вся комната
            if (!visible)
            {
                _mirrorCam.enabled = false;
                return;
            }

            // глаз, отражённый в плоскости зеркала
            var reflected = eye - 2f * side * _normal;
            _mirrorCam.transform.SetPositionAndRotation(reflected, Quaternion.LookRotation(_normal, _up));

            // косая пирамида через квадрат вокруг диска (Kooima): углы pa (низ-лево), pb (низ-право), pc (верх-лево)
            var pa = _center - _right * _radius - _up * _radius;
            var pb = _center + _right * _radius - _up * _radius;
            var pc = _center - _right * _radius + _up * _radius;
            var vn = -_normal; // от «экрана» к глазу зеркальной камеры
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
            _mirrorCam.enabled = true;
        }

        private void OnDestroy()
        {
            if (_rt != null) _rt.Release();
        }
    }
}
