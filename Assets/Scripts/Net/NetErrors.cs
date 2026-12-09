using System;
using Unity.Services.Core;
using Unity.Services.Multiplayer;

namespace PocketHex.Net
{
    /// <summary>Why creating or joining an online room failed, in terms a player can act on.</summary>
    public enum NetFailure
    {
        Unknown,
        RoomNotFound,
        RoomFull,
        NoInternet,
        /// <summary>Unity's online services refuse new rooms: the project's free Relay allowance is used up.</summary>
        ServiceLimit,
        /// <summary>Too many requests right now (rate limit) or no free relay server: a short wait helps.</summary>
        ServersBusy,
    }

    /// <summary>
    /// Turns Unity Gaming Services exceptions into a <see cref="NetFailure"/> and a short message.
    /// Codes: Relay 15xxx and Lobby 16xxx end in the HTTP status (403, 429, 503…); common codes are in <see cref="CommonErrorCodes"/>.
    /// </summary>
    public static class NetErrors
    {
        public static NetFailure Classify(Exception e, bool joining)
        {
            // the services wrap their errors (SessionException → RequestFailedException), so look through the whole chain
            for (var x = e; x != null; x = x.InnerException is AggregateException a && a.InnerExceptions.Count > 0 ? a.InnerExceptions[0] : x.InnerException)
            {
                var kind = x switch
                {
                    SessionException s => FromSession(s.Error, joining),
                    RequestFailedException r => FromCode(r.ErrorCode, joining),
                    _ => NetFailure.Unknown,
                };
                if (kind != NetFailure.Unknown) return kind;
            }

            return FromText(e?.ToString() ?? "", joining);
        }

        public static NetFailure FromSession(SessionError error, bool joining) => error switch
        {
            SessionError.RateLimitExceeded => NetFailure.ServersBusy,
            SessionError.Forbidden => NetFailure.ServiceLimit,
            SessionError.SessionNotFound when joining => NetFailure.RoomNotFound,
            _ => NetFailure.Unknown,
        };

        public static NetFailure FromCode(int code, bool joining)
        {
            if (code == 16004) return NetFailure.RoomFull; // Lobby: LobbyFull
            if (code == 15010) return NetFailure.ServersBusy; // Relay: NoSuitableRelay ("try again later")
            if (code == CommonErrorCodes.TransportError || code == CommonErrorCodes.Timeout) return NetFailure.NoInternet;
            if (code == CommonErrorCodes.TooManyRequests || code == CommonErrorCodes.ServiceUnavailable) return NetFailure.ServersBusy;
            if (code == CommonErrorCodes.Forbidden || code == CommonErrorCodes.ProjectPolicyAccessDenied) return NetFailure.ServiceLimit;
            if (code == CommonErrorCodes.NotFound && joining) return NetFailure.RoomNotFound;
            if (code < 10000) return NetFailure.Unknown;
            return (code % 1000) switch
            {
                402 or 403 => NetFailure.ServiceLimit,
                429 or 503 => NetFailure.ServersBusy,
                404 when joining => NetFailure.RoomNotFound,
                9 when joining => NetFailure.RoomNotFound, // Relay: JoinCodeNotFound (15009)
                _ => NetFailure.Unknown,
            };
        }

        private static NetFailure FromText(string m, bool joining)
        {
            if (Has(m, "quota") || Has(m, "free tier") || Has(m, "limit exceeded") || Has(m, "forbidden")) return NetFailure.ServiceLimit;
            if (Has(m, "rate limit") || Has(m, "too many requests") || Has(m, "unavailable")) return NetFailure.ServersBusy;
            if (joining && (Has(m, "not found") || Has(m, "notfound") || m.Contains("404"))) return NetFailure.RoomNotFound;
            if (Has(m, "full")) return NetFailure.RoomFull;
            if (Has(m, "network") || Has(m, "connect") || Has(m, "timeout") || Has(m, "timed out")) return NetFailure.NoInternet;
            return NetFailure.Unknown;
        }

        private static bool Has(string s, string part) => s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>English message (also the localization key) shown under the room buttons.</summary>
        public static string Message(NetFailure kind, bool joining) => kind switch
        {
            NetFailure.RoomNotFound => "Room not found. Check the code.",
            NetFailure.RoomFull => "This room is full (4 players max).",
            NetFailure.NoInternet => "No connection to the server. Check your internet.",
            NetFailure.ServiceLimit => "Free server limit reached. Wait until other players finish their games and try again.",
            NetFailure.ServersBusy => "Online servers are busy. Wait a minute and try again.",
            _ => joining ? "Couldn't join the room." : "Couldn't create a room.",
        };
    }
}
