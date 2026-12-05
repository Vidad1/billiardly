using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// Temporary IMGUI interface (before the "UI" block): scaling to the screen height and shared styles.
    /// All layout is in "virtual" pixels for a screen height of 720.
    /// </summary>
    public static class Gui
    {
        public const float ReferenceHeight = 720f;

        private static GUIStyle _title, _label, _button, _box;

        public static float Scale => Screen.height / ReferenceHeight;
        public static float Width => Screen.width / Scale;
        public static float Height => ReferenceHeight;

        public static void Begin()
        {
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
            // the game font (UiTheme) — for all IMGUI labels: styles without their own font take it from the skin
            var font = UiTheme.Font;
            if (font != null && GUI.skin.font != font) GUI.skin.font = font;
            EnsureStyles();
        }

        /// <summary>No "fake" bold for our own font — the letters get blurry.</summary>
        private static FontStyle Bold => UiTheme.Font != null ? FontStyle.Normal : FontStyle.Bold;

        public static GUIStyle Title { get { EnsureStyles(); return _title; } }
        public static GUIStyle Label { get { EnsureStyles(); return _label; } }
        public static GUIStyle Button { get { EnsureStyles(); return _button; } }
        public static GUIStyle Box { get { EnsureStyles(); return _box; } }

        private static void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = new Color(0.95f, 0.88f, 0.55f);
            _label = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            _label.normal.textColor = Color.white;
            _button = new GUIStyle(GUI.skin.button) { fontSize = 20 };
            _box = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.UpperLeft, padding = new RectOffset(12, 12, 10, 10) };
            _box.normal.textColor = Color.white;
            _title.hover = _title.normal;
            _label.hover = _label.normal;
        }

        /// <summary>A rectangle in the center of the screen.</summary>
        public static Rect Centered(float width, float height, float yOffset = 0) =>
            new Rect((Width - width) / 2, (Height - height) / 2 + yOffset, width, height);

        // ------------------------------------------------------------------ cartoon elements

        public static readonly Color Ink = new Color(0.14f, 0.11f, 0.16f);
        public static readonly Color Panel = new Color(0.98f, 0.94f, 0.86f);

        /// <summary>Text color for "gained points" and "lost a point" (slightly lighter than plain green and red).</summary>
        public static readonly Color GoodText = new Color(0.62f, 1f, 0.6f);
        public static readonly Color BadText = new Color(1f, 0.58f, 0.52f);

        /// <summary>In linear color space IMGUI brightens colors — we convert them in advance.</summary>
        public static Color ToUi(Color c) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? new Color(c.linear.r, c.linear.g, c.linear.b, c.a) : c;

        /// <summary>A rounded plate.</summary>
        public static void Round(Rect r, Color c, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ToUi(c), 0f, radius);

        /// <summary>A cartoon-style plate: shadow, dark outline, fill.</summary>
        public static void Card(Rect r, Color fill, float radius = 14f, float outline = 3f)
        {
            Round(new Rect(r.x, r.y + 4, r.width, r.height), new Color(0f, 0f, 0f, 0.25f), radius + outline);
            Round(new Rect(r.x - outline, r.y - outline, r.width + outline * 2, r.height + outline * 2), Ink, radius + outline);
            Round(r, fill, radius);
        }

        private static GUIStyle _outlined;

        /// <summary>
        /// A text style without states: the standard label has its own hover color,
        /// and the 5-copy outline was recolored to it — the text looked "doubled". One color for all states.
        /// </summary>
        private static GUIStyle PlainLabel() => new GUIStyle(GUI.skin.label)
        {
            fontStyle = Bold,
            wordWrap = false,
            hover = new GUIStyleState(),
            active = new GUIStyleState(),
            focused = new GUIStyleState(),
            onNormal = new GUIStyleState(),
            onHover = new GUIStyleState(),
            onActive = new GUIStyleState(),
            onFocused = new GUIStyleState(),
        };

        private static void SetColor(GUIStyle style, Color c)
        {
            style.normal.textColor = c;
            style.hover.textColor = c;
            style.active.textColor = c;
            style.focused.textColor = c;
        }

        /// <summary>Bold text with a dark outline (readable on any background).</summary>
        public static void OutlinedLabel(Rect r, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            // a solid black outline, even all round: the text is stamped round a circle (8 directions for small text,
            // 16 for big — 4 left gaps at the diagonals, and a see-through outline went grey where the stamps overlapped)
            OutlinedTitle(r, text, fontSize, color, OutlineInk, 0f, anchor);
        }

        /// <summary>
        /// A big title with a solid even outline: the text stamped round a circle of 16 directions in an opaque colour
        /// (the 4-direction OutlinedLabel shows gaps at the diagonals and goes grey on a light panel at big sizes).
        /// </summary>
        public static void OutlinedTitle(Rect r, string text, int fontSize, Color color, Color outline, float width = 0f, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            if (_outlined == null) _outlined = PlainLabel();
            fontSize = FitSize(_outlined, text, fontSize, r.width);
            _outlined.fontSize = fontSize;
            _outlined.alignment = anchor;
            float o = width > 0f ? width : Mathf.Max(1.3f, fontSize / 14f);
            int n = fontSize >= 20 ? 16 : 8;
            SetColor(_outlined, ToUi(outline));
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                GUI.Label(new Rect(r.x + Mathf.Cos(a) * o, r.y + Mathf.Sin(a) * o, r.width, r.height), text, _outlined);
            }

            SetColor(_outlined, ToUi(color));
            GUI.Label(r, text, _outlined);
        }

        private static GUIStyle _plain;
        private static GUIStyle _measure;

        /// <summary>The outline colour of OutlinedLabel: nearly black.</summary>
        public static readonly Color OutlineInk = new Color(0.03f, 0.025f, 0.04f, 1f);

        /// <summary>
        /// The biggest font size up to fontSize at which a one-line text fits the width (a little room left for the outline) —
        /// so no label ever runs out of its window, whatever the text or the screen size.
        /// </summary>
        private static int FitSize(GUIStyle style, string text, int fontSize, float width)
        {
            if (string.IsNullOrEmpty(text) || width <= 0f) return fontSize;
            style.fontSize = fontSize;
            float w = style.CalcSize(new GUIContent(text)).x;
            float room = width - 8f;
            if (w <= room) return fontSize;
            int size = Mathf.Max(8, Mathf.FloorToInt(fontSize * room / w));
            style.fontSize = size;
            while (size > 8 && style.CalcSize(new GUIContent(text)).x > room) style.fontSize = --size;
            return size;
        }

        /// <summary>Text width (with the same font as Text and OutlinedLabel).</summary>
        public static float MeasureText(string text, int fontSize)
        {
            if (_measure == null) _measure = PlainLabel();
            _measure.fontSize = fontSize;
            return _measure.CalcSize(new GUIContent(text)).x;
        }

        /// <summary>
        /// Splits text into lines no wider than width: at spaces, and also between Chinese / Japanese characters
        /// (they don't use spaces). Closing punctuation never starts a line.
        /// </summary>
        public static List<string> WrapLines(string text, int fontSize, float width)
        {
            var lines = new List<string>();
            var cur = new StringBuilder();
            foreach (var (piece, spaceBefore) in WrapPieces(text ?? ""))
            {
                string next = cur.Length == 0 ? piece : cur + (spaceBefore ? " " : "") + piece;
                if (cur.Length > 0 && MeasureText(next, fontSize) > width)
                {
                    lines.Add(cur.ToString());
                    cur.Clear().Append(piece);
                }
                else cur.Clear().Append(next);
            }

            if (cur.Length > 0 || lines.Count == 0) lines.Add(cur.ToString());
            return lines;
        }

        private const string NoLineStart = "、。，．！？：；）」』】〕〉》ー…・ぁぃぅぇぉっゃゅょァィゥェォッャュョ!?.,:;)";

        /// <summary>A line may break before or after this character (CJK ideographs, kana, full-width signs).</summary>
        private static bool BreaksAround(char c) =>
            (c >= '　' && c <= 'ヿ') || (c >= '㐀' && c <= '䶿') || (c >= '一' && c <= '鿿') || (c >= '＀' && c <= '￯');

        private static IEnumerable<(string piece, bool spaceBefore)> WrapPieces(string text)
        {
            bool firstWord = true;
            foreach (var word in text.Split(' '))
            {
                int start = 0;
                for (int i = 1; i < word.Length; i++)
                {
                    bool cut = (BreaksAround(word[i]) || BreaksAround(word[i - 1])) && NoLineStart.IndexOf(word[i]) < 0;
                    if (!cut) continue;
                    yield return (word.Substring(start, i - start), start == 0 && !firstWord);
                    start = i;
                }

                yield return (word.Substring(start), start == 0 && !firstWord);
                firstWord = false;
            }
        }

        /// <summary>Plain bold text of a given color.</summary>
        public static void Text(Rect r, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (_plain == null) _plain = PlainLabel();
            _plain.fontSize = FitSize(_plain, text, fontSize, r.width);
            _plain.alignment = anchor;
            SetColor(_plain, ToUi(color));
            GUI.Label(r, text, _plain);
        }

        private static GUIStyle _paragraph;

        /// <summary>Text with line wrapping.</summary>
        public static void Paragraph(Rect r, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.UpperCenter, bool bold = false)
        {
            if (_paragraph == null)
            {
                _paragraph = PlainLabel();
                _paragraph.wordWrap = true;
            }

            _paragraph.fontStyle = bold ? Bold : FontStyle.Normal;
            _paragraph.fontSize = fontSize;
            _paragraph.alignment = anchor;
            SetColor(_paragraph, ToUi(color));
            GUI.Label(r, text, _paragraph);
        }

        /// <summary>A paragraph that always fits its rect: the font gets smaller (down to minSize) until the wrapped text fits.</summary>
        public static void ParagraphFit(Rect r, string text, int fontSize, int minSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            if (_paragraph == null)
            {
                _paragraph = PlainLabel();
                _paragraph.wordWrap = true;
            }

            _paragraph.fontStyle = FontStyle.Normal;
            int size = fontSize;
            for (; size > minSize; size--)
            {
                _paragraph.fontSize = size;
                if (_paragraph.CalcHeight(new GUIContent(text), r.width) <= r.height) break;
            }

            Paragraph(r, text, size, color, anchor);
        }

        /// <summary>A cartoon button. Returns true when pressed.</summary>
        public static bool CartoonButton(Rect r, string text, Color fill, bool enabled = true)
        {
            if (!enabled)
            {
                // inactive: a darker shade of the same button that doesn't react
                Card(r, Color.Lerp(fill, new Color(0.12f, 0.12f, 0.14f), 0.45f), 12f);
                OutlinedLabel(r, text, 22, new Color(0.82f, 0.82f, 0.84f));
                return false;
            }

            bool hover = r.Contains(Event.current.mousePosition);
            Card(r, hover ? Color.Lerp(fill, Color.white, 0.15f) : fill, 12f);
            OutlinedLabel(r, text, 22, Color.white);
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
            if (clicked) PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiClick);
            return clicked;
        }
    }
}
