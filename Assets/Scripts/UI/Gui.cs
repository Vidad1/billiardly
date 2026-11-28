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
            if (_outlined == null) _outlined = PlainLabel();
            _outlined.fontSize = fontSize;
            _outlined.alignment = anchor;
            // a thin semi-transparent outline without a separate drop shadow — readable, but doesn't "pop out"
            SetColor(_outlined, ToUi(new Color(Ink.r, Ink.g, Ink.b, 0.8f)));
            float o = Mathf.Max(1.1f, fontSize / 16f);
            foreach (var d in new[] { new Vector2(-o, 0), new Vector2(o, 0), new Vector2(0, -o), new Vector2(0, o) })
                GUI.Label(new Rect(r.x + d.x, r.y + d.y, r.width, r.height), text, _outlined);
            SetColor(_outlined, ToUi(color));
            GUI.Label(r, text, _outlined);
        }

        /// <summary>
        /// A big title with a solid even outline: the text stamped round a circle of 16 directions in an opaque colour
        /// (the 4-direction OutlinedLabel shows gaps at the diagonals and goes grey on a light panel at big sizes).
        /// </summary>
        public static void OutlinedTitle(Rect r, string text, int fontSize, Color color, Color outline, float width = 0f, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            if (_outlined == null) _outlined = PlainLabel();
            _outlined.fontSize = fontSize;
            _outlined.alignment = anchor;
            float o = width > 0f ? width : Mathf.Max(1.5f, fontSize / 14f);
            SetColor(_outlined, ToUi(outline));
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8f;
                GUI.Label(new Rect(r.x + Mathf.Cos(a) * o, r.y + Mathf.Sin(a) * o, r.width, r.height), text, _outlined);
            }

            SetColor(_outlined, ToUi(color));
            GUI.Label(r, text, _outlined);
        }

        private static GUIStyle _plain;
        private static GUIStyle _measure;

        /// <summary>Text width (with the same font as Text and OutlinedLabel).</summary>
        public static float MeasureText(string text, int fontSize)
        {
            if (_measure == null) _measure = PlainLabel();
            _measure.fontSize = fontSize;
            return _measure.CalcSize(new GUIContent(text)).x;
        }

        /// <summary>Plain bold text of a given color.</summary>
        public static void Text(Rect r, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (_plain == null) _plain = PlainLabel();
            _plain.fontSize = fontSize;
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
