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
    /// In-game check of Unity's online services: anonymous sign-in, Relay allocation,
    /// creating a private room with a code and deleting it. Run by a DevBridge command (development only).
    /// </summary>
    public static class ServicesCheck
    {
        private static string _status = "not run yet";

        public static string DebugRun()
        {
            if (!Application.isPlaying) return "needs Play Mode";
            _status = "running…";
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
                log.Append($"services={UnityServices.State}; ");

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                log.Append($"signed in={AuthenticationService.Instance.IsSignedIn}; ");

                var alloc = await RelayService.Instance.CreateAllocationAsync(3);
                var relayCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                log.Append($"relay={alloc.Region} code={relayCode}; ");

                var session = await MultiplayerService.Instance.CreateSessionAsync(new SessionOptions { MaxPlayers = 4, IsPrivate = true });
                log.Append($"room code={session.Code} seats={session.MaxPlayers}; ");
                await session.AsHost().DeleteAsync();
                log.Append("room deleted; OK");
            }
            catch (Exception e)
            {
                log.Append($"ERROR {e.GetType().Name}: {e.Message}");
            }

            _status = log.ToString();
            Debug.Log($"[Net] {_status}");
        }
    }
}
