using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Saves objects the game builds at run time (meshes, materials and their textures) as assets, so an editor preview
    /// can keep them (<see cref="HubPreviewBaker"/>, <see cref="PocketPreviewBaker"/>). Assets stay as they are;
    /// each run-time object is saved once per bake (<c>saved</c>).
    /// </summary>
    internal static class RuntimeAssetSaver
    {
        public static Object Persist(Object o, string folder, Dictionary<Object, Object> saved)
        {
            if (o == null || AssetDatabase.Contains(o)) return o;
            if (saved.TryGetValue(o, out var done)) return done;
            Object copy;
            string ext;
            switch (o)
            {
                case Mesh m: copy = Object.Instantiate(m); ext = "asset"; break;
                case Texture2D t: copy = Object.Instantiate(t); ext = "asset"; break;
                case Material mat:
                {
                    var mc = new Material(mat);
                    foreach (var prop in mc.GetTexturePropertyNames())
                    {
                        var tex = mc.GetTexture(prop);
                        if (tex != null && !AssetDatabase.Contains(tex)) mc.SetTexture(prop, (Texture)Persist(tex, folder, saved));
                    }
                    copy = mc;
                    ext = "mat";
                    break;
                }
                default: return o;
            }

            var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Clean(o.name, o.GetType().Name)}.{ext}");
            AssetDatabase.CreateAsset(copy, path);
            saved[o] = copy;
            return copy;
        }

        private static string Clean(string name, string fallback)
        {
            name = name.Replace("(Clone)", "").Replace("(Instance)", "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length > 0 ? name : fallback;
        }
    }
}
