using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Game.Visuals
{
    /// <summary>
    /// Простые фигуры-заглушки и материалы для них. Физика PhysX не используется (у нас своя),
    /// поэтому коллайдеры с примитивов снимаются. Материалы копируются из стандартного материала
    /// примитива — так шейдер URP гарантированно попадает в сборку.
    /// </summary>
    public static class Shapes
    {
        private static Material _template;
        private static readonly Dictionary<(Color, float), Material> Cache = new Dictionary<(Color, float), Material>();

        public static Material Material(Color color, float smoothness = 0.3f)
        {
            var key = (color, smoothness);
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            if (_template == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _template = probe.GetComponent<Renderer>().sharedMaterial;
                Object.Destroy(probe);
            }

            var mat = new Material(_template) { name = $"Mat_{ColorUtility.ToHtmlStringRGB(color)}" };
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            Cache[key] = mat;
            return mat;
        }

        public static GameObject Create(PrimitiveType type, string name, Transform parent, Color color, float smoothness = 0.3f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            go.transform.SetParent(parent, false);
            go.GetComponent<Renderer>().sharedMaterial = Material(color, smoothness);
            return go;
        }

        /// <summary>Прямоугольный блок по центру и размерам.</summary>
        public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Color color, float smoothness = 0.2f)
        {
            var go = Create(PrimitiveType.Cube, name, parent, color, smoothness);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            return go;
        }

        /// <summary>Плоский диск (цилиндр) радиуса r и высоты h с центром в точке.</summary>
        public static GameObject Disc(string name, Transform parent, Vector3 center, float radius, float height, Color color)
        {
            var go = Create(PrimitiveType.Cylinder, name, parent, color, 0.1f);
            go.transform.localPosition = center;
            go.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
            return go;
        }
    }
}
