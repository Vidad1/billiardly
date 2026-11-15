using TMPro;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// Оформление интерфейса: шрифт игры (Assets/Fonts) для старых экранов (IMGUI) и для uGUI (TextMeshPro).
    /// Лежит в Resources/UiTheme — создаётся меню «Billiardly → Настроить интерфейс и шрифт».
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/UI Theme", fileName = "UiTheme")]
    public sealed class UiTheme : ScriptableObject
    {
        public Font font;
        public TMP_FontAsset tmpFont;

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

        public static Font Font => Current != null ? Current.font : null;
        public static TMP_FontAsset TmpFont => Current != null ? Current.tmpFont : null;
    }
}
