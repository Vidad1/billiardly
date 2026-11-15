using PocketHex.Core;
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
        private BotLevel _botLevel = BotLevel.Medium;
        private bool _settings;

        private void OnGUI()
        {
            if (config == null) return;
            Gui.Begin();

            GUI.Label(new Rect(0, 70, Gui.Width, 60), "Pocket Hex", Gui.Title);
            GUI.Label(new Rect(0, 130, Gui.Width, 30), "billiards with ability cards",
                new GUIStyle(Gui.Label) { alignment = TextAnchor.MiddleCenter });

            if (_settings)
            {
                if (GameSettings.Draw(Gui.Centered(420, 330, 70))) _settings = false;
                return;
            }

            GUILayout.BeginArea(Gui.Centered(420, 400, 80), Gui.Box);
            GUILayout.Label("Local game (one computer)", Gui.Label);
            GUILayout.Space(8);
            _humans = Stepper("Humans", _humans, 0, config.maxPlayers);
            _bots = Stepper("Bots", _bots, 0, config.maxPlayers);
            if (_humans + _bots > config.maxPlayers) _bots = config.maxPlayers - _humans;
            int total = _humans + _bots;
            GUI.enabled = _bots > 0;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Bot level: {_botLevel}", Gui.Label, GUILayout.Width(200));
            if (GUILayout.Button("<", Gui.Button, GUILayout.Width(48))) _botLevel = (BotLevel)(((int)_botLevel + 2) % 3);
            if (GUILayout.Button(">", Gui.Button, GUILayout.Width(48))) _botLevel = (BotLevel)(((int)_botLevel + 1) % 3);
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            GUILayout.Space(10);
            bool canStart = total >= config.minPlayers && total <= config.maxPlayers;
            GUI.enabled = canStart;
            if (GUILayout.Button(canStart ? $"Play ({total})" : $"Need {config.minPlayers}–{config.maxPlayers} players", Gui.Button, GUILayout.Height(44)))
                GameSession.GetOrCreate().StartLocalMatch(_humans, _bots, config.maxPlayers, _botLevel);
            GUI.enabled = false;
            GUILayout.Space(6);
            GUILayout.Button("Online (coming soon)", Gui.Button, GUILayout.Height(36));
            GUI.enabled = true;
            GUILayout.Space(6);
            if (GUILayout.Button("Settings", Gui.Button, GUILayout.Height(36))) _settings = true;
            GUILayout.Space(6);
            if (GUILayout.Button("Quit", Gui.Button, GUILayout.Height(36))) GameSession.Quit();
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
