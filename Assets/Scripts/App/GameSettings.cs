using PocketHex.UI;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Настройки игрока (PlayerPrefs): чувствительность мыши, инверсия по вертикали, угол обзора в комнате.
    /// Окно настроек рисуется из паузы в комнате и из главного меню.
    /// </summary>
    public static class GameSettings
    {
        private const string SensKey = "PH_MouseSensitivity", InvertKey = "PH_InvertY", FovKey = "PH_FieldOfView";

        public const float MinSensitivity = 0.02f, MaxSensitivity = 0.5f, DefaultSensitivity = 0.12f;

        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(SensKey, DefaultSensitivity);
            set => PlayerPrefs.SetFloat(SensKey, Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
        }

        public static bool InvertY
        {
            get => PlayerPrefs.GetInt(InvertKey, 0) == 1;
            set => PlayerPrefs.SetInt(InvertKey, value ? 1 : 0);
        }

        public static float FieldOfView
        {
            get => PlayerPrefs.GetFloat(FovKey, 70f);
            set => PlayerPrefs.SetFloat(FovKey, Mathf.Clamp(value, 55f, 95f));
        }

        /// <summary>Окно настроек внутри прямоугольника r. Возвращает true, когда нажали Back.</summary>
        public static bool Draw(Rect r)
        {
            Gui.Card(r, Gui.Panel, 18f);
            Gui.OutlinedLabel(new Rect(r.x, r.y + 12, r.width, 40), "Settings", 28, Color.white);
            float x = r.x + 30, w = r.width - 60, y = r.y + 70;

            Gui.Text(new Rect(x, y, w, 26), $"Mouse sensitivity: {MouseSensitivity / DefaultSensitivity:0.0}x", 18, Gui.Ink);
            float sens = GUI.HorizontalSlider(new Rect(x, y + 30, w, 20), MouseSensitivity, MinSensitivity, MaxSensitivity);
            if (!Mathf.Approximately(sens, MouseSensitivity)) MouseSensitivity = sens;
            y += 66;

            Gui.Text(new Rect(x, y, w, 26), $"Field of view: {FieldOfView:0}°", 18, Gui.Ink);
            float fov = GUI.HorizontalSlider(new Rect(x, y + 30, w, 20), FieldOfView, 55f, 95f);
            if (!Mathf.Approximately(fov, FieldOfView)) FieldOfView = Mathf.Round(fov);
            y += 66;

            bool invert = GUI.Toggle(new Rect(x, y + 4, 20, 20), InvertY, GUIContent.none);
            if (invert != InvertY) InvertY = invert;
            Gui.Text(new Rect(x + 28, y, w, 26), "Invert mouse Y", 18, Gui.Ink);

            bool back = Gui.CartoonButton(new Rect(r.x + (r.width - 160) / 2f, r.yMax - 62, 160, 44), "Back", new Color(0.45f, 0.45f, 0.5f));
            if (back) PlayerPrefs.Save();
            return back;
        }
    }
}
