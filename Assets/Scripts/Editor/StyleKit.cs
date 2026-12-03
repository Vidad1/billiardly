using System.IO;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Palette and materials in the spirit of How to Fish: soft, slightly muted colors, almost matte surfaces.
    /// Materials are saved to Assets/Materials and edited as normal assets from then on.
    /// </summary>
    public static class StyleKit
    {
        public const string MaterialsDir = "Assets/Materials";

        public static readonly Color Cloth = Hex("3C8A6E");
        public static readonly Color CushionCloth = Hex("245A49");
        public static readonly Color Wood = Hex("8C5A3A");
        public static readonly Color WoodDark = Hex("5E3A28");
        public static readonly Color Pocket = Hex("2A2630");
        public static readonly Color Brass = Hex("D9B45A");
        public static readonly Color Floor = Hex("C7A07A");
        public static readonly Color Wall = Hex("E8D7B9");
        public static readonly Color WallTrim = Hex("A8734E");
        public static readonly Color CueShaft = Hex("EBD6AA");
        public static readonly Color CueButt = Hex("3B2C3E");
        public static readonly Color CueTip = Hex("4C7BC9");
        public static readonly Color AccentDefault = Hex("F07A2A");

        public static readonly Color SunColor = Hex("FFF0D8");
        public static readonly Color AmbientSky = Hex("A9C9E8");
        public static readonly Color AmbientEquator = Hex("D8C8AE");
        public static readonly Color AmbientGround = Hex("6E5C4C");
        public static readonly Color Fog = Hex("B4CDE3");

        /// <summary>Ball colors 0–8 (9–15 are the same as 1–7, but striped).</summary>
        public static readonly Color[] BallColors =
        {
            Hex("F5F1E6"), Hex("F2C230"), Hex("2F5FBF"), Hex("D8402F"), Hex("6E3FA0"),
            Hex("F07A2A"), Hex("2F8A55"), Hex("8A2E35"), Hex("26232B"),
        };

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.magenta;

        /// <summary>Materials of the Blender models: name → (color, smoothness, metallic, emission).</summary>
        public static readonly System.Collections.Generic.Dictionary<string, (string hex, float smooth, float metal, float emission)> Named =
            new System.Collections.Generic.Dictionary<string, (string, float, float, float)>
            {
                ["Cloth"] = ("3C8A6E", 0.05f, 0f, 0f), ["CushionCloth"] = ("245A49", 0.12f, 0f, 0f),
                ["Wood"] = ("8C5A3A", 0.3f, 0f, 0f), ["WoodDark"] = ("5E3A28", 0.25f, 0f, 0f),
                ["Pocket"] = ("2A2630", 0.1f, 0f, 0f), ["Brass"] = ("D9B45A", 0.55f, 0.6f, 0f), ["Sight"] = ("F2EBDC", 0.5f, 0f, 0f),
                ["CueTip"] = ("4C7BC9", 0.1f, 0f, 0f), ["CueFerrule"] = ("F4EFE4", 0.6f, 0f, 0f), ["CueShaft"] = ("EBD6AA", 0.45f, 0f, 0f),
                ["CueButt"] = ("3B2C3E", 0.55f, 0f, 0f), ["CueAccent"] = ("F07A2A", 0.4f, 0f, 0f), ["CueBumper"] = ("1E1B22", 0.1f, 0f, 0f),
                ["CueInlay"] = ("F2EBDC", 0.7f, 0f, 0f),
                ["FloorA"] = ("C7A07A", 0.1f, 0f, 0f), ["FloorB"] = ("B88F68", 0.1f, 0f, 0f),
                ["Wall"] = ("E8D7B9", 0.05f, 0f, 0f), ["WallB"] = ("DCC8A6", 0.05f, 0f, 0f), ["WallSeam"] = ("C9B391", 0.05f, 0f, 0f), ["WallTrim"] = ("A8734E", 0.15f, 0f, 0f),
                ["Rug"] = ("D9774A", 0.02f, 0f, 0f), ["RugTrim"] = ("2F5E6E", 0.02f, 0f, 0f),
                ["Sea"] = ("4F8FC0", 0.5f, 0f, 0f), ["Sky"] = ("BFDDF2", 0f, 0f, 0.6f),
                ["Barrel"] = ("9A6440", 0.15f, 0f, 0f), ["Metal"] = ("5A5560", 0.4f, 0.4f, 0f),
                ["RingRed"] = ("D8402F", 0.2f, 0f, 0f), ["RingWhite"] = ("F4EFE4", 0.2f, 0f, 0f),
                ["LampGlow"] = ("FFE2A8", 0.5f, 0f, 3f), ["Rope"] = ("CDB487", 0.05f, 0f, 0f),
                ["Bottle"] = ("3F8C5A", 0.7f, 0f, 0f), ["Bottle2"] = ("8A4A2E", 0.7f, 0f, 0f), ["Bottle3"] = ("4C7BC9", 0.7f, 0f, 0f),
                ["FloorC"] = ("BE9670", 0.1f, 0f, 0f), ["WallC"] = ("E2CFAE", 0.05f, 0f, 0f), ["Barrel2"] = ("875536", 0.15f, 0f, 0f),
                ["Crab"] = ("E8643C", 0.35f, 0f, 0f), ["CrabDark"] = ("B8442A", 0.3f, 0f, 0f), ["Plate"] = ("F2EEE6", 0.6f, 0f, 0f),
                ["Eye"] = ("1E1B22", 0.6f, 0f, 0f), ["Mug"] = ("E7DCC6", 0.4f, 0f, 0f), ["Beer"] = ("E9A93A", 0.6f, 0f, 0f),
                ["Felt"] = ("2F6E4F", 0.02f, 0f, 0f),
                ["Deco0"] = ("F2C230", 0.75f, 0f, 0f), ["Deco1"] = ("2F5FBF", 0.75f, 0f, 0f), ["Deco2"] = ("D8402F", 0.75f, 0f, 0f),
                ["Deco3"] = ("6E3FA0", 0.75f, 0f, 0f), ["Deco4"] = ("F07A2A", 0.75f, 0f, 0f), ["Deco5"] = ("2F8A55", 0.75f, 0f, 0f),
                ["Deco6"] = ("8A2E35", 0.75f, 0f, 0f), ["Deco7"] = ("26232B", 0.75f, 0f, 0f), ["Deco8"] = ("F5F1E6", 0.75f, 0f, 0f), ["RouletteRed"] = ("C9352B", 0.5f, 0f, 0f),
                ["RouletteBlack"] = ("2A2630", 0.5f, 0f, 0f), ["RouletteGreen"] = ("2F8A55", 0.5f, 0f, 0f),
                // room: mirror and coat stand
                ["Mirror"] = ("C9D9E4", 0.95f, 1f, 0f), ["Coat"] = ("3E6A5A", 0.1f, 0f, 0f), ["CoatDark"] = ("2C4C41", 0.1f, 0f, 0f),
                ["Scarf"] = ("D8402F", 0.05f, 0f, 0f),
                // bottles (block 18): more glass colors, paper labels, corks
                ["Bottle4"] = ("B9782E", 0.75f, 0f, 0f), ["Bottle5"] = ("2E4A36", 0.75f, 0f, 0f),
                ["Label"] = ("EFE5CB", 0.05f, 0f, 0f), ["LabelB"] = ("D9B45A", 0.3f, 0f, 0f), ["LabelC"] = ("B8442A", 0.05f, 0f, 0f),
                ["Cork"] = ("9C7248", 0.05f, 0f, 0f), ["Foam"] = ("F7F1E1", 0.1f, 0f, 0f),
                // character (CH_Skin, CH_Shirt, CH_Hair are recolored by code — default colors here)
                ["CH_Skin"] = ("F2C29B", 0.25f, 0f, 0f), ["CH_Shirt"] = ("E8743A", 0.1f, 0f, 0f), ["CH_Pants"] = ("3B4A6B", 0.1f, 0f, 0f),
                ["CH_Boot"] = ("3A2A22", 0.3f, 0f, 0f), ["CH_Belt"] = ("2A2026", 0.3f, 0f, 0f), ["CH_Hair"] = ("4A3326", 0.2f, 0f, 0f),
                ["CH_EyeWhite"] = ("F7F4EE", 0.5f, 0f, 0f), ["CH_Pupil"] = ("1E1B22", 0.7f, 0f, 0f), ["CH_Mouth"] = ("5A2A2A", 0.2f, 0f, 0f),
                ["CH_Beanie"] = ("2F5E6E", 0.05f, 0f, 0f), ["CH_Pom"] = ("F4EFE4", 0.05f, 0f, 0f), ["CH_Cap"] = ("D8402F", 0.2f, 0f, 0f),
                ["CH_Fedora"] = ("6B5440", 0.15f, 0f, 0f), ["CH_HatBand"] = ("2A2026", 0.3f, 0f, 0f), ["CH_TopHat"] = ("26232B", 0.35f, 0f, 0f),
                ["CH_Gold"] = ("E8B830", 0.75f, 1f, 0f), ["CH_Gem"] = ("D8402F", 0.85f, 0f, 0f), ["CH_Pirate"] = ("2B2630", 0.2f, 0f, 0f),
                ["CH_Bone"] = ("F2ECDD", 0.3f, 0f, 0f), ["CH_Feather"] = ("C9352B", 0.05f, 0f, 0f),
                ["CH_Cowboy"] = ("B07A45", 0.15f, 0f, 0f), ["CH_Leather"] = ("5A3A26", 0.35f, 0f, 0f),
                ["CH_Steel"] = ("B8BEC8", 0.7f, 1f, 0f), ["CH_Horn"] = ("EFE6CF", 0.35f, 0f, 0f),
                ["CH_Wizard"] = ("3B3A8C", 0.1f, 0f, 0f), ["CH_Beret"] = ("B8322C", 0.05f, 0f, 0f),
            };

        /// <summary>
        /// The room's wood, walls, floor and ceiling get the wear texture (Tools/make-wear-texture.py: grain, scratches, dents) —
        /// multiplied with their own color, so nothing looks perfectly smooth. The room model has world-space UVs (2 m per tile).
        /// </summary>
        public const string WearTexture = "Assets/Textures/Wear.png";

        private static readonly System.Collections.Generic.HashSet<string> Worn = new System.Collections.Generic.HashSet<string>
        {
            "Wood", "WoodDark", "WallTrim", "Wall", "WallB", "WallC", "WallSeam", "FloorA", "FloorB", "FloorC", "Barrel", "Barrel2", "Ceiling", "CeilingB",
        };

        /// <summary>Material by name from the Named table (or with a fallback color).</summary>
        /// <summary>Materials with a texture from Assets/Textures (the painting etc.).</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> NamedTextures =
            new System.Collections.Generic.Dictionary<string, string>
            {
                ["Painting"] = "Assets/Textures/Painting_Friends.png",
            };

        public static Material GetNamed(string name, Color fallback)
        {
            if (NamedTextures.TryGetValue(name, out var texPath))
                return GetOrCreate(name, Color.white, 0.05f, AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));

            var wear = Worn.Contains(name) ? AssetDatabase.LoadAssetAtPath<Texture2D>(WearTexture) : null;
            if (!Named.TryGetValue(name, out var spec)) return GetOrCreate(name, fallback, 0.15f, wear);
            var mat = GetOrCreate(name, Hex(spec.hex), spec.smooth, wear);
            mat.SetFloat("_Metallic", spec.metal);
            if (spec.emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Hex(spec.hex) * spec.emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return mat;
        }

        public static Material GetOrCreate(string name, Color color, float smoothness = 0.15f, Texture2D map = null)
        {
            Directory.CreateDirectory(MaterialsDir);
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (map != null) mat.SetTexture("_BaseMap", map);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
