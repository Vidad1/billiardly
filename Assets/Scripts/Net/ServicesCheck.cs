using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using Unity.Services.Relay;
using UnityEngine;

namespace PocketHex.Net
{
    /// <summary>
    /// Проверка сетевых сервисов Unity из игры: анонимный вход, выделение места на Relay,
    /// создание закрытой комнаты с кодом и её удаление. Запускается командой DevBridge (только для разработки).
    /// </summary>
    public static class ServicesCheck
    {
        private static string _status = "не запускалась";

        public static string DebugRun()
        {
            if (!Application.isPlaying) return "нужен Play Mode";
            _status = "идёт…";
            _ = Run();
            return _status;
        }

        public static string DebugStatus() => _status;

        private static async Task Run()
        {
            var log = new System.Text.StringBuilder();
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync();
                log.Append($"сервисы={UnityServices.State}; ");

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                log.Append($"вход={AuthenticationService.Instance.IsSignedIn}; ");

                var alloc = await RelayService.Instance.CreateAllocationAsync(3);
                var relayCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                log.Append($"relay={alloc.Region} код={relayCode}; ");

                var session = await MultiplayerService.Instance.CreateSessionAsync(new SessionOptions { MaxPlayers = 4, IsPrivate = true });
                log.Append($"комната код={session.Code} мест={session.MaxPlayers}; ");
                await session.AsHost().DeleteAsync();
                log.Append("комната удалена; OK");
            }
            catch (Exception e)
            {
                log.Append($"ОШИБКА {e.GetType().Name}: {e.Message}");
            }

            _status = log.ToString();
            Debug.Log($"[Сеть] {_status}");
        }
    }
}
