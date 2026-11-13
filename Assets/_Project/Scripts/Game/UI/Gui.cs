using UnityEngine;

namespace PocketHex.Game.UI
{
    /// <summary>
    /// Временный интерфейс на IMGUI (до блока «Интерфейс»): масштаб под высоту экрана и общие стили.
    /// Вся разметка считается в «виртуальных» пикселях при высоте экрана 720.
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
            EnsureStyles();
        }

        public static GUIStyle Title { get { EnsureStyles(); return _title; } }
        public static GUIStyle Label { get { EnsureStyles(); return _label; } }
        public static GUIStyle Button { get { EnsureStyles(); return _button; } }
        public static GUIStyle Box { get { EnsureStyles(); return _box; } }

        private static void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _title.normal.textColor = new Color(0.95f, 0.88f, 0.55f);
            _label = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            _label.normal.textColor = Color.white;
            _button = new GUIStyle(GUI.skin.button) { fontSize = 20 };
            _box = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.UpperLeft, padding = new RectOffset(12, 12, 10, 10) };
            _box.normal.textColor = Color.white;
        }

        /// <summary>Прямоугольник по центру экрана.</summary>
        public static Rect Centered(float width, float height, float yOffset = 0) =>
            new Rect((Width - width) / 2, (Height - height) / 2 + yOffset, width, height);
    }
}
