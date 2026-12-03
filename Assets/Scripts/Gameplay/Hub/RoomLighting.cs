using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Room lighting under the ceiling: three spotlights under the pool lamp shades, pendant lamps
    /// (dining table, bar, roulette) and warm lanterns on the back wall. The points match the lamps in the model
    /// (Art/Blender/scripts/build_room.py: POOL_LAMP_Z, PENDANTS, wall_lamp).
    /// The ceiling (RoomCeiling) and the lamp above the table (PoolLamp) are on the Overhead layer: the table top-view camera doesn't draw them.
    /// </summary>
    public static class RoomLighting
    {
        public const string RootName = "RoomLights";

        /// <summary>Layer of the ceiling and the lamp above the table (the table camera hides it when it rises above the lamp).</summary>
        public const int OverheadLayer = 28;

        private static readonly Color Warm = new Color(1f, 0.86f, 0.64f);
        private static readonly Color Lantern = new Color(1f, 0.78f, 0.48f);

        private const float PendantAngle = 140f;
        private const float BarLampIn = 0.8f;                                    // two lamps over the bar, this far in from its ends (BAR_LAMP_IN)
        private const float BulbAboveRim = 0.07f;                                // the bulb's middle above the shade's rim
        private const float ShadeRim = 0.17f;
        private const float PoolShadeRim = 0.22f;                                // just inside a pool lamp shade's rim (r = 0.24)                                    // radius just inside the pendant shade's rim (r = 0.19)
        private const float ConeLength = 1.25f;                                 // the visible beam's length below the rim, m
        private const float PoolLampZ = 1.15f;                                   // bottom of the shades (Blender z)
        private static readonly Vector3[] Pendants =
        {
            new Vector3(HubLayout.DiningX, HubLayout.DiningY, 1.2f),
            new Vector3(HubLayout.HalfX - 1.25f, HubLayout.BarY0 + BarLampIn, 1.35f), new Vector3(HubLayout.HalfX - 1.25f, HubLayout.BarY1 - BarLampIn, 1.35f),
            new Vector3(HubLayout.RouletteX, HubLayout.RouletteY, 1.35f),
        };
        private static readonly float[] Lanterns = { -3.25f, 0.67f };  // x of the lanterns on the window wall (BACK_LANTERNS)
        private const float SideLanternY = 0.35f;                      // lantern on the wall left of the bar (SIDE_LANTERN_Y)
        private static readonly Vector3 PictureLamp = new Vector3(-HubLayout.HalfX + 0.22f, 0f, 1.65f);  // lamp above the painting
        private static readonly Vector3 PictureCenter = new Vector3(-HubLayout.HalfX, 0f, 0.87f);        // center of the painting

        /// <summary>Create the lamps under parent (in the Editor — when building the scene, in the game — if the scene has none).</summary>
        public static Transform Build(Transform parent)
        {
            var root = new GameObject(RootName).transform;
            root.SetParent(parent, false);

            for (int i = 0; i < 3; i++)
            {
                float dx = (i - 1) * 0.62f;
                var l = Add(root, "PoolLampSpot", LightType.Spot, HubLayout.B(dx, 0f, PoolLampZ + 0.05f), 3.4f, 4.2f, Warm);
                l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                l.spotAngle = 125f;
                l.innerSpotAngle = 70f;
                l.shadows = i == 1 ? LightShadows.Soft : LightShadows.None; // shadows — from the central one (table, balls, cues)
                l.shadowStrength = 0.75f;
            }

            // the same visible beams under the three shades over the pool table (r = 0.24); they fade out while a match is played
            var poolCones = new GameObject("PoolLightCones").transform;
            poolCones.SetParent(root, false);
            for (int i = 0; i < 3; i++)
                LightCone(poolCones, HubLayout.B((i - 1) * 0.62f, 0f, PoolLampZ), PoolShadeRim, 26f, PoolConeMaterial());
            poolCones.gameObject.AddComponent<LightConeFade>().Init(PoolConeMaterial());

            // pendants: a wide spotlight down from the bulb's middle (build_room.py shade(): the bulb is 7 cm above the rim) —
            // the shade is opaque, so no light goes up to the ceiling, and the cone ends where the shade's rim cuts it off
            // (from the bulb to the rim ≈ 70° off the vertical); plus a weak narrow beam straight down, like a torch's
            foreach (var p in Pendants)
            {
                var at = HubLayout.B(p.x, p.y, p.z + BulbAboveRim);
                var l = Add(root, "PendantLight", LightType.Spot, at, 4.5f, 2.2f, Warm);
                l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                l.spotAngle = PendantAngle;
                l.innerSpotAngle = 80f;
                var beam = Add(root, "PendantBeam", LightType.Spot, at, 3.5f, 2.4f, Warm);
                beam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                beam.spotAngle = 60f;
                beam.innerSpotAngle = 20f;
                LightCone(root, HubLayout.B(p.x, p.y, p.z), ShadeRim, 30f, ConeMaterial());
                // light the shade throws round the room: off the table, the floor and the walls (no shadows)
                Add(root, "PendantFill", LightType.Point, HubLayout.B(p.x, p.y, p.z - 0.45f), 6f, 0.6f, Warm);
            }

            // lanterns — dim (windows are nearby, their light is visible on the wall anyway)
            // the two on the window wall light it along its length (it looked dark): their own, longer reach; the light sits a little
            // out from the glass so it spreads over the wall instead of grazing it
            foreach (float x in Lanterns)
                Add(root, "WindowLanternLight", LightType.Point, HubLayout.B(x, -HubLayout.HalfY + 0.35f, 1.21f), 12f, 0.5f, Lantern);
            Add(root, "LanternLight", LightType.Point, HubLayout.B(HubLayout.HalfX - 0.2f, SideLanternY, 1.21f), 2.2f, 0.45f, Lantern);

            // soft painting light: a narrow warm beam from above onto the canvas
            var pic = Add(root, "PictureLight", LightType.Spot, HubLayout.B(PictureLamp.x, PictureLamp.y, PictureLamp.z), 2.4f, 1.2f, Warm);
            pic.transform.LookAt(HubLayout.B(PictureCenter.x, PictureCenter.y, PictureCenter.z));
            pic.spotAngle = 95f;
            pic.innerSpotAngle = 40f;

            return root;
        }

        // ------------------------------------------------------------------ visible light cone

        private static Material _coneMaterial;

        /// <summary>
        /// A soft visible beam under a lamp (light in dusty air): a smooth open cone round the beam, drawn by PocketHex/LightCone —
        /// brightest in its middle and near the lamp, fading to its outline, downward, and where it meets the table or the floor.
        /// It starts a little inside the shade, so its top edge hides there. No shadows.
        /// </summary>
        private static void LightCone(Transform root, Vector3 rim, float topRadius, float halfAngle, Material material)
        {
            const int sides = 40, rows = 8;
            var go = new GameObject("LightCone");
            go.transform.SetParent(root, false);
            go.transform.position = rim;
            float top = 0.03f, length = ConeLength + top;                   // from 3 cm up inside the shade
            float r0 = topRadius - top * Mathf.Tan(halfAngle * Mathf.Deg2Rad);
            float r1 = r0 + length * Mathf.Tan(halfAngle * Mathf.Deg2Rad);
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j <= rows; j++)
            {
                float t = j / (float)rows;
                float r = Mathf.Lerp(r0, r1, t);
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * 2f * Mathf.PI / sides;
                    var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(outward * r + Vector3.up * (top - t * length));
                    normals.Add((outward * length + Vector3.up * (r1 - r0)).normalized); // the cone's side, leaning out as it goes down
                    uv.Add(new Vector2(i / (float)sides, t));
                }
            }

            for (int j = 0; j < rows; j++)
            for (int i = 0; i < sides; i++)
            {
                int k = j * (sides + 1) + i, n = k + sides + 1;
                tris.AddRange(new[] { k, n, k + 1, k + 1, n, n + 1 });
            }

            var mesh = new Mesh { name = "LightCone" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static Material _poolConeMaterial;

        /// <summary>The pool table's beams have their own material: they fade out while a match is played.</summary>
        private static Material PoolConeMaterial()
        {
            if (_poolConeMaterial != null) return _poolConeMaterial;
            var shader = Shader.Find("PocketHex/LightCone");
            if (shader == null) return null;
            _poolConeMaterial = new Material(shader) { name = "PoolLightCone" };
            return _poolConeMaterial;
        }

        private static Material ConeMaterial()
        {
            if (_coneMaterial != null) return _coneMaterial;
            var shader = Shader.Find("PocketHex/LightCone");
            if (shader == null) return null;
            _coneMaterial = new Material(shader) { name = "LightCone" };
            return _coneMaterial;
        }

        private static Light Add(Transform root, string name, LightType type, Vector3 position, float range, float intensity, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = position;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.range = range;
            l.intensity = intensity;
            l.color = color;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        /// <summary>
        /// In the game: the ceiling and the lamp above the table go to the Overhead layer, lamps are added if the scene has none, then the light
        /// follows the <see cref="RoomLightSettings"/>. Called from GameManager and MenuBackdrop on start.
        /// </summary>
        public static void SetupScene()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t.name == "RoomCeiling" || t.name == "PoolLamp")
                    SetLayer(t, OverheadLayer);
                // the ceiling and the light fixtures cast no shadows: light from inside a lamp produced extra shadows
                // from its own shade, rim and lantern grille
                if (t.name == "RoomCeiling" || t.name == "PoolLamp" || t.name == "RoomLamps")
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = ShadowCastingMode.Off;
            }

            // the scene's own lamps are rebuilt from the layout: a scene saved before the room changed keeps them where they belong
            var old = GameObject.Find(RootName);
            Transform parent = old != null ? old.transform.parent : null;
            if (old != null) Object.DestroyImmediate(old); // at once: the light settings below look for lamps by name
            Build(parent);
            CandleFlame.Ensure(); // the candle on the dresser by the mirror burns
            RememberAmbient();
            Apply();
        }

        /// <summary>Default values (for building the scene in the Editor) — the same as in RoomLightSettings.</summary>
        public const float SunIntensity = 0.55f;
        public const float FogStart = 5.5f, FogEnd = 40f;
        public static readonly Color FogColor = new Color(0.84f, 0.76f, 0.66f);

        private static UnityEngine.SceneManagement.Scene _ambientScene;
        private static Color _sky, _equator, _ground;

        /// <summary>Remember the scene's ambient light (the ambient slider is a multiplier on it).</summary>
        private static void RememberAmbient()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (_ambientScene == scene) return;
            _ambientScene = scene;
            _sky = RenderSettings.ambientSkyColor;
            _equator = RenderSettings.ambientEquatorColor;
            _ground = RenderSettings.ambientGroundColor;
        }

        /// <summary>
        /// Apply the light settings to every lamp in the scene. Shadows come from the lamps, not the "sun": the table (three spotlights),
        /// pendant lamps and lanterns. Shadows are soft and light, so shadows from several lamps don't fight each other;
        /// point light fades with distance — the shadow from a far lamp is barely visible, from a near one it's stronger.
        /// </summary>
        public static void Apply()
        {
            var s = RoomLightSettings.Current;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = s.fogStart;
            RenderSettings.fogEndDistance = Mathf.Max(s.fogStart + 0.5f, s.fogEnd);
            RenderSettings.fogColor = s.fogColor;
            if (_ambientScene.IsValid())
            {
                RenderSettings.ambientSkyColor = _sky * s.ambient;
                RenderSettings.ambientEquatorColor = _equator * s.ambient;
                RenderSettings.ambientGroundColor = _ground * s.ambient;
            }

            if (_coneMaterial != null) _coneMaterial.SetColor("_Color", new Color(s.pendantColor.r, s.pendantColor.g, s.pendantColor.b, s.pendantConeStrength));
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            _central = CentralPoolLamp(lights);
            foreach (var l in lights)
            {
                if (l.type == LightType.Directional)
                {
                    l.shadows = LightShadows.None;
                    l.intensity = s.sunIntensity;
                    continue;
                }

                switch (l.gameObject.name)
                {
                    case "PoolLampSpot":
                        // all three spotlights cast shadows: otherwise the side ones light under the table and the table has no shadow on the carpet
                        Set(l, s.poolIntensity, s.poolRange, s.poolColor, s.poolShadow, High);
                        l.spotAngle = s.poolAngle;
                        l.innerSpotAngle = Mathf.Min(s.poolInnerAngle, s.poolAngle);
                        break;
                    case "PendantLight":
                        Set(l, s.pendantIntensity, s.pendantRange, s.pendantColor, s.pendantShadow, Medium);
                        break;
                    case "PendantBeam":
                        Set(l, s.pendantBeamIntensity, s.pendantRange, s.pendantColor, 0f, Low); // no shadows: the wide one casts them
                        l.spotAngle = s.pendantBeamAngle;
                        l.innerSpotAngle = Mathf.Min(l.innerSpotAngle, s.pendantBeamAngle);
                        break;
                    case "PendantFill":
                        Set(l, s.pendantFillIntensity, s.pendantRange, s.pendantColor, 0f, Low);
                        break;
                    case "WindowLanternLight":
                        Set(l, s.windowLanternIntensity, s.windowLanternRange, s.lanternColor, s.lanternShadow, Low);
                        break;
                    case "LanternLight":
                        Set(l, s.lanternIntensity, s.lanternRange, s.lanternColor, s.lanternShadow, Low);
                        break;
                    case "PictureLight":
                        l.intensity = s.pictureIntensity;
                        l.range = s.pictureRange;
                        l.spotAngle = s.pictureAngle;
                        l.innerSpotAngle = Mathf.Min(l.innerSpotAngle, s.pictureAngle);
                        break;
                }
            }
        }

        private const int Low = 0, Medium = 1, High = 2; // lamp shadow resolution (UniversalAdditionalLightData)

        private static Light _central;

        /// <summary>The middle one of the three spotlights above the table (on Low graphics only it casts shadows).</summary>
        private static Light CentralPoolLamp(Light[] lights)
        {
            var spots = System.Array.FindAll(lights, l => l.gameObject.name == "PoolLampSpot");
            if (spots.Length == 0) return null;
            var mean = Vector3.zero;
            foreach (var l in spots) mean += l.transform.position;
            mean /= spots.Length;
            Light best = spots[0];
            foreach (var l in spots)
                if ((l.transform.position - mean).sqrMagnitude < (best.transform.position - mean).sqrMagnitude) best = l;
            return best;
        }

        /// <summary>The graphics preset changed: lamp shadows again (Low — no shadows from the small wall lanterns).</summary>
        public static void ApplyShadowQuality()
        {
            if (GameObject.Find(RootName) != null) Apply();
        }

        private static void Set(Light l, float intensity, float range, Color color, float shadow, int tier)
        {
            l.intensity = intensity;
            l.range = range;
            l.color = color;
            bool allowed = PocketHex.App.GraphicsQuality.AllowShadow(l.gameObject.name, l == _central);
            l.shadows = shadow > 0f && allowed ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = shadow;
            l.shadowNearPlane = 0.1f;
            var data = l.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            if (data == null) data = l.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            data.additionalLightsShadowResolutionTier = tier;
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }
    }
}
