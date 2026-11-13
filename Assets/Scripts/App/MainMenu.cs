using PocketHex.UI;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Главное меню (временное, на IMGUI — настоящий интерфейс будет в блоке «Интерфейс»).
    /// Локальная игра: число людей и ботов. Сетевая игра появится в блоке «Мультиплеер».
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private GameConfig config;

        private int _humans = 1;
        private int _bots = 1;

        private void OnGUI()
        {
            if (config == null) return;
            Gui.Begin();

            GUI.Label(new Rect(0, 70, Gui.Width, 60), "Pocket Hex", Gui.Title);
            GUI.Label(new Rect(0, 130, Gui.Width, 30), "бильярд с картами-способностями",
                new GUIStyle(Gui.Label) { alignment = TextAnchor.MiddleCenter });

            GUILayout.BeginArea(Gui.Centered(420, 300, 60), Gui.Box);
            GUILayout.Label("Локальная игра (на одном компьютере)", Gui.Label);
            GUILayout.Space(8);
            _humans = Stepper("Людей", _humans, 0, config.maxPlayers);
            _bots = Stepper("Ботов", _bots, 0, config.maxPlayers);
            if (_humans + _bots > config.maxPlayers) _bots = config.maxPlayers - _humans;
            int total = _humans + _bots;

            GUILayout.Space(10);
            bool canStart = total >= config.minPlayers && total <= config.maxPlayers;
            GUI.enabled = canStart;
            if (GUILayout.Button(canStart ? $"Играть ({total})" : $"Нужно {config.minPlayers}–{config.maxPlayers} игрока", Gui.Button, GUILayout.Height(44)))
                GameSession.GetOrCreate().StartLocalMatch(_humans, _bots, config.maxPlayers);
            GUI.enabled = false;
            GUILayout.Space(6);
            GUILayout.Button("Сетевая игра (скоро)", Gui.Button, GUILayout.Height(36));
            GUI.enabled = true;
            GUILayout.Space(6);
            if (GUILayout.Button("Выход", Gui.Button, GUILayout.Height(36))) GameSession.Quit();
            GUILayout.EndArea();
        }

        private static int Stepper(string label, int value, int min, int max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value}", Gui.Label, GUILayout.Width(200));
            if (GUILayout.Button("−", Gui.Button, GUILayout.Width(48))) value--;
            if (GUILayout.Button("+", Gui.Button, GUILayout.Width(48))) value++;
            GUILayout.EndHorizontal();
            return Mathf.Clamp(value, min, max);
        }
    }
}
