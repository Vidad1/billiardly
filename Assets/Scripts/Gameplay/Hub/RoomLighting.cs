using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Свет комнаты под потолком: три прожектора под абажурами бильярдной лампы, подвесные лампы
    /// (обеденный стол, бар, рулетка) и тёплые фонари на задней стене. Точки — те же, что у ламп в модели
    /// (Art/Blender/scripts/build_room.py: POOL_LAMP_Z, PENDANTS, wall_lamp).
    /// Потолок (RoomCeiling) и лампа над столом (PoolLamp) — на слое Overhead: камера обзора стола сверху их не рисует.
    /// </summary>
    public static class RoomLighting
    {
        public const string RootName = "RoomLights";

        /// <summary>Слой потолка и лампы над столом (камера стола скрывает его, когда поднимается выше лампы).</summary>
        public const int OverheadLayer = 28;

        private static readonly Color Warm = new Color(1f, 0.86f, 0.64f);
        private static readonly Color Lantern = new Color(1f, 0.78f, 0.48f);

        private const float PoolLampZ = 1.15f;                                   // низ абажуров (Blender z)
        private static readonly Vector3[] Pendants = { new Vector3(-4.3f, 2.4f, 1.2f), new Vector3(4.75f, -2.1f, 1.35f), new Vector3(3.9f, 3.2f, 1.35f) };
        private static readonly float[] Lanterns = { -3.6f, 3.6f };   // x фонарей у углов на стене с окнами (BACK_LANTERNS)
        private const float SideLanternY = 0.35f;                      // фонарь на стене слева от бара (SIDE_LANTERN_Y)
        private static readonly Vector3 PictureLamp = new Vector3(-5.78f, 0f, 1.65f);  // лампа над картиной
        private static readonly Vector3 PictureCenter = new Vector3(-6f, 0f, 0.87f);   // центр картины

        /// <summary>Создать лампы под parent (в редакторе — при сборке сцены, в игре — если в сцене их нет).</summary>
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
                l.shadows = i == 1 ? LightShadows.Soft : LightShadows.None; // тени — от центральной (стол, шары, кии)
                l.shadowStrength = 0.75f;
            }

            foreach (var p in Pendants)
                Add(root, "PendantLight", LightType.Point, HubLayout.B(p.x, p.y, p.z + 0.06f), 4.5f, 2.2f, Warm);

            // фонари — неяркие (рядом окна, их свет и так виден на стене)
            foreach (float x in Lanterns)
                Add(root, "LanternLight", LightType.Point, HubLayout.B(x, -4.4f, 1.21f), 2.2f, 0.45f, Lantern);
            Add(root, "LanternLight", LightType.Point, HubLayout.B(5.8f, SideLanternY, 1.21f), 2.2f, 0.45f, Lantern);

            // слабая подсветка картины: узкий тёплый луч сверху на полотно
            var pic = Add(root, "PictureLight", LightType.Spot, HubLayout.B(PictureLamp.x, PictureLamp.y, PictureLamp.z), 2.4f, 1.2f, Warm);
            pic.transform.LookAt(HubLayout.B(PictureCenter.x, PictureCenter.y, PictureCenter.z));
            pic.spotAngle = 95f;
            pic.innerSpotAngle = 40f;

            return root;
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
        /// В игре: потолок и лампу над столом — на слой Overhead, лампы — если сцена собрана без них.
        /// Вызывается из GameManager и MenuBackdrop при старте.
        /// </summary>
        public static void SetupScene()
        {
            ApplyFog();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t.name == "RoomCeiling" || t.name == "PoolLamp")
                    SetLayer(t, OverheadLayer);
                // потолок тени не отбрасывает (лампы под ним, а «солнце» тени не даёт)
                if (t.name == "RoomCeiling")
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (GameObject.Find(RootName) == null) Build(null);
            ApplyShadows();
            DimAmbient();
        }

        /// <summary>Рассеянный свет слабее, чем был при «солнце» с тенями: иначе тени ламп почти не видны.</summary>
        public const float AmbientScale = 0.62f;

        private static UnityEngine.SceneManagement.Scene _dimmedScene;

        private static void DimAmbient()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (_dimmedScene == scene) return; // в сцене уже уменьшено (настройки сцены сбрасываются при загрузке)
            _dimmedScene = scene;
            RenderSettings.ambientSkyColor *= AmbientScale;
            RenderSettings.ambientEquatorColor *= AmbientScale;
            RenderSettings.ambientGroundColor *= AmbientScale;
        }

        /// <summary>«Солнце» — без теней, только общая яркость комнаты.</summary>
        public const float SunIntensity = 0.55f;

        /// <summary>
        /// Тени дают лампы, а не «солнце»: стол (центральный прожектор), подвесные лампы и фонари.
        /// Тени мягкие и неплотные, поэтому от нескольких ламп они не спорят друг с другом; свет точечных ламп
        /// гаснет с расстоянием — и тень от дальней лампы почти не видна, от ближней — заметнее.
        /// Применяется и к лампам, уже сохранённым в сценах.
        /// </summary>
        public static void ApplyShadows()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l.type == LightType.Directional)
                {
                    l.shadows = LightShadows.None;
                    l.intensity = SunIntensity;
                    continue;
                }

                switch (l.gameObject.name)
                {
                    case "PoolLampSpot":
                        // все три прожектора с тенью: иначе боковые светят под стол и тени стола на ковре нет
                        SetShadow(l, 0.7f, UniversalAdditionalLightData_High);
                        break;
                    case "PendantLight":
                        l.intensity = PendantIntensity;
                        SetShadow(l, 0.6f, UniversalAdditionalLightData_Medium);
                        break;
                    case "LanternLight":
                        SetShadow(l, 0.4f, UniversalAdditionalLightData_Low);
                        break;
                }
            }
        }

        private const float PendantIntensity = 2.8f;
        private const int UniversalAdditionalLightData_Low = 0, UniversalAdditionalLightData_Medium = 1, UniversalAdditionalLightData_High = 2;

        private static void SetShadow(Light l, float strength, int tier)
        {
            l.shadows = strength > 0f ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = strength;
            l.shadowNearPlane = 0.1f;
            var data = l.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            if (data == null) data = l.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            data.additionalLightsShadowResolutionTier = tier;
        }

        // лёгкая тёплая дымка: у стола её нет, дальняя стена (~10 м) едва заметно растворяется в воздухе
        public const float FogStart = 5.5f, FogEnd = 40f;
        public static readonly Color FogColor = new Color(0.84f, 0.76f, 0.66f);

        /// <summary>Туман комнаты (атмосфера): тёплый, как свет ламп, и неплотный.</summary>
        public static void ApplyFog()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = FogColor;
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }
    }
}
