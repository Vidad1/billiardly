using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Код создаёт часть материалов во время игры через Shader.Find (линия прицела, зеркало, свечение у луз, кирпичи…).
    /// Шейдер, на который не ссылается ни один ассет, в сборку не попадает, и Shader.Find там вернёт null.
    /// Поэтому в Resources лежат материалы-«образцы» с теми же шейдерами и режимами (непрозрачный, прозрачный) —
    /// Unity включает в сборку ровно эти варианты, а не все тысячи вариантов URP.
    /// </summary>
    public static class RuntimeShaderAssets
    {
        private const string Dir = "Assets/Resources/RuntimeShaders";

        [MenuItem("Billiardly/Обновить шейдеры для сборки", priority = 41)]
        public static void EnsureMenu() => Debug.Log("[Billiardly] " + Ensure());

        public static string Ensure()
        {
            Directory.CreateDirectory(Dir);
            int made = 0;
            made += Make("Lit", "Universal Render Pipeline/Lit", null);
            made += Make("Unlit", "Universal Render Pipeline/Unlit", null);
            made += Make("UnlitTransparent", "Universal Render Pipeline/Unlit", m =>
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            });
            made += Make("UnlitTexture", "Unlit/Texture", null);
            made += Make("PreviewBlit", "Hidden/Billiardly/PreviewBlit", null); // превью в окне кастомизации
            AssetDatabase.SaveAssets();
            return $"материалы-образцы для сборки: {Dir} (новых {made})";
        }

        private static int Make(string name, string shaderName, System.Action<Material> setup)
        {
            string path = $"{Dir}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return 0;
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Billiardly] нет шейдера {shaderName}");
                return 0;
            }

            var mat = new Material(shader) { name = name };
            setup?.Invoke(mat);
            AssetDatabase.CreateAsset(mat, path);
            return 1;
        }
    }
}
