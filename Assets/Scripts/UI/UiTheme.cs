using TMPro;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// UI look: the game font (Assets/Fonts) for old screens (IMGUI) and for uGUI (TextMeshPro).
    /// Lives in Resources/UiTheme — created by the menu 'Billiardly → Set Up UI and Font'.
    /// Languages whose letters ZeroCool lacks (Chinese, Japanese, Korean) get their own pair of fonts: ZeroCool again, with that
    /// language's font as the fallback, so Latin letters and digits keep the game's look and only the rest comes from the other font
    /// (a Japanese kanji is drawn by the Japanese font, not the Chinese one). Set up by 'Billiardly → Set Up Language Fonts'.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/UI Theme", fileName = "UiTheme")]
    public sealed class UiTheme : ScriptableObject
    {
        public Font font;
        public TMP_FontAsset tmpFont;

        [System.Serializable]
        public sealed class LanguageFont
        {
            public string language; // Loc code: zh-Hans, ja, ko
            public Font font;
            public TMP_FontAsset tmpFont;
        }

        public LanguageFont[] languageFonts = new LanguageFont[0];

        private LanguageFont ForLanguage()
        {
            string code = PocketHex.Core.Loc.Current;
            if (languageFonts != null)
                foreach (var l in languageFonts)
                    if (l != null && l.language == code) return l;
            return null;
        }

        private static UiTheme _current;
        private static bool _loaded;

        public static UiTheme Current
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _current = Resources.Load<UiTheme>("UiTheme");
                }

                return _current;
            }
        }

        /// <summary>The IMGUI font for the current language.</summary>
        public static Font Font => Current == null ? null : Current.ForLanguage()?.font ?? Current.font;

        /// <summary>The TextMeshPro font for the current language (uGUI screens are built again when the language changes).</summary>
        public static TMP_FontAsset TmpFont => Current == null ? null : Current.ForLanguage()?.tmpFont ?? Current.tmpFont;

        /// <summary>The game's name is always drawn in ZeroCool, whatever the language.</summary>
        public static TMP_FontAsset LogoFont => Current == null ? null : Current.tmpFont;
    }
}
