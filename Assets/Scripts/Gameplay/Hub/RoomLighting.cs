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
        private static readonly float[] Lanterns = { -3.6f, -0.75f, 0.75f, 3.6f };  // x фонарей на задней стене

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

            foreach (float x in Lanterns)
                Add(root, "LanternLight", LightType.Point, HubLayout.B(x, -4.4f, 1.21f), 2.6f, 1.1f, Lantern);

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
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name == "RoomCeiling" || t.name == "PoolLamp")
                    SetLayer(t, OverheadLayer);
            if (GameObject.Find(RootName) == null) Build(null);
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }
    }
}
