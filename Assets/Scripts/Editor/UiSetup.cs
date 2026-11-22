using System.IO;
using System.Linq;
using PocketHex.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// UI (block 11): TextMeshPro resources, a font asset from the game font and the theme Resources/UiTheme.
    /// </summary>
    public static class UiSetup
    {
        public const string FontPath = "Assets/Fonts/ZeroCool.ttf";
        public const string TmpFontPath = "Assets/Fonts/ZeroCool SDF.asset";
        private const string ThemePath = "Assets/Resources/UiTheme.asset";

        [MenuItem("Billiardly/Настроить интерфейс и шрифт", priority = 12)]
        public static void SetupMenu() => Debug.Log("[Billiardly] " + Setup());

        /// <summary>Step 1: TextMeshPro resources (shaders, settings) — once per project.</summary>
        public static string ImportTmpEssentials()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return "ресурсы TextMeshPro уже есть";
            var pkg = Directory.GetDirectories("Library/PackageCache", "com.unity.ugui@*").FirstOrDefault();
            if (pkg == null) return "нет пакета uGUI";
            string path = Path.Combine(pkg, "Package Resources", "TMP Essential Resources.unitypackage");
            AssetDatabase.ImportPackage(path, false);
            return "импорт ресурсов TextMeshPro запущен";
        }

        /// <summary>Step 2: the TextMeshPro font asset and the UI theme.</summary>
        public static string Setup()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null) return $"нет шрифта {FontPath}";

            var tmp = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
            if (tmp == null)
            {
                // dynamic atlas: needed letters are added automatically; a large sampling size gives crisp titles
                tmp = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                tmp.name = "ZeroCool SDF";
                AssetDatabase.CreateAsset(tmp, TmpFontPath);
                foreach (var tex in tmp.atlasTextures)
                {
                    tex.name = "ZeroCool SDF Atlas";
                    AssetDatabase.AddObjectToAsset(tex, tmp);
                }

                tmp.material.name = "ZeroCool SDF Material";
                AssetDatabase.AddObjectToAsset(tmp.material, tmp);
                // up front — all Latin letters, digits and symbols (the atlas is ready in the build)
                tmp.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~•—–←→×…", out _);
                EditorUtility.SetDirty(tmp);
            }

            Directory.CreateDirectory("Assets/Resources");
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UiTheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.font = font;
            theme.tmpFont = tmp;
            EditorUtility.SetDirty(theme);

            // default font for TextMeshPro
            var settings = Resources.Load<TMP_Settings>("TMP Settings");
            if (settings != null)
            {
                var so = new SerializedObject(settings);
                var prop = so.FindProperty("m_defaultFontAsset");
                if (prop != null)
                {
                    prop.objectReferenceValue = tmp;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            AssetDatabase.SaveAssets();
            var missing = new string(" •—–←→×…".Where(c => !font.HasCharacter(c)).ToArray());
            return $"тема готова: {ThemePath}, шрифт TMP {TmpFontPath}, нет в шрифте: «{missing}», TMP Settings={(settings != null)}";
        }
    }
}
