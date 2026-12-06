using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PocketHex.Core
{
    /// <summary>
    /// The game's languages. Every phrase on screen goes through here: the English text is its own key, so the code stays readable
    /// and a phrase with no translation simply shows in English.
    ///  • <see cref="T"/> — a fixed phrase: Loc.T("Main menu").
    ///  • <see cref="F"/> — a phrase with values: Loc.F("{0} won ${1:N0}!", who, win). Translators may move {0} … {n} around.
    ///  • <see cref="Plural"/> — a word that changes with a number: Loc.Plural(n, "point", "points") (Russian has three forms).
    /// The translations live in Resources/Localization/strings.txt: one phrase per line, a column per language
    /// (the header row names them: en, ru, …), "\n" for a line break inside a phrase, "#" starts a comment line.
    /// For a plural the English column holds "one|other" and a language's column all its forms, "|" between them.
    /// The chosen language is saved in PlayerPrefs; <see cref="Changed"/> is raised when it changes (screens rebuild their text).
    /// </summary>
    public static class Loc
    {
        /// <summary>A language the game offers: its code (the strings.txt column) and its name in itself.</summary>
        public readonly struct Language
        {
            public readonly string Code, NativeName;

            public Language(string code, string nativeName)
            {
                Code = code;
                NativeName = nativeName;
            }
        }

        /// <summary>Every language the game knows, in the order the settings list them (one shows only if strings.txt has its column).</summary>
        public static readonly Language[] Known =
        {
            new Language("en", "ENGLISH"),
            new Language("ru", "РУССКИЙ"),
            new Language("es", "ESPAÑOL"),
            new Language("pt-BR", "PORTUGUÊS (BR)"),
            new Language("de", "DEUTSCH"),
            new Language("fr", "FRANÇAIS"),
            new Language("pl", "POLSKI"),
            new Language("tr", "TÜRKÇE"),
            new Language("it", "ITALIANO"),
            new Language("uk", "УКРАЇНСЬКА"),
            new Language("zh-Hans", "简体中文"),
            new Language("ja", "日本語"),
            new Language("ko", "한국어"),
            new Language("ky", "КЫРГЫЗЧА"),
        };

        public const string English = "en";
        private const string PrefKey = "BL_Language", TablePath = "Localization/strings";

        private static readonly Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>();
        private static List<Language> _available;
        private static Dictionary<string, string> _current;
        private static string _code;
        private static bool _loaded;

        /// <summary>Raised after the language changes.</summary>
        public static event Action Changed;

        /// <summary>The languages that have a column in strings.txt (English always).</summary>
        public static IReadOnlyList<Language> Available
        {
            get
            {
                Load();
                return _available;
            }
        }

        /// <summary>The current language's code ("en", "ru", …).</summary>
        public static string Current
        {
            get
            {
                Load();
                return _code;
            }
        }

        /// <summary>Is the current language one with no spaces between words (Chinese, Japanese) — lines break between any two letters.</summary>
        public static bool BreaksAnywhere => Current == "zh-Hans" || Current == "ja";

        /// <summary>Switch the language and save the choice (unknown codes fall back to English).</summary>
        public static void Set(string code)
        {
            Load();
            if (!Tables.ContainsKey(code) && code != English) code = English;
            if (code == _code) return;
            _code = code;
            _current = code == English ? null : Tables[code];
            PlayerPrefs.SetInt(PrefKey + "Set", 1);
            PlayerPrefs.SetString(PrefKey, code);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>A fixed phrase in the current language (English if it has no translation).</summary>
        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;
            Load();
            return _current != null && _current.TryGetValue(english, out var t) ? t : english;
        }

        /// <summary>
        /// A short word whose translation depends on where it stands (the roulette's RED is not the shirt's Red): looked up as
        /// "context::english" in strings.txt, English if there is none.
        /// </summary>
        public static string Ctx(string context, string english)
        {
            Load();
            return _current != null && _current.TryGetValue(context + "::" + english, out var t) ? t : english;
        }

        /// <summary>A phrase with values: the English pattern ({0}, {1:N0} …) translated, then filled in.</summary>
        public static string F(string english, params object[] args)
        {
            string pattern = T(english);
            try
            {
                return string.Format(CultureInfo.CurrentCulture, pattern, args);
            }
            catch (FormatException)
            {
                // a broken translation must never break the game: fall back to the English pattern
                return string.Format(CultureInfo.CurrentCulture, english, args);
            }
        }

        /// <summary>The word for a number: Plural(3, "point", "points") → "points" / "очка".</summary>
        public static string Plural(long n, string one, string other)
        {
            Load();
            string key = one + "|" + other;
            if (_current == null || !_current.TryGetValue(key, out var forms)) return Math.Abs(n) == 1 ? one : other;
            var f = forms.Split('|');
            return f[Math.Min(PluralIndex(_code, Math.Abs(n)), f.Length - 1)];
        }

        /// <summary>Which plural form a language uses for a number (the CLDR rules, whole numbers only).</summary>
        public static int PluralIndex(string code, long n)
        {
            switch (code)
            {
                case "ru":
                case "uk":
                    // 1, 21, 31 … — one; 2–4, 22–24 … — few; the rest — many
                    if (n % 10 == 1 && n % 100 != 11) return 0;
                    if (n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14)) return 1;
                    return 2;
                case "pl":
                    if (n == 1) return 0;
                    if (n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14)) return 1;
                    return 2;
                case "fr":
                case "pt-BR":
                    return n <= 1 ? 0 : 1;
                case "zh-Hans":
                case "ja":
                case "ko":
                case "tr":
                case "ky":
                    return 0;
                default:
                    return n == 1 ? 0 : 1;
            }
        }

        /// <summary>Upper case for the current language (Turkish i → İ).</summary>
        public static string Upper(string s) =>
            s == null ? null : Current == "tr" ? s.ToUpper(CultureInfo.GetCultureInfo("tr-TR")) : s.ToUpperInvariant();

        /// <summary>
        /// For tests and tools: use this table (instead of Resources) and this language, without saving anything.
        /// <see cref="Reload"/> goes back to the game's own table and the player's language.
        /// </summary>
        public static void LoadFrom(string tsv, string language)
        {
            Tables.Clear();
            Parse(tsv);
            Finish();
            _code = language == English || Tables.ContainsKey(language) ? language : English;
            _current = _code == English ? null : Tables[_code];
        }

        /// <summary>Read Resources/Localization/strings.txt and the saved language again.</summary>
        public static void Reload()
        {
            Tables.Clear();
            _loaded = false;
            Load();
        }

        // ------------------------------------------------------------------ loading

        private static void Load()
        {
            if (_loaded) return;
            var asset = Resources.Load<TextAsset>(TablePath);
            if (asset != null) Parse(asset.text);
            Finish();
        }

        private static void Finish()
        {
            _loaded = true;
            _available = new List<Language>();
            foreach (var l in Known)
                if (l.Code == English || Tables.ContainsKey(l.Code))
                    _available.Add(l);

            string saved = PlayerPrefs.GetInt(PrefKey + "Set", 0) == 1 ? PlayerPrefs.GetString(PrefKey, English) : SystemLanguage();
            _code = saved == English || Tables.ContainsKey(saved) ? saved : English;
            _current = _code == English ? null : Tables[_code];
        }

        /// <summary>The first time the game starts, it speaks the computer's language if it has it.</summary>
        private static string SystemLanguage() => Application.systemLanguage switch
        {
            UnityEngine.SystemLanguage.Russian => "ru",
            UnityEngine.SystemLanguage.Ukrainian => "uk",
            UnityEngine.SystemLanguage.Belarusian => "ru",
            UnityEngine.SystemLanguage.Spanish => "es",
            UnityEngine.SystemLanguage.Portuguese => "pt-BR",
            UnityEngine.SystemLanguage.German => "de",
            UnityEngine.SystemLanguage.French => "fr",
            UnityEngine.SystemLanguage.Polish => "pl",
            UnityEngine.SystemLanguage.Turkish => "tr",
            UnityEngine.SystemLanguage.Italian => "it",
            UnityEngine.SystemLanguage.ChineseSimplified => "zh-Hans",
            UnityEngine.SystemLanguage.Chinese => "zh-Hans",
            UnityEngine.SystemLanguage.Japanese => "ja",
            UnityEngine.SystemLanguage.Korean => "ko",
            _ => English,
        };

        /// <summary>
        /// The game's font draws every letter as a capital, but it takes «i» for «I» and «ı» for «İ» — the other way round
        /// in Turkish. So Turkish text is stored in Turkish capitals already (values {0} and tags <color> stay as they are).
        /// </summary>
        public static string TurkishCaps(string s)
        {
            var tr = CultureInfo.GetCultureInfo("tr-TR");
            var sb = new System.Text.StringBuilder(s.Length);
            char close = '\0';
            foreach (char c in s)
            {
                if (close != '\0')
                {
                    sb.Append(c);
                    if (c == close) close = '\0';
                    continue;
                }

                if (c == '{') close = '}';
                else if (c == '<') close = '>';
                sb.Append(close != '\0' ? c : char.ToUpper(c, tr));
            }

            return sb.ToString();
        }

        private static void Parse(string tsv)
        {
            string[] header = null;
            foreach (var raw in tsv.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var cells = line.Split('\t');
                if (header == null)
                {
                    header = cells;
                    for (int i = 1; i < header.Length; i++)
                        if (!Tables.ContainsKey(header[i])) Tables[header[i]] = new Dictionary<string, string>();
                    continue;
                }

                string key = Unescape(cells[0]);
                if (key.Length == 0) continue;
                for (int i = 1; i < cells.Length && i < header.Length; i++)
                {
                    string value = Unescape(cells[i]);
                    if (header[i] == "tr") value = TurkishCaps(value);
                    if (value.Length > 0) Tables[header[i]][key] = value;
                }
            }

            // a column with no translations at all is not a language yet
            var empty = new List<string>();
            foreach (var kv in Tables)
                if (kv.Value.Count == 0) empty.Add(kv.Key);
            foreach (var k in empty) Tables.Remove(k);
        }

        private static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t");
    }
}
