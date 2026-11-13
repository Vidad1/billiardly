using UnityEngine;

namespace PocketHex.Game.App
{
    /// <summary>Сцена Boot: создать сессию, применить базовые настройки и открыть меню.</summary>
    public sealed class BootLoader : MonoBehaviour
    {
        private void Start()
        {
            Application.targetFrameRate = 120;
            QualitySettings.vSyncCount = 1;
            GameSession.EnsureExists().GoToMenu();
        }
    }
}
