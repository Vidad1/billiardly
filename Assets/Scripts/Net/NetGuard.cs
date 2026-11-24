using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Net
{
    /// <summary>
    /// Host-side checks for what clients send. A modified client can send anything, so the host never trusts a message:
    ///  • rate limit per client and message type (a flood is dropped, the host doesn't amplify it to everyone);
    ///  • size limit for a message;
    ///  • numbers must be finite (NaN or ∞ in a shot or a position would break the physics for the whole room) and in range.
    /// </summary>
    public static class NetGuard
    {
        /// <summary>The biggest message a client may send (a lobby state or a match command is far smaller).</summary>
        public const int MaxClientMessage = 4096;

        private struct Bucket
        {
            public float Tokens, Last;
        }

        private static readonly Dictionary<(ulong, string), Bucket> Buckets = new Dictionary<(ulong, string), Bucket>();

        /// <summary>Token bucket: on average perSecond messages, bursts up to burst. false — drop this one.</summary>
        public static bool Allow(ulong sender, string kind, float perSecond, float burst)
        {
            float now = Time.unscaledTime;
            var key = (sender, kind);
            if (!Buckets.TryGetValue(key, out var b)) b = new Bucket { Tokens = burst, Last = now };
            b.Tokens = Mathf.Min(burst, b.Tokens + (now - b.Last) * perSecond);
            b.Last = now;
            bool ok = b.Tokens >= 1f;
            if (ok) b.Tokens -= 1f;
            Buckets[key] = b;
            if (!ok) Warn(sender, $"too many '{kind}' messages");
            return ok;
        }

        /// <summary>The client left: forget its counters.</summary>
        public static void Forget(ulong sender)
        {
            var gone = new List<(ulong, string)>();
            foreach (var k in Buckets.Keys) if (k.Item1 == sender) gone.Add(k);
            foreach (var k in gone) Buckets.Remove(k);
        }

        public static void Reset() => Buckets.Clear();

        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        private static readonly Dictionary<ulong, float> LastWarn = new Dictionary<ulong, float>();

        /// <summary>Log a rejected message (at most once a second per client, so a flood doesn't flood the log too).</summary>
        public static void Warn(ulong sender, string what)
        {
            float now = Time.unscaledTime;
            if (LastWarn.TryGetValue(sender, out var t) && now - t < 1f) return;
            LastWarn[sender] = now;
            Debug.LogWarning($"[Net] client {sender}: {what} — ignored");
        }
    }
}
