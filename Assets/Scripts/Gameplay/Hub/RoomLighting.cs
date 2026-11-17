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
        /// В игре: потолок и лампу над столом — на слой Overhead, лампы — если сцена собрана без них, затем свет
        /// по настройкам <see cref="RoomLightSettings"/>. Вызывается из GameManager и MenuBackdrop при старте.
        /// </summary>
        public static void SetupScene()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t.name == "RoomCeiling" || t.name == "PoolLamp")
                    SetLayer(t, OverheadLayer);
                // потолок и корпуса светильников тени не отбрасывают: свет лампы изнутри давал лишние тени
                // от собственного абажура, ободка, решётки фонаря
                if (t.name == "RoomCeiling" || t.name == "PoolLamp" || t.name == "RoomLamps")
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (GameObject.Find(RootName) == null) Build(null);
            RememberAmbient();
            Apply();
        }

        /// <summary>Значения по умолчанию (для сборки сцены в редакторе) — те же, что в RoomLightSettings.</summary>
        public const float SunIntensity = 0.55f;
        public const float FogStart = 5.5f, FogEnd = 40f;
        public static readonly Color FogColor = new Color(0.84f, 0.76f, 0.66f);

        private static UnityEngine.SceneManagement.Scene _ambientScene;
        private static Color _sky, _equator, _ground;

        /// <summary>Запомнить рассеянный свет сцены (ползунок ambient — множитель к нему).</summary>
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
        /// Применить настройки света ко всем лампам сцены. Тени дают лампы, а не «солнце»: стол (три прожектора),
        /// подвесные лампы и фонари. Тени мягкие и неплотные, поэтому от нескольких ламп они не спорят друг с другом;
        /// свет точечных ламп гаснет с расстоянием — тень от дальней лампы почти не видна, от ближней — заметнее.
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

            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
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
                        // все три прожектора с тенью: иначе боковые светят под стол и тени стола на ковре нет
                        Set(l, s.poolIntensity, s.poolRange, s.poolColor, s.poolShadow, High);
                        l.spotAngle = s.poolAngle;
                        l.innerSpotAngle = Mathf.Min(s.poolInnerAngle, s.poolAngle);
                        break;
                    case "PendantLight":
                        Set(l, s.pendantIntensity, s.pendantRange, s.pendantColor, s.pendantShadow, Medium);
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

        private const int Low = 0, Medium = 1, High = 2; // разрешение тени лампы (UniversalAdditionalLightData)

        private static void Set(Light l, float intensity, float range, Color color, float shadow, int tier)
        {
            l.intensity = intensity;
            l.range = range;
            l.color = color;
            l.shadows = shadow > 0f ? LightShadows.Soft : LightShadows.None;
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
