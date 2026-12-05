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

        [MenuItem("Billiardly/Set Up UI and Font", priority = 12)]
        public static void SetupMenu() => Debug.Log("[Billiardly] " + Setup());

        /// <summary>Step 1: TextMeshPro resources (shaders, settings) — once per project.</summary>
        public static string ImportTmpEssentials()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return "TextMeshPro resources already exist";
            var pkg = Directory.GetDirectories("Library/PackageCache", "com.unity.ugui@*").FirstOrDefault();
            if (pkg == null) return "no uGUI package";
            string path = Path.Combine(pkg, "Package Resources", "TMP Essential Resources.unitypackage");
#pragma warning disable CS0618 // the newer AssetPackage API needs a package object; this one-time setup keeps the simple call
            AssetDatabase.ImportPackage(path, false);
#pragma warning restore CS0618
            return "TextMeshPro resources import started";
        }

        /// <summary>Step 2: the TextMeshPro font asset and the UI theme.</summary>
        public static string Setup()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null) return $"no font {FontPath}";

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
            return $"theme ready: {ThemePath}, TMP font {TmpFontPath}, missing in font: '{missing}', TMP Settings={(settings != null)}";
        }

        // ------------------------------------------------------------------ fonts for Chinese, Japanese and Korean

        private static readonly (string language, string file, string name)[] LanguageFonts =
        {
            ("zh-Hans", "Assets/Fonts/Fallback/ZCOOLKuaiLe-Regular.ttf", "ZCOOL KuaiLe"),
            ("ja", "Assets/Fonts/Fallback/MochiyPopOne-Regular.ttf", "Mochiy Pop One"),
            ("ko", "Assets/Fonts/Fallback/Jua-Regular.ttf", "Jua"),
        };

        private const string LatinSet = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~•—–←→×…";

        /// <summary>
        /// For each of those languages: a dynamic TextMeshPro asset of its font (many atlases — thousands of signs), a copy of the
        /// ZeroCool TextMeshPro asset with it as the fallback, and a copy of ZeroCool.ttf whose importer falls back to it (IMGUI).
        /// All three go into the UI theme, which picks them by the current language.
        /// </summary>
        [MenuItem("Billiardly/Set Up Language Fonts", priority = 13)]
        public static void LanguageFontsMenu() => Debug.Log("[Billiardly] " + SetupLanguageFonts());

        public static string SetupLanguageFonts()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(ThemePath);
            var zeroCool = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (theme == null || zeroCool == null) return "run Set Up UI and Font first";
            var result = new System.Collections.Generic.List<UiTheme.LanguageFont>();
            var log = new System.Text.StringBuilder();
            var zeroCoolSdf = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/ZeroCool SDF.asset");
            foreach (var (language, file, name) in LanguageFonts)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>(file);
                if (source == null) { log.Append($"{language}: no {file}; "); continue; }

                // The language's own font is the main one: ZeroCool has kana, a hundred simple Chinese characters and a couple of
                // Korean syllables, and as the main font it would draw those few in its own style in the middle of words.
                // 1. TextMeshPro: the language's font, then ZeroCool for anything it lacks
                string sdfPath = $"Assets/Fonts/Fallback/{name} SDF.asset";
                var sdf = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sdfPath) ?? CreateTmp(source, $"{name} SDF", sdfPath, 2048);
                if (zeroCoolSdf != null) sdf.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { zeroCoolSdf };
                EditorUtility.SetDirty(sdf);

                // 2. IMGUI: the language's font, falling back to ZeroCool (the importer's setters don't keep these — set them
                // through the serialized fields)
                var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(file);
                var so = new SerializedObject(importer);
                var names = so.FindProperty("m_FontNames");
                names.arraySize = 2;
                names.GetArrayElementAtIndex(0).stringValue = name;
                names.GetArrayElementAtIndex(1).stringValue = "Zero Cool";
                var refs = so.FindProperty("m_FallbackFontReferences");
                refs.arraySize = 1;
                refs.GetArrayElementAtIndex(0).objectReferenceValue = zeroCool;
                so.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();

                result.Add(new UiTheme.LanguageFont { language = language, font = AssetDatabase.LoadAssetAtPath<Font>(file), tmpFont = sdf });
                log.Append($"{language}: {name}; ");
            }

            theme.languageFonts = result.ToArray();
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        private static TMP_FontAsset CreateTmp(Font font, string name, string path, int atlas)
        {
            var tmp = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, atlas, atlas, AtlasPopulationMode.Dynamic, true);
            tmp.name = name;
            AssetDatabase.CreateAsset(tmp, path);
            foreach (var tex in tmp.atlasTextures)
            {
                tex.name = name + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, tmp);
            }

            tmp.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(tmp.material, tmp);
            if (font.name.StartsWith("ZeroCool")) tmp.TryAddCharacters(LatinSet, out _);
            EditorUtility.SetDirty(tmp);
            return tmp;
        }
    }
}
