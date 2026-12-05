using PocketHex.Audio;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PocketHex.UI
{
    /// <summary>
    /// uGUI building blocks in the game's cartoon style (like the old IMGUI): rounded panels with a dark outline,
    /// colored buttons with a "shadow" underneath, text in the game font (UiTheme) with an outline.
    /// The UI is built by code — no prefabs — so it works the same in any scene.
    /// Sizes are in pixels of a 720-high screen (CanvasScaler fits them to the real screen).
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Ink = new Color(0.14f, 0.11f, 0.16f);
        public static readonly Color Cream = new Color(0.98f, 0.94f, 0.86f);
        public static readonly Color Green = new Color(0.36f, 0.72f, 0.4f);
        public static readonly Color Blue = new Color(0.3f, 0.5f, 0.82f);
        public static readonly Color Orange = new Color(0.92f, 0.58f, 0.24f);
        public static readonly Color Red = new Color(0.85f, 0.35f, 0.3f);
        public static readonly Color Grey = new Color(0.52f, 0.5f, 0.56f);
        public static readonly Color Gold = new Color(1f, 0.85f, 0.35f);
        public static readonly Color Lilac = new Color(0.66f, 0.52f, 0.86f);

        private static Sprite _round;

        /// <summary>A rounded rectangle for 9-slice (corners don't stretch).</summary>
        public static Sprite Round
        {
            get
            {
                if (_round != null) return _round;
                const int size = 64, r = 24;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UiRound" };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(r - x - 0.5f, x + 0.5f - (size - r)));
                    float dy = Mathf.Max(0f, Mathf.Max(r - y - 0.5f, y + 0.5f - (size - r)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
                }

                tex.Apply();
                _round = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return _round;
            }
        }

        // ------------------------------------------------------------------ canvas

        /// <summary>A canvas over the screen (scaled by a height of 720) and an EventSystem for mouse and keyboard.</summary>
        public static Canvas CreateCanvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(es);
        }

        // ------------------------------------------------------------------ layout

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Stretch over the whole parent with margins.</summary>
        public static RectTransform Fill(this RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Place: anchor (0..1 of the parent), offset from the anchor and size.</summary>
        public static RectTransform At(this RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static LayoutElement Size(this Component c, float height, float width = -1f)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = height;
            if (width > 0f) le.preferredWidth = le.minWidth = width;
            return le;
        }

        public static VerticalLayoutGroup Column(this RectTransform rt, float spacing, int padding = 0, TextAnchor align = TextAnchor.UpperCenter)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childAlignment = align;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(this RectTransform rt, float spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = align;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = true;
            return h;
        }

        // ------------------------------------------------------------------ panels and text

        /// <summary>A rounded panel with a dark outline and shadow; returns the inner part (where content goes).</summary>
        public static RectTransform Panel(Transform parent, string name, Color fill, float outline = 4f, float radius = 18f)
        {
            var root = Rect(parent, name);
            var shadow = Image(Rect(root, "Shadow").Fill(0, outline + 2, 0, -(outline + 2)), new Color(0f, 0f, 0f, 0.25f), radius + outline);
            shadow.raycastTarget = false;
            Image(Rect(root, "Outline").Fill(), Ink, radius + outline);
            Image(Rect(root, "Fill").Fill(outline, outline, outline, outline), fill, radius);
            var content = Rect(root, "Content").Fill(outline, outline, outline, outline);
            return content;
        }

        public static Image Image(RectTransform rt, Color color, float radius = 0f)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (radius > 0f)
            {
                img.sprite = Round;
                img.type = UnityEngine.UI.Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 24f / radius; // corner radius in canvas pixels
            }

            return img;
        }

        /// <summary>Text in the game font; outline — a dark outline (for light text on a picture).</summary>
        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, float outline = 0f, TMP_FontAsset font = null)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if ((font ?? UiTheme.TmpFont) != null) t.font = font ?? UiTheme.TmpFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            if (outline > 0f)
            {
                // a solid, nearly black outline (a see-through one looked grey and uneven on big text)
                t.outlineWidth = outline * 0.8f;
                t.outlineColor = new Color32(8, 6, 10, 255);
            }

            return t;
        }

        /// <summary>A one-line text shrinks (down to 55 %) rather than run out of its box.</summary>
        public static TextMeshProUGUI FitWidth(TextMeshProUGUI t)
        {
            t.enableAutoSizing = true;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = Mathf.Max(8f, t.fontSize * 0.55f);
            return t;
        }

        /// <summary>A dark shadow under the text (big titles).</summary>
        public static void Shadow(TextMeshProUGUI t, Vector2 offset, float softness = 0.15f)
        {
            var m = t.fontMaterial; // its own material instance
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(Ink.r, Ink.g, Ink.b, 0.5f));
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, offset.x);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, offset.y);
            m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, softness);
            t.UpdateMeshPadding();
        }

        // ------------------------------------------------------------------ controls

        /// <summary>A cartoon button: colored, outlined, shadow underneath; lightens on hover, "sinks" when pressed.</summary>
        public static Button Button(Transform parent, string label, Color color, Action onClick, float fontSize = 26f)
        {
            var root = Rect(parent, "Button " + label);
            var shadow = Image(Rect(root, "Shadow").Fill(0, 5, 0, -5), Color.Lerp(color, Color.black, 0.45f), 16f);
            shadow.raycastTarget = false;
            Image(Rect(root, "Outline").Fill(), Ink, 16f);
            var body = Rect(root, "Body").Fill(3, 3, 3, 3);
            var fill = Image(body, color, 13f);
            var gloss = Image(Rect(body, "Gloss").Fill(8, 4, 8, 0), new Color(1f, 1f, 1f, 0.18f), 8f);
            gloss.rectTransform.anchorMin = new Vector2(0f, 0.55f);
            gloss.raycastTarget = false;

            var t = Text(body, label, fontSize, Color.white, TextAlignmentOptions.Center, 0.22f);
            t.rectTransform.Fill(6, 0, 6, 2);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            FitWidth(t);

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.7f);
            colors.colorMultiplier = 1.2f;
            button.colors = colors;
            button.onClick.AddListener(() => Sfx.Play(SoundId.UiClick));
            if (onClick != null) button.onClick.AddListener(() => onClick());
            root.gameObject.AddComponent<PressDip>().Init(body, t.rectTransform);
            return button;
        }

        public static void SetLabel(this Button b, string label)
        {
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) t.text = label;
        }

        /// <summary>A slider: a groove, a color fill and a round handle.</summary>
        public static Slider Slider(Transform parent, float min, float max, float value, Action<float> onChange, Color? color = null)
        {
            var root = Rect(parent, "Slider");
            var slider = root.gameObject.AddComponent<Slider>();
            Image(Rect(root, "Track").Fill(0, 9, 0, 9), Ink, 9f);
            var fillArea = Rect(root, "Fill Area").Fill(3, 12, 3, 12);
            var fill = Rect(fillArea, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.sizeDelta = Vector2.zero;
            Image(fill, color ?? Gold, 6f);
            var handleArea = Rect(root, "Handle Area").Fill(12, 0, 12, 0);
            var handle = Rect(handleArea, "Handle");
            handle.sizeDelta = new Vector2(26, 0);
            Image(handle, Ink, 13f);
            var inner = Image(Rect(handle, "Inner").Fill(4, 4, 4, 4), Cream, 9f);
            inner.raycastTarget = false;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;
            if (onChange != null) slider.onValueChanged.AddListener(v => onChange(v));
            return slider;
        }

        /// <summary>A checkbox with a label on the right.</summary>
        public static Toggle Toggle(Transform parent, string label, bool value, Action<bool> onChange, float fontSize = 20f)
        {
            var root = Rect(parent, "Toggle " + label);
            root.Row(12f).childForceExpandHeight = false; // the box stays a 32×32 square however tall the row is
            var box = Rect(root, "Box");
            box.Size(32f, 32f);
            var bg = Image(box, Ink, 8f);
            var empty = Image(Rect(box, "Empty").Fill(3, 3, 3, 3), Color.white, 6f); // off — a light cell
            empty.raycastTarget = false;
            var mark = Image(Rect(box, "Check").Fill(5, 5, 5, 5), Green, 5f);
            var t = Text(root, label, fontSize, Ink, TextAlignmentOptions.Left);
            t.Size(32f).flexibleWidth = 1f;
            var toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = bg;
            toggle.graphic = mark;
            toggle.isOn = value;
            toggle.onValueChanged.AddListener(_ => Sfx.Play(SoundId.UiClick));
            if (onChange != null) toggle.onValueChanged.AddListener(v => onChange(v));
            return toggle;
        }

        /// <summary>An input field (nickname, room code).</summary>
        public static TMP_InputField Input(Transform parent, string placeholder, string value, int limit, Action<string> onChange, float fontSize = 22f)
        {
            var root = Rect(parent, "Input");
            Image(root, Ink, 12f);
            var bg = Image(Rect(root, "Field").Fill(3, 3, 3, 3), Color.white, 10f);
            var area = Rect(root, "Text Area").Fill(14, 4, 14, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = Text(area, placeholder, fontSize, new Color(0.55f, 0.52f, 0.56f), TextAlignmentOptions.Left);
            ph.rectTransform.Fill();
            ph.textWrappingMode = TextWrappingModes.NoWrap;
            FitWidth(ph);
            var txt = Text(area, "", fontSize, Ink, TextAlignmentOptions.Left);
            txt.rectTransform.Fill();
            txt.textWrappingMode = TextWrappingModes.NoWrap;

            var input = root.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.textComponent = txt;
            input.placeholder = ph;
            input.targetGraphic = bg;
            input.characterLimit = limit;
            input.fontAsset = txt.font;
            input.pointSize = fontSize;
            input.caretWidth = 3;
            input.customCaretColor = true;
            input.caretColor = Ink;
            input.text = value ?? "";
            if (onChange != null) input.onValueChanged.AddListener(v => onChange(v));
            return input;
        }

        /// <summary>A scrollable area: returns the content (a column that grows with the text height).</summary>
        public static RectTransform Scroll(Transform parent, out ScrollRect scroll)
        {
            var root = Rect(parent, "Scroll");
            scroll = root.gameObject.AddComponent<ScrollRect>();
            var viewport = Rect(root, "Viewport").Fill(0, 0, 18, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            content.Column(10f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bar = Rect(root, "Scrollbar");
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = Vector2.one;
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = new Vector2(10f, 0f);
            Image(bar, new Color(0f, 0f, 0f, 0.15f), 5f);
            var handle = Rect(Rect(bar, "Sliding Area").Fill(), "Handle").Fill();
            Image(handle, Ink, 5f);
            var sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle;
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.targetGraphic = handle.GetComponent<Image>();

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.verticalScrollbar = sb;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            return content;
        }

        /// <summary>The button "sinks" slightly when pressed (like in the old cartoon IMGUI).</summary>
        private sealed class PressDip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            private RectTransform _body, _label;

            public void Init(RectTransform body, RectTransform label)
            {
                _body = body;
                _label = label;
            }

            public void OnPointerDown(PointerEventData e) => Dip(true);
            public void OnPointerUp(PointerEventData e) => Dip(false);
            public void OnPointerExit(PointerEventData e) => Dip(false);

            private void Dip(bool down)
            {
                if (_body == null) return;
                _body.offsetMin = new Vector2(3, down ? -1 : 3);
                _body.offsetMax = new Vector2(-3, down ? -7 : -3);
            }
        }
    }
}
