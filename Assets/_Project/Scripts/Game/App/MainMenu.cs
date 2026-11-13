using PocketHex.Game.UI;
using UnityEngine;

namespace PocketHex.Game.App
{
    /// <summary>
    /// Главное меню (временное, на IMGUI). Локальная игра: выбор числа людей и ботов.
    /// Сетевая игра появится в блоке «Мультиплеер».
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private GameSession _session;
        private int _humans = 1;
        private int _bots = 1;

        private void Start()
        {
            _session = GameSession.EnsureExists();
            _session.SetState(AppState.Menu);

            if (Camera.main == null)
            {
                var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.07f, 0.12f, 0.1f);
            }
        }

        private void OnGUI()
        {
            Gui.Begin();
            var rules = _session.Rules;

            GUI.Label(new Rect(0, 80, Gui.Width, 60), "Pocket Hex", Gui.Title);
            GUI.Label(new Rect(0, 140, Gui.Width, 30), "бильярд с картами-способностями", new GUIStyle(Gui.Label) { alignment = TextAnchor.MiddleCenter });

            var panel = Gui.Centered(420, 300, 60);
            GUILayout.BeginArea(panel, Gui.Box);
            GUILayout.Label("Локальная игра (на одном компьютере)", Gui.Label);
            GUILayout.Space(8);

            _humans = Stepper("Людей", _humans, 0, rules.MaxPlayers);
            _bots = Stepper("Ботов", _bots, 0, rules.MaxPlayers);
            int total = _humans + _bots;
            if (total > rules.MaxPlayers) _bots = rules.MaxPlayers - _humans;
            total = _humans + _bots;

            GUILayout.Space(10);
            bool canStart = total >= rules.MinPlayers && total <= rules.MaxPlayers;
            GUI.enabled = canStart;
            if (GUILayout.Button(canStart ? $"Играть ({total})" : $"Нужно {rules.MinPlayers}–{rules.MaxPlayers} игрока", Gui.Button, GUILayout.Height(44)))
                _session.StartLocalMatch(_humans, _bots);
            GUI.enabled = true;

            GUILayout.Space(6);
            GUI.enabled = false;
            GUILayout.Button("Сетевая игра (скоро)", Gui.Button, GUILayout.Height(36));
            GUI.enabled = true;

            GUILayout.Space(6);
            if (GUILayout.Button("Выход", Gui.Button, GUILayout.Height(36))) _session.QuitGame();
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
